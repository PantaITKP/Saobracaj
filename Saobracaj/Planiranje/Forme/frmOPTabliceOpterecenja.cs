using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // Pregled tablica opterećenja lokomotiva (OP_076): serije levo, matrica uspon × brzina desno, kalkulator dole. Samo čitanje.
    public partial class frmOPTabliceOpterecenja : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPTabliceOpterecenja";
        public bool Pravo { get; }

        internal static readonly Color BojaOriginal = ColorTranslator.FromHtml("#DCEFD9");
        internal static readonly Color BojaKopija = ColorTranslator.FromHtml("#DCE8F7");
        internal static readonly Color BojaProcena = ColorTranslator.FromHtml("#FFF2B8");
        internal static readonly Color BojaPrivremeno = ColorTranslator.FromHtml("#FFD9A8");

        private readonly DataGridView tabSerije = EkranOP.NovaTabela("SerijaID", "SerijaOznaka", "Podserija", "VrstaVuce", "Izvor", "Napomena",
                                                                     "Opis", "MasaT", "SnagaKW", "VmaxKmh", "Vrednosti");
        private DataGridView tabMatrica = NovaMatrica();
        private readonly ComboBox cbPogon = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        private readonly Label lblSerija = new Label();
        private readonly Label lblPodaci = new Label();
        private readonly Label lblIzvor = new Label();
        private readonly Label lblNapomena = new Label { Visible = false };
        private readonly Label lblUpozorenje = new Label { Visible = false };
        private readonly NumericUpDown nudUspon = new NumericUpDown { Minimum = 0, Maximum = 60, DecimalPlaces = 1, Increment = 1, Width = 90 };
        private readonly NumericUpDown nudBrzina = new NumericUpDown { Minimum = 0, Maximum = 250, DecimalPlaces = 0, Increment = 5, Value = 40, Width = 90 };
        private readonly Label lblRezultat = new Label();

        private DataTable serije;
        private DataTable matrica;
        private readonly string pocetnaSerija;

        public frmOPTabliceOpterecenja() : this(null) { }

        // serija: prikaz kao u listi („647“, „647-100“) – forma je izabere posle učitavanja (poziv iz Lokomotive i serije).
        public frmOPTabliceOpterecenja(string serija)
        {
            pocetnaSerija = serija;
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private sealed class Ucitano
        {
            internal bool ImaTabelu;
            internal DataTable Serije;
        }

        private async Task Osvezi()
        {
            string izabrana = IzabranaSerija()?["Prikaz"] as string ?? pocetnaSerija;
            await EkranOP.Ucitaj(this, () =>
            {
                var u = new Ucitano { ImaTabelu = TabliceOpterecenjaRepo.ImaTabelu() };
                if (u.ImaTabelu)
                {
                    u.Serije = TabliceOpterecenjaRepo.Serije();
                    ProveriPrimereDebug();
                }
                return u;
            }, u =>
            {
                if (!u.ImaTabelu)
                {
                    lblSerija.Text = "Tablice opterećenja nisu dostupne";
                    lblPodaci.Text = "Pokrenuti OP_076 (skripta OP_076_TabliceOpterecenja.sql nije puštena na bazi).";
                    EkranOP.Poruka(this, TabliceOpterecenjaRepo.PorukaBezTabele);
                    return;
                }
                serije = u.Serije;
                tabSerije.DataSource = serije.DefaultView;
                PrimeniFilterPogona();
                IzaberiSeriju(izabrana);
            });
        }

        [Conditional("DEBUG")]
        private static void ProveriPrimereDebug()
        {
            TabliceOpterecenjaRepo.ProveriPrimere(TabliceOpterecenjaRepo.Tacke(TabliceOpterecenjaRepo.Vrednosti("647", "").Rows.Cast<DataRow>()));
        }

        private void PrimeniFilterPogona()
        {
            if (serije == null) return;
            string izbor = Convert.ToString(cbPogon.SelectedItem);
            serije.DefaultView.RowFilter = izbor == "Elektro" ? "VrstaVuce = 'E'" : izbor == "Dizel" ? "VrstaVuce = 'D'" : "";
        }

        private DataRow IzabranaSerija()
        {
            return tabSerije.SelectedRows.Count > 0 ? EkranOP.Izabran(tabSerije) : null;
        }

        private void IzaberiSeriju(string prikaz)
        {
            DataGridViewRow cilj = tabSerije.Rows.Cast<DataGridViewRow>()
                .FirstOrDefault(r => prikaz != null && string.Equals(Convert.ToString((r.DataBoundItem as DataRowView)?.Row["Prikaz"]), prikaz.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? tabSerije.Rows.Cast<DataGridViewRow>().FirstOrDefault();
            if (cilj == null) { PrikaziSeriju(null); return; }
            tabSerije.ClearSelection();
            tabSerije.CurrentCell = cilj.Cells.Cast<DataGridViewCell>().First(c => c.Visible);
            cilj.Selected = true;
            PrikaziSeriju((cilj.DataBoundItem as DataRowView)?.Row);
        }

        private DataRow prikazana;

        private void PrikaziSeriju(DataRow r)
        {
            prikazana = r;
            lblRezultat.Text = "";
            if (r == null)
            {
                lblSerija.Text = "Izaberite seriju";
                lblPodaci.Text = lblIzvor.Text = "";
                lblNapomena.Visible = lblUpozorenje.Visible = false;
                PostaviMatricu(null);
                return;
            }
            string status = Convert.ToString(r["Status"]);
            lblSerija.Text = "Serija " + r["Prikaz"] + (r.IsNull("Opis") ? "" : " – " + r["Opis"]) + "   ·   " + status;
            lblPodaci.Text = "Pogon: " + Tekst(r["Pogon"]) + "   ·   Masa: " + Broj(r["MasaT"], " t") + "   ·   Vmax: " + Broj(r["VmaxKmh"], " km/h")
                             + "   ·   Snaga: " + Broj(r["SnagaKW"], " kW");
            lblIzvor.Text = "Izvor: " + Tekst(r["Izvor"]);
            lblNapomena.Text = "Napomena: " + Tekst(r["Napomena"]);
            lblNapomena.Visible = Tekst(r["Napomena"]).Length > 0;
            lblUpozorenje.Visible = status == "Procena" || status == "Privremeno";
            lblUpozorenje.Text = "Vrednosti nisu zvanične (" + status + ") – proveriti pre planiranja.";
            string serija = Convert.ToString(r["SerijaOznaka"]), podserija = Convert.ToString(r["Podserija"]);
            var _ = EkranOP.Ucitaj(this, () => Matrica(TabliceOpterecenjaRepo.Vrednosti(serija, podserija)), m =>
            {
                if (prikazana != r) return;
                PostaviMatricu(m);
            });
        }

        // Svaka serija dobija nov grid: postojeći bi pri promeni izvora zadržao kolone istog imena iz prethodne tabele
        // (redosled i indekse → IndexOutOfRange pri crtanju), a čišćenje kolona živog grida ruši crtanje.
        private void PostaviMatricu(DataTable m)
        {
            matrica = m;
            DataGridView stara = tabMatrica;
            Control roditelj = stara.Parent;
            DataGridView nova = NovaMatrica();
            if (roditelj != null)
            {
                roditelj.SuspendLayout();
                int mesto = roditelj.Controls.GetChildIndex(stara);
                roditelj.Controls.Add(nova);
                roditelj.Controls.SetChildIndex(nova, mesto);
                roditelj.Controls.Remove(stara);
                roditelj.ResumeLayout(true);
            }
            tabMatrica = nova;
            stara.Dispose();
            if (m != null) nova.DataSource = m;
        }

        private static DataGridView NovaMatrica()
        {
            var g = new DataGridView
            {
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                RowHeadersVisible = false,
                Dock = DockStyle.Fill
            };
            Saobracaj.Tema.ThemeApplier.StilTabele(g);
            g.DataBindingComplete += (s, e) =>
            {
                if (g.Columns.Count == 0) return;
                foreach (DataGridViewColumn c in g.Columns)
                {
                    c.SortMode = DataGridViewColumnSortMode.NotSortable;
                    c.Width = 72;
                    c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    c.DefaultCellStyle.Format = "N0";
                }
                DataGridViewColumn prva = g.Columns[0];
                prva.Width = 80;
                prva.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
                prva.DefaultCellStyle.BackColor = Saobracaj.Tema.Theme.ZaglavljeTabele;
                prva.DefaultCellStyle.Font = Saobracaj.Tema.Theme.Tekstualni(9f, true);
                prva.Frozen = true;
            };
            return g;
        }

        private static string Tekst(object v) { return v == null || v == DBNull.Value ? "" : Convert.ToString(v).Trim(); }

        private static string Broj(object v, string jedinica)
        {
            if (v == null || v == DBNull.Value) return "–";
            return Convert.ToDecimal(v).ToString("0.##", CultureInfo.CurrentCulture) + jedinica;
        }

        // Pivot: redovi = uspon ‰ (prvi „0 (7a)“ iz tablice 7a), kolone = BrzinaOznaka poređane po BrzinaKmh (bez brzine prvo);
        // kolone 7a i 7b se spajaju po oznaci; prazne ćelije ostaju prazne.
        internal static DataTable Matrica(DataTable vrednosti)
        {
            var m = new DataTable("Tablica");
            m.Columns.Add("Uspon ‰", typeof(string));
            var redovi = vrednosti.Rows.Cast<DataRow>().ToList();
            var kolone = redovi
                .Select(r => new
                {
                    Oznaka = Convert.ToString(r["BrzinaOznaka"]).Trim(),
                    Brzina = r.IsNull("BrzinaKmh") ? (decimal?)null : Convert.ToDecimal(r["BrzinaKmh"]),
                    Tip = Convert.ToString(r["TipTablice"]).Trim()
                })
                .GroupBy(k => k.Oznaka)
                .Select(g => new { Oznaka = g.Key, Brzina = g.Min(x => x.Brzina), Tip = g.Min(x => x.Tip) })
                .OrderBy(k => k.Brzina.HasValue ? 1 : 0).ThenBy(k => k.Brzina ?? 0).ThenBy(k => k.Tip, StringComparer.Ordinal)
                .ToList();
            foreach (var k in kolone) m.Columns.Add(k.Oznaka, typeof(int));

            var nizovi = redovi
                .GroupBy(r => new { Tip = Convert.ToString(r["TipTablice"]).Trim(), Uspon = Convert.ToDecimal(r["UsponPromil"]) })
                .OrderBy(g => g.Key.Tip == "7a" ? 0 : 1).ThenBy(g => g.Key.Uspon);
            foreach (var g in nizovi)
            {
                DataRow novi = m.NewRow();
                string uspon = g.Key.Uspon.ToString("0.#", CultureInfo.CurrentCulture);
                novi[0] = g.Key.Tip == "7a" ? uspon + " (7a)" : uspon;
                foreach (DataRow r in g) novi[Convert.ToString(r["BrzinaOznaka"]).Trim()] = Convert.ToInt32(r["OpterecenjeT"]);
                m.Rows.Add(novi);
            }
            return m;
        }

        internal static Color BojaStatusa(string status)
        {
            switch (status)
            {
                case "Original": return BojaOriginal;
                case "Kopija": return BojaKopija;
                case "Procena": return BojaProcena;
                case "Privremeno": return BojaPrivremeno;
                default: return Color.Empty;
            }
        }

        private void Izracunaj()
        {
            DataRow r = prikazana;
            if (r == null || r.IsNull("SerijaID")) { lblRezultat.Text = "Izaberite seriju."; return; }
            int serijaId = Convert.ToInt32(r["SerijaID"]);
            string podserija = Convert.ToString(r["Podserija"]);
            decimal uspon = nudUspon.Value, brzina = nudBrzina.Value;
            var _ = EkranOP.Ucitaj(this, () => TabliceOpterecenjaRepo.MaxOpterecenje(serijaId, podserija, uspon, brzina), t =>
            {
                string ulaz = "Serija " + r["Prikaz"] + ", " + uspon.ToString("0.#", CultureInfo.CurrentCulture) + " ‰, " + brzina.ToString("0", CultureInfo.CurrentCulture) + " km/h: ";
                lblRezultat.Text = t.HasValue
                    ? ulaz + t.Value.ToString("N0", CultureInfo.CurrentCulture) + " t (prvi veći uspon iz tablice, interpolacija po brzini)"
                    : ulaz + "nema podatka u tablici (uspon ili brzina van tablice).";
            });
        }

        private void IzveziUExcel()
        {
            if (matrica == null || prikazana == null) { EkranOP.Poruka(this, "Izaberite seriju."); return; }
            string ime = "Tablica_opterecenja_" + Convert.ToString(prikazana["Prikaz"]) + "_" + DateTime.Today.ToString("yyyyMMdd") + ".csv";
            using (var sd = new SaveFileDialog { Filter = "CSV (Excel)|*.csv", FileName = ime })
                if (sd.ShowDialog(this) == DialogResult.OK) EkranOP.Izvrsi(this, () => IzvestajLargoRepo.UpisiCsv(matrica, sd.FileName));
        }
    }
}
