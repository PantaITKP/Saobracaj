using System;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Planiranje.Forme;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Servis
{
    public partial class frmEvidencijaKvarovaAnaliza
    {
        // Dva taba nad istim podacima: Dashboard (kartice, filter klikom) i Tabela (Excel filter, grupisanje, boje KP teme).
        private readonly KvaroviDashboard dashboard = new KvaroviDashboard { Dock = DockStyle.Fill };
        private readonly TabelaSaFilterom tabela = new TabelaSaFilterom("ID", "StatusID");
        private readonly TabControl tabovi = new TabControl { Name = "tabovi" };
        private readonly TabPage tabDashboard = new TabPage("Dashboard") { Name = "tabDashboard" };
        private readonly TabPage tabTabela = new TabPage("Tabela") { Name = "tabTabela" };

        private void PrimeniNoviIzgled()
        {
            tabela.Grid.Dock = DockStyle.Fill;
            tabDashboard.Controls.Add(dashboard);
            tabTabela.Controls.Add(tabela.Grid);
            tabovi.TabPages.Add(tabDashboard);
            tabovi.TabPages.Add(tabTabela);
            tabela.DodajUMeni("Prikaži na dashboardu", () => tabovi.SelectedTab = tabDashboard);
            // Kritičan kvar (StatusKvara 2) blago bordo, kao na dashboardu.
            tabela.BojaReda = r => !r.IsNull("StatusID") && Convert.ToInt32(r["StatusID"]) == 2 ? Theme.Mesaj(Color.White, Theme.Sjaj, .12) : (Color?)null;

            dashboard.Osvezi += (s, e) => UcitajAsync();
            dashboard.PrikaziUTabeli += (s, id) =>
            {
                tabovi.SelectedTab = tabTabela;
                if (!tabela.Izaberi(id))
                    EkranOP.Poruka(this, "Kvar " + id + " nije među redovima koje tabela prikazuje (filter). Poništite filtere desnim klikom.");
            };

            var izgled = new IzgledForme(this, "Servis / Obrada kvarova", "Analiza evidencije kvarova", null);
            izgled.Zavrsi(tabovi, 1280, 820);
        }
    }
}
