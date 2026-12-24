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

        // v3.8.2 (APP2, korisnik 24.12. 17:28): „Izmeni stavku“ otključava polja izabrane stavke na samoj formi (kao „Izmeni ručno“ na tmpJobs) → „Potvrdi izmene“ ili
        // „Odustani“. RB se ne menja; broj kola mora proći UIC kontrolnu cifru; bruto = neto + tara uz ±0,5 % (inače „sačuvaj ipak“); izmena je ručna (istorija RUCNO –
        // agent je ne prepisuje). Dok traje izmena, tabela, izbor teretnice i ostala dugmad su zaključani.
        private static readonly (string baza, string polje, string natpis)[] PoljaForme =
        {
            ("BrojKola", "Broj Kola", "Broj kola"), ("Serija", "Serija", "Serija"), ("BrojOsovina", "Br. osovina", "Br. osovina"), ("Duzina", "Dužina", "Dužina"),
            ("Tara", "Tara", "Tara"), ("Neto", "Neto", "Neto"), ("G", "G", "G"), ("P", "P", "P"), ("R", "R", "R"), ("RR", "RR", "RR"), ("VRNP", "VRNP", "NHM (VRNP)"),
            ("Otpravna", "OtpravnaID", "Otpravna"), ("Uputna", "UputnaID", "Uputna"), ("Izvozna", "IzvoznaID", "Izvozna"), ("Uvozna", "UvoznaID", "Uvozna"),
            ("Reon", "Reon", "Rejon"), ("Primedba", "Primedba", "Primedba"), ("RucKoc", "Ruč. koč", "Ruč. koč."), ("RID", "RID", "RID broj"), ("Dokument", "Dokument", "Dokument"),
        };
        private static readonly string[] BrojcanaPolja = { "BrojOsovina", "Duzina", "Tara", "Neto", "G", "P", "R", "RR", "RucKoc" };
        private static readonly CultureInfo Sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
        private readonly Button btnIzmeniStavku = new Button { Text = "Izmeni stavku" };
        private readonly Button btnPotvrdiStavku = new Button { Text = "Potvrdi izmene", Visible = false };
        private readonly Button btnOdustaniStavku = new Button { Text = "Odustani", Visible = false };
        private Control[] dugmadBezIzmene = new Control[0];
        private DataRow stavkaUIzmeni;

        private static string PrikazPolja(object v) => v == null || v == DBNull.Value ? "" : v is decimal d ? d.ToString("0.###", Sr) : Convert.ToString(v, Sr).Trim();
        private static decimal? BrojPolja(string s) { decimal d; return decimal.TryParse((s ?? "").Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, Sr, out d) || decimal.TryParse((s ?? "").Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out d) ? d : (decimal?)null; }

        private Control PoljeStavke(string kolona)
        {
            foreach (UredjivacReda u in PoljaStavke) { try { return u.Polje(kolona); } catch (System.Collections.Generic.KeyNotFoundException) { } }
            return null;
        }

        private void UrediStavku(bool da)
        {
            if (!da) stavkaUIzmeni = null;
            foreach (var (_, polje, _) in PoljaForme)
            {
                Control c = PoljeStavke(polje);
                if (c is TextBox t) t.ReadOnly = !da; else if (c != null) c.Enabled = da;
            }
            ((TextBox)PoljeStavke("Bruto")).ReadOnly = !da;
            btnIzmeniStavku.Visible = !da;
            btnPotvrdiStavku.Visible = btnOdustaniStavku.Visible = da;
            foreach (Control c in dugmadBezIzmene) c.Enabled = !da;
            tabela.Enabled = !da;
            cboTeretnica.Enabled = !da;
        }

        private void PocniIzmenuStavke()
        {
            DataRow izabrana = EkranOP.Izabran(tabela);
            if (izabrana == null || !izabrana.Table.Columns.Contains("ID")) { EkranOP.Poruka(this, "Izaberite stavku (kola) u tabeli „Stavke teretnice“."); return; }
            int id = Convert.ToInt32(izabrana["ID"]);
            DataRow r = null;
            if (!EkranOP.Izvrsi(this, () => { using (var c = Db.Open()) r = TmpTeretnicaRucno.UcitajStavku(c, id); })) return;
            if (r == null) { EkranOP.Poruka(this, "Stavka više ne postoji."); return; }
            // sveže vrednosti iz baze (agent je mogao da promeni stavku posle prikaza)
            foreach (var (baza, polje, _) in PoljaForme)
            {
                Control c = PoljeStavke(polje);
                if (c is TextBox t)
                {
                    t.MaxLength = TmpTeretnicaRucno.DuzinaTeksta.TryGetValue(baza, out var max) ? max : 32767;
                    t.Text = PrikazPolja(r[baza]);
                }
                else if (c is ComboBox k) { if (r[baza] == DBNull.Value) k.SelectedIndex = k.Items.Count > 0 ? 0 : -1; else k.SelectedValue = r[baza]; }
            }
            PoljeStavke("Bruto").Text = r["Tara"] is decimal ta && r["Neto"] is decimal ne ? (ta + ne).ToString("0.###", Sr) : "";
            stavkaUIzmeni = r;
            UrediStavku(true);
            PoljeStavke("Broj Kola").Focus();
        }

        private void PotvrdiIzmenuStavke()
        {
            DataRow r = stavkaUIzmeni;
            if (r == null) return;
            int id = Convert.ToInt32(r["ID"]);
            if (TmpTeretnicaRucno.IspravanBrojKola(PoljeStavke("Broj Kola").Text) == null) { EkranOP.Poruka(this, "Broj kola nije ispravan UIC broj (12 cifara, kontrolna cifra)."); return; }
            var nove = new System.Collections.Generic.Dictionary<string, object>();
            var spisak = new System.Collections.Generic.List<string>();
            decimal? bruto = BrojPolja(PoljeStavke("Bruto").Text);
            if (PoljeStavke("Bruto").Text.Trim().Length > 0 && !bruto.HasValue) { EkranOP.Poruka(this, "Polje „Bruto“ nije broj."); return; }
            foreach (var (baza, polje, natpis) in PoljaForme)
            {
                Control c = PoljeStavke(polje);
                object nova; string prikaz, bilo = PrikazPolja(r[baza]);
                if (c is ComboBox k)
                {
                    int? st = k.SelectedValue == null || k.SelectedValue == DBNull.Value ? (int?)null : Convert.ToInt32(k.SelectedValue);
                    if (!st.HasValue && k.Text.Trim().Length > 0) { EkranOP.Poruka(this, "Stanica „" + k.Text + "“ nije u šifarniku – izaberite je iz liste."); return; }
                    // šifra koje nema u šifarniku se ne vidi u listi – polje koje korisnik nije popunio ostaje kako je bilo
                    if (!st.HasValue && bilo.Length > 0 && !ImaStanicu(k, r[baza])) continue;
                    nova = st.HasValue ? (object)st.Value : null;
                    prikaz = st.HasValue ? k.GetItemText(k.SelectedItem) : "";
                    if (bilo.Length > 0) { string sifra = bilo; bilo = NazivStanice(k, r[baza]) ?? sifra; }
                    if (st.HasValue && r[baza] != DBNull.Value && Convert.ToInt32(r[baza]) == st.Value) prikaz = bilo;
                }
                else if (Array.IndexOf(BrojcanaPolja, baza) >= 0)
                {
                    var b = BrojPolja(c.Text);
                    if (c.Text.Trim().Length > 0 && !b.HasValue) { EkranOP.Poruka(this, "Polje „" + natpis + "“ nije broj."); return; }
                    // neto prazan, a uneti su bruto i tara – neto = bruto − tara
                    if (baza == "Neto" && !b.HasValue && bruto.HasValue && BrojPolja(PoljeStavke("Tara").Text).HasValue) b = bruto.Value - BrojPolja(PoljeStavke("Tara").Text).Value;
                    nova = b; prikaz = b.HasValue ? b.Value.ToString("0.###", Sr) : "";
                }
                else { nova = c.Text.Trim(); prikaz = c.Text.Trim(); }
                if (baza == "BrojKola" && TmpTeretnicaRucno.IspravanBrojKola(bilo) == TmpTeretnicaRucno.IspravanBrojKola(prikaz)) continue;
                if (bilo == prikaz) continue;
                nove[baza] = nova;
                spisak.Add(natpis + ": " + (bilo.Length == 0 ? "(prazno)" : bilo) + " → " + (prikaz.Length == 0 ? "(prazno)" : prikaz));
            }
            if (nove.Count == 0) { EkranOP.Poruka(this, "Nema izmena."); UrediStavku(false); IzabranaStavka(); return; }
            var tara = nove.ContainsKey("Tara") ? nove["Tara"] as decimal? : r["Tara"] as decimal?;
            var neto = nove.ContainsKey("Neto") ? nove["Neto"] as decimal? : r["Neto"] as decimal?;
            // bruto koji korisnik nije menjao prati novu taru i neto; proverava se samo uneti bruto
            var brutoPre = r["Tara"] is decimal t0 && r["Neto"] is decimal n0 ? t0 + n0 : (decimal?)null;
            var upoz = bruto == brutoPre && (nove.ContainsKey("Tara") || nove.ContainsKey("Neto")) ? null : TmpTeretnicaRucno.ProveraMasa(tara, neto, bruto);
            if (!EkranOP.Potvrdi(this, "Sačuvati izmene stavke RB " + PrikazPolja(r["RB"]) + " (" + PrikazPolja(r["BrojKola"]) + ")?\n\n" + string.Join("\n", spisak) + (upoz != null ? "\n\nUPOZORENJE: " + upoz + "\nSačuvati ipak?" : ""))) return;
            string poruka = null;
            if (!EkranOP.Izvrsi(this, () => { using (var c = Db.Open()) poruka = TmpTeretnicaRucno.IzmeniStavku(c, id, nove, PlaniranjeDb.Korisnik); })) return;
            UrediStavku(false);
            EkranOP.Poruka(this, poruka);
            var _x = PrikaziIIzaberi(id);
        }

        private static string NazivStanice(ComboBox k, object id)
        {
            var t = k.DataSource as DataTable;
            if (t == null) return null;
            foreach (DataRow r in t.Rows) if (!r.IsNull("ID") && Convert.ToInt32(r["ID"]) == Convert.ToInt32(id)) return Convert.ToString(r["Naziv"]);
            return null;
        }
        private static bool ImaStanicu(ComboBox k, object id) => id != DBNull.Value && NazivStanice(k, id) != null;

        // Posle potvrde ostaje izabran isti red; zbir teretnice je ponovo izračunat u Prikazi().
        private async System.Threading.Tasks.Task PrikaziIIzaberi(int stavkaId)
        {
            await Prikazi();
            foreach (DataGridViewRow red in tabela.Rows)
                if (red.DataBoundItem is DataRowView v && Convert.ToInt32(v["ID"]) == stavkaId)
                {
                    foreach (DataGridViewCell c in red.Cells) if (c.Visible) { tabela.CurrentCell = c; break; }
                    red.Selected = true;
                    break;
                }
            IzabranaStavka();
        }

        private void OdustaniOdStavke()
        {
            UrediStavku(false);
            IzabranaStavka();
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
