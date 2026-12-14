using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPTabliceOpterecenja
    {
        private readonly KarticaPolja kartSerije = new KarticaPolja("Serije sa tablicom");
        private readonly KarticaPolja kartSerija = new KarticaPolja("Izabrana serija");
        private readonly KarticaPolja kartKalkulator = new KarticaPolja("Kalkulator: najveće opterećenje");

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Šifarnici planiranja", "Tablice opterećenja", null);

            // ---------- Levo: serije ----------
            cbPogon.Items.AddRange(new object[] { "Sve", "Elektro", "Dizel" });
            cbPogon.SelectedIndex = 0;
            cbPogon.SelectedIndexChanged += (s, e) => PrimeniFilterPogona();
            kartSerije.Polje(new Label { Text = "Pogon" }, cbPogon);
            kartSerije.Tekst(new Label { Text = "Boja statusa: Original zelena, Kopija plava, Procena žuta, Privremeno narandžasta." });
            kartSerije.Dugmad(EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }));
            tabSerije.SelectionChanged += (s, e) =>
            {
                DataRow r = IzabranaSerija();
                if (r != null && r != prikazana) PrikaziSeriju(r);
            };
            tabSerije.DataBindingComplete += (s, e) =>
            {
                Naslov(tabSerije, "Prikaz", "Serija", 90);
                Naslov(tabSerije, "Pogon", "Pogon", 70);
                Naslov(tabSerije, "Status", "Status", 90);
            };
            tabSerije.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || tabSerije.Columns[e.ColumnIndex].Name != "Status") return;
                Color boja = BojaStatusa(Convert.ToString(e.Value));
                if (!boja.IsEmpty) { e.CellStyle.BackColor = boja; e.CellStyle.SelectionBackColor = Theme.Mesaj(boja, Color.Black, 0.15); e.CellStyle.SelectionForeColor = Theme.Tekst; }
            };

            // ---------- Desno: zaglavlje serije, matrica, kalkulator ----------
            kartSerija.Tekst(lblSerija);
            kartSerija.Tekst(lblPodaci);
            kartSerija.Tekst(lblIzvor);
            kartSerija.Tekst(lblNapomena);
            kartSerija.Tekst(lblUpozorenje);
            // Stil oznake kartice (StilOznake) se menja tek posle dodavanja.
            lblSerija.Font = Theme.Tekstualni(10.5f, true);
            lblUpozorenje.Font = Theme.Tekstualni(9.5f, true);
            lblUpozorenje.ForeColor = Color.FromArgb(0x9A, 0x3D, 0x00);
            lblUpozorenje.BackColor = BojaPrivremeno;

            // Grid matrice pravi NovaMatrica (nov za svaku seriju, vidi PostaviMatricu).

            kartKalkulator.Polje(new Label { Text = "Uspon (‰)" }, nudUspon);
            kartKalkulator.Polje(new Label { Text = "Brzina (km/h)" }, nudBrzina);
            kartKalkulator.Dugmad(
                EkranOP.Dugme("Izračunaj", (s, e) => Izracunaj()),
                EkranOP.Dugme("Izvoz u Excel", (s, e) => IzveziUExcel()));
            lblRezultat.Font = Theme.Tekstualni(10f, true);
            kartKalkulator.Tekst(lblRezultat);

            var desno = new Panel { Dock = DockStyle.Fill };
            tabMatrica.Dock = DockStyle.Fill;
            desno.Controls.Add(tabMatrica);
            kartSerija.Dock = DockStyle.Top;
            desno.Controls.Add(kartSerija);
            kartKalkulator.Dock = DockStyle.Bottom;
            desno.Controls.Add(kartKalkulator);
            EventHandler rasporediDesno = (s, e) =>
            {
                if (desno.ClientSize.Width <= 0) return;
                kartSerija.Height = kartSerija.Rasporedi(desno.ClientSize.Width);
                kartKalkulator.Height = kartKalkulator.Rasporedi(desno.ClientSize.Width);
            };
            desno.Resize += rasporediDesno;
            desno.HandleCreated += rasporediDesno;
            lblUpozorenje.VisibleChanged += rasporediDesno;
            lblNapomena.VisibleChanged += rasporediDesno;

            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            podela.Panel1.Controls.Add(Okvir(kartSerije, tabSerije));
            podela.Panel2.Controls.Add(desno);
            bool postavljeno = false;
            podela.SizeChanged += (s, e) =>
            {
                if (postavljeno || podela.Width < 400) return;
                postavljeno = true;
                podela.SplitterDistance = Math.Max(260, (int)(podela.Width * 0.26));
            };

            Load += (s, e) => { var _ = Osvezi(); };
            izgled.Zavrsi(podela, 1300, 820);
        }

        private static void Naslov(DataGridView g, string kolona, string naslov, int sirina)
        {
            if (!g.Columns.Contains(kolona)) return;
            g.Columns[kolona].HeaderText = naslov;
            g.Columns[kolona].Width = sirina;
        }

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
    }
}
