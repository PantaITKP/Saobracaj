using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Planiranje.Forme;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;
using Syncfusion.Drawing;
using Syncfusion.Windows.Forms.Grid.Grouping;

namespace Saobracaj.Mobile
{
    public partial class frmAnalizaGO
    {
        // Dva taba nad istim podacima: Dashboard (kartice, filter klikom) i Tabela (Excel filter, grupisanje, boje KP teme).
        private readonly OdmoriDashboard dashboard = new OdmoriDashboard { Dock = DockStyle.Fill };
        private readonly TabelaSaFilterom tabela = new TabelaSaFilterom("StavkaID", "StatusID");
        private readonly TabControl tabovi = new TabControl { Name = "tabovi" };
        private readonly TabPage tabDashboard = new TabPage("Dashboard") { Name = "tabDashboard" };
        private readonly TabPage tabTabela = new TabPage("Tabela") { Name = "tabTabela" };

        private void PrimeniNoviIzgled()
        {
            tabela.Kolona("RadnoMesto", "Radno mesto")
                .Kolona("VremeOd", "Vreme od", "dd.MM.yyyy HH:mm")
                .Kolona("VremeDo", "Vreme do", "dd.MM.yyyy HH:mm")
                .Kolona("DatumZahteva", "Datum zahteva", "dd.MM.yyyy")
                .Kolona("DatumPovratka", "Datum povratka", "dd.MM.yyyy");
            tabela.Grid.Dock = DockStyle.Fill;
            tabDashboard.Controls.Add(dashboard);
            tabTabela.Controls.Add(tabela.Grid);
            tabovi.TabPages.Add(tabDashboard);
            tabovi.TabPages.Add(tabTabela);
            tabela.DodajUMeni("Prikaži na dashboardu", () => tabovi.SelectedTab = tabDashboard);
            // Odmor koji je danas u toku blago bordo, kao na dashboardu.
            tabela.BojaReda = r => r.IsNull("VremeOd") || r.IsNull("VremeDo") ? (Color?)null
                : OdmoriDashboard.Stanje(Convert.ToDateTime(r["VremeOd"]), Convert.ToDateTime(r["VremeDo"]), danas) == "U toku"
                    ? Theme.Mesaj(Color.White, Theme.Sjaj, .12) : (Color?)null;

            dashboard.Osvezi += (s, e) => UcitajAsync();
            dashboard.PrikaziUTabeli += (s, id) =>
            {
                tabovi.SelectedTab = tabTabela;
                if (!tabela.Izaberi(id))
                    EkranOP.Poruka(this, "Zahtev " + id + " nije među redovima koje tabela prikazuje (filter). Poništite filtere desnim klikom.");
            };

            var izgled = new IzgledForme(this, "Evidencija rada / Zahtevi", "Analitička forma", null);
            izgled.Zavrsi(tabovi, 1280, 820);
        }

        // Zbir dana (kao „Potrošeno“ u staroj tabeli), u svakoj grupi i na dnu; prati filtere.
        private void DodajZbir()
        {
            GridTableDescriptor td = tabela.Grid.TableDescriptor;
            if (td.SummaryRows.Count > 0) return;
            var kolona = new GridSummaryColumnDescriptor
            {
                Name = "Potrošeno",
                DataMember = "Ukupno",
                Format = "{Sum}",
                SummaryType = Syncfusion.Grouping.SummaryType.Int32Aggregate
            };
            kolona.Appearance.AnySummaryCell.Interior = new BrushInfo(Theme.SvetloNaBordo);
            kolona.Appearance.AnySummaryCell.Font.Bold = true;
            var red = new GridSummaryRowDescriptor { Name = "Zbir" };
            red.SummaryColumns.Add(kolona);
            td.SummaryRows.Add(red);
        }
    }
}
