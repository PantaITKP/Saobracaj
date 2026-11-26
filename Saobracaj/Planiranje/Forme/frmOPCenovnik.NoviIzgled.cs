using System;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPCenovnik
    {
        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Ponude", "Cenovnik", null);

            poljaUvoz.Tekst("Fajl", "Fajl", siroko: true)
                .Broj("Godina", "Godina (listovi „… godina“)", 0, 2100)
                .Datum("VaziOd", "Važi od")
                .Tekst("Sazetak", "Sažetak", siroko: true)
                .Podrazumevano("Godina", 2027)
                .Dugmad(
                    EkranOP.Dugme("Izaberi fajl…", (s, e) => IzaberiFajl()),
                    EkranOP.Dugme("Uvezi", (s, e) => Uvezi()),
                    EkranOP.Dugme("Sačuvaj izveštaj", (s, e) => SacuvajIzvestaj()));
            poljaUvoz.Isprazni();
            ((TextBox)poljaUvoz.Polje("Fajl")).ReadOnly = true;
            ((TextBox)poljaUvoz.Polje("Sazetak")).ReadOnly = true;
            ((DateTimePicker)poljaUvoz.Polje("VaziOd")).Value = new DateTime(2027, 1, 1);
            ((NumericUpDown)poljaUvoz.Polje("Godina")).ValueChanged += (s, e) =>
                ((DateTimePicker)poljaUvoz.Polje("VaziOd")).Value = new DateTime(Math.Max(2000, Godina()), 1, 1);

            poljaPregled.Izbor("CenovnikID", "Cenovnik", siroko: true)
                .Cekiranja("Sa2026", "Prikaži i cene 2026")
                .Dugmad(EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }));
            ((ComboBox)poljaPregled.Polje("CenovnikID")).SelectionChangeCommitted += (s, e) => { var _ = PrikaziCenovnik(); };
            ((CheckBox)poljaPregled.Polje("Sa2026")).CheckedChanged += (s, e) => { var _ = PrikaziCenovnik(); };

            poljaIstorija.Dugmad(EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }));

            poljaObracun.Izbor("Stanica1ID", "Stanica 1")
                .Izbor("Stanica2ID", "Stanica 2 (dva pravca)")
                .Izbor("Stanica3ID", "Stanica 3")
                .BrojPrazno("Km", "Km (umesto stanica)")
                .Tekst("Mase", "Bruto (t), više razdvojiti zarezom")
                .IzborVrednosti("Vrsta", "Cenovnik", "JEFTINA", "RID")
                .IzborVrednosti("Smer1", "Pravac 1", "Puno", "Prazno")
                .IzborVrednosti("Smer2", "Pravac 2", "", "Puno", "Prazno")
                .Datum("Datum", "Datum ponude")
                .Prikaz("KmOpis", "Km po mreži")
                .Podrazumevano("Vrsta", "JEFTINA")
                .Podrazumevano("Smer1", "Puno")
                .Podrazumevano("Smer2", "")
                .Dugmad(EkranOP.Dugme("Izračunaj", (s, e) => Izracunaj()));
            poljaObracun.Isprazni();
            poljaObracun.Polje("Mase").Text = "2000";
            foreach (string k in new[] { "Stanica1ID", "Stanica2ID", "Stanica3ID" })
            {
                var c = (ComboBox)poljaObracun.Polje(k);
                c.AutoCompleteSource = AutoCompleteSource.ListItems;
                c.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            }
            // Red bez cene je crven, a opis izračunavanja je i u oblačiću (vezano za podatke reda, pa radi i posle sortiranja).
            tabObracun.CellFormatting += (s, e) =>
            {
                var red = e.RowIndex >= 0 ? tabObracun.Rows[e.RowIndex].DataBoundItem as System.Data.DataRowView : null;
                if (red != null && red.Row.Table.Columns.Contains("Cena EUR") && red["Cena EUR"] == DBNull.Value)
                    e.CellStyle.ForeColor = System.Drawing.Color.Firebrick;
            };
            tabObracun.CellToolTipTextNeeded += (s, e) =>
            {
                var red = e.RowIndex >= 0 ? tabObracun.Rows[e.RowIndex].DataBoundItem as System.Data.DataRowView : null;
                if (red != null && red.Row.Table.Columns.Contains("Objašnjenje")) e.ToolTipText = Convert.ToString(red["Objašnjenje"]);
            };

            var tabovi = new TabControl();
            var s1 = new TabPage("Uvoz");
            var s2 = new TabPage("Pregled");
            var s3 = new TabPage("Istorija");
            var s4 = new TabPage("Kalkulator");
            EkranOP.Strana(s1, poljaUvoz.Kartica, tabNalazi);
            EkranOP.Strana(s2, poljaPregled.Kartica, tabPregled);
            EkranOP.Strana(s3, poljaIstorija.Kartica, tabIstorija);
            EkranOP.Strana(s4, poljaObracun.Kartica, tabObracun);
            tabovi.TabPages.Add(s1);
            tabovi.TabPages.Add(s2);
            tabovi.TabPages.Add(s3);
            tabovi.TabPages.Add(s4);

            Load += (s, e) => { var _ = Osvezi(); };
            izgled.Zavrsi(tabovi, 1200, 780);
        }
    }
}
