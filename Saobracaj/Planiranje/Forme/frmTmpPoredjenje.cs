using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Rezultat poređenja: zbirno, po najavi, po lokomotivi i oba plana na istoj traci. Planove ne menja; upisuje samo odgovor operatike.
    internal sealed class frmTmpPoredjenje : Form
    {
        private static readonly Color Drugacije = ColorTranslator.FromHtml("#FFF4D6");
        private readonly RezultatPoredjenja rez;
        private readonly int poredjenjeID;
        private readonly string izvorTeksta, tekstCoveka, tekstPrograma;
        private readonly Func<int, string> naziv;
        private readonly DataGridView tabZbir = frmTmpJobsPlan.SlobodnaTabela(), tabNajave = frmTmpJobsPlan.SlobodnaTabela(), tabLok = frmTmpJobsPlan.SlobodnaTabela();
        private readonly KontrolaTrakePoredjenja traka = new KontrolaTrakePoredjenja { Dock = DockStyle.Fill };
        private readonly TabControl tabovi = new TabControl { Dock = DockStyle.Fill };
        private readonly Label lblStanje = new Label { Dock = DockStyle.Bottom, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        private readonly Button btnProveri;
        private volatile bool prekid;
        private bool racuna;

        // Plan (čoveka ili programa), zadatak i lokomotiva; forma tmpJOBS otvara taj plan.
        internal event Action<PlanTmp, int, int?> OtvoriZadatak;

        internal frmTmpPoredjenje(RezultatPoredjenja r, int id, string izvor, string tekstC, string tekstP, Func<int, string> nazivStanice)
        {
            rez = r;
            poredjenjeID = id;
            izvorTeksta = izvor;
            tekstCoveka = tekstC;
            tekstPrograma = tekstP;
            naziv = nazivStanice;
            Text = "Plan operatike i plan programa, " + r.Od.ToString("dd.MM.yyyy. HH:mm") + " – " + r.Do.ToString("dd.MM. HH:mm");
            Font = Theme.Tekstualni(9.5f);
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle ekran = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(Theme.Dp(1500), ekran.Width), Math.Min(Theme.Dp(880), ekran.Height));
            MinimumSize = new Size(Theme.Dp(900), Theme.Dp(500));

            btnProveri = frmTmpJobsPlan.Dugme("Proveri razlog", () => { var _ = Proveri(); });
            FlowLayoutPanel vrh = frmTmpJobsPlan.Traka(frmTmpJobsPlan.Dugme("Kopiraj", () => EkranOP.Izvrsi(this, () => Clipboard.SetText(Izvestaj()))), frmTmpJobsPlan.Dugme("Sačuvaj izveštaj…", Sacuvaj, true), btnProveri,
                new Label { Text = "Vremena i ljude je u oba plana izračunao program; poredi se raspored lokomotiva i vozova. Dvoklik otvara zadatak u planu." });
            new ToolTip { AutoPopDelay = 20000 }.SetToolTip(btnProveri, "Za izabranu najavu: račun programa (do 60 s) u kome je voze lokomotive iz plana čoveka. Pokazuje da li je razlog tačan.");

            frmTmpJobsPlan.Kolona(tabZbir, "Naziv", "", 480);
            foreach (string k in new[] { "Čovek", "Program", "Razlika" }) { frmTmpJobsPlan.Kolona(tabZbir, k, k, 110); tabZbir.Columns[k].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; }
            foreach (RedZbira x in rez.Tabela()) tabZbir.Rows.Add(x.Naziv, x.Covek, x.Program, x.Razlika);

            foreach (var k in new[] { new { I = "Naziv", N = "Najava", S = 62 }, new { I = "Rel", N = "Od – cilj", S = 120 }, new { I = "LokC", N = "Čovek", S = 80 }, new { I = "RedC", N = "Red.", S = 46 }, new { I = "PolC", N = "Polazak", S = 82 }, new { I = "DolC", N = "Na cilju", S = 82 }, new { I = "StC", N = "Stanje", S = 84 },
                new { I = "LokP", N = "Program", S = 80 }, new { I = "RedP", N = "Red.", S = 46 }, new { I = "PolP", N = "Polazak", S = 82 }, new { I = "DolP", N = "Na cilju", S = 82 }, new { I = "StP", N = "Stanje", S = 84 }, new { I = "Razlika", N = "Razlika", S = 94 } }) frmTmpJobsPlan.Kolona(tabNajave, k.I, k.N, k.S);
            frmTmpJobsPlan.Kolona(tabNajave, "Razlog", "Zašto se razlikuju", 200, true);
            frmTmpJobsPlan.Kolona(tabNajave, "Zasto", "Zašto je čovek ovako uradio", 200, true);
            tabNajave.ReadOnly = false;
            foreach (DataGridViewColumn k in tabNajave.Columns) k.ReadOnly = k.Name != "Zasto";
            ((DataGridViewTextBoxColumn)tabNajave.Columns["Zasto"]).MaxInputLength = 1000;
            tabNajave.Columns["Zasto"].DefaultCellStyle.BackColor = ColorTranslator.FromHtml("#F4F8FD");
            tabNajave.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            foreach (string k in new[] { "Rel", "LokC", "LokP", "StC", "StP", "Razlog", "Zasto" }) tabNajave.Columns[k].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            foreach (RedNajave n in rez.Najave) { DataGridViewRow x = tabNajave.Rows[tabNajave.Rows.Add()]; x.Tag = n; Popuni(x); }
            tabNajave.CellEndEdit += UpisiZasto;
            tabNajave.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0 || tabNajave.Columns[e.ColumnIndex].Name == "Zasto") return;
                var n = (RedNajave)tabNajave.Rows[e.RowIndex].Tag;
                bool covek = e.ColumnIndex < tabNajave.Columns["LokP"].Index;
                VoznjaNajave v = covek ? n.Covek : n.Program;
                if (!v.Vozi) { EkranOP.Poruka(this, "U planu " + (covek ? "čoveka" : "programa") + " ova najava se u ovom periodu ne vozi."); return; }
                Otvori(covek, v.Zadaci[0].RB, v.Zadaci[0].Vucna);
            };

            frmTmpJobsPlan.Kolona(tabLok, "Naziv", "Lokomotiva", 100);
            frmTmpJobsPlan.Kolona(tabLok, "Covek", "Čovek", 300, true);
            frmTmpJobsPlan.Kolona(tabLok, "Program", "Program", 300, true);
            tabLok.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            foreach (DataGridViewColumn k in tabLok.Columns) { k.DefaultCellStyle.WrapMode = DataGridViewTriState.True; k.DefaultCellStyle.Alignment = DataGridViewContentAlignment.TopLeft; }
            foreach (RedLokomotive l in rez.Lokomotive)
            {
                DataGridViewRow x = tabLok.Rows[tabLok.Rows.Add(l.Naziv, Niz(l.Covek, l), Niz(l.Program, l))];
                x.Tag = l;
                if (l.Razlika) x.DefaultCellStyle.BackColor = Drugacije;
            }
            tabLok.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex == 0) return;
                var l = (RedLokomotive)tabLok.Rows[e.RowIndex].Tag;
                List<ZadatakPlana> z = e.ColumnIndex == 1 ? l.Covek : l.Program;
                if (z.Count == 0) return;
                // Red zadatka na koji je kliknuto.
                int i = (tabLok.PointToClient(MousePosition).Y - tabLok.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false).Top - Theme.Dp(3)) / Math.Max(1, tabLok.DefaultCellStyle.Font == null ? tabLok.Font.Height : tabLok.DefaultCellStyle.Font.Height);
                Otvori(e.ColumnIndex == 1, z[Math.Max(0, Math.Min(z.Count - 1, i))].RB, l.LokomotivaID);
            };

            traka.Prikazi(rez, naziv);
            traka.OtvoriZadatak += Otvori;
            foreach (var k in new[] { new { N = "Zbirno", K = (Control)tabZbir }, new { N = "Po najavi", K = (Control)tabNajave }, new { N = "Po lokomotivi", K = (Control)tabLok }, new { N = "Traka", K = (Control)traka } })
            {
                var t = new TabPage(k.N) { BackColor = Color.White };
                t.Controls.Add(k.K);
                tabovi.TabPages.Add(t);
            }
            ThemeApplier.TabeviNovogIzgleda(tabovi);
            lblStanje.Height = Theme.Dp(28);
            lblStanje.Padding = new Padding(Theme.Dp(8), 0, 0, 0);
            lblStanje.Text = "Sačuvano: Plan-Operatika v" + rez.Covek.Verzija + " i Plan iz najave v" + rez.Program.Verzija + ". " + string.Join(" ", rez.Ukratko().Take(3));
            Controls.Add(tabovi);
            Controls.Add(lblStanje);
            Controls.Add(vrh);
            Shown += (s, e) => { foreach (DataGridView g in new[] { tabZbir, tabNajave, tabLok }) g.ClearSelection(); };
            FormClosing += (s, e) => { prekid = true; tabNajave.EndEdit(); };
        }

        private static string V(DateTime? t) { return t.HasValue ? t.Value.ToString("dd.MM. HH:mm") : "–"; }
        private string Niz(List<ZadatakPlana> l, RedLokomotive r) { return l.Count == 0 ? "stoji" : string.Join("\n", l.Select(z => rez.Zadatak(z, r.LokomotivaID))); }

        private void Popuni(DataGridViewRow x)
        {
            var n = (RedNajave)x.Tag;
            x.SetValues(n.Cilj.Naziv, naziv(n.Cilj.OdID) + " – " + naziv(n.Cilj.CiljID), n.Covek.Lokomotive, n.Covek.Vozi ? n.Covek.Redosled.ToString() : "", V(n.Covek.Polazak), V(n.Covek.Dolazak), rez.Stanje(n.Covek),
                n.Program.Lokomotive, n.Program.Vozi ? n.Program.Redosled.ToString() : "", V(n.Program.Polazak), V(n.Program.Dolazak), rez.Stanje(n.Program), n.RazlikaH.HasValue ? RezultatPoredjenja.H(n.RazlikaH.Value) : "–",
                n.Razlika ? n.Vrsta + ": " + n.Razlog + "\n" + (n.Potvrda ?? "Pretpostavka.") : "", n.Zasto);
            if (n.Razlika) foreach (string k in new[] { "LokP", "RedP", "PolP", "DolP", "StP", "Razlika" }) x.Cells[k].Style.BackColor = Drugacije;
        }

        private void UpisiZasto(object s, DataGridViewCellEventArgs e)
        {
            if (tabNajave.Columns[e.ColumnIndex].Name != "Zasto") return;
            var n = (RedNajave)tabNajave.Rows[e.RowIndex].Tag;
            string novo = Convert.ToString(tabNajave[e.ColumnIndex, e.RowIndex].Value).Trim(), staro = n.Zasto;
            if (novo.Length == 0) novo = null;
            if (novo == staro) return;
            n.Zasto = novo;
            if (EkranOP.Izvrsi(this, () => TmpPoredjenjeRepo.Upisi(poredjenjeID, n))) lblStanje.Text = "Sačuvano: " + n.Cilj.Naziv + ", zašto je čovek ovako uradio.";
            else n.Zasto = staro;   // tekst ostaje u polju, pa može ponovo da se potvrdi
        }

        private void Otvori(bool covek, int rb, int? lok) { OtvoriZadatak?.Invoke(covek ? rez.Covek : rez.Program, rb, lok); }

        private async Task Proveri()
        {
            if (racuna) { prekid = true; return; }
            RedNajave n = tabNajave.CurrentRow == null || tabNajave.SelectedRows.Count == 0 && tabNajave.SelectedCells.Count == 0 ? null : (RedNajave)tabNajave.CurrentRow.Tag;
            if (n == null || !n.Razlika) { tabovi.SelectedIndex = 1; EkranOP.Poruka(this, "Na tabu „Po najavi“ izabrati najavu kod koje se planovi razlikuju."); return; }
            if (!n.Covek.Vozi) { EkranOP.Poruka(this, "Čovek ovu najavu ne vozi u ovom periodu, pa nema odluke koja bi se zamenila."); return; }
            DataGridViewRow red = tabNajave.CurrentRow;
            racuna = true;
            prekid = false;
            btnProveri.Text = "Prekini";
            lblStanje.Text = "Račun za " + n.Cilj.Naziv + " sa lokomotivom iz plana čoveka…";
            try
            {
                PlanTmp p = await Task.Run(() => rez.Ulaz.RacunajSaOdlukom(n, 60, null, () => prekid));
                if (IsDisposed || prekid) return;
                if (rez.Potvrdi(n, p) == null) { lblStanje.Text = "Ta odluka ne može da se zameni u planu programa."; return; }
                Popuni(red);
                lblStanje.Text = n.Potvrda;
                EkranOP.Izvrsi(this, () => TmpPoredjenjeRepo.Upisi(poredjenjeID, n));
            }
            catch (OperationCanceledException) { if (!IsDisposed) lblStanje.Text = "Provera je prekinuta."; }
            catch (Exception ex) { if (!IsDisposed) EkranOP.Greska(this, ex); }
            finally { racuna = false; if (!IsDisposed) { btnProveri.Text = "Proveri razlog"; if (prekid) lblStanje.Text = "Provera je prekinuta."; } }
        }

        private string Izvestaj() { tabNajave.EndEdit(); return rez.Izvestaj(null, null, tekstCoveka, tekstPrograma, "Tekst: " + izvorTeksta + "."); }

        private void Sacuvaj()
        {
            using (var d = new SaveFileDialog { Filter = "Izveštaj (Markdown)|*.md", FileName = "POREDJENJE_covek_program_" + rez.Od.ToString("dd.MM.yyyy") + ".md", Title = "Sačuvaj izveštaj" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string slika = Path.ChangeExtension(d.FileName, ".png");
                if (EkranOP.Izvrsi(this, () =>
                {
                    File.WriteAllText(d.FileName, Izvestaj(), new UTF8Encoding(true));
                    using (Bitmap b = traka.Slika(1700, 1.5f, Text)) b.Save(slika, ImageFormat.Png);
                })) lblStanje.Text = "Sačuvano: " + d.FileName + " i " + Path.GetFileName(slika);
            }
        }
    }
}
