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
        private readonly Button dugmeIzmeni = new Button { Text = "Izmeni" };
        private readonly List<Button> dugmadUredjivanja = new List<Button>();

        // Delovi ekrana se sakrivaju i prikazuju kvačicama „Prikaži:“ (kao na ekranima JOBS i Taskovi); prostor sakrivenog dela preuzimaju ostali.
        private readonly CheckBox chkLista = new CheckBox { Text = "Lista", Checked = true, AutoSize = true };
        private readonly CheckBox chkZaglavlje = new CheckBox { Text = "Zaglavlje", Checked = true, AutoSize = true };
        private readonly CheckBox chkTekstovi = new CheckBox { Text = "Tekstovi", Checked = true, AutoSize = true };
        private readonly CheckBox chkStavke = new CheckBox { Text = "Stavke", Checked = true, AutoSize = true };
        private SplitContainer podela, desnaPodela;

        // Stavke se menjaju samo u režimu IZMENA ili UNOS: tada su izmenljive kolone žute, u PREGLEDU je sve zaključano.
        private void PodesiKoloneStavki()
        {
            bool uredjuje = rezim != Rezim.Pregled && dok != null;
            tabStavke.ReadOnly = !uredjuje;
            foreach (DataGridViewColumn c in tabStavke.Columns)
            {
                bool menja = uredjuje && LargoDokumentiRepo.IzmenljiveStavke.Contains(c.Name);
                c.ReadOnly = !menja;
                if (c.ValueType == typeof(decimal)) c.DefaultCellStyle.Format = c.Name == "Rabat %" || c.Name == "Cena" || c.Name == "Iznos" || c.Name == "PDV" || c.Name == "Ukupno" ? "N2" : "#,##0.####";
                c.DefaultCellStyle.BackColor = menja ? Color.LightYellow : Color.Empty;
            }
            // Artikal se prikazuje nazivom iz šifarnika (šifra je skrivena); „Naziv na dokumentu“ je tekst stavke u Largu.
            if (tabStavke.Columns.Contains("Naziv artikla"))
            {
                tabStavke.Columns["Naziv artikla"].HeaderText = "Artikal";
                tabStavke.Columns["Naziv artikla"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                tabStavke.Columns["Naziv artikla"].MinimumWidth = Theme.Dp(160);
            }
            if (tabStavke.Columns.Contains("Naziv"))
            {
                tabStavke.Columns["Naziv"].HeaderText = "Naziv na dokumentu";
                tabStavke.Columns["Naziv"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            }
        }

        // Zaglavlje kao u Largu, samo polja koja se koriste (popunjenost od 2025, docs/LARGO_DOKUMENTI.md).
        private static UredjivacReda NapraviZaglavlje(VrstaDokumenta v)
        {
            var z = new UredjivacReda(v.Naziv + " – zaglavlje");
            z.Prikaz("Broj", "Broj").IzborVrednosti("Status", "Status", LargoDokumentiRepo.Statusi).Datum("Datum", v.JePonuda ? "Datum ponude" : "Datum porudžbine");
            if (v.JePonuda) z.Datum("DatumUpita", "Datum upita").Datum("VaziDo", "Važi do");
            else z.Tekst("BrojKupca", "Br. porudžbine kupca").Izbor("ObjekatID", "Vrsta prevoza");
            z.IzborSaPretragom("PlatilacID", "Platilac", siroko: true).IzborSaPretragom("PrimalacID", "Primalac", siroko: true)
                .Tekst("Kontakt", "Kontakt osoba").Izbor("ReferentID", "Referent").Izbor("MestoTroska", "Mesto troška")
                .Izbor("Valuta", "Valuta").Izbor("UsloviID", "Uslovi (rok)").Izbor("NacinDobaveID", "Način isporuke").Izbor("NacinPlacanjaID", "Način plaćanja")
                .Broj("DanaDoPlacanja", "Dana do plaćanja", 0, 999).Izbor("Jezik", "Jezik").Izbor("Modul", "Modul").Prikaz("Iznos", "Iznos");
            return z;
        }

        private static UredjivacReda NapraviTekstove(VrstaDokumenta v)
        {
            var t = new UredjivacReda(v.Naziv + " – tekstovi");
            t.Tekst("Napomena1", "Tekst 1", siroko: true, visina: Theme.Dp(40)).Tekst("Napomena2", "Tekst 2", siroko: true, visina: Theme.Dp(40))
                .Tekst("Napomena3", "Tekst 3", siroko: true, visina: Theme.Dp(60));
            return t;
        }

        // Jedan deo uvek ostaje vidljiv. Zaglavlje i tekstovi dele gornji deo desne strane, stavke donji.
        private void PrikaziDelove(CheckBox promenjen)
        {
            if (podela == null) return;
            bool lista = chkLista.Checked, zag = chkZaglavlje.Checked, tek = chkTekstovi.Checked, stavke = chkStavke.Checked;
            if (!lista && !zag && !tek && !stavke)
            {
                if (promenjen != null) promenjen.Checked = true;
                return;
            }
            foreach (KeyValuePair<string, UredjivacReda> p in zaglavlja) p.Value.Kartica.Visible = zag && p.Key == vrsta.Sifra;
            foreach (KeyValuePair<string, UredjivacReda> p in tekstovi) p.Value.Kartica.Visible = tek && p.Key == vrsta.Sifra;
            bool gore = zag || tek, desno = gore || stavke;
            // SplitContainer ne dozvoljava da oba dela budu skrivena, zato se prvo otvara ono što ostaje.
            desnaPodela.Panel1Collapsed = false;
            desnaPodela.Panel2Collapsed = false;
            if (!gore && stavke) desnaPodela.Panel1Collapsed = true;
            if (gore && !stavke) desnaPodela.Panel2Collapsed = true;
            podela.Panel1Collapsed = false;
            podela.Panel2Collapsed = false;
            if (!lista) podela.Panel1Collapsed = true;
            else if (!desno) podela.Panel2Collapsed = true;
            RasporediZaglavlje?.Invoke();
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
                    dugmeIzmeni);
            dugmeIzmeni.Click += (s, e) => Izmeni();
            // Dugmad uređivanja su uz stavke (iznad tabele) i rade samo u režimu IZMENA ili UNOS.
            dugmadUredjivanja.Add(EkranOP.Dugme("Dodaj stavku", (s, e) => { var _ = DodajStavku(); }));
            dugmadUredjivanja.Add(EkranOP.Dugme("Obriši stavku", (s, e) => ObrisiStavku()));
            dugmadUredjivanja.Add(EkranOP.Dugme("Sačuvaj", (s, e) => Sacuvaj()));
            dugmadUredjivanja.Add(EkranOP.Dugme("Odustani", (s, e) => { var _ = Odustani(); }));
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
                tekstovi[v.Sifra] = NapraviTekstove(v);
                // Svaka izmena polja označava dokument kao izmenjen; platilac novog dokumenta popunjava ostala polja.
                foreach (string k in v.Zaglavlje.Select(p => p.Key).Concat(new[] { "Status" }))
                {
                    Control c = Uredjivac(v, k).Polje(k);
                    if (c is ComboBox cb) cb.SelectedIndexChanged += (s, e) => Izmena();
                    else if (c is DateTimePicker d) d.ValueChanged += (s, e) => Izmena();
                    else if (c is NumericUpDown n) n.ValueChanged += (s, e) => Izmena();
                    else c.TextChanged += (s, e) => Izmena();
                }
                ((ComboBox)z.Polje("PlatilacID")).SelectedIndexChanged += (s, e) => { if (zaglavlja[vrsta.Sifra] == z) { var _ = IzabranPlatilac(); } };
            }

            // Lista: Syncfusion tabela sa Excel filterom po kolonama (kao JOBS i Taskovi).
            tabLista.Kolona("Datum", "Datum", "dd.MM.yyyy").Kolona("Važi do", "Važi do", "dd.MM.yyyy").Kolona("Iznos", "Iznos", "N2");
            tabLista.RedIzabran += r => { var _ = IzabranDokument(); };
            tabLista.DodajUMeni("Izmeni", Izmeni);
            tabLista.DodajUMeni("Kopiraj kao nov dokument", () => { var _ = Kopiraj(); });

            tabStavke.DataBindingComplete += (s, e) => PodesiKoloneStavki();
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

            // Desno gore: zaglavlje i tekstovi (sa klizačem). Poslednja dodata kartica stoji na vrhu, zato tekstovi idu prvi.
            var zagPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            foreach (UredjivacReda u in tekstovi.Values.Concat(zaglavlja.Values))
            {
                u.Kartica.Dock = DockStyle.Top;
                zagPanel.Controls.Add(u.Kartica);
            }
            RasporediZaglavlje = () =>
            {
                int sirina = zagPanel.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
                if (sirina <= 0) return;
                Zag.Kartica.Height = Zag.Kartica.Rasporedi(sirina);
                Tek.Kartica.Height = Tek.Kartica.Rasporedi(sirina);
            };
            zagPanel.Resize += (s, e) => RasporediZaglavlje();
            zagPanel.HandleCreated += (s, e) => RasporediZaglavlje();

            // Desno dole: traka STAVKE sa dugmadima uređivanja, pa tabela stavki.
            var stavkePanel = new Panel { Dock = DockStyle.Fill };
            tabStavke.Dock = DockStyle.Fill;
            stavkePanel.Controls.Add(tabStavke);
            var traka = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Theme.Dp(36), WrapContents = false, Padding = new Padding(0, Theme.Dp(4), 0, 0) };
            traka.Controls.Add(new Label { Text = "STAVKE", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(Theme.Dp(4), Theme.Dp(6), Theme.Dp(12), 0) });
            foreach (Button b in dugmadUredjivanja) { b.AutoSize = true; traka.Controls.Add(b); }
            traka.Controls.Add(new Label { Text = "žuto = menja se · zeleno = nova stavka · narandžasto = preneta / otpremljena", AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(Theme.Dp(12), Theme.Dp(8), 0, 0) });
            stavkePanel.Controls.Add(traka);

            desnaPodela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = Theme.Dp(6), BackColor = Theme.Pozadina2 };
            desnaPodela.Panel1.BackColor = Color.White;
            desnaPodela.Panel2.BackColor = Color.White;
            desnaPodela.Panel1.Controls.Add(zagPanel);
            desnaPodela.Panel2.Controls.Add(stavkePanel);
            bool podeljenoDesno = false;
            desnaPodela.SizeChanged += (s, e) =>
            {
                if (podeljenoDesno || desnaPodela.Height < Theme.Dp(300)) return;
                podeljenoDesno = true;
                desnaPodela.SplitterDistance = desnaPodela.Height * 45 / 100;
            };

            // Traka režima (PREGLED / IZMENA / UNOS) iznad dokumenta.
            var desno = new Panel { Dock = DockStyle.Fill };
            desno.Controls.Add(desnaPodela);
            natpisDokumenta.Dock = DockStyle.Top;
            natpisDokumenta.Height = Theme.Dp(30);
            natpisDokumenta.TextAlign = ContentAlignment.MiddleLeft;
            natpisDokumenta.Padding = new Padding(Theme.Dp(8), 0, 0, 0);
            natpisDokumenta.Font = new Font(Font.FontFamily, Font.Size + 1.5f, FontStyle.Bold);
            desno.Controls.Add(natpisDokumenta);

            // Levo lista dokumenata, desno izabrani dokument; granica se pomera mišem.
            podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = Theme.Dp(6), BackColor = Theme.Pozadina2 };
            podela.Panel1.BackColor = Color.White;
            podela.Panel2.BackColor = Color.White;
            tabLista.Grid.Dock = DockStyle.Fill;
            podela.Panel1.Controls.Add(tabLista.Grid);
            podela.Panel2.Controls.Add(desno);
            bool podeljeno = false;
            podela.SizeChanged += (s, e) =>
            {
                if (podeljeno || podela.Width < Theme.Dp(600)) return;
                podeljeno = true;
                podela.SplitterDistance = podela.Width * 38 / 100;
            };

            // Traka „Prikaži:“ ispod filtera.
            var trakaPrikaza = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Theme.Dp(30), WrapContents = false, Padding = new Padding(Theme.Dp(8), Theme.Dp(4), 0, 0), BackColor = Theme.Pozadina };
            trakaPrikaza.Controls.Add(new Label { Text = "Prikaži:", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, Theme.Dp(4), Theme.Dp(8), 0) });
            foreach (CheckBox c in new[] { chkLista, chkZaglavlje, chkTekstovi, chkStavke })
            {
                CheckBox ovaj = c;
                c.Margin = new Padding(0, Theme.Dp(2), Theme.Dp(14), 0);
                c.CheckedChanged += (s, e) => PrikaziDelove(ovaj);
                trakaPrikaza.Controls.Add(c);
            }

            var strana = new Panel { Dock = DockStyle.Fill };
            strana.Controls.Add(podela);
            strana.Controls.Add(trakaPrikaza);
            filter.Kartica.Dock = DockStyle.Top;
            strana.Controls.Add(filter.Kartica);
            EventHandler rasporedi = (s, e) =>
            {
                if (strana.ClientSize.Width > 0) filter.Kartica.Height = filter.Kartica.Rasporedi(strana.ClientSize.Width);
            };
            strana.Resize += rasporedi;
            strana.HandleCreated += rasporedi;

            PrikaziDelove(null);
            Load += (s, e) => { PostaviRezim(Rezim.Pregled); var _ = UcitajSifarnike(); };
            FormClosing += (s, e) => { if (!MozeDaNapusti()) e.Cancel = true; };
            izgled.Zavrsi(strana, 1400, 860);
        }
    }
}
