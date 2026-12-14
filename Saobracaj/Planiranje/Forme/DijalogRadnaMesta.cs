using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Pravilo 8.16: posle promene vremena taskova (gantogram JOBS-a, Vremena, kašnjenje, završetak) program ne pomera radna mesta sam,
    // nego javlja koja mesta više ne prate task i predlaže nova vremena (TaskPravila.PomeriTacku); korisnik bira šta se pomera.
    // Mesto sa poslatim ili prihvaćenim zadatkom nije unapred čekirano: pomera se i zadatak, a radniku treba javiti.
    internal sealed class DijalogRadnaMesta : Form
    {
        private const string KolonaPomeri = "Pomeri";
        private readonly DataGridView tabela = EkranOP.NovaTabela("RB");
        private readonly List<TaskRepo.PomeranjeMesta> predlozi;

        private DijalogRadnaMesta(List<TaskRepo.PomeranjeMesta> predlozi)
        {
            this.predlozi = predlozi;
            Text = "Radna mesta posle promene vremena taskova";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(Theme.Dp(1050), Theme.Dp(420));
            Font = Theme.Tekstualni(9.5f);
            BackColor = Color.White;

            var opis = new Label
            {
                Dock = DockStyle.Top, Height = Theme.Dp(46), Padding = new Padding(Theme.Dp(10), Theme.Dp(6), Theme.Dp(10), 0),
                Text = "Vremena taskova su promenjena, a ova radna mesta i dalje imaju stara vremena. Čekirana mesta se pomeraju na predložena vremena.\n" +
                       "Mesto sa poslatim zadatkom nije čekirano: ako ga pomerite, pomera se i zadatak, pa radniku treba javiti."
            };
            var t = new DataTable();
            t.Columns.Add("RB", typeof(int));
            t.Columns.Add(KolonaPomeri, typeof(bool));
            foreach (string k in new[] { "Task", "Radno mesto", "Osoba", "Zadatak", "Sada", "Predlog" }) t.Columns.Add(k);
            for (int i = 0; i < predlozi.Count; i++)
            {
                TaskRepo.PomeranjeMesta p = predlozi[i];
                bool poslat = Poslat(p.Mesto);
                t.Rows.Add(i, !poslat, p.Task.ID, TaskOsoba.NazivUloge(p.Mesto.Uloga) + (string.IsNullOrEmpty(p.Mesto.Napomena) ? "" : " · " + p.Mesto.Napomena),
                    p.Mesto.Osoba ?? "", p.Mesto.StatusZadatka ?? "", Period(p.Mesto.Od, p.Mesto.Do), Period(p.NovoOd, p.NovoDo));
            }
            tabela.Dock = DockStyle.Fill;
            tabela.ReadOnly = false;
            tabela.DataBindingComplete += (s, e) =>
            {
                tabela.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
                foreach (DataGridViewColumn c in tabela.Columns)
                {
                    c.ReadOnly = c.Name != KolonaPomeri;
                    c.FillWeight = c.Name == KolonaPomeri || c.Name == "Task" ? 45 : c.Name == "Sada" || c.Name == "Predlog" ? 150 : 100;
                }
            };
            tabela.CurrentCellDirtyStateChanged += (s, e) => { if (tabela.IsCurrentCellDirty) tabela.CommitEdit(DataGridViewDataErrorContexts.Commit); };

            var dugmad = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Dp(46), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Theme.Dp(8)) };
            var ok = new Button { Text = "Pomeri čekirana", DialogResult = DialogResult.OK, AutoSize = true };
            var ne = new Button { Text = "Ne menjaj", DialogResult = DialogResult.Cancel, AutoSize = true };
            ThemeApplier.StilDugmeta(ok, true);
            ThemeApplier.StilDugmeta(ne, false);
            dugmad.Controls.Add(ok);
            dugmad.Controls.Add(ne);
            AcceptButton = ok;
            CancelButton = ne;

            Controls.Add(tabela);
            Controls.Add(opis);
            Controls.Add(dugmad);
            Shown += (s, e) => tabela.DataSource = t;
        }

        private static bool Poslat(TaskOsoba m)
        {
            return m.StatusZadatka == "POSLAT" || m.StatusZadatka == "PRIHVACEN";
        }

        private static string Period(DateTime od, DateTime doV)
        {
            return od.ToString("dd.MM. HH:mm") + " – " + doV.ToString("dd.MM. HH:mm");
        }

        private List<TaskRepo.PomeranjeMesta> Cekirana()
        {
            var t = (DataTable)tabela.DataSource;
            return t.Rows.Cast<DataRow>().Where(r => Convert.ToBoolean(r[KolonaPomeri])).Select(r => predlozi[Convert.ToInt32(r["RB"])]).ToList();
        }

        // Mesta otvorenih i lansiranih taskova kojima se promenio polazak ili kraj, a mesto se ne poklapa sa predlogom.
        internal static List<TaskRepo.PomeranjeMesta> Predlozi(IEnumerable<TaskOP> pre, IEnumerable<TaskOP> posle)
        {
            var lista = new List<TaskRepo.PomeranjeMesta>();
            Dictionary<int, TaskOP> stari = pre.GroupBy(x => x.ID).ToDictionary(g => g.Key, g => g.First());
            foreach (TaskOP n in posle)
            {
                TaskOP s;
                if (n.Status != StatusTaska.Otvoren && n.Status != StatusTaska.Lansiran) continue;
                if (!stari.TryGetValue(n.ID, out s) || !s.Od.HasValue || !s.Do.HasValue || !n.Od.HasValue || !n.Do.HasValue) continue;
                if (s.Od == n.Od && s.Do == n.Do) continue;
                foreach (TaskOsoba m in n.Osoblje)
                {
                    DateTime od = TaskPravila.PomeriTacku(m.Od, s.Od.Value, s.Do.Value, n.Od.Value, n.Do.Value);
                    DateTime doV = TaskPravila.PomeriTacku(m.Do, s.Od.Value, s.Do.Value, n.Od.Value, n.Do.Value);
                    if (od != m.Od || doV != m.Do) lista.Add(new TaskRepo.PomeranjeMesta { Task = n, Mesto = m, NovoOd = od, NovoDo = doV });
                }
            }
            return lista;
        }

        // Javlja (ako ima šta) i upisuje izbor; vraća true kad je nešto pomereno.
        internal static async Task<bool> Ponudi(Form vlasnik, IEnumerable<TaskOP> pre, IEnumerable<TaskOP> posle)
        {
            if (pre == null || posle == null) return false;
            List<TaskRepo.PomeranjeMesta> predlozi = Predlozi(pre, posle);
            if (predlozi.Count == 0) return false;
            List<TaskRepo.PomeranjeMesta> izabrana;
            using (var d = new DijalogRadnaMesta(predlozi))
            {
                if (d.ShowDialog(vlasnik) != DialogResult.OK) return false;
                izabrana = d.Cekirana();
            }
            if (izabrana.Count == 0) return false;
            bool upisano = false;
            await EkranOP.Ucitaj(vlasnik, () => { TaskRepo.PomeriMesta(izabrana); return true; }, _ => upisano = true);
            return upisano;
        }
    }
}
