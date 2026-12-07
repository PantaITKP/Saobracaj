using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPLargoDokumenti
    {
        private Action RasporediZaglavlje;

        // Zaglavlje kao u Largu, samo polja koja se koriste (popunjenost od 2025, docs/LARGO_DOKUMENTI.md).
        private static UredjivacReda NapraviZaglavlje(VrstaDokumenta v)
        {
            var z = new UredjivacReda(v.Naziv);
            z.Prikaz("Broj", "Broj").IzborVrednosti("Status", "Status", LargoDokumentiRepo.Statusi).Datum("Datum", v.JePonuda ? "Datum ponude" : "Datum porudžbine");
            if (v.JePonuda) z.Datum("DatumUpita", "Datum upita").Datum("VaziDo", "Važi do");
            else z.Tekst("BrojKupca", "Br. porudžbine kupca").Izbor("ObjekatID", "Vrsta prevoza");
            z.IzborSaPretragom("PlatilacID", "Platilac", siroko: true).IzborSaPretragom("PrimalacID", "Primalac", siroko: true)
                .Tekst("Kontakt", "Kontakt osoba").Izbor("ReferentID", "Referent").Izbor("MestoTroska", "Mesto troška")
                .Izbor("Valuta", "Valuta").Izbor("UsloviID", "Uslovi (rok)").Izbor("NacinDobaveID", "Način isporuke").Izbor("NacinPlacanjaID", "Način plaćanja")
                .Broj("DanaDoPlacanja", "Dana do plaćanja", 0, 999).Izbor("Jezik", "Jezik").Izbor("Modul", "Modul").Prikaz("Iznos", "Iznos")
                .Tekst("Napomena1", "Tekst 1", siroko: true, visina: Theme.Dp(40)).Tekst("Napomena2", "Tekst 2", siroko: true, visina: Theme.Dp(40))
                .Tekst("Napomena3", "Tekst 3", siroko: true, visina: Theme.Dp(60));
            return z;
        }

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Prodaja / Ponude", "Ponude i porudžbine", null);

            filter.IzborVrednosti("Vrsta", "Dokumenti", VrstaDokumenta.Ponuda.Mnozina, VrstaDokumenta.Narudzbina.Mnozina)
                .Datum("Od", "Od datuma")
                .Dugmad(
                    EkranOP.Dugme("Osveži", (s, e) => { var _ = OsveziListu(dok?.Broj); }),
                    EkranOP.Dugme("Nova", (s, e) => { var _ = Nova(); }),
                    EkranOP.Dugme("Kopiraj", (s, e) => { var _ = Kopiraj(); }),
                    EkranOP.Dugme("Porudžbina iz ponude", (s, e) => { var _ = PorudzbinaIzPonude(); }),
                    EkranOP.Dugme("Dodaj stavku", (s, e) => { var _ = DodajStavku(); }),
                    EkranOP.Dugme("Obriši stavku", (s, e) => ObrisiStavku()),
                    EkranOP.Dugme("Sačuvaj", (s, e) => Sacuvaj()),
                    EkranOP.Dugme("Odustani", (s, e) => { var _ = Odustani(); }));
            vezivanje = true;
            try
            {
                ((ComboBox)filter.Polje("Vrsta")).SelectedItem = VrstaDokumenta.Ponuda.Mnozina;
                ((DateTimePicker)filter.Polje("Od")).Value = LargoDokumentiRepo.OdDatuma;
            }
            finally { vezivanje = false; }
            ((ComboBox)filter.Polje("Vrsta")).SelectedIndexChanged += (s, e) => { var _ = IzabranaVrsta(); };
            ((DateTimePicker)filter.Polje("Od")).ValueChanged += (s, e) => { if (!vezivanje) { var _ = OsveziListu(dok?.Broj); } };

            foreach (VrstaDokumenta v in new[] { VrstaDokumenta.Ponuda, VrstaDokumenta.Narudzbina })
            {
                UredjivacReda z = NapraviZaglavlje(v);
                zaglavlja[v.Sifra] = z;
                // Svaka izmena polja označava dokument kao izmenjen; platilac novog dokumenta popunjava ostala polja.
                foreach (string k in v.Zaglavlje.Select(p => p.Key).Concat(new[] { "Status" }))
                {
                    Control c = z.Polje(k);
                    if (c is ComboBox cb) cb.SelectedIndexChanged += (s, e) => Izmena();
                    else if (c is DateTimePicker d) d.ValueChanged += (s, e) => Izmena();
                    else if (c is NumericUpDown n) n.ValueChanged += (s, e) => Izmena();
                    else c.TextChanged += (s, e) => Izmena();
                }
                ((ComboBox)z.Polje("PlatilacID")).SelectedIndexChanged += (s, e) => { if (zaglavlja[vrsta.Sifra] == z) { var _ = IzabranPlatilac(); } };
            }

            tabLista.SelectionChanged += (s, e) => { var _ = IzabranDokument(); };
            tabLista.DataBindingComplete += (s, e) =>
            {
                foreach (string k in new[] { "Datum", "Važi do" })
                    if (tabLista.Columns.Contains(k)) tabLista.Columns[k].DefaultCellStyle.Format = "dd.MM.yyyy";
                if (tabLista.Columns.Contains("Iznos")) tabLista.Columns["Iznos"].DefaultCellStyle.Format = "N2";
            };

            // Stavke: menjaju se količine, cena, rabat, status, napomena i neto kg; iznosi se računaju odmah.
            tabStavke.DataBindingComplete += (s, e) =>
            {
                tabStavke.ReadOnly = false;
                foreach (DataGridViewColumn c in tabStavke.Columns)
                {
                    c.ReadOnly = !LargoDokumentiRepo.IzmenljiveStavke.Contains(c.Name);
                    if (c.ValueType == typeof(decimal)) c.DefaultCellStyle.Format = c.Name == "Rabat %" ? "N2" : c.Name == "Cena" || c.Name == "Iznos" || c.Name == "PDV" || c.Name == "Ukupno" ? "N2" : "#,##0.####";
                    if (!c.ReadOnly) c.DefaultCellStyle.BackColor = Color.LightYellow;
                }
                if (tabStavke.Columns.Contains("Naziv")) tabStavke.Columns["Naziv"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            };
            tabStavke.CellValueChanged += (s, e) => StavkaPromenjena(e);
            tabStavke.DataError += (s, e) =>
            {
                e.ThrowException = false;
                EkranOP.Poruka(this, "Vrednost u koloni „" + tabStavke.Columns[e.ColumnIndex].HeaderText + "“ nije ispravna (broj ili tekst).");
            };
            tabStavke.CellValidating += (s, e) =>
            {
                if (e.ColumnIndex < 0 || tabStavke.Columns[e.ColumnIndex].Name != "Status" || !tabStavke.IsCurrentCellDirty) return;
                string st = Convert.ToString(e.FormattedValue).Trim().ToUpperInvariant();
                if (!LargoDokumentiRepo.StatusiStavke.Contains(st)) { EkranOP.Poruka(this, "Status stavke je OD (otvorena) ili ZA (zatvorena)."); e.Cancel = true; }
            };
            tabStavke.CellParsing += (s, e) =>
            {
                if (tabStavke.Columns[e.ColumnIndex].Name == "Status" && e.Value != null) { e.Value = e.Value.ToString().Trim().ToUpperInvariant(); e.ParsingApplied = true; }
            };
            // Stavka preneta u porudžbinu (ponuda) ili otpremljena (porudžbina): tamnonarandžasto slovo.
            tabStavke.CellFormatting += (s, e) =>
            {
                var v = e.RowIndex >= 0 && e.RowIndex < tabStavke.Rows.Count ? tabStavke.Rows[e.RowIndex].DataBoundItem as DataRowView : null;
                if (v == null) return;
                if (Dec(v.Row, "U porudžbini") > 0m || Dec(v.Row, "Otpremljeno") > 0m) e.CellStyle.ForeColor = Color.DarkOrange;
                if (v.Row.RowState == DataRowState.Added) e.CellStyle.ForeColor = Color.SeaGreen;
            };

            // Desno: zaglavlje izabrane vrste gore, stavke ispod.
            var desno = new Panel { Dock = DockStyle.Fill };
            tabStavke.Dock = DockStyle.Fill;
            desno.Controls.Add(tabStavke);
            desno.Controls.Add(new Label { Text = "Stavke (žuta polja se menjaju; zeleno = nova stavka, narandžasto = preneta / otpremljena)", Dock = DockStyle.Top, Height = Theme.Dp(22), TextAlign = ContentAlignment.MiddleLeft });
            foreach (KeyValuePair<string, UredjivacReda> p in zaglavlja)
            {
                p.Value.Kartica.Dock = DockStyle.Top;
                p.Value.Kartica.Visible = p.Key == vrsta.Sifra;
                desno.Controls.Add(p.Value.Kartica);
            }
            natpisDokumenta.Dock = DockStyle.Top;
            natpisDokumenta.Height = Theme.Dp(26);
            natpisDokumenta.TextAlign = ContentAlignment.MiddleLeft;
            natpisDokumenta.Font = new Font(natpisDokumenta.Font, FontStyle.Bold);
            desno.Controls.Add(natpisDokumenta);
            RasporediZaglavlje = () =>
            {
                if (desno.ClientSize.Width > 0) Zag.Kartica.Height = Zag.Kartica.Rasporedi(desno.ClientSize.Width);
            };
            desno.Resize += (s, e) => RasporediZaglavlje();
            desno.HandleCreated += (s, e) => RasporediZaglavlje();

            // Levo lista dokumenata, desno izabrani dokument; granica se pomera mišem.
            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            tabLista.Dock = DockStyle.Fill;
            podela.Panel1.Controls.Add(tabLista);
            podela.Panel2.Controls.Add(desno);
            bool podeljeno = false;
            podela.SizeChanged += (s, e) =>
            {
                if (podeljeno || podela.Width < Theme.Dp(600)) return;
                podeljeno = true;
                podela.SplitterDistance = podela.Width * 38 / 100;
            };

            var strana = new Panel { Dock = DockStyle.Fill };
            strana.Controls.Add(podela);
            filter.Kartica.Dock = DockStyle.Top;
            strana.Controls.Add(filter.Kartica);
            EventHandler rasporedi = (s, e) =>
            {
                if (strana.ClientSize.Width > 0) filter.Kartica.Height = filter.Kartica.Rasporedi(strana.ClientSize.Width);
            };
            strana.Resize += rasporedi;
            strana.HandleCreated += rasporedi;

            Load += (s, e) => { OsveziNatpis(); var _ = UcitajSifarnike(); };
            FormClosing += (s, e) => { if (!MozeDaNapusti()) e.Cancel = true; };
            izgled.Zavrsi(strana, 1400, 860);
        }
    }
}
