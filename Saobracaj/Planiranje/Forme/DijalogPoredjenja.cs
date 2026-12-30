using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Pre poređenja: koje najave i lokomotive ulaze. Šta se ovde izbaci, ne ulazi ni u plan čoveka ni u plan programa.
    internal sealed class DijalogPoredjenja : Form
    {
        private readonly UlazPlana ulaz;
        private readonly Func<List<IspravkaTeksta>, TmpPoredjenje> procitaj;
        private readonly List<IspravkaTeksta> ispravke;
        private readonly DataGridView tabNajave = Tabela("Najava"), tabLok = Tabela("Lokomotiva");
        private readonly TextBox txtOdluke = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Color.White, Dock = DockStyle.Fill };
        private readonly Label lblZbir = new Label { Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };

        internal TmpPoredjenje Poredjenje { get; private set; }

        internal DijalogPoredjenja(string izvorTeksta, UlazPlana u, List<IspravkaTeksta> isp, Func<List<IspravkaTeksta>, TmpPoredjenje> citaj)
        {
            ulaz = u;
            ispravke = isp;
            procitaj = citaj;
            Text = "Uporedi sa planom operatike";
            Font = Theme.Tekstualni(9.5f);
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = ShowInTaskbar = false;
            Rectangle ekran = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Theme.Dp(1180), ekran.Width - Theme.Dp(60)), Math.Min(Theme.Dp(760), ekran.Height - Theme.Dp(90)));
            MinimumSize = new Size(Theme.Dp(800), Theme.Dp(480));

            SplitContainer dole = frmTmpJobsPlan.Podela(Orientation.Horizontal), gore = frmTmpJobsPlan.Podela(Orientation.Vertical);
            gore.Panel1.Controls.Add(frmTmpJobsPlan.Odeljak("Najave iz teksta", frmTmpJobsPlan.Traka(frmTmpJobsPlan.Dugme("Dodaj najavu…", DodajNajavu), frmTmpJobsPlan.Dugme("Masa…", UpisiMasu)), tabNajave));
            gore.Panel2.Controls.Add(frmTmpJobsPlan.Odeljak("Lokomotive iz teksta", frmTmpJobsPlan.Traka(frmTmpJobsPlan.Dugme("Dodaj lokomotivu…", DodajLokomotivu)), tabLok));
            dole.Panel1.Controls.Add(gore);
            dole.Panel2.Controls.Add(frmTmpJobsPlan.Odeljak("Izostavljeno iz oba plana i neodlučeno u tekstu", null, txtOdluke));
            Button uporedi = frmTmpJobsPlan.Dugme("Uporedi", Uporedi, true), odustani = frmTmpJobsPlan.Dugme("Odustani", Close);
            FlowLayoutPanel dno = frmTmpJobsPlan.Traka(uporedi, odustani);
            dno.Dock = DockStyle.Bottom;
            dno.FlowDirection = FlowDirection.RightToLeft;
            CancelButton = odustani;
            lblZbir.Height = Theme.Dp(30);
            lblZbir.Padding = new Padding(Theme.Dp(8), 0, 0, 0);
            lblZbir.Text = "Tekst: " + izvorTeksta + ". Program dobija samo označene najave i lokomotive, a ko vuče i kojim redom bira sam. Račun oba plana traje nekoliko minuta.";
            Controls.Add(dole);
            Controls.Add(dno);
            Controls.Add(lblZbir);
            Shown += (s, e) => { frmTmpJobsPlan.Postavi(dole, dole.Height * 70 / 100); frmTmpJobsPlan.Postavi(gore, gore.Width * 55 / 100); };
            Procitaj();
        }

        private static DataGridView Tabela(string prva)
        {
            DataGridView g = frmTmpJobsPlan.SlobodnaTabela();
            g.ReadOnly = false;
            g.EditMode = DataGridViewEditMode.EditOnEnter;
            g.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Ulazi", HeaderText = "Ulazi", Width = Theme.Dp(46), SortMode = DataGridViewColumnSortMode.NotSortable });
            frmTmpJobsPlan.Kolona(g, "Naziv", prva, 80);
            frmTmpJobsPlan.Kolona(g, "Opis", "Opis", 150, true);
            frmTmpJobsPlan.Kolona(g, "Razlog", "Napomena", 150, true);
            foreach (DataGridViewColumn k in g.Columns) k.ReadOnly = k.Name != "Ulazi";
            g.CurrentCellDirtyStateChanged += (s, e) => { if (g.IsCurrentCellDirty) g.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            g.CellValueChanged += (s, e) => { if (e.RowIndex >= 0 && g.Columns[e.ColumnIndex].Name == "Ulazi" && g.Rows[e.RowIndex].Tag is StavkaPoredjenja) ((StavkaPoredjenja)g.Rows[e.RowIndex].Tag).Ulazi = Equals(g[e.ColumnIndex, e.RowIndex].Value, true); };
            return g;
        }

        // Čitanje posle upisa mase zadržava kvačice i dodato.
        private void Procitaj()
        {
            TmpPoredjenje staro = Poredjenje;
            Poredjenje = procitaj(ispravke);
            if (staro != null) Poredjenje.Preuzmi(staro);
            Prikazi();
        }

        private void Prikazi()
        {
            Napuni(tabNajave, Poredjenje.Najave);
            Napuni(tabLok, Poredjenje.Lokomotive);
            txtOdluke.Text = string.Join("\r\n", Poredjenje.Odluke.Concat(Poredjenje.Pregled.Zadaci.SelectMany(z => z.Poruke.Where(p => p.Trazi).Select(p => "#" + z.RB + " „" + z.Izvor.Tekst.Trim() + "“: " + p.Tekst + " Neodlučeno; važi kako piše u tekstu. Ispravka se unosi u Plan-Operatika."))).Distinct());
        }

        private static void Napuni(DataGridView g, IEnumerable<StavkaPoredjenja> l)
        {
            g.Rows.Clear();
            foreach (StavkaPoredjenja s in l)
            {
                DataGridViewRow r = g.Rows[g.Rows.Add(s.Ulazi, s.Naziv, s.Opis, s.Razlog)];
                r.Tag = s;
                r.Cells["Ulazi"].ReadOnly = !s.Moze;
                r.Cells["Razlog"].ToolTipText = s.Razlog ?? "";
                if (!s.Moze) r.DefaultCellStyle.ForeColor = Theme.TekstSporedni;
            }
            g.ClearSelection();
        }

        private void DodajNajavu()
        {
            using (var d = new MaliDijalog("Dodaj najavu"))
            {
                TextBox t = d.Tekst("Broj najave (ulazi u plan programa; čovek je u tekstu nema)");
                if (!d.Prikazi(this)) return;
                int id;
                string razlog = int.TryParse(t.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id) ? Poredjenje.DodajNajavu(id) : "Upisati ceo broj najave, na primer 261883.";
                if (razlog != null) { EkranOP.Poruka(this, razlog); return; }
            }
            Prikazi();
        }

        private void DodajLokomotivu()
        {
            List<LokomotivaPlana> l = ulaz.Lokomotive.Where(q => q.Serija != null && q.StanicaID.HasValue && Poredjenje.Lokomotive.All(s => s.ID != q.ID)).OrderBy(q => q.Oznaka).ToList();
            if (l.Count == 0) { EkranOP.Poruka(this, "Nema drugih lokomotiva sa poznatom serijom i pozicijom."); return; }
            using (var d = new MaliDijalog("Dodaj lokomotivu"))
            {
                ComboBox c = d.Izbor("Lokomotiva (samo program sme da je koristi; čovek je u tekstu nema)", l.Select(q => q.Oznaka + ", " + ulaz.Kontekst.Naziv(q.StanicaID)).ToArray());
                if (!d.Prikazi(this) || c.SelectedIndex < 0) return;
                Poredjenje.DodajLokomotivu(l[c.SelectedIndex].ID);
            }
            Prikazi();
        }

        private void UpisiMasu()
        {
            var s = tabNajave.CurrentRow == null ? null : tabNajave.CurrentRow.Tag as StavkaPoredjenja;
            ZadatakTeksta z = s == null ? null : Poredjenje.Pregled.Redom.FirstOrDefault(q => q.Vrsta == VrstaZadatka.Prevoz && q.Masa != null && q.Vozovi.Any(v => v.Najava != null && v.Najava.ID == s.ID));
            if (z == null) { EkranOP.Poruka(this, "Izabrati najavu iz teksta."); return; }
            using (var d = new MaliDijalog("Masa voza " + s.Naziv))
            {
                d.ClientSize = new Size(Theme.Dp(520), d.ClientSize.Height);
                TextBox t = d.Tekst("Bruto masa kola u tonama, bez lokomotiva. Važi u oba plana. Sada: " + z.Masa.Kratko);
                if (!d.Prikazi(this)) return;
                if (!TmpOperatikaTekst.BrojMase(t.Text.Trim()).HasValue) { EkranOP.Poruka(this, "Upisati broj tona od 10 do 8000, na primer 1450."); return; }
                foreach (string k in Poredjenje.Pregled.Redom.Where(q => q.Vrsta == VrstaZadatka.Prevoz && q.Masa != null && q.Vozovi.Count == z.Vozovi.Count && q.Vozovi.All(z.Vozovi.Contains)).Select(q => q.Masa.Kljuc).Distinct())
                {
                    ispravke.RemoveAll(q => q.Vrsta == VrstaIspravke.Masa && q.Kljuc == k);
                    ispravke.Add(new IspravkaTeksta { Vrsta = VrstaIspravke.Masa, Kljuc = k, Vrednost = t.Text.Trim() });
                }
                s.Ulazi = true;
            }
            EkranOP.Izvrsi(this, Procitaj);
        }

        private void Uporedi()
        {
            if (!Poredjenje.Najave.Any(s => s.Ulazi && !s.Dodato) || !Poredjenje.Lokomotive.Any(s => s.Ulazi && !s.Dodato)) { EkranOP.Poruka(this, "Označiti bar jednu najavu i jednu lokomotivu iz teksta."); return; }
            DialogResult = DialogResult.OK;
        }
    }
}
