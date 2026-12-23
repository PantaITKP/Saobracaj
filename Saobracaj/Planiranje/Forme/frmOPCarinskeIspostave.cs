using System;
using System.Data;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Agenti_jobs;
using Saobracaj.Common.NT;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    // NT1 (H): šifarnik carinskih ispostava planiranje.OP_CarinskeIspostave (stalan, kao planiranje.OP_Stanice).
    // Agent dodaje nove šifre sa dokumenata (Stanje NOVO); korisnik potvrđuje ili odbacuje i može da ispravi naziv. Brisanja nema.
    // Potvrđen ili ručno menjan red agent više ne prepisuje; ODBACENO se ne vraća u NOVO.
    public partial class frmOPCarinskeIspostave : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPCarinskeIspostave";
        public bool Pravo { get; }

        private readonly DataGridView tabela = EkranOP.NovaTabela("ID");
        private readonly ComboBox cboStanje = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Label lblBroj = new Label { AutoSize = true };
        private static readonly string[] Stanja = { "", "NOVO", "POTVRDJENO", "ODBACENO" };

        public frmOPCarinskeIspostave()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Priprema / Porudžbine", "Carinske ispostave (šifarnik)", null, () => "");
            izgled.Mreza.MaxKolona = 1;
            cboStanje.Items.AddRange(new object[] { "(sve)", "NOVO – čeka potvrdu", "POTVRĐENO", "ODBAČENO" });
            cboStanje.SelectedIndex = 1;
            cboStanje.SelectedIndexChanged += (s, e) => { var _ = Osvezi(); };
            var k = new KarticaPolja("Šifarnik");
            k.Polje(new Label { Text = "Stanje" }, cboStanje).Polje(new Label { Text = "" }, lblBroj);
            k.Dugmad(EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }),
                EkranOP.Dugme("Potvrdi", (s, e) => Promeni(TmpNtUpiti.PotvrdiIspostavu, "potvrditi")),
                EkranOP.Dugme("Odbaci", (s, e) => Promeni(TmpNtUpiti.OdbaciIspostavu, "odbaciti")),
                EkranOP.Dugme("Izmeni naziv", (s, e) => IzmeniNaziv()),
                EkranOP.Dugme("Prihvati predlog naziva", (s, e) => PrihvatiPredlog()));
            izgled.Mreza.Dodaj(k);
            tabela.Dock = DockStyle.Fill;
            tabela.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var r = (tabela.Rows[e.RowIndex].DataBoundItem as DataRowView)?.Row;
                if (r == null) return;
                var st = Convert.ToString(r["Stanje"]);
                e.CellStyle.BackColor = st == "NOVO" ? Color.FromArgb(255, 241, 186) : st == "ODBACENO" ? Color.FromArgb(233, 233, 233) : Color.White;
            };
            tabela.DataBindingComplete += (s, e) =>
            {
                tabela.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
                foreach (DataGridViewColumn c in tabela.Columns) if (c.ValueType == typeof(DateTime)) c.DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
            };
            Load += (s, e) => { var _ = Osvezi(); };
            izgled.Zavrsi(tabela, 1100, 700);
        }

        private async Task Osvezi()
        {
            string stanje = Stanja[Math.Max(0, cboStanje.SelectedIndex)];
            await EkranOP.Ucitaj(this, () =>
            {
                using (var c = Db.Open())
                {
                    if (Db.Table(c, null, TmpNtUpiti.SqlImaIspostave).Rows[0]["d"] == DBNull.Value) return null;
                    return Db.Table(c, null, TmpNtUpiti.Ispostave, "@Stanje", stanje);
                }
            }, t =>
            {
                if (t == null) { lblBroj.Text = "Tabela planiranje.OP_CarinskeIspostave ne postoji (OP_942)."; tabela.DataSource = null; return; }
                tabela.DataSource = t;
                lblBroj.Text = t.Rows.Count + " redova";
            });
        }

        private DataRow Izabran()
        {
            var r = EkranOP.Izabran(tabela);
            if (r == null) EkranOP.Poruka(this, "Izaberite ispostavu.");
            return r;
        }

        private void Promeni(string sql, string radnja)
        {
            var r = Izabran(); if (r == null) return;
            if (!EkranOP.Potvrdi(this, "Ispostavu " + r["Šifra"] + " " + r["Naziv"] + " " + radnja + "?")) return;
            int id = Convert.ToInt32(r["ID"]);
            if (!EkranOP.Izvrsi(this, () => { using (var c = Db.Open()) using (var cmd = Db.Command(c, null, sql, "@k", PlaniranjeDb.Korisnik, "@id", id)) cmd.ExecuteNonQuery(); })) return;
            var _ = Osvezi();
        }

        private void IzmeniNaziv()
        {
            var r = Izabran(); if (r == null) return;
            string n = frmTmpNT.Unos("Naziv ispostave " + r["Šifra"], "Naziv:", r.IsNull("Naziv") ? "" : Convert.ToString(r["Naziv"]), this);
            if (n == null || n.Length == 0) return;
            Sacuvaj(r, n);
        }

        private void PrihvatiPredlog()
        {
            var r = Izabran(); if (r == null) return;
            if (r.IsNull("Predlog naziva")) { EkranOP.Poruka(this, "Za ovu ispostavu nema predloga naziva."); return; }
            Sacuvaj(r, Convert.ToString(r["Predlog naziva"]));
        }

        private void Sacuvaj(DataRow r, string naziv)
        {
            int id = Convert.ToInt32(r["ID"]);
            if (naziv.Length > 200) naziv = naziv.Substring(0, 200);
            if (!EkranOP.Izvrsi(this, () =>
            {
                using (var c = Db.Open())
                using (var cmd = Db.Command(c, null, TmpNtUpiti.NazivIspostave, "@n", naziv, "@napomena", "naziv ručno: " + PlaniranjeDb.Korisnik + " " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"), "@id", id))
                    cmd.ExecuteNonQuery();
            })) return;
            var _ = Osvezi();
        }
    }
}
