using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Reporting.WinForms;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // Funkcije sa forme Najave nad JOBS podacima (migracija Najave → JOBS, 003): filter po platiocu, LOG svih poslova,
    // štampa i mejl po pravcu, Excel kašnjenja. dbo se samo čita.
    public partial class frmOPJobs
    {
        // „Filtriraj po platiocu“: platilac prikazanog posla; „Poništi filtere“ ga briše.
        private int? filterPlatilac;
        private string filterPlatilacNaziv;

        private void FiltrirajPoPlatiocu()
        {
            int? pl = poljaOpste.IzabranID("PlatilacID");
            if (!poljaOpste.ID.HasValue || !pl.HasValue) { EkranOP.Poruka(this, "Izaberite posao koji ima platioca."); return; }
            filterPlatilac = pl;
            filterPlatilacNaziv = ((ComboBox)poljaOpste.Polje("PlatilacID")).Text;
            var _ = Osvezi();
        }

        private void PonistiFiltere()
        {
            tabelaJobs.PonistiFiltere();
            if (!filterPlatilac.HasValue) return;
            filterPlatilac = null;
            filterPlatilacNaziv = null;
            var _ = Osvezi();
        }

        private string OpisFilteraPlatioca { get { return filterPlatilac.HasValue ? " · platilac " + filterPlatilacNaziv : ""; } }

        private void PrikaziLogSvih()
        {
            DataTable t;
            try { t = JobsIzvestajRepo.LogSvih(100); }
            catch (Exception ex) { EkranOP.Greska(this, ex); return; }
            PrikaziLogTabelu("LOG · poslednjih 100 zapisa za sve poslove", t);
        }

        // Štampa po pravcu: sa jednim pravcem bez pitanja o pravcu; sa dva korisnik bira pravac 1, 2 ili oba (dva dokumenta).
        private async Task Stampaj()
        {
            int? id = tabelaJobs.Izabran ?? poljaOpste.ID;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao u tabeli."); return; }
            int broj = 0;
            await EkranOP.Ucitaj(this, () => JobsIzvestajRepo.BrojPravaca(id.Value), b => broj = b);
            if (broj == 0) return;
            List<int> pravci;
            bool prijem;
            using (var dlg = new MaliDijalog("Štampa · posao " + id))
            {
                ComboBox pravac = broj > 1 ? dlg.Izbor("Pravac", "Pravac 1", "Pravac 2", "Oba (dva dokumenta)") : null;
                ComboBox vrsta = dlg.Izbor("Dokument", "Prijem", "Predaja");
                if (!dlg.Prikazi(this)) return;
                pravci = Pravci(pravac);
                prijem = vrsta.SelectedIndex == 0;
            }
            List<PravacIzvestaja> podaci = null;
            await EkranOP.Ucitaj(this, () => pravci.Select(x => JobsIzvestajRepo.Pravac(id.Value, x)).ToList(), d => podaci = d);
            if (podaci == null) return;
            List<string> upozorenja = podaci.SelectMany(x => x.Upozorenja).ToList();
            if (upozorenja.Count > 0) EkranOP.Poruka(this, string.Join("\n", upozorenja));
            foreach (PravacIzvestaja p in podaci) PrikaziDokument(p, prijem);
        }

        private static List<int> Pravci(ComboBox izbor)
        {
            if (izbor == null || izbor.SelectedIndex == 0) return new List<int> { 1 };
            return izbor.SelectedIndex == 1 ? new List<int> { 2 } : new List<int> { 1, 2 };
        }

        // Iste kolone kao dbo.SelectNajava (DataSet3 izveštaja Najava.rdlc i NajavaPrim.rdlc); Jobs.rdlc i JobsPrim.rdlc su njihove kopije.
        private static DataTable PodaciIzvestaja(PravacIzvestaja p)
        {
            var t = new DataTable();
            foreach (string k in new[] { "ID", "Voz", "Posiljalac", "Prevoznik", "Otpravna", "Uputna", "Primalac", "RobaNHM", "PrevozniPut", "RID", "Status",
                "OnBroj", "Verzija", "Razlog", "Opis", "Granicna", "Expr1", "Kod", "Broj", "Naziv", "PaNaziv", "Expr2", "Expr3", "RIDBroj", "Dodaj", "UIC",
                "Komentar", "StatusVoza", "BrojNajave", "Voz1", "PrevoznikZaO", "PrevozZaUIC" })
                t.Columns.Add(k, typeof(string));
            foreach (string k in new[] { "Tezina", "Duzina" }) t.Columns.Add(k, typeof(decimal));
            t.Columns.Add("BrojKola", typeof(int));
            foreach (string k in new[] { "PredvidjenoPrimanje", "StvarnoPrimanje", "PredvidjenaPredaja", "StvarnaPredaja", "DatumUnosa" }) t.Columns.Add(k, typeof(DateTime));
            DataRow r = t.NewRow();
            r["ID"] = p.Oznaka;
            r["BrojNajave"] = p.Oznaka;
            r["Voz"] = p.Voz;
            r["Voz1"] = p.Voz;
            r["Opis"] = p.Od;                       // otpravna stanica pravca
            r["Expr1"] = p.Do;                      // uputna stanica pravca
            r["PaNaziv"] = "";                      // pošiljalac (O1)
            r["Expr3"] = "";                        // primalac (O1)
            r["Expr2"] = p.PreuzimaOd ?? "";        // prevoznik na prijemu, samo pravac 1 (O4)
            r["UIC"] = p.PreuzimaOdUIC ?? "";
            r["PrevoznikZaO"] = p.PredajeOperateru ?? "";   // operater na predaji, samo poslednji pravac (O4)
            r["PrevozZaUIC"] = p.PredajeOperateruUIC ?? "";
            r["Broj"] = p.NHM;
            r["PrevozniPut"] = p.PrevozniPut;
            r["OnBroj"] = p.RIDBroj;
            r["RIDBroj"] = p.RIDBroj;
            r["StatusVoza"] = p.Status;
            r["Komentar"] = p.Napomena;
            if (p.Bruto.HasValue) r["Tezina"] = p.Bruto.Value;
            if (p.Duzina.HasValue) r["Duzina"] = p.Duzina.Value;
            if (p.BrojKola.HasValue) r["BrojKola"] = p.BrojKola.Value;
            if (p.Prijem.HasValue) { r["PredvidjenoPrimanje"] = p.Prijem.Value; r["StvarnoPrimanje"] = p.Prijem.Value; }
            if (p.Predaja.HasValue) r["PredvidjenaPredaja"] = p.Predaja.Value;
            t.Rows.Add(r);
            return t;
        }

        private void PrikaziDokument(PravacIzvestaja p, bool prijem)
        {
            string resurs = prijem ? "Saobracaj.Izvestaji.Jobs.rdlc" : "Saobracaj.Izvestaji.JobsPrim.rdlc";
            var rv = new ReportViewer { Dock = DockStyle.Fill, ProcessingMode = ProcessingMode.Local };
            try
            {
                rv.LocalReport.ReportEmbeddedResource = resurs;
                rv.LocalReport.SetParameters(new[] { new ReportParameter("ID", p.Oznaka) });
                rv.LocalReport.DataSources.Add(new ReportDataSource("DataSet3", PodaciIzvestaja(p)));
            }
            catch (Exception ex)
            {
                rv.Dispose();
                EkranOP.Greska(this, ex);
                return;
            }
            var f = new Form
            {
                Text = (prijem ? "Prijem" : "Predaja") + " · posao " + p.Oznaka + (p.BrojPravaca > 1 ? " · pravac " + p.Pravac : "") + " · " + p.PrevozniPut,
                Width = 1000, Height = 850, StartPosition = FormStartPosition.CenterParent, ShowIcon = false
            };
            f.Controls.Add(rv);
            f.Shown += (s, e) => rv.RefreshReport();
            f.Show(this);
        }

        // Mejl po pravcu (O5): isti izbor pravca kao kod štampe; „oba“ šalje dva mejla, svaki sa podacima svog pravca.
        private async Task PosaljiMail()
        {
            int? id = tabelaJobs.Izabran ?? poljaOpste.ID;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao u tabeli."); return; }
            int broj = 0;
            await EkranOP.Ucitaj(this, () => JobsIzvestajRepo.BrojPravaca(id.Value), b => broj = b);
            if (broj == 0) return;
            List<int> pravci = Pravci(null);
            if (broj > 1)
                using (var dlg = new MaliDijalog("Pošalji email · posao " + id))
                {
                    ComboBox pravac = dlg.Izbor("Pravac", "Pravac 1", "Pravac 2", "Oba (dva mejla)");
                    if (!dlg.Prikazi(this)) return;
                    pravci = Pravci(pravac);
                }
            List<PravacIzvestaja> podaci = null;
            DataTable prilozi = null;
            await EkranOP.Ucitaj(this, () => new { P = pravci.Select(x => JobsIzvestajRepo.Pravac(id.Value, x)).ToList(), D = JobsIzvestajRepo.PriloziPosla(id.Value) },
                d => { podaci = d.P; prilozi = d.D; });
            if (podaci == null) return;
            foreach (PravacIzvestaja p in podaci)
                using (var f = new frmOPJobsMail(p, prilozi))
                    if (f.ShowDialog(this) != DialogResult.OK && podaci.Count > 1 && p != podaci.Last()
                        && !EkranOP.Potvrdi(this, "Mejl pravca " + p.Pravac + " nije poslat. Nastaviti sa sledećim pravcem?")) return;
        }

        // Excel kašnjenja (O8): kao na Najavama, nad JOBS podacima; nova biblioteka se ne uvodi (Excel preko Interop-a, kao stari izveštaj).
        private async Task ExcelKasnjenja()
        {
            DataTable t = null;
            await EkranOP.Ucitaj(this, () => JobsIzvestajRepo.Kasnjenja(DateTime.Now), d => t = d);
            if (t == null) return;
            if (t.Rows.Count == 0) { EkranOP.Poruka(this, "Nema poslova sa kašnjenjem (status 3, ili 2, 4 i 5 sa stvarnim prijemom)."); return; }
            string fajl;
            using (var d = new SaveFileDialog
            {
                Filter = "Excel (*.xlsx)|*.xlsx", FileName = "Izvestaj o kasnjenju JOBS " + DateTime.Now.ToString("dd-MM-yyyy") + ".xlsx",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                fajl = d.FileName;
            }
            try
            {
                UseWaitCursor = true;
                SacuvajExcel(t, fajl);
                UseWaitCursor = false;
                EkranOP.Poruka(this, "Dokument je kreiran: " + fajl + " (poslova: " + t.Rows.Count + ").");
            }
            catch (Exception ex)
            {
                UseWaitCursor = false;
                EkranOP.Greska(this, ex);
            }
        }

        private static void SacuvajExcel(DataTable t, string fajl)
        {
            var excel = new Microsoft.Office.Interop.Excel.Application { DisplayAlerts = false };
            try
            {
                Microsoft.Office.Interop.Excel.Workbook knjiga = excel.Workbooks.Add();
                var list = (Microsoft.Office.Interop.Excel.Worksheet)knjiga.Worksheets[1];
                int kolona = t.Columns.Count;
                var podaci = new object[t.Rows.Count + 1, kolona];
                for (int j = 0; j < kolona; j++) podaci[0, j] = t.Columns[j].ColumnName;
                for (int i = 0; i < t.Rows.Count; i++)
                    for (int j = 0; j < kolona; j++) podaci[i + 1, j] = Convert.ToString(t.Rows[i][j]);
                Microsoft.Office.Interop.Excel.Range opseg = list.Range[list.Cells[1, 1], list.Cells[t.Rows.Count + 1, kolona]];
                opseg.NumberFormat = "@";
                opseg.Value2 = podaci;
                opseg.Borders.Weight = 2d;
                Microsoft.Office.Interop.Excel.Range zaglavlje = list.Range[list.Cells[1, 1], list.Cells[1, kolona]];
                zaglavlje.Font.Bold = true;
                zaglavlje.Interior.Color = System.Drawing.ColorTranslator.ToOle(System.Drawing.Color.Red);
                opseg.Columns.AutoFit();
                if (File.Exists(fajl)) File.Delete(fajl);
                knjiga.SaveAs(fajl);
                knjiga.Close(false);
            }
            finally
            {
                excel.Quit();
                System.Runtime.InteropServices.Marshal.ReleaseComObject(excel);
            }
        }
    }
}
