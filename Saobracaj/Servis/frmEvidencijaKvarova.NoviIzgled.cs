using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Forme;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Servis
{
    public partial class frmEvidencijaKvarova
    {
        // Syncfusion tabela sa Excel filterom; više kvarova se bira Ctrl/Shift + klik (promena statusa, kvara, štampa).
        private readonly TabelaSaFilterom tabelaKvarova = new TabelaSaFilterom("ID", true, "KvarID");
        private readonly Label lblStanje = new Label();
        private readonly CheckBox chkTabela = new CheckBox { Text = "Tabela" };
        private readonly List<KeyValuePair<CheckBox, Control>> grupe = new List<KeyValuePair<CheckBox, Control>>();
        private IzgledForme izgled;
        private FlowLayoutPanel trakaPrikaza;

        private static readonly Color BojaPopravljen = ColorTranslator.FromHtml("#DFF2DF");
        private static readonly Color BojaKritican = ColorTranslator.FromHtml("#F8D0C8");

        private void PrimeniNoviIzgled()
        {
            izgled = new IzgledForme(this, "Servis / Obrada kvarova", "Evidencija Kvarova", null, () => string.IsNullOrWhiteSpace(txtSifra.Text) ? "" : "#" + txtSifra.Text.Trim());
            txtSifra.TextChanged += (s, e) => izgled.OsveziZaglavlje();
            txtSifra.ReadOnly = true;
            txtDirectory.ReadOnly = true;
            btnPickDirectory.Visible = false;

            cboPretraziLokomotivu.Text = "Prikaži za lokomotivu";
            metroButton1.Text = "Prikaži sve";
            metroButton4.Text = "Prikaži sa ovim statusom";
            metroLabel3.Text = "Novi status";
            label2.Text = "Folder slika";

            // Grupe se sakrivaju u traci „Prikaži:“; prostor sakrivene preuzimaju ostale.
            Grupa("Pretraga", new KarticaPolja("Pretraga")
                .Polje(metroLabel1, cboLokomotiva)
                .Dugmad(cboPretraziLokomotivu, metroButton1));
            Grupa("Promena statusa", new KarticaPolja("Promena statusa")
                .Polje(metroLabel3, cboStatusi)
                .Polje(metroLabel2, cboZaposleni)
                .Dugmad(metroButton2, metroButton4));
            Grupa("Promena vrste kvara", new KarticaPolja("Promena vrste kvara")
                .Polje(metroLabel4, cboGrupaKvara)
                .Polje(metroLabel5, cboKvar)
                .Dugmad(metroButton3));
            Grupa("Štampa", new KarticaPolja("Štampa")
                .Tekst(new Label { Text = "Izabrani kvarovi idu na tab Štampaj." })
                .Dugmad(metroButton5, metroButton6));
            flpThumbnails.BackColor = Theme.Pozadina;
            flpThumbnails.BorderStyle = BorderStyle.None;
            Grupa("Slike kvara", new KarticaPolja("Slike kvara")
                .Polje(new Label { Text = "Kvar" }, txtSifra)
                .Polje(label2, txtDirectory)
                .Sadrzaj(flpThumbnails, Theme.Dp(200)));
            izgled.Mreza.MaxKolona = 3;

            // Tabela: Excel filter u zaglavlju, filter bar, grupisanje prevlačenjem kolone; boja reda po statusu kao do sada.
            tabelaKvarova.BojaReda = r =>
            {
                string status = Convert.ToString(r["Status"]).Trim();
                if (status == "Popravljen") return BojaPopravljen;
                if (status == "Kritican") return BojaKritican;
                return null;
            };
            tabelaKvarova.RedIzabran += KvarIzabran;
            // Excel filter nema svoj događaj: broj prikazanih se osvežava posle promene prikaza, jednom po seriji promena.
            tabelaKvarova.Grid.DisplayElementChanged += (s, e) => ZakaziStanje();
            tabelaKvarova.Grid.FilterBarSelectedItemChanged += (s, e) => ZakaziStanje();
            tabelaKvarova.DodajUMeni("Promeni status izabranih", () => metroButton2_Click(this, EventArgs.Empty));
            tabelaKvarova.DodajUMeni("Promeni kvar izabranih", () => metroButton3_Click(this, EventArgs.Empty));
            tabelaKvarova.DodajUMeni("Izabrani za štampu", () => metroButton5_Click(this, EventArgs.Empty));
            // Tema tabova pre ubacivanja tabele: ThemeApplier bi tabelu vratio na Metro stil, a ona ima boje KP teme.
            ThemeApplier.Apply(tabControl1);
            ThemeApplier.TabeviNovogIzgleda(tabControl1);
            tabPage1.Controls.Add(tabelaKvarova.Grid);
            tabelaKvarova.Grid.Dock = DockStyle.Fill;
            tabPage1.Padding = Padding.Empty;
            reportViewer1.Dock = DockStyle.Fill;

            var traka = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), Theme.Dp(4)) };
            traka.Controls.Add(Oznaka("Prikaži:"));
            foreach (KeyValuePair<CheckBox, Control> g in grupe) traka.Controls.Add(Cekiranje(g.Key));
            traka.Controls.Add(Cekiranje(chkTabela));
            var ponisti = EkranOP.Dugme("Poništi filtere", (s, e) => { tabelaKvarova.PonistiFiltere(); OsveziStanje(); });
            ThemeApplier.StilDugmeta(ponisti, false);
            ponisti.Height = Theme.Dp(28);
            ponisti.Width = TextRenderer.MeasureText(ponisti.Text, Theme.Tekstualni(9f, true)).Width + Theme.Dp(22);
            ponisti.Margin = new Padding(Theme.Dp(16), Theme.Dp(2), Theme.Dp(6), Theme.Dp(2));
            traka.Controls.Add(ponisti);
            lblStanje.AutoSize = true;
            lblStanje.ForeColor = Theme.TekstSporedni;
            lblStanje.Font = Theme.Tekstualni(9f);
            lblStanje.Margin = new Padding(Theme.Dp(8), Theme.Dp(8), Theme.Dp(4), 0);
            traka.Controls.Add(lblStanje);
            trakaPrikaza = traka;

            var okvir = new Panel();
            okvir.Controls.Add(tabControl1);
            okvir.Controls.Add(traka);
            tabControl1.Dock = DockStyle.Fill;
            izgled.Zavrsi(okvir, 1500, 900);
        }

        private void Grupa(string naziv, KarticaPolja kartica)
        {
            izgled.Mreza.Dodaj(kartica);
            grupe.Add(new KeyValuePair<CheckBox, Control>(new CheckBox { Text = naziv }, kartica));
        }

        private static Label Oznaka(string tekst)
        {
            return new Label { Text = tekst, AutoSize = true, ForeColor = Theme.TekstSporedni, Font = Theme.Tekstualni(9f), Margin = new Padding(Theme.Dp(8), Theme.Dp(8), Theme.Dp(4), 0) };
        }

        private CheckBox Cekiranje(CheckBox c)
        {
            ThemeApplier.StilCheckBoxa(c);
            c.AutoSize = true;
            c.Margin = new Padding(Theme.Dp(10), Theme.Dp(7), Theme.Dp(4), 0);
            c.Checked = true;
            c.CheckedChanged += (s, e) => PrikaziDelove(c);
            return c;
        }

        // Svaka grupa (kartica) i tabela se sakrivaju posebno; bar jedan deo ostaje vidljiv.
        private void PrikaziDelove(CheckBox promenjen)
        {
            if (!chkTabela.Checked && grupe.All(g => !g.Key.Checked))
            {
                promenjen.Checked = true;
                return;
            }
            foreach (KeyValuePair<CheckBox, Control> g in grupe)
                if (g.Key == promenjen) izgled.Mreza.PrikaziKarticu(g.Value, g.Key.Checked);
            tabControl1.Visible = chkTabela.Checked;
            izgled.PrikaziDelove(izgled.Mreza.ImaPrikazanih, chkTabela.Checked, trakaPrikaza.Height);
        }

        private bool stanjeZakazano;

        private void ZakaziStanje()
        {
            if (stanjeZakazano || !IsHandleCreated) return;
            stanjeZakazano = true;
            BeginInvoke((Action)(() => { stanjeZakazano = false; OsveziStanje(); }));
        }

        private void OsveziStanje()
        {
            DataTable t = tabelaKvarova.Tabela;
            lblStanje.Text = t == null ? "" : "Prikazano " + tabelaKvarova.Prikazano + " od " + t.Rows.Count;
        }
    }
}
