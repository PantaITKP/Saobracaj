using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Agenti_jobs;
using Saobracaj.Common.NT;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    // NT1 (D): „Kontrola dokumenata (NT)“ – pošiljke koje je agent CimProvera upisao u planiranje.tmpNT* (EX, fakture, NT, TCD) i razlike među njima.
    // Agent ništa ne ispravlja; forma samo prikazuje. Korisnik može: potvrditi pregled (sa napomenom), povezati pošiljku sa poslom ili ukloniti vezu (samo JobID).
    // Boja uvek ide uz reč (RAZLIKA / PROVERITI …). Bez tabela (OP_940) forma prikazuje poruku i ne pada.
    public partial class frmTmpNT : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmTmpNT";
        public bool Pravo { get; }

        private readonly DataGridView lista = EkranOP.NovaTabela("ID", "_Status", "_StanjeNT");
        private readonly DataGridView poredjenje = EkranOP.NovaTabela("ID", "_Ocena", "_DokF", "_StrF", "_DokE", "_StrE", "_DokN", "_StrN");
        private readonly DataGridView dokumenti = EkranOP.NovaTabela("ID", "PutanjaFajla");
        private readonly DateTimePicker dtOd = new DateTimePicker { Format = DateTimePickerFormat.Short, ShowCheckBox = true };
        private readonly DateTimePicker dtDo = new DateTimePicker { Format = DateTimePickerFormat.Short, ShowCheckBox = true };
        private readonly TextBox txtVoz = new TextBox();
        private readonly ComboBox cboStatus = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly CheckBox chkRazlike = new CheckBox { Text = "samo razlike", Checked = true, AutoSize = true };
        private readonly CheckBox chkBezPosla = new CheckBox { Text = "bez posla", AutoSize = true };
        private readonly TextBox txtTrazi = new TextBox();
        private readonly CheckBox chkZelene = new CheckBox { Text = "prikaži zelene redove", AutoSize = true };
        private readonly Label lblZelene = new Label { AutoSize = false };
        private readonly Label lblBroj = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };   // v3.8.2 (BN6)
        private readonly Label lblPosiljka = new Label { AutoSize = false };
        private readonly Button btnFaktura = EkranOP.Dugme("Faktura (PDF)", null);
        private readonly Button btnEx = EkranOP.Dugme("EX (PDF)", null);
        private readonly Button btnNt = EkranOP.Dugme("NT (PDF)", null);
        private readonly Button btnIspostave;
        private DataTable poslednjePoredjenje;
        private DataTable poslednjiDokumenti;
        private bool imaTabele;
        private int? prikazana;

        public frmTmpNT()
        {
            InitializeComponent();
            btnIspostave = EkranOP.Dugme("Carinske ispostave", (s, e) => OtvoriIspostave());
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        // Zahtev 006: kartica „CIM NT“ na modulu Priprema. Razlike = „samo razlike“ za sve datume; Danas = pošiljke izmenjene (primljene ili dopunjene) danas,
        // bez „samo razlike“. Isti parametri broje karticu (KarticeRepo.Priprema).
        internal frmTmpNT(Saobracaj.Planiranje.Pravila.FilterCimNT filter) : this()
        {
            if (filter == Saobracaj.Planiranje.Pravila.FilterCimNT.Razlike) { dtOd.Checked = false; dtDo.Checked = false; chkRazlike.Checked = true; }
            else if (filter == Saobracaj.Planiranje.Pravila.FilterCimNT.Danas)
            {
                dtOd.Value = DateTime.Today; dtOd.Checked = true;
                dtDo.Value = DateTime.Today; dtDo.Checked = true;
                chkRazlike.Checked = false;
            }
        }

        // ---------- izgled ----------

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Priprema / Porudžbine", "Kontrola dokumenata (NT) – agent CimProvera (EX, fakture, NT, TCD)", null,
                () => prikazana.HasValue ? "pošiljka #" + prikazana.Value : "");
            izgled.Mreza.MaxKolona = 2;
            dtOd.Value = DateTime.Today.AddDays(-30); dtOd.Checked = true;
            dtDo.Value = DateTime.Today; dtDo.Checked = false;
            cboStatus.Items.Add("(svi)");
            foreach (var s in TmpNtUpiti.Statusi) cboStatus.Items.Add(TmpNtUpiti.StatusRecima(s));
            cboStatus.SelectedIndex = 0;

            var filteri = new KarticaPolja("Pošiljke");
            filteri.Polje(new Label { Text = "Izmenjeno od" }, dtOd)
                .Polje(new Label { Text = "do" }, dtDo)
                .Polje(new Label { Text = "Voz" }, txtVoz)
                .Polje(new Label { Text = "Status" }, cboStatus)
                .Polje(new Label { Text = "Traži (jedinica, LRN, MRN, faktura, UID)" }, txtTrazi, siroko: true)
                .Polje(new Label { Text = "" }, chkRazlike)
                .Polje(new Label { Text = "" }, chkBezPosla);
            filteri.Dugmad(EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }), btnIspostave);

            var radnje = new KarticaPolja("Izabrana pošiljka");
            lblPosiljka.Height = Theme.Dp(60);
            radnje.Polje(new Label { Text = "" }, lblPosiljka, siroko: true);
            radnje.Dugmad(EkranOP.Dugme("Potvrdi pregled", (s, e) => PotvrdiPregled()),
                EkranOP.Dugme("Poveži sa poslom", (s, e) => PoveziSaPoslom()),
                EkranOP.Dugme("Ukloni vezu", (s, e) => UkloniVezu()),
                EkranOP.Dugme("Teretnica posla", (s, e) => OtvoriPosao()));
            izgled.Mreza.Dodaj(filteri);
            izgled.Mreza.Dodaj(radnje);

            foreach (var t in new[] { txtVoz, txtTrazi }) t.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; var _ = Osvezi(); } };
            chkRazlike.CheckedChanged += (s, e) => { var _ = Osvezi(); };
            chkBezPosla.CheckedChanged += (s, e) => { var _ = Osvezi(); };
            cboStatus.SelectedIndexChanged += (s, e) => { var _ = Osvezi(); };
            chkZelene.CheckedChanged += (s, e) => PrikaziPoredjenje();

            lista.Dock = DockStyle.Fill;
            lista.SelectionChanged += (s, e) => { var r = EkranOP.Izabran(lista); int? id = r == null ? (int?)null : Convert.ToInt32(r["ID"]); if (id != prikazana) { var _ = Prikazi(id); izgled.OsveziZaglavlje(); } };
            lista.CellFormatting += (s, e) => Oboji(lista, e, "_Status");
            lista.DataBindingComplete += (s, e) => { lista.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells; Formati(lista); };

            poredjenje.Dock = DockStyle.Fill;
            poredjenje.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            poredjenje.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            poredjenje.CellFormatting += (s, e) => Oboji(poredjenje, e, "_Ocena");
            poredjenje.SelectionChanged += (s, e) => DugmadStrana();
            poredjenje.DataBindingComplete += (s, e) => poredjenje.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
            btnFaktura.Click += (s, e) => OtvoriIzReda("_DokF", "_StrF");
            btnEx.Click += (s, e) => OtvoriIzReda("_DokE", "_StrE");
            btnNt.Click += (s, e) => OtvoriIzReda("_DokN", "_StrN");

            dokumenti.Dock = DockStyle.Fill;
            dokumenti.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OtvoriDokument(EkranOP.Izabran(dokumenti), null); };
            dokumenti.DataBindingComplete += (s, e) => { dokumenti.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells; Formati(dokumenti); };

            // poređenje: traka sa PDF dugmadima i prikazom zelenih
            var traka = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Theme.Dp(34), WrapContents = false, BackColor = Color.White, Padding = new Padding(Theme.Dp(4), Theme.Dp(4), 0, 0) };
            lblZelene.Width = Theme.Dp(320); lblZelene.Height = Theme.Dp(24); lblZelene.TextAlign = ContentAlignment.MiddleLeft;
            foreach (Control c in new Control[] { btnFaktura, btnEx, btnNt, chkZelene, lblZelene }) traka.Controls.Add(c);
            var strPoredjenje = new TabPage("Poređenje");
            strPoredjenje.Controls.Add(poredjenje);
            strPoredjenje.Controls.Add(traka);
            var strDokumenti = new TabPage("Dokumenti");
            var trakaDok = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Theme.Dp(34), BackColor = Color.White, Padding = new Padding(Theme.Dp(4), Theme.Dp(4), 0, 0) };
            trakaDok.Controls.Add(EkranOP.Dugme("Otvori dokument", (s, e) => OtvoriDokument(EkranOP.Izabran(dokumenti), null)));
            strDokumenti.Controls.Add(dokumenti);
            strDokumenti.Controls.Add(trakaDok);
            var detalj = new TabControl { Dock = DockStyle.Fill };
            detalj.TabPages.Add(strPoredjenje);
            detalj.TabPages.Add(strDokumenti);
            ThemeApplier.Apply(detalj);
            ThemeApplier.TabeviNovogIzgleda(detalj);

            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = Theme.Dp(260) };
            podela.Panel1.Controls.Add(lista);
            lblBroj.Dock = DockStyle.Top; lblBroj.Height = Theme.Dp(24); lblBroj.Padding = new Padding(Theme.Dp(6), 0, 0, 0); lblBroj.Font = Theme.Tekstualni(9f, true);
            podela.Panel1.Controls.Add(lblBroj);
            podela.Panel2.Controls.Add(detalj);

            Load += async (s, e) =>
            {
                await EkranOP.Ucitaj(this, () => ImaTabele(), ima =>
                {
                    imaTabele = ima;
                    if (!ima) { lblPosiljka.Text = "Tabele planiranje.tmpNT* ne postoje (OP_940) – forma nema šta da prikaže."; return; }
                    var _ = Osvezi();
                });
            };
            izgled.Zavrsi(podela, 1400, 900);
            DugmadStrana();
        }

        private static void Formati(DataGridView g)
        {
            foreach (DataGridViewColumn k in g.Columns)
            {
                if (k.ValueType == typeof(DateTime)) k.DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
                if (k.ValueType == typeof(decimal)) k.DefaultCellStyle.Format = k.Name == "Iznos" ? "N2" : "N3";
            }
        }

        private static readonly Color Crveno = Color.FromArgb(255, 205, 205), Zuto = Color.FromArgb(255, 241, 186), Zeleno = Color.FromArgb(214, 240, 214), Sivo = Color.FromArgb(233, 233, 233);

        private static void Oboji(DataGridView g, DataGridViewCellFormattingEventArgs e, string kolona)
        {
            if (e.RowIndex < 0) return;
            var r = (g.Rows[e.RowIndex].DataBoundItem as DataRowView)?.Row;
            if (r == null || !r.Table.Columns.Contains(kolona) || r.IsNull(kolona)) return;
            switch (Convert.ToString(r[kolona]))
            {
                case "CRVENO": case "RAZLIKA": e.CellStyle.BackColor = Crveno; break;
                case "ZUTO": case "PROVERITI": e.CellStyle.BackColor = Zuto; break;
                case "ZELENO": case "SLAZE_SE": e.CellStyle.BackColor = Zeleno; break;
                case "SIVO": case "CEKA_DOKUMENTA": e.CellStyle.BackColor = Sivo; break;
            }
        }

        // ---------- čitanje ----------

        private static bool ImaTabele()
        {
            using (var c = Db.Open())
                return Db.Table(c, null, TmpNtUpiti.SqlImaTabele).Rows[0]["d"] != DBNull.Value;
        }

        private async Task Osvezi()
        {
            if (!imaTabele) return;
            int? bila = prikazana;
            object od = dtOd.Checked ? (object)dtOd.Value.Date : DBNull.Value;
            object @do = dtDo.Checked ? (object)dtDo.Value.Date : DBNull.Value;
            string voz = txtVoz.Text.Trim(), trazi = txtTrazi.Text.Trim();
            string status = cboStatus.SelectedIndex <= 0 ? "" : TmpNtUpiti.Statusi[cboStatus.SelectedIndex - 1];
            bool razlike = chkRazlike.Checked, bez = chkBezPosla.Checked;
            await EkranOP.Ucitaj(this, () =>
            {
                DataTable t; int novih = 0; var poStatusu = new Dictionary<string, int>();
                using (var c = Db.Open())
                {
                    t = Db.Table(c, null, TmpNtUpiti.Lista, "@Od", od, "@Do", @do, "@Voz", voz, "@Status", status, "@SamoRazlike", razlike, "@BezPosla", bez, "@Trazi", trazi);
                    foreach (DataRow r in Db.Table(c, null, TmpNtUpiti.BrojPoStatusu, "@Od", od, "@Do", @do, "@Voz", voz, "@Status", status, "@SamoRazlike", false, "@BezPosla", bez, "@Trazi", trazi).Rows)
                        poStatusu[Convert.ToString(r["s"])] = Convert.ToInt32(r["n"]);
                    if (Db.Table(c, null, TmpNtUpiti.SqlImaIspostave).Rows[0]["d"] != DBNull.Value)
                        novih = Convert.ToInt32(Db.Table(c, null, TmpNtUpiti.BrojNovihIspostava).Rows[0]["n"]);
                }
                foreach (DataRow r in t.Rows)
                {
                    r["Status"] = TmpNtUpiti.StatusRecima(Convert.ToString(r["_Status"]));
                    r["NT"] = TmpNtUpiti.StanjeNtRecima(Convert.ToString(r["_StanjeNT"]));
                }
                return Tuple.Create(t, novih, TmpNtUpiti.TekstBroja(t.Rows.Count, poStatusu));
            }, x =>
            {
                btnIspostave.Text = x.Item2 > 0 ? "Carinske ispostave (" + x.Item2 + " novih)" : "Carinske ispostave";
                lista.DataSource = x.Item1;
                lblBroj.Text = x.Item3;
                if (x.Item1.Rows.Count == 0) { prikazana = null; poredjenje.DataSource = null; dokumenti.DataSource = null; lblPosiljka.Text = "Nema pošiljki za izabrane uslove" + (razlike ? " (uključeno „samo razlike“)." : "."); return; }
                if (bila.HasValue)
                    foreach (DataGridViewRow gr in lista.Rows)
                        if (gr.DataBoundItem is DataRowView v && Convert.ToInt32(v.Row["ID"]) == bila.Value) { gr.Selected = true; lista.CurrentCell = gr.Cells[lista.Columns.Cast<DataGridViewColumn>().First(k => k.Visible).Index]; break; }
            });
        }

        private async Task Prikazi(int? id)
        {
            prikazana = id;
            if (!id.HasValue) { poredjenje.DataSource = null; dokumenti.DataSource = null; lblPosiljka.Text = ""; return; }
            int p = id.Value;
            await EkranOP.Ucitaj(this, () =>
            {
                using (var c = Db.Open())
                {
                    var por = Db.Table(c, null, TmpNtUpiti.Poredjenje, "@id", p);
                    foreach (DataRow r in por.Rows) r["Ocena"] = TmpNtUpiti.OcenaRecima(Convert.ToString(r["_Ocena"]));
                    bool imaPutanju = Db.Table(c, null, "SELECT COL_LENGTH(N'planiranje.tmpDokument', N'PutanjaFajla') AS d").Rows[0]["d"] != DBNull.Value;
                    var dok = Db.Table(c, null, string.Format(TmpNtUpiti.DokumentiFormat, imaPutanju ? TmpNtUpiti.PutanjaIzraz : "CAST(NULL AS nvarchar(500))"), "@id", p);
                    return Tuple.Create(por, dok);
                }
            }, x =>
            {
                if (prikazana != p) return;
                poslednjePoredjenje = x.Item1; poslednjiDokumenti = x.Item2;
                dokumenti.DataSource = x.Item2;
                PrikaziPoredjenje();
                var r = EkranOP.Izabran(lista);
                lblPosiljka.Text = r == null ? "" : "#" + p + " · " + r["Status"] + " · " + r["NT"] + " · jedinica " + r["Jedinica"] + " · voz " + r["Voz"]
                    + (r.IsNull("Posao") ? " · bez posla" : " · posao " + r["Posao"] + " (" + r["Veza"] + ")")
                    + (r.IsNull("Pregledano") ? "" : "\nPregledao " + r["Pregledao"] + " " + Convert.ToDateTime(r["Pregledano"]).ToString("dd.MM.yyyy HH:mm") + (Convert.ToString(r["Posle pregleda"]).Length > 0 ? " – PROMENJENO POSLE PREGLEDA" : ""));
            });
        }

        private void PrikaziPoredjenje()
        {
            var t = poslednjePoredjenje;
            if (t == null) { poredjenje.DataSource = null; lblZelene.Text = ""; return; }
            int zelenih = t.Rows.Cast<DataRow>().Count(r => Convert.ToString(r["_Ocena"]) == "ZELENO");
            var v = new DataView(t) { RowFilter = chkZelene.Checked ? "" : "_Ocena <> 'ZELENO'" };
            poredjenje.DataSource = v;
            lblZelene.Text = zelenih == 0 ? "" : chkZelene.Checked ? zelenih + " zelenih redova (slaže se) prikazano" : zelenih + " zelenih redova (slaže se) – skriveno";
            DugmadStrana();
        }

        // ---------- PDF sa brojem strane ----------

        private void DugmadStrana()
        {
            var r = poredjenje.DataSource == null ? null : EkranOP.Izabran(poredjenje);
            Postavi(btnFaktura, "Faktura", r, "_DokF", "_StrF");
            Postavi(btnEx, "EX", r, "_DokE", "_StrE");
            Postavi(btnNt, "NT", r, "_DokN", "_StrN");
        }

        private static void Postavi(Button b, string naziv, DataRow r, string dok, string str)
        {
            bool ima = r != null && !r.IsNull(dok);
            b.Enabled = ima;
            b.Text = naziv + (ima && !r.IsNull(str) ? " (PDF, str. " + r[str] + ")" : " (PDF)");
            b.AutoSize = true;
        }

        private void OtvoriIzReda(string dok, string str)
        {
            var r = EkranOP.Izabran(poredjenje);
            if (r == null || r.IsNull(dok)) { EkranOP.Poruka(this, "Izaberite red poređenja koji ima taj dokument."); return; }
            int id = Convert.ToInt32(r[dok]);
            var d = poslednjiDokumenti?.Rows.Cast<DataRow>().FirstOrDefault(x => Convert.ToInt32(x["ID"]) == id);
            OtvoriDokument(d, r.IsNull(str) ? (int?)null : Convert.ToInt32(r[str]));
        }

        private void OtvoriDokument(DataRow d, int? strana)
        {
            if (d == null) { EkranOP.Poruka(this, "Izaberite dokument."); return; }
            string put = d.IsNull("PutanjaFajla") ? null : Convert.ToString(d["PutanjaFajla"]);
            if (string.IsNullOrEmpty(put)) { EkranOP.Poruka(this, "Fajl „" + d["Fajl"] + "“ nije sačuvan u folderu posla agenta (pošiljka je popunjena iz arhive ili prilog nije sačuvan). UID maila: " + d["UID"] + "."); return; }
            if (strana.HasValue) EkranOP.Poruka(this, "Otvara se „" + d["Fajl"] + "“ – podatak je na strani " + strana.Value + ".");
            frmTmpJobs.OtvoriFajl(this, put);
        }

        // ---------- radnje korisnika (samo planiranje.tmpNTPosiljka) ----------

        private void PotvrdiPregled()
        {
            if (!prikazana.HasValue) { EkranOP.Poruka(this, "Izaberite pošiljku."); return; }
            string napomena = Unos("Potvrdi pregled", "Napomena pregleda (nije obavezna):", "");
            if (napomena == null) return;
            int id = prikazana.Value;
            if (!EkranOP.Izvrsi(this, () =>
            {
                using (var c = Db.Open())
                using (var cmd = Db.Command(c, null, TmpNtUpiti.PotvrdiPregled, "@k", PlaniranjeDb.Korisnik, "@n", napomena.Length == 0 ? null : (napomena.Length > 1000 ? napomena.Substring(0, 1000) : napomena), "@id", id))
                    cmd.ExecuteNonQuery();
            })) return;
            var _ = Osvezi();
        }

        private void PoveziSaPoslom()
        {
            if (!prikazana.HasValue) { EkranOP.Poruka(this, "Izaberite pošiljku."); return; }
            string s = Unos("Poveži sa poslom", "Broj posla (planiranje.tmpJobs.ID):", "");
            if (s == null) return;
            if (!int.TryParse(s.Trim(), out int job) || job <= 0) { EkranOP.Poruka(this, "Broj posla nije ispravan."); return; }
            int id = prikazana.Value;
            bool postoji = false;
            if (!EkranOP.Izvrsi(this, () =>
            {
                using (var c = Db.Open())
                {
                    postoji = Convert.ToInt32(Db.Table(c, null, TmpNtUpiti.PostojiPosao, "@j", job).Rows[0]["n"]) > 0;
                    if (postoji) using (var cmd = Db.Command(c, null, TmpNtUpiti.PoveziSaPoslom, "@j", job, "@id", id)) cmd.ExecuteNonQuery();
                }
            })) return;
            if (!postoji) { EkranOP.Poruka(this, "Posao " + job + " ne postoji."); return; }
            var _ = Osvezi();
        }

        private void UkloniVezu()
        {
            if (!prikazana.HasValue) { EkranOP.Poruka(this, "Izaberite pošiljku."); return; }
            if (!EkranOP.Potvrdi(this, "Ukloniti vezu pošiljke #" + prikazana.Value + " sa poslom? (Posao se ne menja.)")) return;
            int id = prikazana.Value;
            if (!EkranOP.Izvrsi(this, () => { using (var c = Db.Open()) using (var cmd = Db.Command(c, null, TmpNtUpiti.UkloniVezu, "@id", id)) cmd.ExecuteNonQuery(); })) return;
            var _ = Osvezi();
        }

        private void OtvoriPosao()
        {
            var r = EkranOP.Izabran(lista);
            if (r == null || r.IsNull("Posao")) { EkranOP.Poruka(this, "Pošiljka nije povezana sa poslom."); return; }
            var forma = new frmTmpTeretnica(Convert.ToInt32(r["Posao"]));
            if (forma.Pravo) forma.Show(this); else forma.Dispose();
        }

        private void OtvoriIspostave()
        {
            var forma = new frmOPCarinskeIspostave();
            if (!forma.Pravo) { forma.Dispose(); return; }
            forma.FormClosed += (s, e) => { var _ = Osvezi(); };
            forma.Show(this);
        }

        internal static string Unos(string naslov, string tekst, string pocetno, IWin32Window vlasnik = null)
        {
            using (var f = new Form { Text = naslov, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ClientSize = new Size(Theme.Dp(460), Theme.Dp(150)) })
            {
                var l = new Label { Text = tekst, Left = Theme.Dp(12), Top = Theme.Dp(12), Width = Theme.Dp(436), Height = Theme.Dp(20) };
                var t = new TextBox { Text = pocetno, Left = Theme.Dp(12), Top = Theme.Dp(36), Width = Theme.Dp(436), Height = Theme.Dp(60), Multiline = true };
                var ok = new Button { Text = "U redu", DialogResult = DialogResult.OK, Left = Theme.Dp(280), Top = Theme.Dp(108), Width = Theme.Dp(80) };
                var odustani = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Left = Theme.Dp(368), Top = Theme.Dp(108), Width = Theme.Dp(80) };
                f.Controls.AddRange(new Control[] { l, t, ok, odustani });
                f.AcceptButton = ok; f.CancelButton = odustani;
                return f.ShowDialog(vlasnik) == DialogResult.OK ? t.Text.Trim() : null;
            }
        }
    }
}
