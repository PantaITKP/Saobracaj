using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // v3.1 (DOPUNA_v3.1_2): pregled poslova koje je agent CimProvera upisao (planiranje.tmpJobs) – ISTI izgled i raspored kao forma JOBS (frmOPJobs):
    // iste kartice (Opšti podaci, Relacija, Podaci o robi · pravac 1 i 2), ista polja istim redom i sa istim nazivima, iste padajuće liste sa nazivima.
    // Samo prikaz: sva polja su zaključana; nema čuvanja, brisanja ni prenosa u OP_Jobs. Prava forma JOBS se ne menja.
    // Podaci agenta (dokumenti, poreklo polja, istorija, referenca, ponuda, verzija, greške, izvor) su na posebnoj kartici „Agent“.
    // Polje koje agent nije pronašao (NULL) ostaje prazno kao na pravoj formi; ispod kartica se u boji prikazuje tekst iz dokumenta.
    public partial class frmTmpJobs : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmTmpJobs";
        public bool Pravo { get; }

        private static readonly Color BojaNepronadjenog = Color.FromArgb(0xC0, 0x50, 0x00);

        private readonly UredjivacReda poljaOpste = new UredjivacReda("Opšti podaci");
        private readonly UredjivacReda poljaRelacija = new UredjivacReda("Relacija");
        private readonly UredjivacReda poljaRoba1 = new UredjivacReda("Podaci o robi · pravac 1");
        private readonly UredjivacReda poljaRoba2 = new UredjivacReda("Podaci o robi · pravac 2");
        private readonly DataGridView tabJobs = EkranOP.NovaTabela();
        private readonly DataGridView tabDokumenti = EkranOP.NovaTabela("ID");
        private readonly DataGridView tabPoreklo = EkranOP.NovaTabela();
        private readonly DataGridView tabIstorija = EkranOP.NovaTabela();
        private readonly DataGridView tabAgent = EkranOP.NovaTabela();
        private readonly TextBox txtNapomena = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Color.White };
        private readonly Label lblNepronadjeno = new Label { AutoSize = false };
        private readonly DateTimePicker dtOd = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy" };
        private readonly DateTimePicker dtDo = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy" };
        private readonly TextBox txtTrazi = new TextBox();
        private readonly ComboBox cboIzvor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly CheckBox chkPrazni = new CheckBox { Text = "Samo sa praznim partnerom ili stanicom" };
        private readonly Label lblStanje = new Label();
        private bool punjenje;
        private int? prikazanPosao;

        public frmTmpJobs()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private IEnumerable<UredjivacReda> SvaPolja { get { return new[] { poljaOpste, poljaRelacija, poljaRoba1, poljaRoba2 }; } }

        private string Izvor => cboIzvor.SelectedIndex <= 0 ? null : Convert.ToString(cboIzvor.SelectedItem);

        private async Task UcitajSifarnike()
        {
            await EkranOP.Ucitaj(this, TmpCimRepo.Sifarnici, d =>
            {
                poljaOpste.IzvorIzbora("PlatilacID", d.Partneri, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("OrganizatorID", d.Partneri, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("TipPrevozaID", d.TipoviPrevoza, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("OtpravnaID", d.Stanice, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("UputnaID", d.Stanice, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("Status", d.Statusi, "Naziv", "ID", true);
                poljaRelacija.IzvorIzbora("PreuzimaOdID", d.Prevoznici, "Naziv", "ID", true);
                poljaRelacija.IzvorIzbora("PredajeOperateruID", d.Partneri, "Naziv", "ID", true);
                poljaRelacija.IzvorIzbora("Stanica1ID", d.Stanice, "Naziv", "ID", true);
                poljaRelacija.IzvorIzbora("Stanica2ID", d.Stanice, "Naziv", "ID", true);
                poljaRelacija.IzvorIzbora("Stanica3ID", d.Stanice, "Naziv", "ID", true);
                poljaRoba1.IzvorIzbora("NHM1", d.NHM, "Naziv", "ID", true);
                poljaRoba2.IzvorIzbora("NHM2", d.NHM, "Naziv", "ID", true);
                poljaRoba1.IzvorIzbora("SerijaKola1", d.SerijeKola, "Naziv", "ID", true);
                poljaRoba2.IzvorIzbora("SerijaKola2", d.SerijeKola, "Naziv", "ID", true);
                foreach (UredjivacReda p in SvaPolja) p.Isprazni();
                var _ = Osvezi();
            });
        }

        private async Task Osvezi()
        {
            DateTime od = dtOd.Value, doDana = dtDo.Value;
            string tekst = txtTrazi.Text, izvor = Izvor;
            bool prazni = chkPrazni.Checked;
            int? bio = prikazanPosao;
            await EkranOP.Ucitaj(this, () => TmpCimRepo.ListaJobs(od, doDana, tekst, prazni, izvor), t =>
            {
                punjenje = true;
                tabJobs.DataSource = t;
                punjenje = false;
                lblStanje.Text = "Poslova: " + t.Rows.Count + (izvor != null ? " · izvor " + izvor : "") + (t.Rows.Count == 0 ? " – agent u izabranom periodu nije upisao nijedan posao." : "");
                if (bio.HasValue)
                    foreach (DataGridViewRow r in tabJobs.Rows)
                        if (Convert.ToInt32(r.Cells["Sifra"].Value) == bio.Value) { tabJobs.CurrentCell = r.Cells["Sifra"]; r.Selected = true; return; }
                if (t.Rows.Count == 0) Prikazi(null);
            });
        }

        private void IzabranPosao()
        {
            if (punjenje) return;
            DataRow r = EkranOP.Izabran(tabJobs);
            if (r == null) return;
            Prikazi(Convert.ToInt32(r["Sifra"]));
        }

        private void Prikazi(int? id)
        {
            prikazanPosao = id;
            if (!id.HasValue)
            {
                foreach (UredjivacReda p in SvaPolja) p.Isprazni();
                txtNapomena.Text = ""; lblNepronadjeno.Text = "";
                tabDokumenti.DataSource = null; tabPoreklo.DataSource = null; tabIstorija.DataSource = null; tabAgent.DataSource = null;
                return;
            }
            int posao = id.Value;
            var _ = EkranOP.Ucitaj(this, () => new
            {
                Red = TmpCimRepo.Jedan(posao),
                Nep = TmpCimRepo.TekstNepronadjenih(posao),
                Dok = TmpCimRepo.Dokumenti(posao),
                Por = TmpCimRepo.PorekloPolja(posao),
                Ist = TmpCimRepo.Istorija(posao),
                Agt = TmpCimRepo.PodaciAgenta(posao),
            }, d =>
            {
                if (prikazanPosao != posao) return;   // korisnik je u međuvremenu izabrao drugi posao
                if (d.Red == null) { EkranOP.Poruka(this, "Posao " + posao + " više ne postoji."); return; }
                ObezbediSeriju(poljaRoba1, "SerijaKola1", d.Red);
                ObezbediSeriju(poljaRoba2, "SerijaKola2", d.Red);
                foreach (UredjivacReda p in SvaPolja) p.Popuni(d.Red);
                OznaciNepronadjeno(d.Nep);
                txtNapomena.Text = (d.Red.IsNull("Napomena") ? "" : Convert.ToString(d.Red["Napomena"])).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
                tabDokumenti.DataSource = d.Dok;
                tabPoreklo.DataSource = d.Por;
                tabIstorija.DataSource = d.Ist;
                tabAgent.DataSource = d.Agt;
            });
        }

        // Natpisi polja forme JOBS po kolonama – za red „nije pronađeno u šifarniku“ ispod kartica.
        private static readonly Dictionary<string, string> Natpisi = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["PlatilacID"] = "Platilac", ["OrganizatorID"] = "Organizator", ["OtpravnaID"] = "Otpravna", ["UputnaID"] = "Uputna",
            ["PreuzimaOdID"] = "Preuzima od operatera", ["PredajeOperateruID"] = "Predaje operateru", ["Stanica1ID"] = "Stanica preuzimanja (1)",
            ["Stanica2ID"] = "Stanica istovara (2)", ["Stanica3ID"] = "Stanica predaje (3)", ["NHM1"] = "NHM 1", ["NHM2"] = "NHM 2",
        };

        // Prazno polje (agent nije pronašao šifru) ostaje prazno; tekst iz dokumenta se prikazuje u boji ispod kartica i polje dobija istu boju okvira.
        private void OznaciNepronadjeno(DataTable t)
        {
            var delovi = new List<string>();
            foreach (UredjivacReda u in SvaPolja)
                foreach (string k in Natpisi.Keys)
                {
                    Control c;
                    try { c = u.Polje(k); } catch (KeyNotFoundException) { continue; }
                    c.BackColor = SystemColors.Window;
                }
            foreach (DataRow r in t.Rows)
            {
                string k = Convert.ToString(r["Kolona"]);
                if (!Natpisi.ContainsKey(k)) continue;
                delovi.Add(Natpisi[k] + ": „" + Convert.ToString(r["TekstIzDokumenta"]).Replace("\n", " ").Trim() + "“");
                foreach (UredjivacReda u in SvaPolja)
                {
                    try { u.Polje(k).BackColor = Color.FromArgb(0xFF, 0xF0, 0xE0); } catch (KeyNotFoundException) { }
                }
            }
            lblNepronadjeno.Text = delovi.Count == 0 ? "" : "Nije pronađeno u šifarniku (tekst iz dokumenta): " + string.Join(" · ", delovi);
        }

        // Serija koje nema u dbo.VagoniSerije – dodaje se u listu (kao na formi JOBS), da se vidi šta je agent upisao.
        private static void ObezbediSeriju(UredjivacReda u, string kolona, DataRow red)
        {
            if (!red.Table.Columns.Contains(kolona) || red.IsNull(kolona)) return;
            string s = Convert.ToString(red[kolona]).Trim();
            var t = ((ComboBox)u.Polje(kolona)).DataSource as DataTable;
            if (s.Length == 0 || t == null || t.Rows.Cast<DataRow>().Any(r => string.Equals(Convert.ToString(r["ID"]).Trim(), s, StringComparison.OrdinalIgnoreCase))) return;
            t.Rows.Add(s, s);
        }

        private void OtvoriTeretnicu()
        {
            int? id = prikazanPosao;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao."); return; }
            int broj = 0;
            if (!EkranOP.Izvrsi(this, () => broj = TmpCimRepo.BrojTeretnica(id.Value))) return;
            if (broj == 0) { EkranOP.Poruka(this, "Za ovaj posao nema teretnice"); return; }
            var forma = new frmTmpTeretnica(id.Value);
            if (forma.Pravo) forma.Show(this); else forma.Dispose();
        }

        // Naziv koji agent nije pronašao („? tekst iz dokumenta“) – u boji, kurzivom.
        private Font kurziv;
        private void Oboji(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || !(e.Value is string s) || !s.StartsWith("? ", StringComparison.Ordinal)) return;
            e.CellStyle.ForeColor = BojaNepronadjenog;
            e.CellStyle.Font = kurziv ?? (kurziv = new Font(tabJobs.Font, FontStyle.Italic));
        }
    }
}
