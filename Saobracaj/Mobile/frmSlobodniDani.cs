using System;
using Saobracaj.Planiranje.Podaci;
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
using MetroFramework.Forms;
using Syncfusion.Windows.Forms.Grid.Grouping;

namespace Saobracaj.Mobile
{
    
    public partial class frmSlobodniDani :  Saobracaj.Tema.BaseForm
    {
       
        public frmSlobodniDani()
        {
            Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense("MzcwMDg5QDMxMzgyZTM0MmUzMFhQSmlDM0M2bGpxcXVtT1VScTg1a0dtVTFLcUZiK0tLRnpvRTYyRFpMc3M9");
            InitializeComponent();
            PrimeniNoviIzgled();
            IdGrupe();
            IdForme();
            PravoPristupa();
        }
        string niz = "";
        public static string code = "frmSlobodniDani";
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
                       // tsNew.Enabled = false;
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
        public frmSlobodniDani(string Korisnik)
        {
            Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense("MzcwMDg5QDMxMzgyZTM0MmUzMFhQSmlDM0M2bGpxcXVtT1VScTg1a0dtVTFLcUZiK0tLRnpvRTYyRFpMc3M9");
            InitializeComponent();
            PrimeniNoviIzgled();
            string KorisnikL = Korisnik;
            IdGrupe();
            IdForme();
            PravoPristupa();

        }
        private void RefreshDataGrid()
        {
            var select = " Select EvidencijaZahteva.ID, Zaposleni, (Rtrim(Delavci.DeIme) + ' ' + Rtrim(Delavci.DePriimek)) as Radnik, " +
            " EvidencujaZahtevaVrsta.Naziv as Tip, DatumOd, DatumDo, Status, Napomena, " +
            " Odobrio as OdobrioSifra, (Rtrim(o.DeIme) + ' ' + Rtrim(o.DePriimek)) as Odobrio, DatumZahteva, " +
            " Delavci.DeOdobrava as NadredjeniSifra, (Rtrim(n.DeIme) + ' ' + Rtrim(n.DePriimek)) as Nadredjeni " +   // 023
            " from EvidencijaZahteva " +
            " left join EvidencujaZahtevaVrsta on EvidencujaZahtevaVrsta.ID = EvidencijaZahteva.VrstaZahtevaID " +
            " inner " +
            " join Delavci on Delavci.DeSifra = Zaposleni " +
            " left join Delavci n on n.DeSifra = Delavci.DeOdobrava " +
            " left " +
            " join Delavci o on o.DeSifra = Odobrio order by EvidencijaZahteva.DatumZahteva desc, EvidencijaZahteva.ID desc";   // 015 A: najnoviji prvi
          
            var s_connection = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            SqlConnection myConnection = new SqlConnection(s_connection);
            var c = new SqlConnection(s_connection);
            var dataAdapter = new SqlDataAdapter(select, c);

            var commandBuilder = new SqlCommandBuilder(dataAdapter);
            var ds = new DataSet();
            dataAdapter.Fill(ds);
            tabela.Prikazi(ds.Tables[0], RedZaIzbor());
            PosleOsvezavanja();   // 012: otvaranje na zahtevu – polja i poruka „Zahtev je već rešen.”
        }

        private void frmSlobodniDani_Load(object sender, EventArgs e)
        {
            /*
            var select3 = " select DeSifra as ID, (Rtrim(DePriimek) + ' ' + RTrim(DeIme)) as Opis from Delavci where DeSifStat <> 'P' order by opis";
            var s_connection3 = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            SqlConnection myConnection3 = new SqlConnection(s_connection3);
            var c3 = new SqlConnection(s_connection3);
            var dataAdapter3 = new SqlDataAdapter(select3, c3);

            var commandBuilder3 = new SqlCommandBuilder(dataAdapter3);
            var ds3 = new DataSet();
            dataAdapter3.Fill(ds3);
            cboZaposleni.DataSource = ds3.Tables[0];
            cboZaposleni.DisplayMember = "Opis";
            cboZaposleni.ValueMember = "ID";
            */

            string query = "Select DeSifra from Korisnici where Rtrim(Korisnik)=" + "'" + Kor + "'";
            var s_connection10 = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            SqlConnection conn = new SqlConnection(s_connection10);
            conn.Open();
            SqlCommand cmd = new SqlCommand(query, conn);
            int DeSifra = 0;
            SqlDataReader dr = cmd.ExecuteReader();
            while (dr.Read())
            {
                DeSifra = Convert.ToInt32(dr[0].ToString());
            }
            conn.Close();

            var select5 = " select DeSifra as ID, (Rtrim(DePriimek) + ' ' + RTrim(DeIme)) as Opis from Delavci where DeSifra=" + DeSifra + " and DeSifStat <> 'P' order by opis";
            var s_connection5 = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            SqlConnection myConnection5 = new SqlConnection(s_connection5);
            var c5 = new SqlConnection(s_connection5);
            var dataAdapter5 = new SqlDataAdapter(select5, c5);

            var commandBuilder5 = new SqlCommandBuilder(dataAdapter5);
            var ds5 = new DataSet();
            dataAdapter5.Fill(ds5);
            cboZaposleni.DataSource = ds5.Tables[0];
            cboZaposleni.DisplayMember = "Opis";
            cboZaposleni.ValueMember = "ID";
            RefreshDataGrid();
        }

