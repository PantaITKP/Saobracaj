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

namespace Saobracaj.Mobile
{
    public partial class frmAnalizaGO : Saobracaj.Tema.BaseForm
    {
        public frmAnalizaGO()
        {
            Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense("MzcwMDg5QDMxMzgyZTM0MmUzMFhQSmlDM0M2bGpxcXVtT1VScTg1a0dtVTFLcUZiK0tLRnpvRTYyRFpMc3M9");
            InitializeComponent();
            PrimeniNoviIzgled();
            IdGrupe();
            IdForme();
            PravoPristupa();
        }
        public static string code = "frmAnalizaGO";
        public bool Pravo;
        int idGrupe;
        int idForme;
        bool insert;
        bool update;
        bool delete;
        string Kor = Sifarnici.frmLogovanje.user.ToString();
        string niz = "";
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
        private void frmAnalizaGO_Load(object sender, EventArgs e)
        {
            if (Pravo) UcitajAsync();
        }

        // LEFT JOIN: stavka se prikazuje i kad radnik, odobravalac ili zaglavlje (Dopust) nisu nađeni (ranije je takva ispadala iz tabele).
        // Status: StatusGodmora kao u frmEvidencijaGodišnjihOdmora (0 = nije izabran).
        private const string IzrazRadnika = "(RTRIM(i.DeIme) + ' ' + RTRIM(i.DePriimek))";

        private const string UpitZahteva =
            "SELECT s.ID AS StavkaID, d.DoLeto AS Godina, d.DoSifDe AS SifraRadnik, " + IzrazRadnika + " AS Radnik, RTRIM(dm.DmNaziv) AS RadnoMesto, " +
            " s.VremeOd, s.VremeDo, s.Ukupno, s.Napomena, s.Razlog, s.StatusGodmora AS StatusID, " +
            " CASE ISNULL(s.StatusGodmora, 0) WHEN 1 THEN N'Zahtevano' WHEN 2 THEN N'Planirano' WHEN 3 THEN N'Prihvaćeno' WHEN 4 THEN N'Realizovano' WHEN 5 THEN N'Odbijeno' ELSE N'Bez statusa' END AS Status, " +
            " s.Odobrio AS SifraOdobrio, (RTRIM(o.DeIme) + ' ' + RTRIM(o.DePriimek)) AS Odobrio, s.DatumZahteva, s.DatumPovratka " +
            "FROM DopustStavke s " +
            " LEFT JOIN Dopust d ON d.DoStZapisa = s.IdNadredjena " +
            " LEFT JOIN Delavci i ON i.DeSifra = d.DoSifDe " +
            " LEFT JOIN DelovnaMesta dm ON dm.DmSifra = i.DeSifDelMes " +
            " LEFT JOIN Delavci o ON o.DeSifra = s.Odobrio " +
            "ORDER BY s.ID DESC";

        // Pravo na dane po radniku i godini, samo aktivni radnici (preostali dani na dashboardu).
        private const string UpitPrava =
            "SELECT d.DoLeto AS Godina, d.DoSifDe AS SifraRadnik, " + IzrazRadnika + " AS Radnik, RTRIM(dm.DmNaziv) AS RadnoMesto, d.DoSkupaj AS Pravo " +
            "FROM Dopust d " +
            " INNER JOIN Delavci i ON i.DeSifra = d.DoSifDe " +
            " LEFT JOIN DelovnaMesta dm ON dm.DmSifra = i.DeSifDelMes " +
            "WHERE i.DeSifStat = 'A'";

        private bool ucitava;
        private DateTime danas = DateTime.Now;

        private async void UcitajAsync()
        {
            if (ucitava) return;
            ucitava = true;
            dashboard.Ucitavanje(true);
            try
            {
                var s_connection = ConfigurationManager.ConnectionStrings["Saobracaj.Properties.Settings.Perftech_BeogradConnectionString"].ConnectionString;
                DateTime sada = DateTime.Now;
                var prava = new DataTable();
                DataTable t = await System.Threading.Tasks.Task.Run(() =>
                {
                    var rez = new DataTable();
                    using (var c = new SqlConnection(s_connection))
                    {
                        c.Open();
                        using (var cmd = new SqlCommand("SELECT GETDATE()", c)) sada = (DateTime)cmd.ExecuteScalar();
                        using (var da = new SqlDataAdapter(UpitZahteva, c)) da.Fill(rez);
                        using (var da = new SqlDataAdapter(UpitPrava, c)) da.Fill(prava);
                    }
                    return rez;
                });
                if (IsDisposed) return;
                danas = sada;
                tabela.Prikazi(t, tabela.Izabran);
                DodajZbir();
                dashboard.Prikazi(t, prava, sada);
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
