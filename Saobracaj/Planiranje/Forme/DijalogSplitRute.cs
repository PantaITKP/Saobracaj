using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using MessageBox = Saobracaj.Lokalizacija.Poruka;

namespace Saobracaj.Planiranje.Forme
{
    // Predlog splita taska (PredlogSplita): ruta se deli na stanicama gde se menja elektrifikacija, a bruto svakog dela rute
    // na delove koje dozvoljava najmanja masa trasa tog dela. Korisnik čekira stanice i menja bruto delova, a ispod se
    // odmah vidi koji taskovi nastaju. Rezultat (Delovi) je proveren, a upis radi ekran Taskovi.
    internal sealed class DijalogSplitRute : Form
    {
        private static readonly CultureInfo Kultura = CultureInfo.GetCultureInfo("sr-Latn-RS");
        private static readonly Color BojaGreske = ColorTranslator.FromHtml("#C62828");
        private const string KolonaBruto = "Bruto delova t";

        private readonly CheckedListBox lista = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
        private readonly DataGridView tabDelovi = EkranOP.NovaTabela("A", "B");
        private readonly CheckBox chkLokomotive = new CheckBox { Text = "Lokomotive taska i na ostalim bruto delovima (inače ih ima samo prvi)", AutoSize = true };
        private readonly Label lblDelovi = new Label { Dock = DockStyle.Fill, AutoSize = false };
        private readonly List<int> indeksi = new List<int>();
        private readonly TaskOP task;
        private readonly Func<int, string> naziv;
        private readonly Func<int, int, bool?> elektro;
        private readonly Func<int, decimal?> masaTrase;
        private readonly List<int> promeneElektro;
        // Bruto delova koji je korisnik upisao za deo rute (od–do indeks stanice), da ostane kad se čekira druga stanica.
        private readonly Dictionary<string, string> upisano = new Dictionary<string, string>();
        private bool punim;

        internal List<TaskOP> Delovi { get; private set; }
        // Split rute kad se ruta deli (i ako se delovi dele i po brutu), inače split bruto.
        internal string Vrsta { get; private set; }
        internal bool BrutoSeDeli => task.Najave.Count == 1;

        internal DijalogSplitRute(TaskOP t, Func<int, string> naziv, ICollection<int> promeneTrase, Func<int, int, bool?> elektrificirana, Func<int, decimal?> masaTrase)
        {
            task = t;
            this.naziv = naziv;
            elektro = elektrificirana;
            this.masaTrase = masaTrase;
            promeneElektro = PredlogSplita.PromeneElektrifikacije(t, elektrificirana);
            Text = "Predlog splita · task " + t.ID;
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ClientSize = new Size(Theme.Dp(820), Theme.Dp(760));
            Font = Theme.Tekstualni(9.5f);

            for (int i = 1; i < t.Stanice.Count - 1; i++)
            {
                indeksi.Add(i);
                var oznake = new List<string>();
                if (promeneElektro.Contains(i))
                    oznake.Add("promena elektrifikacije (" + Elektro(elektrificirana(t.Stanice[i - 1].StanicaID, t.Stanice[i].StanicaID)) + " → "
                        + Elektro(elektrificirana(t.Stanice[i].StanicaID, t.Stanice[i + 1].StanicaID)) + ")");
                if (promeneTrase.Contains(i)) oznake.Add("promena trase");
                lista.Items.Add(naziv(t.Stanice[i].StanicaID) + "   ·   km " + t.Stanice[i].Km.ToString("#,##0.0", Kultura)
                    + (oznake.Count > 0 ? "   ← " + string.Join(", ", oznake) : ""));
            }
            // Predlog: podela na svakoj promeni elektrifikacije.
            foreach (int i in promeneElektro) lista.SetItemChecked(indeksi.IndexOf(i), true);
            // CheckedIndices se menja tek posle ItemCheck, zato se delovi računaju kad se događaj završi.
            lista.ItemCheck += (s, e) => { if (!punim) BeginInvoke((Action)PrikaziDelove); };

            decimal? masaCele = PredlogSplita.NajmanjaMasa(t, 0, t.Stanice.Count - 1, masaTrase);
            var opis = new Label
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                Text = naziv(t.OdID) + " – " + naziv(t.DoID) + " · " + t.Km.ToString("#,##0.0", Kultura) + " km · bruto " + t.BrutoT.ToString("#,##0.#", Kultura) + " t · "
                    + t.BrojKola + " EA" + (masaCele.HasValue ? " · najmanja masa trasa " + masaCele.Value.ToString("#,##0.#", Kultura) + " t" : " · trase nemaju masu") + "\n"
                    + "Predlog: ruta se deli gde se menja elektrifikacija (" + (promeneElektro.Count == 0 ? "nema promene" : promeneElektro.Count + (promeneElektro.Count == 1 ? " stanica" : " stanice")) + "), "
                    + "a bruto dela rute na delove do najmanje mase trasa tog dela. Promenite čekirane stanice i bruto delova kako želite; task " + t.ID + " se stornira."
            };

