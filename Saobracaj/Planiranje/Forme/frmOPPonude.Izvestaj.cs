using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // Izveštaj: Largo ponude od datuma i cena po cenovniku (IzvestajLargoRepo). Samo čitanje.
    public partial class frmOPPonude
    {
        private void IzvestajLargoCenovnik()
        {
            DateTime od;
            using (var d = new Form { Text = "Izveštaj: Largo ponude i cenovnik", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                                      ClientSize = new Size(340, 110), MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false })
            {
                var dtp = new DateTimePicker { Format = DateTimePickerFormat.Short, Value = new DateTime(2026, 10, 25), Left = 150, Top = 18, Width = 170 };
                var ok = new Button { Text = "Napravi", DialogResult = DialogResult.OK, Left = 150, Top = 62, Width = 80 };
                var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Left = 240, Top = 62, Width = 80 };
                d.Controls.AddRange(new Control[] { new Label { Text = "Ponude od datuma:", Left = 16, Top = 22, AutoSize = true }, dtp, ok, ne });
                d.AcceptButton = ok; d.CancelButton = ne;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                od = dtp.Value.Date;
            }
            var _ = EkranOP.Ucitaj(this, () => IzvestajLargoRepo.Napravi(od), t =>
            {
                PrikaziTabelu("Largo ponude od " + od.ToString("dd.MM.yyyy") + " i cena po cenovniku (" + t.Rows.Count + " stavki)", t);
                if (!EkranOP.Potvrdi(this, "Sačuvati izveštaj (" + t.Rows.Count + " stavki) kao CSV za Excel?")) return;
                using (var sd = new SaveFileDialog { Filter = "CSV (Excel)|*.csv", FileName = "Largo_ponude_vs_cenovnik_" + DateTime.Today.ToString("yyyyMMdd") + ".csv" })
                    if (sd.ShowDialog(this) == DialogResult.OK) EkranOP.Izvrsi(this, () => IzvestajLargoRepo.UpisiCsv(t, sd.FileName));
            });
        }

        // Izveštaj: porudžbenice iz Larga za godinu (VOZ, otpremljeno > 0, bez storniranih), stara cena i nova po cenovniku (IzvestajPorudzbeniceRepo).
        private void IzvestajPorudzbenice()
        {
            int godina;
            using (var d = new Form { Text = "Izveštaj: porudžbenice, stara i nova cena", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                                      ClientSize = new Size(340, 110), MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false })
            {
                var god = new NumericUpDown { Minimum = 2000, Maximum = 2100, Value = DateTime.Today.Year, Left = 150, Top = 18, Width = 80 };
                var ok = new Button { Text = "Napravi", DialogResult = DialogResult.OK, Left = 150, Top = 62, Width = 80 };
                var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Left = 240, Top = 62, Width = 80 };
                d.Controls.AddRange(new Control[] { new Label { Text = "Porudžbenice iz godine:", Left = 16, Top = 22, AutoSize = true }, god, ok, ne });
                d.AcceptButton = ok; d.CancelButton = ne;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                godina = (int)god.Value;
            }
            var _ = EkranOP.Ucitaj(this, () => IzvestajPorudzbeniceRepo.Napravi(godina), t =>
            {
                PrikaziTabelu("Porudžbenice " + godina + ": stara cena i nova po cenovniku (" + t.Rows.Count + " redova)", t);
                if (!EkranOP.Potvrdi(this, "Sačuvati izveštaj (" + t.Rows.Count + " redova) kao CSV za Excel?")) return;
                using (var sd = new SaveFileDialog { Filter = "CSV (Excel)|*.csv", FileName = "Porudzbenice_" + godina + "_stara_nova_cena_" + DateTime.Today.ToString("yyyyMMdd") + ".csv" })
                    if (sd.ShowDialog(this) == DialogResult.OK) EkranOP.Izvrsi(this, () => IzvestajLargoRepo.UpisiCsv(t, sd.FileName));
            });
        }
    }
}
