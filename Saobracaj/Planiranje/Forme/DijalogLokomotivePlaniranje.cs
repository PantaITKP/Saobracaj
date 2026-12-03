using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Sve aktivne lokomotive (Taskovi): da li ulaze u planiranje i, za one bez GPS-a, status u putu ili rasformirana
    // sa stanicom. Ponuda lokomotiva za task ne prikazuje lokomotive van planiranja, a ručnu stanicu koristi za km i vreme dolaska.
    internal sealed class DijalogLokomotivePlaniranje : Form
    {
        private const string KolonaPlaniranje = "Planiranje";
        private readonly DataGridView tabela = EkranOP.NovaTabela("ID", "LokacijaStanicaID");
        private readonly UredjivacReda polja = new UredjivacReda("Lokomotiva");
        private readonly Label lblStanje = new Label { Dock = DockStyle.Top, AutoSize = false };
        private int? izaberiPosle;

        // Posle bar jednog upisa ekran Taskovi ponovo čita kontekst plana.
        internal bool Promenjeno { get; private set; }

        internal DijalogLokomotivePlaniranje()
        {
            Text = "Lokomotive za planiranje";
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ClientSize = new Size(Theme.Dp(1100), Theme.Dp(680));
            Font = Theme.Tekstualni(9.5f);

            lblStanje.Height = Theme.Dp(44);
            lblStanje.Padding = new Padding(Theme.Dp(8), Theme.Dp(6), Theme.Dp(8), 0);
            lblStanje.ForeColor = Theme.TekstSporedni;
            lblStanje.Text = "Planiranje: lokomotiva ulazi u ponudu lokomotiva za task. Za lokomotivu u putu ili rasformiranu unesite stanicu: "
                + "izvor lokacije je tada ručno, a km i vreme dolaska računaju se od te stanice. Klik na Planiranje u tabeli odmah menja polje.";

            polja.Cekiranja(KolonaPlaniranje, "Planiranje")
                .IzborVrednosti("Status", "Status", "", StatusLokomotive.Naziv(StatusLokomotive.UPutu), StatusLokomotive.Naziv(StatusLokomotive.Rasformirana))
                .IzborSaPretragom("LokacijaStanicaID", "Stanica (lokacija)", siroko: true)
                .Podrazumevano(KolonaPlaniranje, true)
                .Dugmad(
                    EkranOP.Dugme("Sačuvaj", (s, e) => Sacuvaj()),
                    EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }));
            var chk = (CheckBox)polja.Polje(KolonaPlaniranje);
            var status = (ComboBox)polja.Polje("Status");
            Action omoguci = () =>
            {
                status.Enabled = chk.Checked;
                polja.Omoguci("LokacijaStanicaID", chk.Checked && status.SelectedIndex > 0);
            };
            chk.CheckedChanged += (s, e) => omoguci();
            status.SelectedIndexChanged += (s, e) => omoguci();

            tabela.Dock = DockStyle.Fill;
            tabela.SelectionChanged += (s, e) => { if (tabela.SelectedRows.Count > 0) polja.Popuni(EkranOP.Izabran(tabela)); };
            tabela.CellFormatting += Boja;
            tabela.DataBindingComplete += (s, e) =>
            {
                tabela.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
                if (tabela.Columns.Contains("Matična stanica")) tabela.Columns["Matična stanica"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                if (tabela.Columns.Contains(KolonaPlaniranje))
                    tabela.Columns[KolonaPlaniranje].ToolTipText = "Klik menja: lokomotiva van planiranja ne vidi se u ponudi lokomotiva za task.";
            };
            // Klik na čekiranje „Planiranje“ menja samo to polje; status i stanica ostaju, osim kad lokomotiva izlazi iz planiranja.
            tabela.CellContentClick += (s, e) =>
            {
                if (e.RowIndex < 0 || tabela.Columns[e.ColumnIndex].Name != KolonaPlaniranje || EkranOP.UcitavaSe(this)) return;
                var red = ((DataRowView)tabela.Rows[e.RowIndex].DataBoundItem).Row;
                bool novo = !Convert.ToBoolean(red[KolonaPlaniranje]);
                if (!novo && red["Status"] != DBNull.Value && Convert.ToString(red["Status"]).Length > 0
                    && !EkranOP.Potvrdi(this, "Lokomotiva " + red["Lokomotiva"] + " izlazi iz planiranja, pa se briše i status „" + red["Status"] + "“ sa stanicom. Nastaviti?")) return;
                var _ = Upisi(red, novo, StatusLokomotive.Sifra(Convert.ToString(red["Status"])), Ceo(red["LokacijaStanicaID"]));
            };

            var kartica = polja.Kartica;
            kartica.Dock = DockStyle.Top;
            var okvir = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(8), 0, Theme.Dp(8), Theme.Dp(8)) };
            okvir.Controls.Add(tabela);
            okvir.Controls.Add(kartica);
            EventHandler rasporedi = (s, e) => { if (okvir.ClientSize.Width > 0) kartica.Height = kartica.Rasporedi(okvir.ClientSize.Width); };
            okvir.Resize += rasporedi;
            okvir.HandleCreated += rasporedi;
            Controls.Add(okvir);
            Controls.Add(lblStanje);

            Load += (s, e) => { var _ = Osvezi(); };
        }

        private static int? Ceo(object v)
        {
            return v == null || v == DBNull.Value ? (int?)null : Convert.ToInt32(v);
        }

        private async System.Threading.Tasks.Task Osvezi()
        {
            await EkranOP.Ucitaj(this, () => new { Lok = LokomotiveRepo.ZaPlaniranje(), Stanice = StaniceRepo.ZaRutu() }, p =>
            {
                polja.IzvorIzbora("LokacijaStanicaID", p.Stanice, "Naziv", "ID", true);
                var t = new DataTable();
                t.Columns.Add("ID", typeof(int));
                t.Columns.Add("RowVer", typeof(byte[]));
                t.Columns.Add(KolonaPlaniranje, typeof(bool));
                foreach (string k in new[] { "Lokomotiva", "Vuča", "GPS", "Status" }) t.Columns.Add(k);
                t.Columns.Add("LokacijaStanicaID", typeof(int));
                foreach (string k in new[] { "Lokacija", "Upisano", "Upisao", "Matična stanica" }) t.Columns.Add(k);
                foreach (DataRow r in p.Lok.Rows)
                {
                    string vuca = Convert.ToString(r["VrstaVuce"]).Trim();
                    t.Rows.Add(r["ID"], r["RowVer"], Convert.ToBoolean(r["UPlaniranju"]), Convert.ToString(r["Broj"]).Trim(),
                        vuca == "E" ? "EL" : vuca == "D" ? "DZ" : "?", Convert.ToBoolean(r["ImaGPS"]) ? "Da" : "Ne",
                        StatusLokomotive.Naziv(Convert.ToString(r["StatusPlana"]).Trim()), r["LokacijaStanicaID"], r["Lokacija"],
                        r.IsNull("LokacijaVreme") ? "" : Convert.ToDateTime(r["LokacijaVreme"]).ToString("dd.MM.yyyy HH:mm"), r["LokacijaIzmenio"], r["MaticnaStanica"]);
                }
                tabela.DataSource = t;
                int u = 0, rucno = 0;
                foreach (DataRow r in t.Rows)
                {
                    if ((bool)r[KolonaPlaniranje]) u++;
                    if (Convert.ToString(r["Status"]).Length > 0) rucno++;
                }
                Text = "Lokomotive za planiranje · " + t.Rows.Count + " aktivnih, u planiranju " + u + ", sa ručnom lokacijom " + rucno;
                if (izaberiPosle.HasValue)
                    foreach (DataGridViewRow r in tabela.Rows)
                        if (Convert.ToInt32(r.Cells["ID"].Value) == izaberiPosle.Value) { tabela.ClearSelection(); tabela.CurrentCell = r.Cells[KolonaPlaniranje]; r.Selected = true; break; }
                izaberiPosle = null;
            });
        }

        private void Sacuvaj()
        {
            DataRow red = polja.Red;
            if (red == null) { EkranOP.Poruka(this, "Izaberite lokomotivu u tabeli."); return; }
            bool u = polja.Cek(KolonaPlaniranje);
            string status = u ? StatusLokomotive.Sifra(polja.Tekst("Status")) : null;
            int? stanica = status == null ? null : polja.IzabranID("LokacijaStanicaID");
            if (status != null && !stanica.HasValue) { EkranOP.Poruka(this, "Za status „" + StatusLokomotive.Naziv(status) + "“ izaberite stanicu u kojoj je lokomotiva."); return; }
            var _ = Upisi(red, u, status, stanica);
        }

        private async System.Threading.Tasks.Task Upisi(DataRow red, bool uPlaniranju, string status, int? stanica)
        {
            int id = Convert.ToInt32(red["ID"]);
            byte[] rowVer = red["RowVer"] as byte[];
            izaberiPosle = id;
            bool uspeh = false;
            await EkranOP.Ucitaj(this, () => { LokomotiveRepo.SacuvajPlaniranje(id, rowVer, uPlaniranju, status, stanica); return true; }, _ => uspeh = true);
            if (!uspeh) { izaberiPosle = null; return; }
            Promenjeno = true;
            await Osvezi();
        }

        // Van planiranja sivo, ručna lokacija plavo.
        private void Boja(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0) return;
            var red = (tabela.Rows[e.RowIndex].DataBoundItem as DataRowView)?.Row;
            if (red == null) return;
            if (!Convert.ToBoolean(red[KolonaPlaniranje])) e.CellStyle.ForeColor = ColorTranslator.FromHtml("#9AA0A6");
            else if (Convert.ToString(red["Status"]).Length > 0) e.CellStyle.ForeColor = ColorTranslator.FromHtml("#1F4E79");
        }
    }
}