            tabDelovi.ReadOnly = false;
            tabDelovi.EditMode = DataGridViewEditMode.EditOnEnter;
            tabDelovi.SelectionMode = DataGridViewSelectionMode.CellSelect;
            tabDelovi.DataBindingComplete += (s, e) =>
            {
                tabDelovi.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
                foreach (DataGridViewColumn c in tabDelovi.Columns)
                {
                    c.ReadOnly = c.Name != KolonaBruto || !BrutoSeDeli;
                    c.SortMode = DataGridViewColumnSortMode.NotSortable;
                }
                if (tabDelovi.Columns.Contains(KolonaBruto))
                {
                    DataGridViewColumn b = tabDelovi.Columns[KolonaBruto];
                    b.DefaultCellStyle.BackColor = BrutoSeDeli ? Color.FromArgb(255, 250, 225) : b.DefaultCellStyle.BackColor;
                    b.ToolTipText = BrutoSeDeli ? "Bruto delova, npr. 1000; 1000; 500. Jedan broj: deo rute se ne deli po brutu." : "Task nosi više JOBS-ova: bruto se ne deli.";
                }
            };
            tabDelovi.CellEndEdit += (s, e) =>
            {
                if (e.RowIndex < 0 || tabDelovi.Columns[e.ColumnIndex].Name != KolonaBruto) return;
                var v = tabDelovi.Rows[e.RowIndex].DataBoundItem as DataRowView;
                if (v != null) upisano[v["A"] + "-" + v["B"]] = Convert.ToString(v[KolonaBruto]);
                BeginInvoke((Action)PrikaziPregled);
            };

            lblDelovi.Padding = new Padding(Theme.Dp(2), Theme.Dp(4), Theme.Dp(2), 0);
            lblDelovi.Font = Theme.Tekstualni(9.5f, true);

            var trakaStanica = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
            trakaStanica.Controls.Add(MaloDugme("Predlog po elektrifikaciji", (s, e) => Cekiraj(promeneElektro)));
            trakaStanica.Controls.Add(MaloDugme("Bez podele rute", (s, e) => Cekiraj(new List<int>())));
            trakaStanica.Controls.Add(MaloDugme("Predlog bruta", (s, e) => { upisano.Clear(); PrikaziDelove(); }));

            var dugmad = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
            var ok = new Button { Text = "Podeli", AutoSize = true };
            var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, AutoSize = true };
            ThemeApplier.StilDugmeta(ok, true);
            ThemeApplier.StilDugmeta(ne, false);
            ok.Click += (s, e) => Potvrdi();
            dugmad.Controls.Add(ok);
            dugmad.Controls.Add(ne);

