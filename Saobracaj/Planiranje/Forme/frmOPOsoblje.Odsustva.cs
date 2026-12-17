using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    // Panel „Odsustva“ izabranog radnika na tabu Osobe (KP-26-12-10-Turnusi odsustva, OP_064): isti izgled kao „Premeštaj i teren po periodu“.
    // Lista: ručna odsustva (menjaju se) i kadrovska evidencija (bolovanje, godišnji – samo čitanje). Novo / Sačuvaj / Obriši (uz potvrdu i istoriju)
    // odmah preračunavaju plan turnusa radnika od danas (OdsustvoTok).
    public partial class frmOPOsoblje
    {
        private Panel panelOdsustva;
        private Splitter splitOdsustva;
        private readonly DataGridView tabOdsustvaRadnika = EkranOP.NovaTabela("IzvorID");
        private readonly KarticaPolja kartOdsustva = new KarticaPolja("Odsustva (izabrani radnik)");
        private readonly ComboBox cbVrstaOdsustva = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        private readonly DateTimePicker dtOdsustvoOd = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Width = 110 };
        private readonly DateTimePicker dtOdsustvoDo = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Width = 110 };
        private readonly CheckBox cekDeoDana = new CheckBox { Text = "Lekarski u delu dana", AutoSize = true };
        private readonly DateTimePicker dtOdsustvoOdSat = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = 70 };
        private readonly DateTimePicker dtOdsustvoDoSat = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = 70 };
        private readonly TextBox txtOdsustvoNapomena = new TextBox { Width = 320, MaxLength = 500 };
        private readonly Label lblOdsustva = new Label { AutoSize = true };
        private Button btnSacuvajOdsustvo, btnObrisiOdsustvo;
        private int? odsustvaOsoba;
        private string odsustvaNaziv;
        private List<OdsustvoRadnika> odsustvaLista = new List<OdsustvoRadnika>();
        private OdsustvoRadnika izabranoOdsustvo;      // null = novo
        private bool punimOdsustva;
        private string napomenaVeze;                  // 011: poslednja ispravna napomena vezanog reda („Zahtev #N …“)

        private void NapraviPanelOdsustva(TabPage strana)
        {
            cbVrstaOdsustva.Items.AddRange(OdsustvoTok.Kodovi.Select(OdsustvoTok.NazivVrste).Cast<object>().ToArray());
            cbVrstaOdsustva.SelectedIndex = 0;
            dtOdsustvoOdSat.Value = DateTime.Today.AddHours(9);
            dtOdsustvoDoSat.Value = DateTime.Today.AddHours(11);
            kartOdsustva.Polje(new Label { Text = "Vrsta" }, cbVrstaOdsustva);
            kartOdsustva.Polje(new Label { Text = "Od" }, dtOdsustvoOd);
            kartOdsustva.Polje(new Label { Text = "Do (uključivo)" }, dtOdsustvoDo);
            kartOdsustva.Cekiranja(cekDeoDana);
            kartOdsustva.Polje(new Label { Text = "Pregled od" }, dtOdsustvoOdSat);
            kartOdsustva.Polje(new Label { Text = "Pregled do" }, dtOdsustvoDoSat);
            kartOdsustva.Polje(new Label { Text = "Napomena" }, txtOdsustvoNapomena, siroko: true);
            btnSacuvajOdsustvo = EkranOP.Dugme("Sačuvaj", (s, e) => { var _ = SacuvajOdsustvoRadnika(); });
            btnObrisiOdsustvo = EkranOP.Dugme("Obriši", (s, e) => { var _ = ObrisiOdsustvoRadnika(); });
            kartOdsustva.Dugmad(
                EkranOP.Dugme("Novo", (s, e) => NovoOdsustvo()),
                btnSacuvajOdsustvo,
                btnObrisiOdsustvo,
                EkranOP.Dugme("Zatvori", (s, e) => SakrijOdsustva()));
            kartOdsustva.Tekst(lblOdsustva);
            kartOdsustva.Tekst(new Label { Text = "Vrste: godišnji (GO), slobodan dan (SD), lekarski pregled (LP – ceo dan, ili u delu dana: smena koja se preklapa ± " +
                                                   TurnusPlan.LekarskiRezervaSati + " h se ne planira), bolovanje (BO), ostalo (OS). Čuvanje i brisanje odmah preračunavaju plan turnusa od danas; " +
                                                   "ručno menjani dani se označavaju tek posle potvrde. Odsustva iz kadrovske evidencije (bolovanje, godišnji) se ovde samo prikazuju." });
            tabOdsustvaRadnika.Dock = DockStyle.Fill;
            tabOdsustvaRadnika.SelectionChanged += (s, e) => { if (!punimOdsustva) IzaberiOdsustvo(); };
            cbVrstaOdsustva.SelectedIndexChanged += (s, e) => OsveziPoljaOdsustva();
            dtOdsustvoOd.ValueChanged += (s, e) => { if (dtOdsustvoDo.Value.Date < dtOdsustvoOd.Value.Date) dtOdsustvoDo.Value = dtOdsustvoOd.Value.Date; OsveziPoljaOdsustva(); };
            dtOdsustvoDo.ValueChanged += (s, e) => OsveziPoljaOdsustva();
            cekDeoDana.CheckedChanged += (s, e) => OsveziPoljaOdsustva();
            txtOdsustvoNapomena.TextChanged += (s, e) => CuvajPrefiksVeze();

            var p = new Panel { Dock = DockStyle.Bottom, Height = Theme.Dp(300), Visible = false };
            panelOdsustva = p;
            p.Controls.Add(tabOdsustvaRadnika);
            kartOdsustva.Dock = DockStyle.Top;
            p.Controls.Add(kartOdsustva);
            p.Resize += (s, e) => { if (p.ClientSize.Width > 0) kartOdsustva.Height = kartOdsustva.Rasporedi(p.ClientSize.Width); };
            splitOdsustva = new Splitter { Dock = DockStyle.Bottom, Height = Theme.Dp(4), Visible = false };
            strana.Controls.Add(splitOdsustva);
            strana.Controls.Add(p);
            // Promena radnika dok je panel otvoren: panel prikazuje odsustva novog radnika.
            tabOsoblje.SelectionChanged += (s, e) =>
            {
                if (panelOdsustva.Visible && !filtriram && IzabranaOsoba.HasValue && IzabranaOsoba != odsustvaOsoba) BeginInvoke((Action)(() => { var _ = OtvoriOdsustva(); }));
            };
        }

        // Dugme „Odsustva“ na tabu Osobe.
        private async Task OtvoriOdsustva()
        {
            DataRow r = EkranOP.Izabran(tabOsoblje);
            if (r == null) { EkranOP.Poruka(this, "Izaberite radnika u tabeli."); return; }
            if (!OsobljeRepo.ImaOdsustvaPlana) { EkranOP.Poruka(this, TurnusPlanRepo.PorukaSemaOdsustva); return; }
            if (panelPeriod.Visible) OtkaziPeriod();
            odsustvaOsoba = Convert.ToInt32(r["DeSifra"]);
            odsustvaNaziv = Convert.ToString(r["Naziv"]);
            splitOdsustva.Visible = panelOdsustva.Visible = true;
            if (panelOdsustva.ClientSize.Width > 0) kartOdsustva.Height = kartOdsustva.Rasporedi(panelOdsustva.ClientSize.Width);
            await UcitajOdsustva(null);
        }

        private void SakrijOdsustva()
        {
            splitOdsustva.Visible = panelOdsustva.Visible = false;
            odsustvaOsoba = null;
        }

        private async Task UcitajOdsustva(int? izaberiId)
        {
            int? d = odsustvaOsoba;
            if (!d.HasValue) return;
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.OdsustvaRadnika(d.Value), l =>
            {
                if (odsustvaOsoba != d) return;
                odsustvaLista = l;
                var t = new DataTable();
                t.Columns.Add("IzvorID", typeof(int));
                t.Columns.Add("Vrsta", typeof(string));
                t.Columns.Add("Od", typeof(DateTime));
                t.Columns.Add("Do", typeof(DateTime));
                t.Columns.Add("Vreme", typeof(string));
                t.Columns.Add("Napomena", typeof(string));
                t.Columns.Add("Izvor", typeof(string));
                foreach (OdsustvoRadnika o in l)
                    // OP_065: zahtev koji nije odobren se vidi („Zahtevano: …“), ali ne blokira smenu.
                {
                    // 011: red vezan za zahtev („Zahtev #N“) – menja se samo odlukom o zahtevu; upozorenje kada ga godišnji iz kadrovske pokriva delimično.
                    int? veza = o.Izvor == "PLANIRANJE" ? TurnusPlanRepo.ZahtevIzNapomene(o.Napomena) : null;
                    string upozorenje = TurnusPlanRepo.UpozorenjeDelimicnogGodisnjeg(o, l);
                    t.Rows.Add(o.Izvor == "PLANIRANJE" ? o.IzvorID : -1 - t.Rows.Count,
                               o.Potvrdjeno ? TurnusPlan.NazivOdsustva(o.Kod) : TurnusPlan.TekstZahteva(o) + " – ne blokira (čeka odobrenje)", o.Od, o.Do,
                               o.OdVreme.HasValue ? o.OdVreme.Value.ToString(@"hh\:mm") + "–" + o.DoVreme.Value.ToString(@"hh\:mm") : "",
                               o.Napomena,
                               (veza.HasValue ? "zahtev #" + veza + " – menja se odlukom o zahtevu"
                                : o.Izvor == "PLANIRANJE" ? "planiranje" : o.Izvor == "ZAHTEV" ? "mobilni zahtev – samo čitanje" : "kadrovska (" + o.Izvor.ToLowerInvariant() + ") – samo čitanje") +
                               (upozorenje == null ? "" : " · UPOZORENJE: " + upozorenje));
                }
                punimOdsustva = true;
                try
                {
                    tabOdsustvaRadnika.DataSource = t;
                    foreach (string k in new[] { "Od", "Do" }) if (tabOdsustvaRadnika.Columns.Contains(k)) tabOdsustvaRadnika.Columns[k].DefaultCellStyle.Format = "dd.MM.yyyy";
                    tabOdsustvaRadnika.ClearSelection();
                    for (int i = 0; i < l.Count && i < tabOdsustvaRadnika.Rows.Count; i++)
                    {
                        if (!l[i].Potvrdjeno) tabOdsustvaRadnika.Rows[i].DefaultCellStyle.ForeColor = Color.FromArgb(120, 120, 120);
                        if (TurnusPlanRepo.UpozorenjeDelimicnogGodisnjeg(l[i], l) != null) tabOdsustvaRadnika.Rows[i].DefaultCellStyle.BackColor = PlanTurnusaPanel.BojaIstice;
                    }
                    if (izaberiId.HasValue)
                        foreach (DataGridViewRow g in tabOdsustvaRadnika.Rows)
                            if (Convert.ToInt32(g.Cells["IzvorID"].Value) == izaberiId.Value) { g.Selected = true; tabOdsustvaRadnika.CurrentCell = g.Cells["Vrsta"]; }
                }
                finally { punimOdsustva = false; }
                if (izaberiId.HasValue) IzaberiOdsustvo(); else NovoOdsustvo();
            });
        }

        private void IzaberiOdsustvo()
        {
            DataRow r = EkranOP.Izabran(tabOdsustvaRadnika);
            if (r == null) return;
            int i = r.Table.Rows.IndexOf(r);
            if (i < 0 || i >= odsustvaLista.Count) return;
            OdsustvoRadnika o = odsustvaLista[i];
            izabranoOdsustvo = o;
            cbVrstaOdsustva.SelectedIndex = Math.Max(0, Array.IndexOf(OdsustvoTok.Kodovi, o.Kod));
            dtOdsustvoOd.Value = o.Od;
            dtOdsustvoDo.Value = o.Do;
            cekDeoDana.Checked = o.OdVreme.HasValue;
            if (o.OdVreme.HasValue) { dtOdsustvoOdSat.Value = DateTime.Today + o.OdVreme.Value; dtOdsustvoDoSat.Value = DateTime.Today + o.DoVreme.Value; }
            napomenaVeze = null;
            txtOdsustvoNapomena.Text = o.Napomena ?? "";
            napomenaVeze = VezaIzabranog().HasValue ? txtOdsustvoNapomena.Text : null;
            OsveziPoljaOdsustva();
        }

        // 011: zahtev za koji je izabran red vezan (null = nije vezan ili nije izabran).
        private int? VezaIzabranog()
        {
            return izabranoOdsustvo != null && izabranoOdsustvo.Izvor == "PLANIRANJE" ? TurnusPlanRepo.ZahtevIzNapomene(izabranoOdsustvo.Napomena) : null;
        }

        // 011 (pitanje 4): „Zahtev #N“ na početku napomene vezanog reda je zaključan – planer dopisuje tekst iza (razmak se dodaje sam);
        // izmena koja kvari početak se vraća.
        private void CuvajPrefiksVeze()
        {
            int? veza = VezaIzabranog();
            if (!veza.HasValue || napomenaVeze == null) return;
            string p = TurnusPlanRepo.NapomenaZahteva(veza.Value), t = txtOdsustvoNapomena.Text;
            if (t.StartsWith(p, StringComparison.Ordinal) && t.Length > p.Length && t[p.Length] != ' ')
            {
                int k = txtOdsustvoNapomena.SelectionStart;
                txtOdsustvoNapomena.Text = p + " " + t.Substring(p.Length);
                txtOdsustvoNapomena.SelectionStart = k + 1;
                return;
            }
            if (t == p || t.StartsWith(p + " ", StringComparison.Ordinal)) { napomenaVeze = t; return; }
            int poz = Math.Min(txtOdsustvoNapomena.SelectionStart, napomenaVeze.Length);
            txtOdsustvoNapomena.Text = napomenaVeze;
            txtOdsustvoNapomena.SelectionStart = Math.Max(poz, p.Length);
        }

        private void NovoOdsustvo()
        {
            izabranoOdsustvo = null;
            napomenaVeze = null;
            punimOdsustva = true;
            try { tabOdsustvaRadnika.ClearSelection(); } finally { punimOdsustva = false; }
            cbVrstaOdsustva.SelectedIndex = 0;
            dtOdsustvoOd.Value = dtOdsustvoDo.Value = DateTime.Today;
            cekDeoDana.Checked = false;
            txtOdsustvoNapomena.Text = "";
            OsveziPoljaOdsustva();
        }

        // Polja: kadrovska evidencija samo čitanje; vreme samo za lekarski jednog dana.
        private void OsveziPoljaOdsustva()
        {
            bool menja = izabranoOdsustvo == null || izabranoOdsustvo.Izvor == "PLANIRANJE";
            int? veza = VezaIzabranog();       // 011: vezan za zahtev – samo napomena (iza „Zahtev #N“)
            foreach (Control c in new Control[] { cbVrstaOdsustva, dtOdsustvoOd, dtOdsustvoDo }) c.Enabled = menja && !veza.HasValue;
            txtOdsustvoNapomena.Enabled = menja;
            bool lp = OdsustvoTok.Kodovi[Math.Max(0, cbVrstaOdsustva.SelectedIndex)] == "LP" && dtOdsustvoOd.Value.Date == dtOdsustvoDo.Value.Date;
            if (!lp && cekDeoDana.Checked && !veza.HasValue) cekDeoDana.Checked = false;
            cekDeoDana.Enabled = menja && lp && !veza.HasValue;
            dtOdsustvoOdSat.Enabled = dtOdsustvoDoSat.Enabled = menja && cekDeoDana.Checked && !veza.HasValue;
            if (btnSacuvajOdsustvo != null) btnSacuvajOdsustvo.Enabled = menja;
            if (btnObrisiOdsustvo != null) btnObrisiOdsustvo.Enabled = izabranoOdsustvo != null && izabranoOdsustvo.Izvor == "PLANIRANJE" && !veza.HasValue;
            string upozorenja = string.Join("; ", odsustvaLista.Select(o => TurnusPlanRepo.UpozorenjeDelimicnogGodisnjeg(o, odsustvaLista)).Where(x => x != null).ToArray());
            lblOdsustva.Text = (odsustvaNaziv ?? "") + ": " +
                (izabranoOdsustvo == null ? "novo odsustvo (unesite vrstu i period, pa Sačuvaj)."
                 : veza.HasValue ? TurnusPlanRepo.PorukaVezanogOdsustva(veza.Value) + " Napomena se može dopuniti iza „" + TurnusPlanRepo.NapomenaZahteva(veza.Value) + "“."
                 : izabranoOdsustvo.Izvor == "PLANIRANJE" ? "izmena odsustva " + OdsustvoTok.Period(izabranoOdsustvo) + "."
                 : "odsustvo iz kadrovske evidencije – samo čitanje (menja se u kadrovskoj).") +
                (upozorenja.Length > 0 ? "\nUPOZORENJE: " + upozorenja + " (prikazuju se i zahtev i godišnji; nijedan odobren dan se ne gubi)." : "");
        }

        private async Task SacuvajOdsustvoRadnika()
        {
            if (!odsustvaOsoba.HasValue) return;
            var u = new OdsustvoTok.Unos
            {
                Kod = OdsustvoTok.Kodovi[Math.Max(0, cbVrstaOdsustva.SelectedIndex)], Od = dtOdsustvoOd.Value.Date, Do = dtOdsustvoDo.Value.Date,
                Napomena = string.IsNullOrWhiteSpace(txtOdsustvoNapomena.Text) ? null : txtOdsustvoNapomena.Text.Trim()
            };
            if (cekDeoDana.Checked)
            {
                u.OdVreme = new TimeSpan(dtOdsustvoOdSat.Value.Hour, dtOdsustvoOdSat.Value.Minute, 0);
                u.DoVreme = new TimeSpan(dtOdsustvoDoSat.Value.Hour, dtOdsustvoDoSat.Value.Minute, 0);
            }
            // Brza provera pre baze (preklapanje proverava i repo, sa kadrovskom evidencijom).
            string greska = TurnusPlan.ProveriOdsustvo(u.Kod, u.Od, u.Do, u.OdVreme, u.DoVreme, odsustvaLista,
                                                       izabranoOdsustvo == null ? (int?)null : izabranoOdsustvo.IzvorID);
            if (greska != null) { EkranOP.Poruka(this, greska); return; }
            int? id = izabranoOdsustvo == null ? (int?)null : izabranoOdsustvo.IzvorID;
            if (!await OdsustvoTok.Sacuvaj(this, id, odsustvaOsoba.Value, odsustvaNaziv, u, null, null, TurnusPlan.UlogaPlaner)) return;
            await PosleOdsustvaOsoblje(id);
        }

        private async Task ObrisiOdsustvoRadnika()
        {
            if (!odsustvaOsoba.HasValue || izabranoOdsustvo == null) return;
            if (!await OdsustvoTok.Obrisi(this, izabranoOdsustvo, odsustvaNaziv, TurnusPlan.UlogaPlaner)) return;
            await PosleOdsustvaOsoblje(null);
        }

        // Posle upisa: lista panela i kolone Smena danas / sutra (tab Osobe se osvežava samo bez nesačuvanih izmena).
        private async Task PosleOdsustvaOsoblje(int? id)
        {
            await UcitajOdsustva(id);
            if (IzmenjeniRedovi().Count == 0) await Osvezi();
        }

        // Tab „Odsustva“ i forma Dostupnost: razlog određuje vrstu (OP_RazlogOdsustva.Vrsta).
        internal static string KodZaVrstu(string vrsta)
        {
            switch ((vrsta ?? "").Trim().ToUpperInvariant())
            {
                case "GODISNJI": return "GO";
                case "SLOBODAN": return "SD";
                case "LEKARSKI": return "LP";
                case "BOLOVANJE": return "BO";
                default: return "OS";
            }
        }

        // Boja reda za lekarski pregled (ćelija Radnik): crveno istekao, narandžasto ističe u 30 dana.
        private static void BojaLekarskog(DataRow red, DataGridViewCellStyle stil)
        {
            if (!red.Table.Columns.Contains("LekarskiIstek") || red.IsNull("LekarskiIstek")) return;
            int dana = (Convert.ToDateTime(red["LekarskiIstek"]).Date - DateTime.Today).Days;
            if (dana < 0) stil.BackColor = stil.SelectionBackColor = PlanTurnusaPanel.BojaIstekao;
            else if (dana <= DanaDoIsteka) stil.BackColor = stil.SelectionBackColor = PlanTurnusaPanel.BojaIstice;
            else return;
            stil.SelectionForeColor = Theme.Tekst;
        }
    }
}
