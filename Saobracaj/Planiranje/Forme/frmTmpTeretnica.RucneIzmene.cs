using System;
using System.Data;
using System.Globalization;
using System.Windows.Forms;
using Saobracaj.Agenti_jobs;
using Saobracaj.Common;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // v3.3.13 (APP1–APP3, zahtev korisnika 14.12. 12:46): ručne izmene teretnice agenta – brisanje stavke (RB se pomera, nema praznog mesta), dodavanje stavke
    // (uvek poslednja) i dodela teretnice postojećem poslu (combo poslova + „Dodeli“). Upis samo u planiranje.tmp* (Saobracaj.Common.TmpTeretnicaRucno);
    // zbir grupe posla se preračunava u istoj transakciji, istorija „RUCNO“ sa korisnikom. Agent kasnijim dokumentom te izmene ne vraća (samo INTERNO).
    public partial class frmTmpTeretnica
    {
        private void ObrisiStavku()
        {
            DataRow r = EkranOP.Izabran(tabela);
            if (r == null || !r.Table.Columns.Contains("ID")) { EkranOP.Poruka(this, "Izaberite stavku (kola) u tabeli „Stavke teretnice“."); return; }
            string kola = Convert.ToString(r["Broj Kola"]);
            if (!EkranOP.Potvrdi(this, "Obrisati kola " + kola + " (RB " + Convert.ToString(r["RB"]) + ") iz teretnice?\nRedni brojevi ostalih kola se pomeraju, zbir posla se preračunava.")) return;
            int id = Convert.ToInt32(r["ID"]);
            string poruka = null;
            if (EkranOP.Izvrsi(this, () => { using (var c = Db.Open()) poruka = TmpTeretnicaRucno.ObrisiStavku(c, id, PlaniranjeDb.Korisnik); }))
            {
                EkranOP.Poruka(this, poruka);
                var _ = Prikazi();
            }
        }

        private void DodajStavku()
        {
            int? ter = IzabranaTeretnica;
            if (!ter.HasValue) { EkranOP.Poruka(this, "Izaberite teretnicu."); return; }
            using (var f = new Form { Text = "Dodaj stavku (poslednja kola)", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, Width = 420, Height = 330 })
            {
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8) };
                TextBox Polje(string natpis)
                {
                    var tb = new TextBox { Dock = DockStyle.Fill };
                    t.Controls.Add(new Label { Text = natpis, AutoSize = true, Anchor = AnchorStyles.Left });
                    t.Controls.Add(tb);
                    return tb;
                }
                var kola = Polje("Broj kola (12 cifara)"); var serija = Polje("Serija"); var tara = Polje("Tara [t]"); var neto = Polje("Neto [t]");
                var nhm = Polje("NHM (VRNP)"); var uputna = Polje("Uputna (ID stanice)"); var rid = Polje("RID");
                var ok = new Button { Text = "Dodaj", DialogResult = DialogResult.OK, Width = 100 };
                var odustani = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Width = 100 };
                t.Controls.Add(ok); t.Controls.Add(odustani);
                f.Controls.Add(t); f.AcceptButton = ok; f.CancelButton = odustani;
                f.FormClosing += (s, e) =>
                {
                    if (f.DialogResult != DialogResult.OK) return;
                    if (TmpTeretnicaRucno.IspravanBrojKola(kola.Text) == null) { MessageBox.Show(f, "Broj kola nije ispravan UIC broj (12 cifara, kontrolna cifra)."); e.Cancel = true; }
                };
                if (f.ShowDialog(this) != DialogResult.OK) return;
                var c0 = CultureInfo.GetCultureInfo("sr-Latn-RS");
                decimal? Br(string s) { decimal d; return decimal.TryParse((s ?? "").Trim(), NumberStyles.Number, c0, out d) || decimal.TryParse((s ?? "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out d) ? d : (decimal?)null; }
                int up;
                var n = new TmpTeretnicaRucno.NovaStavka
                {
                    BrojKola = kola.Text, Serija = serija.Text.Trim().Length > 0 ? serija.Text.Trim() : null, Tara = Br(tara.Text), Neto = Br(neto.Text),
                    Nhm = nhm.Text.Trim().Length > 0 ? nhm.Text.Trim() : null, Uputna = int.TryParse(uputna.Text.Trim(), out up) ? up : (int?)null, Rid = rid.Text.Trim().Length > 0 ? rid.Text.Trim() : null,
                };
                string poruka = null;
                if (EkranOP.Izvrsi(this, () => { using (var c = Db.Open()) poruka = TmpTeretnicaRucno.DodajStavku(c, ter.Value, n, PlaniranjeDb.Korisnik); }))
                {
                    EkranOP.Poruka(this, poruka);
                    var _ = Prikazi();
                }
            }
        }

        private void DodeliPoslu()
        {
            int? ter = IzabranaTeretnica;
            if (!ter.HasValue || prikazanoZaglavlje == null) { EkranOP.Poruka(this, "Izaberite teretnicu."); return; }
            int? kand = TmpTeretnicaRucno.KandidatAgenta(prikazanoZaglavlje.Table.Columns.Contains("Napomena") ? Convert.ToString(prikazanoZaglavlje["Napomena"]) : null);
            int? grupaT = prikazanoZaglavlje.Table.Columns.Contains("Grupa") && !prikazanoZaglavlje.IsNull("Grupa") ? Convert.ToInt32(prikazanoZaglavlje["Grupa"]) : (int?)null;
            var stavke = tabela.DataSource as DataTable;
            int praznih = 0, ukupno = stavke?.Rows.Count ?? 0;
            if (stavke != null) foreach (DataRow s in stavke.Rows) if (s.IsNull("Neto") || Convert.ToDecimal(s["Neto"]) == 0m) praznih++;
            using (var f = new Form { Text = "Dodeli teretnicu " + ter + " poslu", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, Width = 760, Height = 220 })
            {
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(8) };
                var trazi = new TextBox { Width = 160 };
                var cbo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 560 };
                var cboGrupa = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
                cboGrupa.Items.AddRange(new object[] { "1 – dolazak / natovarena", "2 – odlazak / prazna kola" });
                cboGrupa.SelectedIndex = TmpTeretnicaRucno.PredlogGrupe(grupaT, ukupno, praznih) - 1;
                void Ucitaj()
                {
                    using (var c = Db.Open())
                    {
                        var dt = Db.Table(c, null, TmpTeretnicaRucno.SqlPosloviZaDodelu, "@q", trazi.Text.Trim(), "@kand", (object)kand ?? -1);
                        if (kand.HasValue) foreach (DataRow r in dt.Rows) if (Convert.ToInt32(r["ID"]) == kand.Value) r["Naziv"] = "★ predlog agenta · " + r["Naziv"];
                        cbo.DisplayMember = "Naziv"; cbo.ValueMember = "ID"; cbo.DataSource = dt;
                    }
                }
                var btnTrazi = new Button { Text = "Traži (ID / referenca)", AutoSize = true };
                btnTrazi.Click += (s, e) => EkranOP.Izvrsi(f, Ucitaj);
                var dodeli = new Button { Text = "Dodeli", DialogResult = DialogResult.OK, Width = 100 };
                var odustani = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Width = 100 };
                t.Controls.Add(new Label { Text = "Traži", AutoSize = true }); t.Controls.Add(trazi); t.Controls.Add(btnTrazi);
                t.Controls.Add(new Label { Text = "Posao", AutoSize = true }); t.Controls.Add(cbo); t.SetColumnSpan(cbo, 2);
                t.Controls.Add(new Label { Text = "Grupa", AutoSize = true }); t.Controls.Add(cboGrupa); t.Controls.Add(new Label());
                t.Controls.Add(new Label()); t.Controls.Add(dodeli); t.Controls.Add(odustani);
                f.Controls.Add(t); f.CancelButton = odustani;
                f.Load += (s, e) => EkranOP.Izvrsi(f, Ucitaj);
                if (f.ShowDialog(this) != DialogResult.OK || cbo.SelectedValue == null) return;
                int job = Convert.ToInt32(cbo.SelectedValue);
                int grupa = cboGrupa.SelectedIndex + 1;
                bool zameni = false;
                int postoji = 0;
                EkranOP.Izvrsi(this, () =>
                {
                    using (var c = Db.Open())
                        postoji = Convert.ToInt32(Db.Table(c, null, "SELECT COUNT(*) AS n FROM planiranje.tmpTeretnica WHERE JobID = @j AND Grupa = @g AND ISNULL(Zamenjena, 0) = 0 AND ID <> @t",
                            "@j", job, "@g", grupa, "@t", ter.Value).Rows[0]["n"]);
                });
                if (postoji > 0)
                {
                    var odg = MessageBox.Show(this, "Grupa " + grupa + " posla " + job + " već ima teretnicu (" + postoji + ").\n\nDa = zameni postojeću\nNe = dodaj uz postojeću\nOtkaži = odustani",
                        "Dodela teretnice", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (odg == DialogResult.Cancel) return;
                    zameni = odg == DialogResult.Yes;
                }
                string poruka = null;
                if (EkranOP.Izvrsi(this, () => { using (var c = Db.Open()) poruka = TmpTeretnicaRucno.DodeliPoslu(c, ter.Value, job, grupa, zameni, PlaniranjeDb.Korisnik); }))
                {
                    EkranOP.Poruka(this, poruka);
                    var _ = Osvezi();
                }
            }
        }
    }
}
