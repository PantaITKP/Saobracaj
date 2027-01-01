using System;
using System.Data;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Zahtev 008: dugme „Teretnica“ – teretnice posla po broju JOBS-a i po broju izvorne najave (TeretniceJobsRepo).
    // Jedna teretnica se otvara odmah, više njih daje listu; bez teretnice se nudi nova (nosi broj JOBS-a).
    public partial class frmOPJobs
    {
        private async Task OtvoriTeretnice()
        {
            int? id = tabelaJobs.Izabran ?? poljaOpste.ID;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao u tabeli."); return; }
            int posao = id.Value;
            DataTable t = null;
            await EkranOP.Ucitaj(this, () => TeretniceJobsRepo.Teretnice(posao), d => t = d);
            if (t == null) return;
            if (t.Rows.Count == 1)
            {
                frmTmpJobs.OtvoriTeretnicuNajave(Convert.ToInt32(t.Rows[0]["Teretnica"]));
                return;
            }
            if (t.Rows.Count == 0)
            {
                if (EkranOP.Potvrdi(this, "JOBS " + posao + " nema teretnicu (ni pod brojem izvorne najave).\n\nNapraviti novu teretnicu sa brojem JOBS-a " + posao + "?"))
                    NovaTeretnica(posao);
                return;
            }
            int? izbor;
            bool nova;
            if (!IzaberiTeretnicu(posao, t, out izbor, out nova)) return;
            if (nova) NovaTeretnica(posao);
            else if (izbor.HasValue) frmTmpJobs.OtvoriTeretnicuNajave(izbor.Value);
        }

        // Lista teretnica: dvoklik ili „Otvori“ otvara izabranu, „Nova teretnica“ pravi novu sa brojem JOBS-a.
        private bool IzaberiTeretnicu(int posao, DataTable t, out int? izbor, out bool nova)
        {
            izbor = null;
            nova = false;
            using (var f = new Form { Text = "Teretnice · JOBS " + posao, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
                                      ShowInTaskbar = false, Font = Theme.Tekstualni(9.5f), ClientSize = new Size(Theme.Dp(760), Theme.Dp(320)) })
            {
                DataGridView g = EkranOP.NovaTabela();
                g.Dock = DockStyle.Fill;
                g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
                var dugmad = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Dp(44), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
                var otvori = new Button { Text = "Otvori", DialogResult = DialogResult.OK, AutoSize = true };
                var zatvori = new Button { Text = "Zatvori", DialogResult = DialogResult.Cancel, AutoSize = true };
                var novaB = new Button { Text = "Nova teretnica", DialogResult = DialogResult.Yes, AutoSize = true };
                dugmad.Controls.AddRange(new Control[] { zatvori, otvori, novaB });
                f.Controls.Add(g);
                f.Controls.Add(dugmad);
                f.Controls.Add(new Label { Text = "Teretnice sa brojem JOBS-a " + posao + " i sa brojem najave iz koje je posao prenet.", Dock = DockStyle.Top,
                                           Height = Theme.Dp(26), Padding = new Padding(8, 6, 8, 0), ForeColor = Theme.TekstSporedni });
                f.AcceptButton = otvori;
                f.CancelButton = zatvori;
                g.DataSource = t;
                g.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) f.DialogResult = DialogResult.OK; };
                DialogResult r = f.ShowDialog(this);
                if (r == DialogResult.Yes) { nova = true; return true; }
                if (r != DialogResult.OK) return false;
                DataRow red = EkranOP.Izabran(g);
                if (red == null) return false;
                izbor = Convert.ToInt32(red["Teretnica"]);
                return true;
            }
        }

        private void NovaTeretnica(int posao)
        {
            var _ = EkranOP.Ucitaj(this, () => TeretniceJobsRepo.NovaZaJobs(posao, PlaniranjeDb.Korisnik), id =>
            {
                var f = new Saobracaj.Dokumenta.frmTeretnica(id.ToString(System.Globalization.CultureInfo.InvariantCulture), PlaniranjeDb.Korisnik);
                // stavke nove teretnice se unose sa brojem JOBS-a (polje „Broj najave“ na formi Teretnica)
                Control[] broj = f.Controls.Find("txtBrojNajave", true);
                if (broj.Length > 0) broj[0].Text = posao.ToString(System.Globalization.CultureInfo.InvariantCulture);
                f.Show();
                EkranOP.Poruka(this, "Napravljena je teretnica " + id + " za JOBS " + posao + " (relacija stanica 1 → stanica 3, vreme ETD). Stavke unesite na formi Teretnica.");
            });
        }
    }
}
