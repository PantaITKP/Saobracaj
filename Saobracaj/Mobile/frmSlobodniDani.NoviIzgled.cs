using System.Windows.Forms;
using Saobracaj.Planiranje.Forme;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Mobile
{
    public partial class frmSlobodniDani
    {
        // Syncfusion tabela sa Excel filterom (TabelaSaFilterom); izbor se vraća po ID-ju zahteva.
        private readonly TabelaSaFilterom tabela = new TabelaSaFilterom("ID", "OdobrioSifra");

        private void PrimeniNoviIzgled()
        {
            tabela.Kolona("Zaposleni", "Zaposleni ID")
                .Kolona("Radnik", "Radnik zahtevao")
                .Kolona("DatumOd", "Vreme od", "dd.MM.yyyy")
                .Kolona("DatumDo", "Vreme do", "dd.MM.yyyy")
                .Kolona("DatumZahteva", "Vreme zahteva");
            tabela.RedIzabran += r =>
            {
                txtID.Text = r["ID"].ToString();
                txtNapomena.Text = r["Napomena"].ToString();
            };

            var izgled = new IzgledForme(this, "Evidencija rada / Zahtevi", "Mobilni obrada", null);
            izgled.Mreza.Dodaj(new KarticaPolja("Podaci")
                .Polje(autoLabel1, txtID)
                .Polje(autoLabel2, cboZaposleni)
                .Polje(autoLabel3, txtNapomena, siroko: true, visina: Theme.Dp(72))
                .Dugmad(metroButton1, metroButton2, metroButton3));
            izgled.Mreza.MaxKolona = 1;
            // Grid u panelu: Zavrsi bi Syncfusion grid vratio na Metro stil, a TabelaSaFilterom ima boje KP teme.
            var okvir = new Panel();
            tabela.Grid.Dock = DockStyle.Fill;
            okvir.Controls.Add(tabela.Grid);
            izgled.Zavrsi(okvir, 1013, 761);
        }
    }
}
