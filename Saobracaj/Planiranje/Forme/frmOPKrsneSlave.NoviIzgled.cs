using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPKrsneSlave
    {
        private static readonly Color BojaSlave = ColorTranslator.FromHtml("#FBEFC9");   // zaglavlje kolona slave (kao BojaSL, svetlije)

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Šifarnici planiranja", "Krsne slave", null);

            // ---------- Levo: slava radnika ----------
            cbPrikaz.Items.AddRange(new object[] { "Svi", "Bez slave", "Sa slavom" });
            cbPrikaz.SelectedIndex = 0;
            kartRadnici.Polje(new Label { Text = "Prikaz" }, cbPrikaz);
            kartRadnici.Polje(new Label { Text = "Pretraga po imenu" }, txtIme);
            kartRadnici.Tekst(new Label
            {
                Text = "Aktivni zaposleni (kadrovska evidencija, samo čitanje). Slava: izbor iz šifarnika, prazno = bez slave. Datum: kucanje DD.MM (npr. 19.12) bira " +
                       "slavu sa tim datumom; ako ih je više – izbor; ako nema – ponuda nove slave. Klik na zaglavlje: filter i sortiranje. Dan slave je neradni dan " +
                       "u turnusu (SL): posle čuvanja plan radnika se usklađuje od sutra, ručni i potvrđeni dani se samo navode."
            });
            kartRadnici.Tekst(lblStanje);
            kartRadnici.Dugmad(
                EkranOP.Dugme("Sačuvaj", (s, e) => { var _ = SacuvajRadnike(); }),
                EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }));
            cbPrikaz.SelectedIndexChanged += (s, e) => PrimeniFilter();
            txtIme.TextChanged += (s, e) => PrimeniFilter();
            DefinisiKoloneRadnika();

            var filter = Saobracaj.Agenti_jobs.GridColumnFilters.Za(tabRadnici);
            if (filter != null)
            {
                filter.MozeSortiranje = c => c.Name == "DeSifra" || c.Name == "Zaposleni" || c == kolSlava || c.Name == "Datum" || c.Name == "Napomena";
                filter.Sortiraj = SortirajRadnike;
                filter.Prikaz = PrikazZaFilter;
            }
            tabRadnici.DataBindingComplete += (s, e) =>
            {
                tabRadnici.ReadOnly = false;
                foreach (DataGridViewColumn c in tabRadnici.Columns)
                    c.ReadOnly = !(c == kolSlava || c.Name == "Datum" || c.Name == "Napomena");
                if (e.ListChangedType == System.ComponentModel.ListChangedType.Reset) PrimeniFilter();
            };
            // Izbor iz combo-a odmah ulazi u izvor podataka (datum slave se prikazuje odmah).
            tabRadnici.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (tabRadnici.IsCurrentCellDirty && tabRadnici.CurrentCell is DataGridViewComboBoxCell) tabRadnici.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            tabRadnici.CellValueChanged += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || menjamDatum) return;
                if (tabRadnici.Columns[e.ColumnIndex] == kolSlava) SlavaPromenjena(e.RowIndex);
            };
            tabRadnici.CellEndEdit += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && tabRadnici.Columns[e.ColumnIndex].Name == "Datum")
                {
                    int red = e.RowIndex;
                    BeginInvoke((Action)(() => DatumUnet(red)));
                }
            };
            tabRadnici.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                DataRow r = RedGrida(e.RowIndex);
                if (r == null) return;
                if (r.RowState == DataRowState.Modified && (tabRadnici.Columns[e.ColumnIndex] == kolSlava || tabRadnici.Columns[e.ColumnIndex].Name == "Napomena")
                    && Izmenjen(r, tabRadnici.Columns[e.ColumnIndex] == kolSlava ? "SlavaID" : "Napomena"))
                    e.CellStyle.Font = podebljan ?? (podebljan = new Font(tabRadnici.Font, FontStyle.Bold));
            };
            tabRadnici.DataError += (s, e) => { e.ThrowException = false; };

            // ---------- Desno: šifarnik slava ----------
            for (int g = DateTime.Today.Year - 1; g <= DateTime.Today.Year + 5; g++) cbGodina.Items.Add(g);
            cbGodina.SelectedItem = DateTime.Today.Year;
            cbGodina.SelectedIndexChanged += (s, e) => { var _ = OsveziSlave(); };
            btnAktivna = EkranOP.Dugme("Deaktiviraj", (s, e) => { var _ = PromeniAktivnu(); });
            poljaSlave.Tekst("Naziv", "Naziv")
                .Tekst("DatumUnos", "Datum (DD.MM)")
                .Izbor("Pokretna", "ili pokretni praznik")
                .Cekiranja("Aktivna", "Aktivna")
                .Podrazumevano("Aktivna", true)
                .Dugmad(
                    EkranOP.Dugme("Novo", (s, e) => { tabSlave.ClearSelection(); poljaSlave.Popuni(null); ((TextBox)poljaSlave.Polje("Naziv")).Focus(); }),
                    EkranOP.Dugme("Sačuvaj", (s, e) => { var _ = SacuvajSlavu(); }),
                    btnAktivna,
                    EkranOP.Dugme("Obriši", (s, e) => { var _ = ObrisiSlavu(); }));
            poljaSlave.Kartica.Polje(new Label { Text = "Godina (kolona datuma)" }, cbGodina);
            poljaSlave.Kartica.Tekst(new Label
            {
                Text = "Nepokretna slava ima datum DD.MM, pokretna (Lazareva subota, Svete Trojice) se računa od pravoslavnog Uskrsa. Deaktivirana slava se ne nudi " +
                       "za nove radnike, a radnici koji je imaju je zadržavaju. Obriše se samo slava koju nema nijedan radnik."
            });
            tabSlave.SelectionChanged += (s, e) =>
            {
                if (tabSlave.SelectedRows.Count == 0) return;
                DataRow r = EkranOP.Izabran(tabSlave);
                poljaSlave.Popuni(r);
                btnAktivna.Text = r != null && !Convert.ToBoolean(r["Aktivna"]) ? "Aktiviraj" : "Deaktiviraj";
            };
            tabSlave.DataBindingComplete += (s, e) =>
            {
                Naslov(tabSlave, "Naziv", "Naziv", 170);
                Naslov(tabSlave, "Datum", "Datum", 110);
                Naslov(tabSlave, "PokretnaNaziv", "Pokretna", 110);
                Naslov(tabSlave, "Aktivna", "Aktivna", 60);
                Naslov(tabSlave, "Radnika", "Radnika", 65);
                Naslov(tabSlave, "DatumGodine", Godina == DateTime.Today.Year ? "Datum ove godine" : "Datum " + Godina + ".", 115);
                if (tabSlave.Columns.Contains("DatumGodine")) tabSlave.Columns["DatumGodine"].DefaultCellStyle.Format = "dd.MM.yyyy.";
                foreach (string k in new[] { "Dan", "Mesec", "Pokretna", "DatumOveGodine", "DatumUnos", "Izmenio", "DatumIzmene", "ID" })
                    if (tabSlave.Columns.Contains(k)) tabSlave.Columns[k].Visible = false;
            };
            tabSlave.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                var r = (tabSlave.Rows[e.RowIndex].DataBoundItem as DataRowView)?.Row;
                if (r != null && !Convert.ToBoolean(r["Aktivna"])) e.CellStyle.ForeColor = Theme.TekstSporedni;
            };

            // ---------- Raspored: radnici levo, šifarnik desno ----------
            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            podela.Panel1.Controls.Add(Okvir(kartRadnici, tabRadnici));
            podela.Panel2.Controls.Add(Okvir(poljaSlave.Kartica, tabSlave));
            bool postavljeno = false;
            podela.SizeChanged += (s, e) =>
            {
                if (postavljeno || podela.Width < 400) return;
                postavljeno = true;
                podela.SplitterDistance = (int)(podela.Width * 0.58);
            };

            FormClosing += (s, e) =>
            {
                if (ImaNesacuvano() && !EkranOP.Potvrdi(this, "Imate nesačuvane izmene slava radnika. Zatvoriti formu bez čuvanja?")) e.Cancel = true;
            };
            Load += (s, e) => { var _ = Osvezi(); };
            izgled.Zavrsi(podela, 1300, 820);
        }

        private Font podebljan;

        private static bool Izmenjen(DataRow r, string kolona)
        {
            return r.HasVersion(DataRowVersion.Original) && !Equals(r[kolona, DataRowVersion.Original], r[kolona]);
        }

        private static void Naslov(DataGridView g, string kolona, string naslov, int sirina)
        {
            if (!g.Columns.Contains(kolona)) return;
            g.Columns[kolona].HeaderText = naslov;
            g.Columns[kolona].Width = sirina;
        }

        // Kartica gore, tabela ispod (kao EkranOP.Strana, ali u panelu); visina kartice prati širinu.
        private static Control Okvir(KarticaPolja kartica, Control tabela)
        {
            var p = new Panel { Dock = DockStyle.Fill };
            tabela.Dock = DockStyle.Fill;
            p.Controls.Add(tabela);
            kartica.Dock = DockStyle.Top;
            p.Controls.Add(kartica);
            EventHandler rasporedi = (s, e) =>
            {
                if (p.ClientSize.Width > 0) kartica.Height = kartica.Rasporedi(p.ClientSize.Width);
            };
            p.Resize += rasporedi;
            p.HandleCreated += rasporedi;
            return p;
        }

        // Kolone radnika definiše forma, jednom, pre prvog učitavanja.
        private void DefinisiKoloneRadnika()
        {
            tabRadnici.AutoGenerateColumns = false;
            tabRadnici.Columns.Clear();
            tabRadnici.Columns.Add(new DataGridViewTextBoxColumn { Name = "DeSifra", DataPropertyName = "DeSifra", HeaderText = "Šifra", Width = 60 });
            tabRadnici.Columns.Add(new DataGridViewTextBoxColumn { Name = "Zaposleni", DataPropertyName = "Zaposleni", HeaderText = "Zaposleni", Width = 200 });
            tabRadnici.Columns.Add(kolSlava);
            tabRadnici.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Datum", DataPropertyName = "Datum", HeaderText = "Datum (DD.MM)", Width = 190,
                ToolTipText = "Datum slave iz šifarnika. Kucanje DD.MM bira slavu sa tim datumom."
            });
            tabRadnici.Columns.Add(new DataGridViewTextBoxColumn { Name = "Napomena", DataPropertyName = "Napomena", HeaderText = "Napomena", Width = 240, MaxInputLength = 300 });
            tabRadnici.EnableHeadersVisualStyles = false;
            kolSlava.HeaderCell.Style.BackColor = BojaSlave;
            tabRadnici.Columns["Datum"].HeaderCell.Style.BackColor = BojaSlave;
            tabRadnici.Columns["Zaposleni"].Frozen = true;
        }
    }
}
