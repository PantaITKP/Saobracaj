using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using System.Data.OleDb;
using System.Data.SqlClient;
using System.Configuration;
using Syncfusion.Windows.Forms.Grid.Grouping;

namespace Saobracaj.Servis
{
    public partial class frmEvidencijaKvarovaAnaliza : Saobracaj.Tema.BaseForm
    {
        public frmEvidencijaKvarovaAnaliza()
        {
            Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense("MzcwMDg5QDMxMzgyZTM0MmUzMFhQSmlDM0M2bGpxcXVtT1VScTg1a0dtVTFLcUZiK0tLRnpvRTYyRFpMc3M9");
            InitializeComponent();
            PrimeniNoviIzgled();
            IdGrupe();
            IdForme();
            PravoPristupa();
        }
        string niz = "";
        public static string code = "frmEvidencijaKvarovaAnaliza";
        public bool Pravo;
        int idGrupe;
        int idForme;
        bool insert;
        bool update;
        bool delete;
        string Kor = Sifarnici.frmLogovanje.user.ToString();
        public string IdGrupe()
        {
            var s_connection = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            //Sifarnici.frmLogovanje frm = new Sifarnici.frmLogovanje();         
            string query = "Select IdGrupe from KorisnikGrupa Where Korisnik = " + "'" + Kor.TrimEnd() + "'";
            SqlConnection conn = new SqlConnection(s_connection);
            conn.Open();
            SqlCommand cmd = new SqlCommand(query, conn);
            SqlDataReader dr = cmd.ExecuteReader();
            int count = 0;

            while (dr.Read())
            {
                if (count == 0)
                {
                    niz = dr["IdGrupe"].ToString();
                    count++;
                }
                else
                {
                    niz = niz + "," + dr["IdGrupe"].ToString();
                    count++;
                }

            }
            conn.Close();
            return niz;
        }
        private int IdForme()
        {
            var s_connection = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            string query = "Select IdForme from Forme where Rtrim(Code)=" + "'" + code + "'";
            SqlConnection conn = new SqlConnection(s_connection);
            conn.Open();
            SqlCommand cmd = new SqlCommand(query, conn);

            SqlDataReader dr = cmd.ExecuteReader();
            while (dr.Read())
            {
                idForme = Convert.ToInt32(dr["IdForme"].ToString());
            }
            conn.Close();
            return idForme;
        }

        private void PravoPristupa()
        {
            var s_connection = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            string query = "Select * From GrupeForme Where IdGrupe in (" + niz + ") and IdForme=" + idForme;
            SqlConnection conn = new SqlConnection(s_connection);
            conn.Open();
            SqlCommand cmd = new SqlCommand(query, conn);
            SqlDataReader reader = cmd.ExecuteReader();
            if (reader.HasRows == false)
            {
                MessageBox.Show("Nemate prava za pristup ovoj formi", code);
                Pravo = false;
            }
            else
            {
                Pravo = true;
                while (reader.Read())
                {
                    insert = Convert.ToBoolean(reader["Upis"]);
                    if (insert == false)
                    {
                        //tsNew.Enabled = false;
                    }
                    update = Convert.ToBoolean(reader["Izmena"]);
                    if (update == false)
                    {
                        //tsSave.Enabled = false;
                    }
                    delete = Convert.ToBoolean(reader["Brisanje"]);
                    if (delete == false)
                    {
                        //tsDelete.Enabled = false;
                    }
                }
            }

            conn.Close();
        }
        private void frmEvidencijaKvarovaAnaliza_Load(object sender, EventArgs e)
        {
            if (Pravo) UcitajAsync();
        }

        // LEFT JOIN: prijava se prikazuje i kad mašinovođa, kvar ili status nisu u šifarniku (ranije je takva ispadala iz tabele).
        private const string UpitKvarova =
            "SELECT ek.ID, RTRIM(ek.Lokomotiva) AS Lokomotiva, kv.Naziv AS Kvar, gk.Naziv AS [Grupa kvara], ek.DatumPrijave AS [Datum prijave], " +
            " RTRIM(d.DePriimek) + ' ' + RTRIM(d.DeIme) AS Prijavio, sk.Naziv AS Status, ek.StatusKvara AS StatusID, " +
            " RTRIM(d2.DePriimek) + ' ' + RTRIM(d2.DeIme) AS Promenio, ek.DatumPromene AS [Datum promene], ek.Napomena " +
            "FROM EvidencijaKvarova ek " +
            " LEFT JOIN Delavci d ON d.DeSifra = ek.Prijavio " +
            " LEFT JOIN Delavci d2 ON d2.DeSifra = ek.Promenio " +
            " LEFT JOIN Kvarovi kv ON kv.ID = ek.Kvar " +
            " LEFT JOIN StatusKvara sk ON sk.ID = ek.StatusKvara " +
            " LEFT JOIN GrupaKvarova gk ON gk.ID = kv.GrupaKvarovaID " +
            "ORDER BY ek.ID DESC";

        private bool ucitava;

        private async void UcitajAsync()
        {
            if (ucitava) return;
            ucitava = true;
            dashboard.Ucitavanje(true);
            try
            {
                var s_connection = ConfigurationManager.ConnectionStrings["Saobracaj.Properties.Settings.Perftech_BeogradConnectionString"].ConnectionString;
                DateTime sada = DateTime.Now;
                DataTable t = await System.Threading.Tasks.Task.Run(() =>
                {
                    var rez = new DataTable();
                    using (var c = new SqlConnection(s_connection))
                    {
                        c.Open();
                        using (var cmd = new SqlCommand("SELECT GETDATE()", c)) sada = (DateTime)cmd.ExecuteScalar();
                        using (var da = new SqlDataAdapter(UpitKvarova, c)) da.Fill(rez);
                    }
                    return rez;
                });
                if (IsDisposed) return;
                tabela.Prikazi(t, tabela.Izabran);
                dashboard.Prikazi(t, sada);
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                dashboard.Ucitavanje(false, "Podaci nisu učitani: " + ex.Message);
            }
            finally { ucitava = false; }
        }
    }
}