        private void metroButton1_Click(object sender, EventArgs e)
        {
            RefreshDataGrid();
        }

        int ProveriNadredjenog(int RegistrovaniKorisnik)
        {
            DataRow row = tabela.IzabranRed;
            int ZaposleniID = row == null ? 0 : Convert.ToInt32(row["Zaposleni"]);

            string query = "Select DeOdobrava from Delavci where DeSifra="  + ZaposleniID;
            var s_connection10 = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            SqlConnection conn = new SqlConnection(s_connection10);
            conn.Open();
            SqlCommand cmd = new SqlCommand(query, conn);
            int DeSifra = 0;
            SqlDataReader dr = cmd.ExecuteReader();
            while (dr.Read())
            {
                DeSifra = Convert.ToInt32(dr[0].ToString());
            }
            conn.Close();
            if (DeSifra == RegistrovaniKorisnik)
            { return 1; }
                
            else
            {
                return 0;
            }
        }

        private async void metroButton2_Click(object sender, EventArgs e)
        {
            int RegistrovaniKorisnik = Convert.ToInt32(cboZaposleni.SelectedValue);

            //Vratiti nadredjenog
            int DobarNadredjeni = ProveriNadredjenog(RegistrovaniKorisnik);
            //

            if (DobarNadredjeni == 0)
            {
                MessageBox.Show("Niste nadredjeni i ne možete odobriti odmor");
                return;
            
            }

            ZahtevOdsustva mobilni = MobilniZahtev(Convert.ToInt32(txtID.Text));
            if (mobilni != null)
            {
                // Mobile 009 Faza 4: odluka + obaveštenje zaposlenom + odsustvo u turnusu.
                if (!await OdobriMobilno(mobilni, txtNapomena.Text, RegistrovaniKorisnik)) return;
            }
            else
            {
                InsertSlobodniDani ins = new InsertSlobodniDani();
                ins.UpdSlobodniDani(Convert.ToInt32(txtID.Text), txtNapomena.Text, Convert.ToInt32(cboZaposleni.SelectedValue), 2);
            }

            // 012 B: za slobodan dan (VrstaZahtevaID = 1) nema ponude za GO i rešenje o godišnjem; ostalo kao do sada.
            if (JeSlobodanDan(Convert.ToInt32(txtID.Text))) return;

            DialogResult dialogResult = MessageBox.Show("Potrebno je da evidentirate GO i izdate rеšenje?", "Unos godisnjeg odmora", MessageBoxButtons.YesNo);
            if (dialogResult == DialogResult.Yes)
            {
                int ZaposleniID = 1;
                DateTime DatumOd = DateTime.Now;
                DateTime DatumDo = DateTime.Now;
                int Odobrio = 0;
                string Napomena = "";
                DateTime DatumZahteva = DateTime.Now;
                int SlobodanDan = 1;
                
                string query = "Select DeSifra from Korisnici where Rtrim(Korisnik)=" + "'" + Kor + "'";
                var s_connection10 = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
                SqlConnection conn = new SqlConnection(s_connection10);
                conn.Open();
                SqlCommand cmd = new SqlCommand(query, conn);
                int DeSifra = 0;
                SqlDataReader dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    DeSifra = Convert.ToInt32(dr[0].ToString());
                }
                conn.Close();
                
                DataRow row = tabela.IzabranRed;
                if (row != null)
                {
                    ZaposleniID = Convert.ToInt32(row["Zaposleni"]);
                    DatumOd = Convert.ToDateTime(row["DatumOd"]);
                    DatumDo = Convert.ToDateTime(row["DatumDo"]);
                    Odobrio = DeSifra ;
                    Napomena = row["Napomena"].ToString();
                    DatumZahteva = Convert.ToDateTime(row["DatumZahteva"]);
                    SlobodanDan = 1;
                    Dokumenta.frmEvidencijaGodišnjihOdmora fego = new Dokumenta.frmEvidencijaGodišnjihOdmora(ZaposleniID, DatumOd, DatumDo, Odobrio, Napomena, 1, DatumZahteva);
                    fego.Show();
                }
            }
        }

        private async void metroButton3_Click(object sender, EventArgs e)
        {
            InsertSlobodniDani ins = new InsertSlobodniDani();


            int RegistrovaniKorisnik = Convert.ToInt32(cboZaposleni.SelectedValue);

            //Vratiti nadredjenog
            int DobarNadredjeni = ProveriNadredjenog(RegistrovaniKorisnik);
            //

            if (DobarNadredjeni == 0)
            {
                MessageBox.Show("Niste nadredjeni i ne možete odbiti odmor");
                return;

            }
            ZahtevOdsustva mobilni = MobilniZahtev(Convert.ToInt32(txtID.Text));
            if (mobilni != null)
            {
                // Mobile 009 Faza 4: odbijanje sa razlogom + obaveštenje zaposlenom.
                await OdbijMobilno(mobilni, txtNapomena.Text, RegistrovaniKorisnik);
                return;
            }
            ins.UpdSlobodniDani(Convert.ToInt32(txtID.Text), txtNapomena.Text, Convert.ToInt32(cboZaposleni.SelectedValue), 1);
        }
    }
}
