using System;
using System.Data;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Reporting.WinForms;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmTmpTeretnica
    {
        // CimProvera 3.3.14 (E): „Kreiraj K-200“ i „Kreiraj KOL-65“ iz teretnice agenta – isti obrasci kao na formi Teretnica (Izvestaji\K200.rdlc,
        // Izvestaji\Kol65.rdlc, DataSet „DataSet2“, parametar „ID“), podaci iz planiranje.tmpTeretnica/tmpTeretnicaStavke (Saobracaj.Common.TmpTeretnicaObrazac,
        // iste kolone kao dbo.SelectTeretnica). Samo prikaz u ReportViewer-u (štampa i izvoz iz njega); ništa se ne upisuje, PDF se ne snima u folder posla.
        private void KreirajObrazac(bool kol65)
        {
            if (!IzabranaTeretnica.HasValue) { MessageBox.Show(this, "Izaberite teretnicu.", "Teretnica", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            int id = IzabranaTeretnica.Value;
            DataTable dt;
            try
            {
                using (var c = Db.Open()) dt = Saobracaj.Common.TmpTeretnicaObrazac.Podaci(c, id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Podaci teretnice nisu učitani: " + ex.Message, "Teretnica", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (dt.Rows.Count == 0) { MessageBox.Show(this, "Teretnica nema stavki", "Teretnica", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }

            var rv = new ReportViewer { Dock = DockStyle.Fill, ProcessingMode = ProcessingMode.Local };
            try
            {
                rv.LocalReport.DataSources.Clear();
                // ugrađen izveštaj aplikacije; bez njega fajl u folderu programa (kao forma Teretnica) – putanja od foldera programa, ne tekućeg foldera
                var resurs = Saobracaj.Common.TmpTeretnicaObrazac.Resurs(kol65);
                if (typeof(frmTmpTeretnica).Assembly.GetManifestResourceNames().Contains(resurs)) rv.LocalReport.ReportEmbeddedResource = resurs;
                else rv.LocalReport.ReportPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Saobracaj.Common.TmpTeretnicaObrazac.Fajl(kol65));
                rv.LocalReport.SetParameters(new[] { new ReportParameter("ID", id.ToString()) });
                rv.LocalReport.DataSources.Add(new ReportDataSource("DataSet2", dt));
            }
            catch (Exception ex)
            {
                rv.Dispose();
                MessageBox.Show(this, "Obrazac " + (kol65 ? "KOL-65" : "K-200") + " nije pripremljen: " + ex.Message, "Teretnica", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var f = new Form
            {
                Text = (kol65 ? "KOL-65" : "K-200") + " – teretnica agenta " + id + (jobId.HasValue ? " (posao " + jobId.Value + ")" : ""),
                Width = 1200, Height = 850, StartPosition = FormStartPosition.CenterParent, ShowIcon = false,
            };
            f.Controls.Add(rv);
            f.Shown += (s, e) => rv.RefreshReport();
            f.Show(this);
        }
    }
}