            var mreza = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(Theme.Dp(10)) };
            mreza.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            mreza.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Dp(64)));
            mreza.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Dp(22)));
            mreza.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            mreza.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            mreza.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Dp(22)));
            mreza.RowStyles.Add(new RowStyle(SizeType.Percent, 30));
            mreza.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            mreza.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
            mreza.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            mreza.Controls.Add(opis, 0, 0);
            mreza.Controls.Add(Naslov("Stanice na kojima se ruta deli"), 0, 1);
            mreza.Controls.Add(lista, 0, 2);
            mreza.Controls.Add(trakaStanica, 0, 3);
            mreza.Controls.Add(Naslov("Delovi rute i bruto (žuto polje se menja)"), 0, 4);
            tabDelovi.Dock = DockStyle.Fill;
            mreza.Controls.Add(tabDelovi, 0, 5);
            mreza.Controls.Add(chkLokomotive, 0, 6);
            mreza.Controls.Add(lblDelovi, 0, 7);
            mreza.Controls.Add(dugmad, 0, 8);
            chkLokomotive.Visible = t.Lokomotive.Count > 0;
            chkLokomotive.CheckedChanged += (s, e) => PrikaziPregled();
            Controls.Add(mreza);
            CancelButton = ne;
            PrikaziDelove();
        }

        private static string Elektro(bool? e)
        {
            return e.HasValue ? (e.Value ? "elektro" : "bez mreže") : "?";
        }

        private static Label Naslov(string tekst)
        {
            return new Label { Text = tekst, Dock = DockStyle.Fill, Font = Theme.Tekstualni(9.5f, true), ForeColor = Theme.Tekst };
        }

        private static Button MaloDugme(string tekst, EventHandler klik)
        {
            var b = new Button { Text = tekst, AutoSize = true, Margin = new Padding(0, Theme.Dp(4), Theme.Dp(6), 0) };
            ThemeApplier.StilDugmeta(b, false);
            b.Click += klik;
            return b;
        }

        private void Cekiraj(ICollection<int> mesta)
        {
            punim = true;
            try
            {
                for (int i = 0; i < indeksi.Count; i++) lista.SetItemChecked(i, mesta.Contains(indeksi[i]));
            }
            finally { punim = false; }
            PrikaziDelove();
        }

        private List<int> Cekirane()
        {
            return lista.CheckedIndices.Cast<int>().Select(x => indeksi[x]).OrderBy(x => x).ToList();
        }

        private List<int> Granice()
        {
            List<int> g = Cekirane();
            g.Insert(0, 0);
            g.Add(task.Stanice.Count - 1);
            return g;
        }

        // Elektrifikacija dela rute po deonicama: Da, Ne, Delimično ili nepoznato.
        private string ElektroDela(int a, int b)
        {
            var vrednosti = new List<bool?>();
            for (int i = a + 1; i <= b; i++) vrednosti.Add(elektro(task.Stanice[i - 1].StanicaID, task.Stanice[i].StanicaID));
            List<bool> poznate = vrednosti.Where(v => v.HasValue).Select(v => v.Value).ToList();
            if (poznate.Count == 0) return "–";
            string tekst = poznate.All(v => v) ? "Da" : poznate.All(v => !v) ? "Ne" : "Delimično";
            return poznate.Count < vrednosti.Count ? tekst + " (delom nepoznato)" : tekst;
        }

        // Tabela delova rute sa predlogom bruta; upisani bruto ostaje za isti deo rute.
        private void PrikaziDelove()
        {
            if (IsDisposed) return;
            List<int> g = Granice();
            var tab = new DataTable();
            tab.Columns.Add("A", typeof(int));
            tab.Columns.Add("B", typeof(int));
            foreach (string k in new[] { "Deo", "Od – Do", "Km", "Elektrifikacija", "Najmanja masa trasa t", KolonaBruto }) tab.Columns.Add(k);
            for (int i = 0; i + 1 < g.Count; i++)
            {
                int a = g[i], b = g[i + 1];
                decimal? masa = PredlogSplita.NajmanjaMasa(task, a, b, masaTrase);
                string bruto;
                if (!BrutoSeDeli || !upisano.TryGetValue(a + "-" + b, out bruto))
                    bruto = PredlogSplita.Tekst(BrutoSeDeli ? PredlogSplita.DeloviBruta(task.BrutoT, masa) : new List<decimal> { task.BrutoT });
                tab.Rows.Add(a, b, i + 1, naziv(task.Stanice[a].StanicaID) + " – " + naziv(task.Stanice[b].StanicaID),
                    (task.Stanice[b].Km - task.Stanice[a].Km).ToString("#,##0.0", Kultura), ElektroDela(a, b),
                    masa.HasValue ? masa.Value.ToString("#,##0.#", Kultura) : "–", bruto);
            }
            tabDelovi.DataSource = tab;
            PrikaziPregled();
        }

        private List<List<decimal>> BrutoPoDelu()
        {
            var rez = new List<List<decimal>>();
            foreach (DataGridViewRow r in tabDelovi.Rows)
            {
                var v = r.DataBoundItem as DataRowView;
                if (v == null) continue;
                try { rez.Add(PredlogSplita.Citaj(Convert.ToString(v[KolonaBruto]))); }
                catch (InvalidOperationException ex) { throw new InvalidOperationException("Deo " + v["Deo"] + ": " + ex.Message); }
            }
            return rez;
        }

        // „Nastaje 4 taska: 1. Šabac – Ruma, 1.000 t, 9 EA …“ ili greška (crveno) dok podela nije ispravna.
        private void PrikaziPregled()
        {
            if (IsDisposed) return;
            try
            {
                List<TaskOP> delovi = PredlogSplita.Podeli(task, Cekirane(), BrutoPoDelu(), chkLokomotive.Checked);
                lblDelovi.ForeColor = Theme.Tekst;
                lblDelovi.Text = "Nastaje " + delovi.Count + (delovi.Count < 5 ? " taska" : " taskova") + ":\n"
                    + string.Join("\n", delovi.Select((x, i) => (i + 1) + ". " + naziv(x.OdID) + " – " + naziv(x.DoID) + " · " + x.Km.ToString("#,##0.0", Kultura) + " km · "
                        + x.BrutoT.ToString("#,##0.#", Kultura) + " t · " + x.BrojKola + " EA" + (x.ETD.HasValue ? " · ETD " + x.ETD.Value.ToString("dd.MM. HH:mm") : "")));
            }
            catch (InvalidOperationException ex)
            {
                lblDelovi.ForeColor = BojaGreske;
                lblDelovi.Text = ex.Message;
            }
        }

        private void Potvrdi()
        {
            tabDelovi.EndEdit();
            try
            {
                Delovi = PredlogSplita.Podeli(task, Cekirane(), BrutoPoDelu(), chkLokomotive.Checked);
                Vrsta = Cekirane().Count > 0 ? NastanakTaska.SplitRute : NastanakTaska.SplitBruto;
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult = DialogResult.OK;
        }
    }
}
