using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Dokumenta
{
    // Pregled učinka, dugme „Dashboard“: UcinakDashboard za čekirane radnike i period sa forme. Samo čitanje.
    internal sealed class frmUcinakDashboard : BaseForm
    {
        private readonly List<UcinakRadnik> radnici;
        private readonly DateTime od, doVremena;
        private readonly UcinakDashboard dashboard = new UcinakDashboard { Dock = DockStyle.Fill };
        private bool ucitava;

        internal frmUcinakDashboard(List<UcinakRadnik> radnici, DateTime od, DateTime doVremena)
        {
            this.radnici = radnici;
            this.od = od;
            this.doVremena = doVremena;
            Text = "Dashboard učinka radnika";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;

            dashboard.Osvezi += (s, e) => { var _ = UcitajAsync(); };
            Load += (s, e) => { var _ = UcitajAsync(); };
            var izgled = new IzgledForme(this, "Evidencija rada / Pregled učinka", "Dashboard učinka", null);
            izgled.Zavrsi(dashboard, 1400, 900);
            izgled.PrikaziDelove(false, true, 0);
        }

        private async Task UcitajAsync()
        {
            if (ucitava) return;
            ucitava = true;
            dashboard.Ucitavanje(true);
            try
            {
                DataTable t = await Task.Run(() => UcinakPodaci.Ucitaj(radnici, od, doVremena));
                if (IsDisposed) return;
                dashboard.Prikazi(t, radnici, od, doVremena);
            }
            catch (SqlException ex)
            {
                if (!IsDisposed) dashboard.Ucitavanje(false, "Greška: " + ex.Message);
            }
            finally
            {
                ucitava = false;
            }
        }
    }
}
