using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // JOBS, dugme i desni klik „Dokumentacija“: dokumenta posla po vrsti, kao forma Dokumenta najava.
    // Fajlovi se dodaju dugmetom ili prevlačenjem na tabelu; dokumenta izvorne najave se vide, ali se ne menjaju.
    internal sealed class frmOPJobsDokumenta : BaseForm
    {
        private static readonly Color BojaNedostaje = ColorTranslator.FromHtml("#C62828");
        private static readonly Color BojaIma = ColorTranslator.FromHtml("#2F6B4F");

        private readonly int jobId;
        private readonly DataGridView tabDokumenta = EkranOP.NovaTabela("ID");
        private readonly ComboBox cboVrsta = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Label lblOcekivano = new Label();
        private readonly Label lblStanje = new Label();
        private readonly Button btnDodaj = new Button { Text = "Dodaj fajlove…" };
        private readonly Button btnObrisi = new Button { Text = "Obriši" };
        private JobsDokumentaRepo.DokumentaPosla podaci;

        internal frmOPJobsDokumenta(int jobId)
        {
            this.jobId = jobId;
            Text = "Dokumentacija · posao " + jobId;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            PrimeniIzgled();
        }

        private static FlowLayoutPanel Traka(params Control[] stavke)
        {
            var t = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(Theme.Dp(8), Theme.Dp(6), Theme.Dp(8), Theme.Dp(4)) };
            foreach (Control c in stavke)
            {
                var b = c as Button;
                if (b != null)
                {
                    ThemeApplier.StilDugmeta(b, b == stavke.OfType<Button>().First());
                    b.Height = Theme.Dp(30);
                    b.Width = TextRenderer.MeasureText(b.Text, Theme.Tekstualni(9f, true)).Width + Theme.Dp(24);
                    b.Margin = new Padding(0, Theme.Dp(2), Theme.Dp(6), Theme.Dp(2));
                }
                else if (c is Label)
                {
                    c.AutoSize = true;
                    c.Font = Theme.Tekstualni(9f, true);
                    c.ForeColor = Theme.TekstSporedni;
                    c.Margin = new Padding(0, Theme.Dp(9), Theme.Dp(6), 0);
                }
                else
                {
                    c.Font = Theme.Tekstualni(9.5f);
                    c.Margin = new Padding(0, Theme.Dp(5), Theme.Dp(10), 0);
                }
                t.Controls.Add(c);
            }
            return t;
        }

        private void PrimeniIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Planiranje / JOBS", "Dokumentacija · posao " + jobId, null);

            cboVrsta.Items.AddRange(JobsDokumentaRepo.Vrste.Select(v => (object)v[0]).ToArray());
            cboVrsta.SelectedItem = JobsDokumentaRepo.Ostalo;
            cboVrsta.Width = Theme.Dp(170);
            btnDodaj.Click += (s, e) => IzaberiFajlove();
            btnObrisi.Click += (s, e) => { var _ = Obrisi(); };
            FlowLayoutPanel traka = Traka(btnDodaj, new Label { Text = "Vrsta" }, cboVrsta,
                EkranOP.Dugme("Otvori", (s, e) => Otvori()),
                EkranOP.Dugme("Otvori folder", (s, e) => OtvoriFolder()),
                btnObrisi,
                EkranOP.Dugme("Objedini u PDF", (s, e) => { var _ = Objedini(); }),
                EkranOP.Dugme("Osveži", (s, e) => { var _ = Ucitaj(); }),
                EkranOP.Dugme("Zatvori", (s, e) => Close()));

            lblOcekivano.Dock = DockStyle.Top;
            lblOcekivano.Height = Theme.Dp(26);
            lblOcekivano.Padding = new Padding(Theme.Dp(10), Theme.Dp(4), Theme.Dp(10), 0);
            lblOcekivano.Font = Theme.Tekstualni(9f, true);
            lblStanje.Dock = DockStyle.Bottom;
            lblStanje.Height = Theme.Dp(24);
            lblStanje.Padding = new Padding(Theme.Dp(10), Theme.Dp(4), Theme.Dp(10), 0);
            lblStanje.Font = Theme.Tekstualni(9f);
            lblStanje.ForeColor = Theme.TekstSporedni;
            lblStanje.Text = "Fajlove možete i da prevučete na tabelu; dodaju se kao izabrana vrsta.";

            tabDokumenta.Dock = DockStyle.Fill;
            tabDokumenta.AllowDrop = true;
            tabDokumenta.DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) && btnDodaj.Enabled ? DragDropEffects.Copy : DragDropEffects.None;
            tabDokumenta.DragDrop += (s, e) =>
            {
                var fajlovi = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (fajlovi != null && fajlovi.Length > 0) { var _ = Dodaj(fajlovi); }
            };
            tabDokumenta.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Otvori(); };
            tabDokumenta.DataBindingComplete += (s, e) =>
            {
                tabDokumenta.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
                if (tabDokumenta.Columns.Contains("Putanja")) tabDokumenta.Columns["Putanja"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                if (tabDokumenta.Columns.Contains("Dodato")) tabDokumenta.Columns["Dodato"].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
            };
            // Dokumenta najave su samo za pregled.
            tabDokumenta.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var v = tabDokumenta.Rows[e.RowIndex].DataBoundItem as DataRowView;
                if (v != null && Convert.ToString(v["Izvor"]) != "JOBS") e.CellStyle.ForeColor = Theme.TekstSporedni;
            };

            var okvir = new Panel { BackColor = Color.White };
            var sadrzaj = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(8), Theme.Dp(2), Theme.Dp(8), Theme.Dp(4)), BackColor = Color.White };
            sadrzaj.Controls.Add(tabDokumenta);
            okvir.Controls.Add(sadrzaj);
            okvir.Controls.Add(lblStanje);
            okvir.Controls.Add(lblOcekivano);
            okvir.Controls.Add(traka);

            Load += (s, e) => { var _ = Ucitaj(); };
            izgled.Zavrsi(okvir, 1100, 600);
            izgled.PrikaziDelove(false, true, 0);
        }

        private async Task Ucitaj()
        {
            int id = jobId;
            await EkranOP.Ucitaj(this, () => JobsDokumentaRepo.Ucitaj(id), d =>
            {
                podaci = d;
                tabDokumenta.DataSource = d.Lista;
                btnDodaj.Enabled = d.ImaTabelu;
                btnObrisi.Enabled = d.ImaTabelu;
                PrikaziOcekivano();
            });
        }

        // Dokumenta koja tip prevoza traži (kao na najavi), sa oznakom koja nedostaju.
        private void PrikaziOcekivano()
        {
            if (!podaci.ImaTabelu)
            {
                lblOcekivano.Text = "Dokumenta JOBS-a se upisuju tek posle skripte OP_046_JobsDokumenta.sql na bazi." + (podaci.NajavaID.HasValue ? " Dokumenta najave se vide." : "");
                lblOcekivano.ForeColor = BojaNedostaje;
                return;
            }
            string[] ocekivana = JobsDokumentaRepo.Ocekivana(podaci.TipPrevoza);
            var ima = new HashSet<string>(podaci.Lista.Rows.Cast<DataRow>().Select(r => Convert.ToString(r["Vrsta"])));
            List<string> nedostaje = ocekivana.Where(v => !ima.Contains(v)).ToList();
            string tip = string.IsNullOrEmpty(podaci.TipPrevoza) ? "tip prevoza nije unet" : "tip prevoza „" + podaci.TipPrevoza + "“";
            if (ocekivana.Length == 0) lblOcekivano.Text = "Dokumenata: " + podaci.Lista.Rows.Count + " (" + tip + ")";
            else lblOcekivano.Text = "Za " + tip + " potrebno: " + string.Join(", ", ocekivana)
                + (nedostaje.Count == 0 ? " · sve je dodato." : " · nedostaje: " + string.Join(", ", nedostaje));
            lblOcekivano.ForeColor = nedostaje.Count > 0 ? BojaNedostaje : BojaIma;
            // Predlog vrste za sledeći fajl: prvo dokument koji nedostaje.
            if (nedostaje.Count > 0 && Convert.ToString(cboVrsta.SelectedItem) == JobsDokumentaRepo.Ostalo) cboVrsta.SelectedItem = nedostaje[0];
        }

        private void IzaberiFajlove()
        {
            using (var dlg = new OpenFileDialog { Multiselect = true, Title = "Dokumenta za posao " + jobId + " (" + cboVrsta.SelectedItem + ")", Filter = "Svi fajlovi (*.*)|*.*|PDF (*.pdf)|*.pdf|Slike|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff" })
                if (dlg.ShowDialog(this) == DialogResult.OK) { var _ = Dodaj(dlg.FileNames); }
        }

        private async Task Dodaj(string[] fajlovi)
        {
            if (podaci == null || !podaci.ImaTabelu) { EkranOP.Poruka(this, "Dokumenta JOBS-a se upisuju tek posle skripte OP_046_JobsDokumenta.sql na bazi."); return; }
            string vrsta = Convert.ToString(cboVrsta.SelectedItem);
            int id = jobId;
            List<string> samoFajlovi = fajlovi.Where(File.Exists).ToList();
            if (samoFajlovi.Count < fajlovi.Length) EkranOP.Poruka(this, "Folderi se ne dodaju, samo fajlovi.");
            if (samoFajlovi.Count == 0) return;
            await EkranOP.Ucitaj(this, () =>
            {
                var greske = new List<string>();
                int dodato = 0;
                foreach (string f in samoFajlovi)
                {
                    try { JobsDokumentaRepo.Dodaj(id, vrsta, f, null); dodato++; }
                    catch (Exception ex) { greske.Add(Path.GetFileName(f) + ": " + ex.Message); }
                }
                return new { Dodato = dodato, Greske = greske };
            }, r =>
            {
                lblStanje.Text = vrsta + ": dodato " + r.Dodato + (r.Dodato == 1 ? " fajl." : " fajla/fajlova.");
                if (r.Greske.Count > 0) EkranOP.Poruka(this, "Nisu dodati:" + Environment.NewLine + string.Join(Environment.NewLine, r.Greske));
                var _ = Ucitaj();
            });
        }

        private DataRow Izabran()
        {
            return EkranOP.Izabran(tabDokumenta);
        }

        private void Otvori()
        {
            DataRow r = Izabran();
            if (r == null) { EkranOP.Poruka(this, "Izaberite dokument."); return; }
            string putanja = Convert.ToString(r["Putanja"]);
            try
            {
                if (!File.Exists(putanja)) throw new FileNotFoundException("Fajl nije dostupan: " + putanja);
                Process.Start(putanja);
            }
            catch (Exception ex) { EkranOP.Greska(this, ex); }
        }

        private void OtvoriFolder()
        {
            string folder = JobsDokumentaRepo.FolderPosla(jobId);
            try
            {
                if (!Directory.Exists(folder)) { EkranOP.Poruka(this, "Folder posla još ne postoji (nastaje sa prvim dodatim fajlom):" + Environment.NewLine + folder); return; }
                Process.Start("explorer.exe", "\"" + folder + "\"");
            }
            catch (Exception ex) { EkranOP.Greska(this, ex); }
        }

        private async Task Obrisi()
        {
            DataRow r = Izabran();
            if (r == null) { EkranOP.Poruka(this, "Izaberite dokument."); return; }
            if (Convert.ToString(r["Izvor"]) != "JOBS") { EkranOP.Poruka(this, "Dokument najave se menja na formi Dokumenta najava."); return; }
            int dok = Convert.ToInt32(r["ID"]);
            if (!EkranOP.Potvrdi(this, "Ukloniti " + r["Fajl"] + " iz dokumentacije posla? Fajl ostaje na serveru, kao i kod najave.")) return;
            int id = jobId;
            await EkranOP.Ucitaj(this, () => { JobsDokumentaRepo.Obrisi(id, dok); return true; }, _ => { var __ = Ucitaj(); });
        }

        // PDF-ovi i slike iz liste (redom kao u tabeli) u jedan PDF, kao „formiraj pdf“ na najavi.
        private async Task Objedini()
        {
            if (podaci == null || podaci.Lista.Rows.Count == 0) { EkranOP.Poruka(this, "Posao nema dokumenata."); return; }
            List<string> putanje = tabDokumenta.Rows.Cast<DataGridViewRow>().Select(x => x.DataBoundItem as DataRowView)
                .Where(x => x != null).Select(x => Convert.ToString(x["Putanja"])).ToList();
            int id = jobId;
            await EkranOP.Ucitaj(this, () =>
            {
                int preskoceno;
                string cilj = JobsDokumentaRepo.Objedini(id, putanje, out preskoceno);
                return new { Cilj = cilj, Preskoceno = preskoceno };
            }, r =>
            {
                lblStanje.Text = "Objedinjen PDF: " + r.Cilj + (r.Preskoceno > 0 ? " (preskočeno " + r.Preskoceno + ": nije PDF ni slika ili nije dostupno)" : "");
                try { Process.Start(r.Cilj); }
                catch (Exception ex) { EkranOP.Greska(this, ex); }
            });
        }
    }
}
