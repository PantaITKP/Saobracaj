using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Dokumenta
{
    // Pregled ucinka za vise radnika bez RDLC izvestaja. Zbirovi dolaze iz procedura koje koristi frmZarade,
    // a smene i iznosi po stavkama iz upita forme; stavke se citaju samo za izabranu smenu. Forma samo cita.
    public class frmPregledUcinka : Saobracaj.Tema.BaseForm
    {
        private class Radnik
        {
            public int Sifra;
            public string Ime;
            public string RadnoMesto;
            public int Smena;
            public bool ImaCenu;
            public override string ToString() { return Ime + "  (" + Smena + ")" + (ImaCenu ? "" : "  - NEMA SATNICU"); }
        }

        private class Rezultat
        {
            public DataTable Smene;
            public object[] Zbir;
        }

        private readonly DateTimePicker dtpOd = Datum();
        private readonly DateTimePicker dtpDo = Datum();
        private readonly Button btnPrikazi = new Button { Text = "Prikaži", AutoSize = true };
        private readonly Button btnGantogram = new Button { Text = "Gantogram", AutoSize = true };
        private readonly Button btnDashboard = new Button { Text = "Dashboard", AutoSize = true };
        private readonly Label lblStatus = new Label { AutoSize = true };
        private readonly TextBox txtTrazi = new TextBox { Dock = DockStyle.Top };
        private readonly ComboBox cmbRadnoMesto = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        private const string SvaRadnaMesta = "(sva radna mesta)";
        private readonly CheckBox chkSaRadom = new CheckBox { Text = "Samo radnici sa smenama u periodu", Dock = DockStyle.Top, Checked = true, Height = Theme.Dp(28) };
        private readonly CheckedListBox lstRadnici = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
        private readonly DataGridView dgvZbir = Tabela();
        private readonly DataGridView dgvSmene = Tabela();
        private readonly DataGridView dgvStavke = Tabela();

        private List<Radnik> sviRadnici = new List<Radnik>();
        private readonly HashSet<int> cekirani = new HashSet<int>();
        private Dictionary<int, DataTable> smenePoRadniku = new Dictionary<int, DataTable>();
        private bool punjenjeListe;

        private static string Veza
        {
            get { return global::Saobracaj.Properties.Settings.Default.Perftech_BeogradConnectionString; }
        }

        public frmPregledUcinka()
        {
            Text = "Pregled učinka radnika";
            ClientSize = new Size(Theme.Dp(1200), Theme.Dp(720));

            DateTime danas = DateTime.Today;
            dtpOd.Value = new DateTime(danas.Year, danas.Month, 1);
            dtpDo.Value = danas.AddDays(1);

            var gore = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(Theme.Dp(8)) };
            gore.Controls.AddRange(new Control[] { Oznaka("Vreme od"), dtpOd, Oznaka("Vreme do"), dtpDo, btnPrikazi, btnGantogram, btnDashboard, lblStatus });

            var dugmad = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            var btnSvi = new Button { Text = "Čekiraj sve", AutoSize = true };
            var btnNijedan = new Button { Text = "Poništi", AutoSize = true };
            dugmad.Controls.AddRange(new Control[] { btnSvi, btnNijedan });

            var levo = new Panel { Dock = DockStyle.Left, Width = Theme.Dp(300), Padding = new Padding(Theme.Dp(8)) };
            // Poslednja dodata kontrola se prva dokuje.
            levo.Controls.Add(lstRadnici);
            levo.Controls.Add(dugmad);
            levo.Controls.Add(chkSaRadom);
            levo.Controls.Add(cmbRadnoMesto);
            levo.Controls.Add(txtTrazi);

            var desno = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(Theme.Dp(8)) };
            desno.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Deo(desno, "Zbir po radniku", dgvZbir, 30);
            Deo(desno, "Smene izabranog radnika", dgvSmene, 45);
            Deo(desno, "Stavke izabrane smene", dgvStavke, 25);

            var koren = new Panel { Dock = DockStyle.Fill };
            koren.Controls.Add(desno);
            koren.Controls.Add(new Splitter { Dock = DockStyle.Left, Width = Theme.Dp(6) });
            koren.Controls.Add(levo);
            koren.Controls.Add(gore);
            Controls.Add(koren);

            IzgledForme.ZadrziRaspored(this, "Evidencija rada / Evidencija aktivnosti", "Pregled učinka radnika");
            foreach (DataGridView t in new[] { dgvZbir, dgvSmene, dgvStavke })
                ThemeApplier.StilTabele(t);

            Load += (s, e) => UcitajRadnike();
            dtpOd.ValueChanged += (s, e) => UcitajRadnike();
            dtpDo.ValueChanged += (s, e) => UcitajRadnike();
            txtTrazi.TextChanged += (s, e) => PopuniListu();
            chkSaRadom.CheckedChanged += (s, e) => PopuniListu();
            cmbRadnoMesto.SelectedIndexChanged += (s, e) => PopuniListu();
            lstRadnici.ItemCheck += (s, e) =>
            {
                if (punjenjeListe) return;
                int sifra = ((Radnik)lstRadnici.Items[e.Index]).Sifra;
                if (e.NewValue == CheckState.Checked) cekirani.Add(sifra); else cekirani.Remove(sifra);
            };
            btnSvi.Click += (s, e) => CekirajVidljive(true);
            btnNijedan.Click += (s, e) => { cekirani.Clear(); PopuniListu(); };
            btnPrikazi.Click += async (s, e) => await PrikaziAsync();
            btnGantogram.Click += (s, e) => OtvoriPrikaz(true);
            btnDashboard.Click += (s, e) => OtvoriPrikaz(false);
            dgvZbir.SelectionChanged += (s, e) => PrikaziSmene();
            dgvSmene.SelectionChanged += (s, e) => PrikaziStavke();
        }

        private static DateTimePicker Datum()
        {
            return new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy HH:mm", Width = Theme.Dp(150) };
        }

        private static Label Oznaka(string tekst)
        {
            return new Label { Text = tekst, AutoSize = true, Margin = new Padding(Theme.Dp(8), Theme.Dp(6), 0, 0) };
        }

        private static DataGridView Tabela()
        {
            return new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
            };
        }

        private static void Deo(TableLayoutPanel panel, string naslov, Control tabela, int procenat)
        {
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Dp(24)));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, procenat));
            panel.Controls.Add(new Label { Text = naslov, AutoSize = true, Anchor = AnchorStyles.Left });
            panel.Controls.Add(tabela);
        }

        private void UcitajRadnike()
        {
            const string upit =
                "SELECT d.DeSifra, RTRIM(d.DePriimek) + ' ' + RTRIM(d.DeIme) AS Ime, COUNT(a.ID) AS Smena, " +
                "CASE WHEN EXISTS (SELECT 1 FROM EvidencijaCenaRadnik c WHERE c.Zaposleni = d.DeSifra) THEN 1 ELSE 0 END AS ImaCenu, " +
                "ISNULL(RTRIM(dm.DmNaziv), '') AS RadnoMesto " +
                "FROM Delavci d LEFT JOIN Aktivnosti a ON a.Zaposleni = d.DeSifra AND a.VremeOd >= @od AND a.VremeOd <= @do " +
                "LEFT JOIN DelovnaMesta dm ON dm.DmSifra = d.DeSifDelMes " +
                "GROUP BY d.DeSifra, d.DePriimek, d.DeIme, dm.DmNaziv ORDER BY Ime";
            try
            {
                var lista = new List<Radnik>();
                using (var veza = new SqlConnection(Veza))
                using (var komanda = new SqlCommand(upit, veza))
                {
                    komanda.Parameters.Add("@od", SqlDbType.DateTime).Value = dtpOd.Value;
                    komanda.Parameters.Add("@do", SqlDbType.DateTime).Value = dtpDo.Value;
                    veza.Open();
                    using (var citac = komanda.ExecuteReader())
                        while (citac.Read())
                            lista.Add(new Radnik { Sifra = Convert.ToInt32(citac[0]), Ime = Convert.ToString(citac[1]), Smena = Convert.ToInt32(citac[2]), ImaCenu = Convert.ToInt32(citac[3]) == 1, RadnoMesto = Convert.ToString(citac[4]) });
                }
                sviRadnici = lista;
                PopuniRadnaMesta();
                PopuniListu();
            }
            catch (SqlException ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Radna mesta radnika iz liste; izabrano ostaje izabrano posle promene perioda.
        private void PopuniRadnaMesta()
        {
            string bilo = cmbRadnoMesto.SelectedItem as string;
            punjenjeListe = true;
            cmbRadnoMesto.BeginUpdate();
            cmbRadnoMesto.Items.Clear();
            cmbRadnoMesto.Items.Add(SvaRadnaMesta);
            foreach (string rm in sviRadnici.Select(r => NazivRadnogMesta(r.RadnoMesto)).Distinct().OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
                cmbRadnoMesto.Items.Add(rm);
            cmbRadnoMesto.SelectedItem = bilo != null && cmbRadnoMesto.Items.Contains(bilo) ? bilo : SvaRadnaMesta;
            cmbRadnoMesto.EndUpdate();
            punjenjeListe = false;
        }

        internal static string NazivRadnogMesta(string rm)
        {
            return string.IsNullOrWhiteSpace(rm) ? "(bez radnog mesta)" : rm.Trim();
        }

        private void PopuniListu()
        {
            if (punjenjeListe) return;
            string trazi = txtTrazi.Text.Trim();
            string radnoMesto = cmbRadnoMesto.SelectedItem as string;
            if (radnoMesto == SvaRadnaMesta) radnoMesto = null;
            punjenjeListe = true;
            lstRadnici.BeginUpdate();
            lstRadnici.Items.Clear();
            foreach (Radnik r in sviRadnici)
            {
                if (chkSaRadom.Checked && r.Smena == 0) continue;
                if (radnoMesto != null && NazivRadnogMesta(r.RadnoMesto) != radnoMesto) continue;
                if (trazi.Length > 0 && r.Ime.IndexOf(trazi, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                lstRadnici.Items.Add(r, cekirani.Contains(r.Sifra));
            }
            lstRadnici.EndUpdate();
            punjenjeListe = false;
        }

        private void CekirajVidljive(bool cekirano)
        {
            for (int i = 0; i < lstRadnici.Items.Count; i++)
                lstRadnici.SetItemChecked(i, cekirano);
        }

        // Cekirani radnik bez smena u novom periodu ostaje izabran, ali se ne ucitava dok je sakriven.
        private List<Radnik> Izabrani()
        {
            var izabrani = sviRadnici.Where(r => cekirani.Contains(r.Sifra) && (r.Smena > 0 || !chkSaRadom.Checked)).ToList();
            if (izabrani.Count == 0)
                MessageBox.Show(this, "Čekirajte bar jednog radnika koji ima smene u periodu.", Text);
            return izabrani;
        }

        // Gantogram smena ili dashboard stavki za cekirane radnike i period; forma se otvara posebno, kao gantogram osoblja.
        private void OtvoriPrikaz(bool gantogram)
        {
            List<Radnik> izabrani = Izabrani();
            if (izabrani.Count == 0) return;
            var radnici = izabrani.Select(r => new UcinakRadnik { Sifra = r.Sifra, Ime = r.Ime, RadnoMesto = NazivRadnogMesta(r.RadnoMesto) }).ToList();
            Form f = gantogram
                ? (Form)new frmUcinakGantogram(radnici, dtpOd.Value, dtpDo.Value)
                : new frmUcinakDashboard(radnici, dtpOd.Value, dtpDo.Value);
            f.Show(TopLevelControl as Form ?? this);
        }

        private async Task PrikaziAsync()
        {
            List<Radnik> izabrani = Izabrani();
            if (izabrani.Count == 0) return;

            DateTime od = dtpOd.Value, doVremena = dtpDo.Value;

            var zbir = NapraviZbir();
            var smene = new Dictionary<int, DataTable>();
            btnPrikazi.Enabled = false;
            dgvZbir.DataSource = null;
            dgvSmene.DataSource = null;
            dgvStavke.DataSource = null;
            try
            {
                for (int i = 0; i < izabrani.Count; i++)
                {
                    Radnik r = izabrani[i];
                    lblStatus.Text = "Učitavam " + (i + 1) + "/" + izabrani.Count + ": " + r.Ime;
                    Rezultat rezultat = await Task.Run(() => Ucitaj(r, od, doVremena));
                    if (IsDisposed) return;
                    zbir.Rows.Add(rezultat.Zbir);
                    smene[r.Sifra] = rezultat.Smene;
                }
                smenePoRadniku = smene;
                dgvZbir.DataSource = zbir;
                dgvZbir.Columns["Sifra"].Visible = false;
                Format(dgvZbir);
                PrikaziSmene();
                lblStatus.Text = "Učitano radnika: " + izabrani.Count;
            }
            catch (SqlException ex)
            {
                if (IsDisposed) return;
                lblStatus.Text = "Greška pri učitavanju.";
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed) btnPrikazi.Enabled = true;
            }
        }

        private static DataTable NapraviZbir()
        {
            var t = new DataTable();
            t.Columns.Add("Sifra", typeof(int));
            t.Columns.Add("Zaposleni", typeof(string));
            t.Columns.Add("Radno mesto", typeof(string));
            t.Columns.Add("Smena", typeof(int));
            foreach (string naziv in new[]
            {
                "Sati", "Po satnici", "Po stavkama", "Lični trošak", "Računi", "Kartica", "PPK", "DISP sati", "DISP umanjenje",
                "Cena radnika", "Obr. sati", "Obr. PPK", "Obr. DISP", "Bodova", "Trošak", "Trošak računi", "Trošak kartica"
            })
                t.Columns.Add(naziv, typeof(decimal));
            return t;
        }

        // Iznos jedne stavke, isto kao u proceduri SelectObracunUkupno: po satu ili po ucinku, prema vrsti aktivnosti.
        internal const string IznosStavke =
            "CASE WHEN v.ObracunPoSatu = 1 THEN v.Cena * (s.Koeficijent / 100) * s.Sati " +
            "ELSE v.FisnaCena + s.BrojVagona * v.Cena * (s.Koeficijent / 100) END";

        // Smene sa oba iznosa. Radnik bez satnice se vidi (procedura SelectAktivnosti ga izostavlja).
        private static DataTable UcitajSmene(SqlConnection veza, int sifra, DateTime od, DateTime doVremena)
        {
            const string upit =
                "SELECT a.ID, a.VremeOd, a.VremeDo, a.Ukupno AS Sati, c.Cena, a.Ukupno * c.Cena AS Zarada, " +
                "ISNULL(x.PoStavkama, 0) AS PoStavkama, a.UkupniTroskovi, a.Placeno, a.RAcun, a.Kartica, a.Opis " +
                "FROM Aktivnosti a LEFT JOIN EvidencijaCenaRadnik c ON c.Zaposleni = a.Zaposleni " +
                "LEFT JOIN (SELECT s.IDNadredjena, SUM(" + IznosStavke + ") AS PoStavkama " +
                "FROM AktivnostiStavke s INNER JOIN VrstaAktivnosti v ON v.ID = s.VrstaAktivnostiID " +
                "INNER JOIN Aktivnosti n ON n.ID = s.IDNadredjena " +
                "WHERE n.Zaposleni = @ID AND n.VremeOd >= @DatumOd AND n.VremeOd <= @DatumDo " +
                "GROUP BY s.IDNadredjena) x ON x.IDNadredjena = a.ID " +
                "WHERE a.Zaposleni = @ID AND a.VremeOd >= @DatumOd AND a.VremeOd <= @DatumDo ORDER BY a.VremeOd";
            var tabela = new DataTable();
            using (var adapter = new SqlDataAdapter(upit, veza))
            {
                adapter.SelectCommand.Parameters.Add("@ID", SqlDbType.Int).Value = sifra;
                adapter.SelectCommand.Parameters.Add("@DatumOd", SqlDbType.DateTime).Value = od;
                adapter.SelectCommand.Parameters.Add("@DatumDo", SqlDbType.DateTime).Value = doVremena;
                adapter.Fill(tabela);
            }
            return tabela;
        }

        private static Rezultat Ucitaj(Radnik r, DateTime od, DateTime doVremena)
        {
            using (var veza = new SqlConnection(Veza))
            {
                veza.Open();
                Func<string, DataTable> procedura = naziv =>
                {
                    using (var komanda = new SqlCommand(naziv, veza) { CommandType = CommandType.StoredProcedure })
                    {
                        komanda.Parameters.Add("@ID", SqlDbType.Int).Value = r.Sifra;
                        komanda.Parameters.Add("@DatumOd", SqlDbType.DateTime).Value = od;
                        komanda.Parameters.Add("@DatumDo", SqlDbType.DateTime).Value = doVremena;
                        komanda.Parameters.Add("@Milsped", SqlDbType.Int).Value = 0; // procedure ga primaju, ali ne koriste
                        var tabela = new DataTable();
                        using (var adapter = new SqlDataAdapter(komanda))
                            adapter.Fill(tabela);
                        return tabela;
                    }
                };

                DataTable smene = UcitajSmene(veza, r.Sifra, od, doVremena);
                DataTable ppk = procedura("dbo.SelectAktPPK");
                DataTable disp = procedura("dbo.SelectAktDISP");
                DataTable umanjen = procedura("dbo.SelectObracunUkupnoUmanjen");
                DataTable trosak = procedura("dbo.SelectAktivnostiTrosak");

                decimal cena = Zbir(umanjen, "CenaRadnika");
                decimal obrSati = Zbir(umanjen, "UKSati");
                decimal obrPpk = Zbir(umanjen, "PPK");
                decimal obrDisp = Zbir(umanjen, "DISP");

                return new Rezultat
                {
                    Smene = smene,
                    Zbir = new object[]
                    {
                        r.Sifra, r.Ime, NazivRadnogMesta(r.RadnoMesto), smene.Rows.Count,
                        Zbir(smene, "Sati"), Zbir(smene, "Zarada"), Zbir(smene, "PoStavkama"), Zbir(smene, "UkupniTroskovi"), Zbir(smene, "RAcun"), Zbir(smene, "Kartica"),
                        Zbir(ppk, 0), Zbir(disp, 0), Zbir(disp, 1),
                        cena, obrSati, obrPpk, obrDisp,
                        // Formula iz Zarada.rdlc, tabela "Obracun po satu".
                        cena * obrSati + obrPpk - obrDisp,
                        Zbir(trosak, "Trosak"), Zbir(trosak, "Racuni"), Zbir(trosak, "KArtica")
                    }
                };
            }
        }

        private static decimal Zbir(DataTable t, string kolona)
        {
            return t.Columns.Contains(kolona) ? Zbir(t, t.Columns[kolona].Ordinal) : 0m;
        }

        private static decimal Zbir(DataTable t, int kolona)
        {
            if (kolona >= t.Columns.Count) return 0m;
            return t.Rows.Cast<DataRow>().Where(red => !red.IsNull(kolona)).Sum(red => Convert.ToDecimal(red[kolona]));
        }

        private void PrikaziSmene()
        {
            var red = dgvZbir.CurrentRow?.DataBoundItem as DataRowView;
            DataTable smene;
            if (red == null || !smenePoRadniku.TryGetValue((int)red["Sifra"], out smene))
                return;
            if (dgvSmene.DataSource == smene) return;

            dgvStavke.DataSource = null;
            dgvSmene.DataSource = smene;
            Sakrij(dgvSmene, "Zaposleni", "Zaposleni1");
            Naslov(dgvSmene, "VremeOd", "Vreme od");
            Naslov(dgvSmene, "VremeDo", "Vreme do");
            Naslov(dgvSmene, "Zarada", "Po satnici");
            Naslov(dgvSmene, "PoStavkama", "Po stavkama");
            Naslov(dgvSmene, "UkupniTroskovi", "Lični trošak");
            Naslov(dgvSmene, "Placeno", "Plaćeno");
            Naslov(dgvSmene, "RAcun", "Računi");
            Format(dgvSmene);
            PrikaziStavke();
        }

        private void PrikaziStavke()
        {
            var red = dgvSmene.CurrentRow?.DataBoundItem as DataRowView;
            if (red == null) return;

            // Nacin obracuna zavisi od vrste aktivnosti.
            string upit =
                "SELECT v.Naziv, CASE WHEN v.ObracunPoSatu = 1 THEN 'po satu' ELSE 'po učinku' END AS Obracun, s.Sati, s.Koeficijent, s.BrojVagona, v.Cena, v.FisnaCena, " +
                IznosStavke + " AS Iznos, " +
                "s.Napomena, s.Razlog, s.Nalogodavac, s.Posao " +
                "FROM AktivnostiStavke s INNER JOIN VrstaAktivnosti v ON v.ID = s.VrstaAktivnostiID " +
                "WHERE s.IDNadredjena = @id ORDER BY s.ID";
            try
            {
                var tabela = new DataTable();
                using (var adapter = new SqlDataAdapter(upit, Veza))
                {
                    adapter.SelectCommand.Parameters.Add("@id", SqlDbType.Int).Value = Convert.ToInt32(red["ID"]);
                    adapter.Fill(tabela);
                }
                dgvStavke.DataSource = tabela;
                Format(dgvStavke);
            }
            catch (SqlException ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void Sakrij(DataGridView t, params string[] kolone)
        {
            foreach (string k in kolone)
                if (t.Columns.Contains(k)) t.Columns[k].Visible = false;
        }

        private static void Naslov(DataGridView t, string kolona, string naslov)
        {
            if (t.Columns.Contains(kolona)) t.Columns[kolona].HeaderText = naslov;
        }

        private static void Format(DataGridView t)
        {
            foreach (DataGridViewColumn k in t.Columns)
            {
                if (k.ValueType == typeof(decimal))
                {
                    k.DefaultCellStyle.Format = "N2";
                    k.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                }
                else if (k.ValueType == typeof(DateTime))
                    k.DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
            }
        }
    }
}
