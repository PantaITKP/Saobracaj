using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Windows.Forms;

namespace Saobracaj.Dokumenta
{
    public partial class frmEvidencijaRada
    {
        private static string Veza
        {
            get { return ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString; }
        }

        // Iznose zarade vide samo ovi nalozi.
        private bool VidiIznose
        {
            get
            {
                string nalog = Kor.Trim();
                return string.Equals(nalog, "admin", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(nalog, "dejan.n", StringComparison.OrdinalIgnoreCase);
            }
        }

        private void PrimeniPravaNaIznose()
        {
            if (VidiIznose)
                return;

            Control[] skriveno =
            {
                label9, txtVreme, label16, txtUkupnoMašinovođa,
                label25, txtIzracun, label26, txtRazlika, label27, txtZarada
            };
            foreach (Control kontrola in skriveno)
                kontrola.Visible = false;

            // Da obracun ne bi mogao da se posalje na drugu adresu.
            txtEmail.ReadOnly = true;

            // Koeficijent reda "Dnevnica" je razlika x 100, pa otkriva iznos.
            dataGridView1.CellFormatting += SakrijRazlikuUStavkama;
        }

        private void SakrijRazlikuUStavkama(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 3 || dataGridView1.Columns.Count < 12)
                return;

            object vrsta = dataGridView1.Rows[e.RowIndex].Cells[11].Value;
            if (vrsta != null && vrsta.ToString() == ObracunDnevnice.VrstaDnevnica.ToString())
            {
                e.Value = "";
                e.FormattingApplied = true;
            }
        }

        // Radnik bez unetog koeficijenta ima 100%.
        private decimal KoeficijentRadnika()
        {
            if (cboZaposleni.SelectedValue == null)
                return 100m;

            using (var con = new SqlConnection(Veza))
            using (var cmd = new SqlCommand("select Koeficijent from DelavciKoeficijenti where DeSifra = @s", con))
            {
                cmd.Parameters.AddWithValue("@s", Convert.ToInt32(cboZaposleni.SelectedValue));
                con.Open();
                object k = cmd.ExecuteScalar();
                return (k == null || k == DBNull.Value) ? 100m : Convert.ToDecimal(k);
            }
        }

        private static decimal Broj(object vrednost)
        {
            return vrednost == DBNull.Value ? 0m : Convert.ToDecimal(vrednost);
        }

        // Jedini preracun smene: zbir stavki, pa zagarantovana dnevnica.
        // Koriste ga dodavanje, brisanje, "Refres" i "Kraj unosa".
        private decimal PreracunajSmenu()
        {
            decimal zbir = 0m;
            using (var con = new SqlConnection(Veza))
            using (var cmd = new SqlCommand(
                "select s.Sati, s.BrojVagona, s.Koeficijent, v.Cena, v.FisnaCena from AktivnostiStavke s " +
                "inner join VrstaAktivnosti v on v.ID = s.VrstaAktivnostiID " +
                "where s.IDNadredjena = @id and s.VrstaAktivnostiID <> @dnevnica", con))
            {
                cmd.Parameters.AddWithValue("@id", Convert.ToInt32(txtSifra.Text));
                cmd.Parameters.AddWithValue("@dnevnica", ObracunDnevnice.VrstaDnevnica);
                con.Open();
                using (SqlDataReader dr = cmd.ExecuteReader())
                {
                    while (dr.Read())
                        zbir += ObracunDnevnice.Stavka(Broj(dr[0]), Broj(dr[1]), Broj(dr[3]), Broj(dr[4]), Broj(dr[2]));
                }
            }

            decimal sati;
            decimal.TryParse(txtVreme.Text, out sati);

            decimal vrednost = ObracunDnevnice.Zaokruzi(zbir);
            decimal zarada = ObracunDnevnice.Zarada(vrednost, chkPravoDnevnice.Checked, chkPregledac.Checked,
                sati, KoeficijentRadnika());

            txtIzracun.Text = vrednost.ToString();
            txtRazlika.Text = (zarada - vrednost).ToString();
            txtZarada.Text = zarada.ToString();
            return zarada;
        }

        private List<int> StavkeSmene(bool dnevnica)
        {
            var lista = new List<int>();
            using (var con = new SqlConnection(Veza))
            using (var cmd = new SqlCommand(
                "select ID from AktivnostiStavke where IDNadredjena = @id and VrstaAktivnostiID " +
                (dnevnica ? "=" : "<>") + " @dnevnica", con))
            {
                cmd.Parameters.AddWithValue("@id", Convert.ToInt32(txtSifra.Text));
                cmd.Parameters.AddWithValue("@dnevnica", ObracunDnevnice.VrstaDnevnica);
                con.Open();
                using (SqlDataReader dr = cmd.ExecuteReader())
                {
                    while (dr.Read())
                        lista.Add(Convert.ToInt32(dr[0]));
                }
            }
            return lista;
        }

        // Koeficijent radnika na sve stavke, osim reda "Dnevnica".
        private void PrimeniKoeficijentNaStavke()
        {
            double koeficijent = Convert.ToDouble(KoeficijentRadnika());
            var ins = new InsertAktivnostiStavke();
            foreach (int stavka in StavkeSmene(false))
                ins.PromeniKoeficijent(stavka, koeficijent);
        }

        // Tabela iz skripte OP_AktivnostiDnevnica.sql. Bez nje forma radi, ali ne pamti kvacice.
        private static bool PostojiTabelaDnevnica(SqlConnection con)
        {
            using (var cmd = new SqlCommand("select object_id('dbo.AktivnostiDnevnica', 'U')", con))
                return cmd.ExecuteScalar() != DBNull.Value;
        }

        private void UcitajOznakeDnevnice()
        {
            chkPregledac.Checked = false;

            // Ranije zakljucene smene sa doplatom: pravo na dnevnicu se vidi po razlici.
            decimal razlika;
            if (decimal.TryParse(txtRazlika.Text, out razlika) && razlika > 0)
                chkPravoDnevnice.Checked = true;

            using (var con = new SqlConnection(Veza))
            {
                con.Open();
                if (!PostojiTabelaDnevnica(con))
                    return;

                using (var cmd = new SqlCommand("select PravoDnevnice, Pregledac from dbo.AktivnostiDnevnica where IDAktivnosti = @id", con))
                {
                    cmd.Parameters.AddWithValue("@id", Convert.ToInt32(txtSifra.Text));
                    using (SqlDataReader dr = cmd.ExecuteReader())
                    {
                        if (dr.Read())
                        {
                            chkPravoDnevnice.Checked = Convert.ToBoolean(dr[0]);
                            chkPregledac.Checked = Convert.ToBoolean(dr[1]);
                        }
                    }
                }
            }
        }

        private void SacuvajOznakeDnevnice()
        {
            int id;
            if (!int.TryParse(txtSifra.Text, out id) || id <= 0)
                return;

            using (var con = new SqlConnection(Veza))
            {
                con.Open();
                if (!PostojiTabelaDnevnica(con))
                    return;

                using (var cmd = new SqlCommand(
                    "update dbo.AktivnostiDnevnica set PravoDnevnice = @p, Pregledac = @g where IDAktivnosti = @id " +
                    "if @@rowcount = 0 insert into dbo.AktivnostiDnevnica (IDAktivnosti, PravoDnevnice, Pregledac) values (@id, @p, @g)", con))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.Parameters.AddWithValue("@p", chkPravoDnevnice.Checked);
                    cmd.Parameters.AddWithValue("@g", chkPregledac.Checked);
                    cmd.ExecuteNonQuery();
                }
            }
        }
    }
}
