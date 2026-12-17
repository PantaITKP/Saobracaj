using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Data.OleDb;
using System.Data.SqlClient;
using System.Configuration;
using System.Globalization;
using Syncfusion.Windows.Forms.Grid.Grouping;
using Syncfusion.Windows.Forms;

using MetroFramework.Forms;
using Saobracaj.Dokumenta;
using Saobracaj.MLProd;
using Saobracaj.Servis;
using MessageBox = Saobracaj.Lokalizacija.Poruka;

namespace Saobracaj.Sifarnici
{
    public partial class frmLogovanje : Saobracaj.Tema.BaseForm
    {
        public static string user = "";
        protected override bool OtvoriMaksimizovano => false;

        public frmLogovanje()
        {
            Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense("MzcwMDg5QDMxMzgyZTM0MmUzMFhQSmlDM0M2bGpxcXVtT1VScTg1a0dtVTFLcUZiK0tLRnpvRTYyRFpMc3M9");
            InitializeComponent();
            PrimeniNoviIzgled();
        }

        private void frmLogovanje_Load(object sender, EventArgs e)
        {
            var select = " Select Distinct RTrim(Korisnik) as Korisnik From Korisnici";
            var s_connection = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            SqlConnection myConnection = new SqlConnection(s_connection);
            var c = new SqlConnection(s_connection);
            var dataAdapter = new SqlDataAdapter(select, c);

            var commandBuilder = new SqlCommandBuilder(dataAdapter);
            var ds = new DataSet();
            dataAdapter.Fill(ds);
            cboKorisnik.DataSource = ds.Tables[0];
            cboKorisnik.DisplayMember = "Korisnik";
            cboKorisnik.ValueMember = "Korisnik";
        }

        private void button1_Click(object sender, EventArgs e)
        {
            if (GlavniOtvoren()) return;
            // var select = " Select Distinct DatumUtovara From RkShipping where Stanje = 1 and Vozilo = '" + cboVozila.Text + "'";
            var s_connection = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            SqlConnection myConnection = new SqlConnection(s_connection);
            var c = new SqlConnection(s_connection);
            SqlCommand command = new SqlCommand("SELECT Korisnik FROM Korisnici where Rtrim(Password) = '" + txtPassword.Text + "'", myConnection);
            myConnection.Open();

            SqlDataReader reader = command.ExecuteReader();
            if (reader.HasRows == false)
            {
                MessageBox.Show("Nije ispravno uneta lozinka");
                return;
            }
            while (reader.Read())
            {
                string myString = reader.GetString(0); //The 0 stands for "the 0'th column", so the first column of the result.
                // Do somthing with this rows string, for example to put them in to a list
                if (myString.TrimEnd() == cboKorisnik.Text)
                {
                    user = myString;
                    OtvoriGlavni();
                }
                else
                {
                    MessageBox.Show("Nije ispravno uneta lozinka");
                    return;
                }
            }
        }

        private void button1_Enter(object sender, EventArgs e)
        {
            if (GlavniOtvoren()) return;
            user = cboKorisnik.Text.ToString();
            // var select = " Select Distinct DatumUtovara From RkShipping where Stanje = 1 and Vozilo = '" + cboVozila.Text + "'";
            var s_connection = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            SqlConnection myConnection = new SqlConnection(s_connection);
            var c = new SqlConnection(s_connection);
            SqlCommand command = new SqlCommand("SELECT Korisnik FROM Korisnici where Password = '" + txtPassword.Text + "'", myConnection);
            myConnection.Open();
            
            SqlDataReader reader = command.ExecuteReader();
            if (reader.HasRows == false)
            {
                MessageBox.Show("Nije ispravno uneta lozinka");
                return;
            }
            while (reader.Read())
            {
                string myString = reader.GetString(0); //The 0 stands for "the 0'th column", so the first column of the result.
                // Do somthing with this rows string, for example to put them in to a list
                if (myString.TrimEnd() == cboKorisnik.Text)
                {
                    user = myString;
                    OtvoriGlavni();
                }
                else
                {
                    MessageBox.Show("Nije ispravno uneta lozinka");
                    return;
                }
            }
        }

        // Mobile 011: dugme „Prijava“ ima i Click i Enter (fokus) – klik mišem pokreće oba. Ranije su se otvarala dva glavna menija jedan preko
        // drugog (i dve prijave na KpServer), pa su klikovi išli u gornji prozor, a ne u onaj sa otvorenom formom („kartice ne reaguju“).
        // Jedna prijava = jedan glavni meni; posle zatvaranja glavnog menija prijava ponovo radi.
        private MainP glavni;

        private bool GlavniOtvoren()
        {
            if (glavni == null || glavni.IsDisposed) return false;
            glavni.Activate();
            return true;
        }

        private void OtvoriGlavni()
        {
            if (GlavniOtvoren()) return;
            MainP mainf = new MainP(cboKorisnik.Text, 1);
            glavni = mainf;
            mainf.FormClosed += (s, e) => { if (glavni == mainf) glavni = null; };
            mainf.Show();
            PrijaviNaKpServer(mainf);
        }

        // Čet i obaveštenja (dorada mobile 007): istim imenom i lozinkom, u pozadini, samo kad je KpServer:Enabled = true.
        // Neuspeh servera ne utiče na rad u Saobracaju; lozinka ostaje samo u memoriji (za obnovu sesije).
        private void PrijaviNaKpServer(MainP glavni)
        {
            try
            {
                Saobracaj.KpKlijent.KpSesija.Instanca.Pokreni(cboKorisnik.Text, txtPassword.Text, glavni);
            }
            catch (Exception ex)
            {
                Saobracaj.KpKlijent.KpLog.Zapisi("Pokretanje veze sa serverom: " + Saobracaj.KpKlijent.KpLog.Opis(ex));
            }
        }

        private void txtPassword_TextChanged(object sender, EventArgs e)
        {
            
        }


        private void button2_Click_2(object sender, EventArgs e)
        {
            PonudaML frm = new PonudaML();
            frm.Show();
        }

        private void button3_Click(object sender, EventArgs e)
        {
            Predict predict = new Predict();
            predict.Show();
        }

        private void sfButton1_Click(object sender, EventArgs e)
        {
          
        }

        private void button2_Click(object sender, EventArgs e)
        {
            Pepeo.PlaniranjeVremena frm = new Pepeo.PlaniranjeVremena();
            frm.Show();
        }
    }
}
