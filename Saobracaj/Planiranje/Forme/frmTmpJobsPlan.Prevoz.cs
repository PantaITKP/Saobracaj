using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Prevoz osoblja (dorada v4, odeljak 6): vožnje, automobili, dan jedne osobe i gantogram automobila.
    public partial class frmTmpJobsPlan
    {
        private static readonly Color BojaVoznje = ColorTranslator.FromHtml("#00796B"), BojaPovratka = ColorTranslator.FromHtml("#5D6D7E"), BojaPuta = ColorTranslator.FromHtml("#0097A7");
        private readonly TabPage stranaPrevoz = new TabPage("Prevoz osoblja"), stranaGantAuto = new TabPage("Gantogram automobila");
        private readonly GanttPanel gantAuto = new GanttPanel { Dock = DockStyle.Fill, UrediSmene = true, NaslovImena = "Automobil" };
        private readonly DataGridView tabVoznje = SlobodnaTabela(), tabAuto = SlobodnaTabela(), tabDan = SlobodnaTabela(), tabDanGant = SlobodnaTabela();
        private readonly ComboBox cboOsoba = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Label lblDan = new Label { Text = "Izabrati osobu." }, lblDanGant = new Label { Text = "Klik na traku ili dvoklik na osobu u spisku vožnji pokazuje ceo dan." };
        private readonly CheckBox chkAutoNaMapi = new CheckBox { Text = "Automobili i vožnje osoblja", Checked = true };
        private SplitContainer podelaPrevoz, podelaVoznje, podelaGantOsoblja;
        private Button btnZakljucajVoznju;
        private Button[] dugmadPrevoza;
        private int? izabranaVoznja, izabranAuto, izabranaOsoba;

        // Pozicije automobila za prikaz i preračun; servis se pita ponovo tek posle 10 minuta, a „Napravi plan“ uvek čita sveže.
        private static List<PozicijaLokomotive> vozilaIzGpsa;
        private static DateTime vozilaU;
        private static List<PozicijaLokomotive> Vozila(bool sveze)
        {
            if (!sveze && vozilaIzGpsa != null && (DateTime.Now - vozilaU).TotalMinutes < 10) return vozilaIzGpsa;
            List<PozicijaLokomotive> l = GpsLokomotive.UcitajVozila();
            vozilaU = DateTime.Now;
            return vozilaIzGpsa = l;
        }

        private void NapraviTabPrevoz()
        {
            Kolona(tabVoznje, "Auto", "Automobil", 108);
            Kolona(tabVoznje, "Vozac", "Vozač", 128);
            Kolona(tabVoznje, "Putnici", "Putnici", 128);
            Kolona(tabVoznje, "Od", "Od", 100);
            Kolona(tabVoznje, "Preko", "Preko (ko ulazi i izlazi)", 130, true);
            Kolona(tabVoznje, "Do", "Do", 100);
            Kolona(tabVoznje, "Polazak", "Polazak", 82);
            Kolona(tabVoznje, "Dolazak", "Dolazak", 82);
            Kolona(tabVoznje, "Km", "Km", 44);
            Kolona(tabVoznje, "Svrha", "Svrha", 122);
            Kolona(tabVoznje, "Ostaje", "Auto ostaje u st.", 150);
            Kolona(tabVoznje, "Stanje", "Stanje", 78);
            tabVoznje.CellMouseDown += IzaberiDesnim;
            tabVoznje.SelectionChanged += (s, e) => { if (!biranje && tabVoznje.CurrentRow != null && tabVoznje.CurrentRow.Tag is int) { izabranaVoznja = (int)tabVoznje.CurrentRow.Tag; OsveziDugmadPrevoza(); } };
            tabVoznje.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OtvoriVoznju((int)tabVoznje.Rows[e.RowIndex].Tag, tabVoznje.Columns[e.ColumnIndex].Name); };

            Kolona(tabAuto, "Auto", "Automobil", 108);
            Kolona(tabAuto, "Stanica", "Stanica", 110);
            Kolona(tabAuto, "Izvor", "Pozicija", 112);
            Kolona(tabAuto, "Km", "Km od st.", 62);
            Kolona(tabAuto, "Krece", "Stoji / kreće se", 98);
            Kolona(tabAuto, "Voznje", "Naredne vožnje", 160, true);
            tabAuto.Columns.Add(new DataGridViewCheckBoxColumn { Name = "UPlanu", HeaderText = "U planu", Width = Theme.Dp(58), SortMode = DataGridViewColumnSortMode.NotSortable });
            tabAuto.CellMouseDown += IzaberiDesnim;
            tabAuto.SelectionChanged += (s, e) => { if (!biranje && tabAuto.CurrentRow != null && tabAuto.CurrentRow.Tag is int) izabranAuto = (int)tabAuto.CurrentRow.Tag; };
            tabAuto.CellClick += (s, e) => { if (e.RowIndex >= 0 && tabAuto.Columns[e.ColumnIndex].Name == "UPlanu") { izabranAuto = (int)tabAuto.Rows[e.RowIndex].Tag; BeginInvoke(new Action(() => PromeniAutoUPlanu(false))); } };
            tabAuto.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && tabAuto.Columns[e.ColumnIndex].Name != "UPlanu") MestoAuta(); };
            var meniAuto = new ContextMenuStrip();
            meniAuto.Items.Add("Upiši mesto i vreme…", null, (s, e) => MestoAuta());
            meniAuto.Items.Add("Vrati na GPS", null, (s, e) => AutoNaGps());
            meniAuto.Items.Add(new ToolStripSeparator());
            ToolStripItem uPlanu = meniAuto.Items.Add("Isključi iz plana…", null, (s, e) => PromeniAutoUPlanu(true));
            meniAuto.Opening += (s, e) => { AutoPlana a = IzabranAuto; uPlanu.Text = a != null && a.Iskljucen ? "Vrati u plan" : "Isključi iz plana…"; };
            tabAuto.ContextMenuStrip = meniAuto;

            foreach (DataGridView g in new[] { tabDan, tabDanGant })
            {
                Kolona(g, "Vreme", "Vreme", 122);
                Kolona(g, "Sta", "Šta radi", 160, true);
                g.Columns["Sta"].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
                g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
                g.CellDoubleClick += (s, e) => { StavkaDana x = e.RowIndex < 0 ? null : g.Rows[e.RowIndex].Tag as StavkaDana; if (x != null) OtvoriZadatak(x.ZadatakRB); };
            }
            cboOsoba.Width = Theme.Dp(240);
            cboOsoba.DisplayMember = "Key";
            cboOsoba.SelectionChangeCommitted += (s, e) => { if (cboOsoba.SelectedItem != null) PrikaziDan(((KeyValuePair<string, int>)cboOsoba.SelectedItem).Value); };

            btnZakljucajVoznju = Dugme("Zaključaj", ZakljucajVoznju);
            dugmadPrevoza = new[] { Dugme("Nova vožnja…", () => UrediVoznju(true)), Dugme("Izmeni vožnju…", () => UrediVoznju(false)), btnZakljucajVoznju, Dugme("Mesto smene…", PromeniMestoSmene) };
            podelaVoznje = Podela(Orientation.Horizontal);
            podelaVoznje.Panel1.Controls.Add(Odeljak("Vožnje osoblja (dvoklik na vozača ili putnika otvara njegov dan, a na ostalo zadatak)", Traka(dugmadPrevoza), tabVoznje));
            podelaVoznje.Panel2.Controls.Add(Odeljak("Službeni automobili", Traka(Dugme("Upiši mesto i vreme…", MestoAuta), Dugme("Vrati na GPS", AutoNaGps)), tabAuto));
            podelaPrevoz = Podela(Orientation.Vertical);
            podelaPrevoz.Panel1.Controls.Add(podelaVoznje);
            podelaPrevoz.Panel2.Controls.Add(Odeljak("Ceo dan jedne osobe", Traka(new Label { Text = "Osoba" }, cboOsoba, lblDan), tabDan));
            stranaPrevoz.Controls.Add(podelaPrevoz);
            podelaPrevoz.SizeChanged += (s, e) => Postavi(podelaPrevoz, podelaPrevoz.Width - Math.Max(Theme.Dp(400), podelaPrevoz.Width * 28 / 100));
            podelaVoznje.SizeChanged += (s, e) => Postavi(podelaVoznje, podelaVoznje.Height * 55 / 100);

            stranaGantAuto.Controls.Add(Odeljak("Automobili: dvoklik na vožnju otvara izmenu", Sa(Traka(), Znacenje(BojaVoznje, "dolazak i prelaz"), Znacenje(BojaPovratka, "samo povratak ili vraćanje auta"), Znacenje(BojaRucno, "ručno ili zaključano"), Znacenje(Theme.TekstSporedni, "stanica u kojoj stoji")), gantAuto));
            gantAuto.KlikTraka += t => IzaberiVoznju(t.ZapisID);
            gantAuto.DvoklikTraka += t => { IzaberiVoznju(t.ZapisID); if (t.ZapisID.HasValue) UrediVoznju(false); };
            OsveziDugmadPrevoza();
        }

        private AutoPlana IzabranAuto { get { return ulaz == null || !izabranAuto.HasValue ? null : ulaz.Automobili.FirstOrDefault(a => a.ID == izabranAuto.Value); } }
        private VoznjaAuta IzabranaVoznja { get { return plan == null ? null : TmpPrikazPrevoza.Voznja(plan, izabranaVoznja); } }

        private string NazivStanice(int id) { return Naziv(id); }

        private void OsveziDugmadPrevoza()
        {
            if (dugmadPrevoza == null) return;
            bool nacrt = !zauzeto && plan != null && !plan.Potvrdjen;
            VoznjaAuta v = IzabranaVoznja;
            foreach (Button b in dugmadPrevoza) b.Enabled = nacrt;
            dugmadPrevoza[1].Enabled = btnZakljucajVoznju.Enabled = nacrt && v != null;
            btnZakljucajVoznju.Text = v != null && (v.Zakljucana || v.Rucno) ? "Otključaj" : "Zaključaj";
        }

        private void PrikaziPrevoz()
        {
            if (IzabranaVoznja == null) izabranaVoznja = null;
            biranje = true;
            tabVoznje.Rows.Clear();
            if (plan != null)
                foreach (VoznjaAuta v in plan.Voznje.OrderBy(q => q.Polazak).ThenBy(q => q.Oznaka, StringComparer.Ordinal))
                {
                    DataGridViewRow r = tabVoznje.Rows[tabVoznje.Rows.Add(v.Oznaka, TmpPrikazPrevoza.Vozaci(v), TmpPrikazPrevoza.Putnici(v), Naziv(v.OdID), TmpPrikazPrevoza.Preko(v, NazivStanice), Naziv(v.DoID), v.Polazak.ToString("dd.MM. HH:mm"), v.Dolazak.ToString("dd.MM. HH:mm"),
                        v.Km.ToString("0"), TmpPrikazPrevoza.Svrha(plan, v), TmpPrikazPrevoza.Ostaje(plan, v, NazivStanice), v.VlasnikID.HasValue ? "predlog" : v.Zakljucana ? "zaključana" : v.Rucno ? "ručno" : "plan")];
                    r.Tag = v.RB;
                    r.Cells["Auto"].Style.Font = Theme.Tekstualni(9f, true);
                    if (v.VlasnikID.HasValue) r.Cells["Stanje"].Style.BackColor = PregledTekstaPlana.PodlogaUpozorenja;
                    string opis = Prelomi(OpisVoznje(v), 110);
                    foreach (DataGridViewCell c in r.Cells) c.ToolTipText = opis;
                    if (izabranaVoznja == v.RB) tabVoznje.CurrentCell = r.Cells["Auto"];
                }
            if (!izabranaVoznja.HasValue) tabVoznje.ClearSelection();

            cboOsoba.BeginUpdate();
            cboOsoba.Items.Clear();
            if (plan != null)
                foreach (var g in plan.Osoblje.Where(m => m.DeSifra.HasValue).Select(m => new { S = m.DeSifra.Value, m.Osoba }).Concat(plan.Putovanja.Select(q => new { S = q.DeSifra, q.Osoba })).GroupBy(q => q.S).OrderBy(g => g.First().Osoba, StringComparer.CurrentCulture))
                {
                    cboOsoba.Items.Add(new KeyValuePair<string, int>(g.First().Osoba, g.Key));
                    if (g.Key == izabranaOsoba) cboOsoba.SelectedIndex = cboOsoba.Items.Count - 1;
                }
            cboOsoba.EndUpdate();
            biranje = false;
            PrikaziAutomobile();
            PrikaziDan(izabranaOsoba);
            OsveziDugmadPrevoza();
        }

        private string OpisVoznje(VoznjaAuta v)
        {
            return v.Oznaka + ", " + v.Km.ToString("0") + " km" + (v.Procena ? " (procena: put nije u tabeli puteva)" : "") + "\n" + string.Join("\n", v.Mesta.Select((m, i) => (i == 0 ? m.Polazak : m.Dolazak).ToString("dd.MM. HH:mm") + " " + Naziv(m.StanicaID) + ": " + TmpPrikazPrevoza.Izmene(v, i) + (m.VozacID.HasValue ? "; vozi " + TmpPrikazPrevoza.Ime(v, m.VozacID) : "")));
        }

        private void PrikaziAutomobile()
        {
            biranje = true;
            tabAuto.Rows.Clear();
            if (ulaz != null)
                foreach (AutoPlana a in ulaz.Automobili.OrderBy(q => q.Iskljucen).ThenBy(q => q.Registracija, StringComparer.Ordinal))
                {
                    List<VoznjaAuta> v = plan == null ? new List<VoznjaAuta>() : plan.Voznje.Where(q => q.VoziloID == a.ID && q.Dolazak > DateTime.Now).OrderBy(q => q.Polazak).ToList();
                    DataGridViewRow r = tabAuto.Rows[tabAuto.Rows.Add(a.Registracija, Naziv(a.StanicaID), a.IzvorPozicije == "RUCNO" ? "ručno, od " + a.SlobodanOd.ToString("dd.MM. HH:mm") : a.VremePozicije.HasValue ? "GPS " + a.VremePozicije.Value.ToString("dd.MM. HH:mm") : "nepoznato",
                        a.KmDoStanice.HasValue ? a.KmDoStanice.Value.ToString("0.#") : "", !a.Brzina.HasValue ? "" : a.KreceSe ? "kreće se, " + a.Brzina.Value.ToString("0") + " km/h" : "stoji",
                        string.Join("; ", v.Select(q => q.Polazak.ToString("dd. HH:mm") + " " + Naziv(q.OdID) + " – " + Naziv(q.DoID))), a.UPlanu)];
                    r.Tag = a.ID;
                    r.Cells["Auto"].Style.Font = Theme.Tekstualni(9f, true);
                    AutoPlana up = plan == null ? null : plan.Automobili.FirstOrDefault(q => q.ID == a.ID);
                    string opis = a.Oznaka + (string.IsNullOrEmpty(a.Model) ? "" : ", " + a.Model) + (a.UPlanu ? "" : "\nNije u planu: " + a.Razlog) + (up != null && up.StanicaID != a.StanicaID ? "\nNa početku plana: " + Naziv(up.StanicaID) : "");
                    foreach (DataGridViewCell c in r.Cells) c.ToolTipText = Prelomi(opis, 110);
                    if (!a.UPlanu) { r.DefaultCellStyle.ForeColor = Theme.TekstSporedni; if (a.Iskljucen) r.DefaultCellStyle.BackColor = Theme.Pozadina2; else r.Cells["Izvor"].Style.BackColor = PregledTekstaPlana.PodlogaUpozorenja; }
                    if (!a.UPlanu && v.Count == 0) r.Cells["Voznje"].Value = a.Razlog;
                    if (izabranAuto == a.ID) tabAuto.CurrentCell = r.Cells["Auto"];
                }
            if (!izabranAuto.HasValue) tabAuto.ClearSelection();
            biranje = false;
        }

        private void IzaberiVoznju(int? rb)
        {
            if (!rb.HasValue) return;
            izabranaVoznja = rb;
            biranje = true;
            foreach (DataGridViewRow r in tabVoznje.Rows) if (Equals(r.Tag, rb.Value)) { tabVoznje.CurrentCell = r.Cells["Auto"]; r.Selected = true; }
            biranje = false;
            OsveziDugmadPrevoza();
        }

        // Dvoklik: vozač ili putnik otvara svoj dan (kad ih je više, bira se iz menija), a ostalo zadatak zbog kog se vozi.
        private void OtvoriVoznju(int rb, string kolona)
        {
            VoznjaAuta v = TmpPrikazPrevoza.Voznja(plan, rb);
            if (v == null) return;
            if (kolona == "Vozac" || kolona == "Putnici")
            {
                List<PutnikVoznje> l = v.Putnici.Where(p => (kolona == "Vozac") == v.Mesta.Any(m => m.VozacID == p.DeSifra)).GroupBy(p => p.DeSifra).Select(g => g.First()).ToList();
                if (l.Count == 1) { PrikaziDan(l[0].DeSifra); return; }
                if (l.Count == 0) return;
                var m2 = new ContextMenuStrip();
                foreach (PutnikVoznje p in l) { int s = p.DeSifra; m2.Items.Add(p.Osoba, null, (o, e) => PrikaziDan(s)); }
                m2.Show(MousePosition);
                return;
            }
            OtvoriZadatak(plan.Putovanja.Where(q => q.VoznjaRB == rb && q.ZadatakRB.HasValue).OrderBy(q => q.Polazak).Select(q => q.ZadatakRB).FirstOrDefault());
        }

        private void OtvoriZadatak(int? rb)
        {
            ZadatakPlana z = plan == null ? null : plan.Zadatak(rb);
            if (z == null) return;
            tabovi.SelectedTab = stranaPlan;
            Izaberi(z.RB, z.Vucna, null);
        }

        private void PrikaziDan(int? sifra)
        {
            izabranaOsoba = sifra;
            List<DanOsobe> d = plan == null || !sifra.HasValue ? new List<DanOsobe>() : TmpPrikazPrevoza.Dan(plan, sifra.Value, NazivStanice);
            bool bilo = biranje;
            biranje = true;
            for (int i = 0; i < cboOsoba.Items.Count; i++) if (((KeyValuePair<string, int>)cboOsoba.Items[i]).Value == sifra && cboOsoba.SelectedIndex != i) cboOsoba.SelectedIndex = i;
            biranje = bilo;
            string ime = plan == null || !sifra.HasValue ? "" : plan.Osoblje.Where(m => m.DeSifra == sifra).Select(m => m.Osoba).Concat(plan.Putovanja.Where(q => q.DeSifra == sifra).Select(q => q.Osoba)).FirstOrDefault() ?? "";
            lblDan.Text = d.Count == 0 ? "Izabrati osobu." : string.Join("; ", d.Select(q => q.Od.ToString("dd.MM. HH:mm") + " – " + q.Do.ToString("dd.MM. HH:mm") + ", ukupno " + TmpTekst.Trajanje((int)Math.Round((q.Do - q.Od).TotalMinutes))));
            lblDanGant.Text = d.Count == 0 ? "Klik na traku pokazuje ceo dan te osobe." : ime + ": " + lblDan.Text;
            foreach (DataGridView g in new[] { tabDan, tabDanGant })
            {
                g.Rows.Clear();
                foreach (DanOsobe s in d)
                    foreach (StavkaDana x in s.Stavke)
                    {
                        DataGridViewRow r = g.Rows[g.Rows.Add(x.Od.ToString("dd. HH:mm") + " – " + x.Do.ToString("HH:mm"), x.Sta)];
                        r.Tag = x;
                        if (x.Ceka) r.DefaultCellStyle.ForeColor = Theme.TekstSporedni;
                        if (x.Put) r.Cells["Sta"].Style.ForeColor = r.Cells["Sta"].Style.SelectionForeColor = BojaPuta;
                        if (x.Upozorenje) r.DefaultCellStyle.BackColor = PregledTekstaPlana.PodlogaUpozorenja;
                    }
                g.ClearSelection();
            }
        }

        // ---------- gantogrami ----------

        private void PrikaziGantAuto()
        {
            var redovi = new List<GanttRed>();
            var trake = new List<GanttTraka>();
            if (plan == null) { gantAuto.Prikazi(DateTime.Now, DateTime.Now.AddDays(1), true, redovi, trake); return; }
            DateTime od = CeoSat(plan.Od), doV = CeoSat(new[] { KrajGantograma() }.Concat(plan.Voznje.Select(v => v.Dolazak)).Max()).AddHours(1);
            // Prvo automobili koji voze, pa ostali po mestu.
            foreach (AutoPlana a in plan.Automobili.Where(q => q.UPlanu || plan.Voznje.Any(v => v.VoziloID == q.ID)).OrderBy(q => plan.Voznje.Any(v => v.VoziloID == q.ID) ? 0 : 1).ThenBy(q => q.Registracija, StringComparer.Ordinal))
            {
                redovi.Add(new GanttRed { Kljuc = a.ID, Naslov = a.Registracija, Podnaslov = Naziv(a.StanicaID) });
                DateTime slobodan = a.SlobodanOd > od ? a.SlobodanOd : od;
                int? gde = a.StanicaID;
                foreach (VoznjaAuta v in plan.Voznje.Where(q => q.VoziloID == a.ID).OrderBy(q => q.Polazak))
                {
                    if ((v.Polazak - slobodan).TotalMinutes > 1) trake.Add(Stoji(a.ID, slobodan, v.Polazak, gde));
                    trake.Add(TrakaVoznje(a.ID, v));
                    slobodan = v.Dolazak;
                    gde = v.DoID;
                }
                if (slobodan < doV) trake.Add(Stoji(a.ID, slobodan, doV, gde));
            }
            foreach (var g in plan.Voznje.Where(v => v.VlasnikID.HasValue).GroupBy(v => v.VlasnikID.Value).OrderBy(g => g.First().Oznaka, StringComparer.CurrentCulture))
            {
                redovi.Add(new GanttRed { Kljuc = -g.Key, Naslov = g.First().Oznaka, Podnaslov = "predlog" });
                foreach (VoznjaAuta v in g) trake.Add(TrakaVoznje(-g.Key, v));
            }
            gantAuto.Prikazi(od, doV, true, redovi, trake);
        }

        private GanttTraka Stoji(int red, DateTime od, DateTime doV, int? gde)
        {
            return new GanttTraka { RedKljuc = red, Od = od, Do = doV, Vrsta = VrstaTrake.Oznaka, Tekst = Naziv(gde), Opis = "Stoji u st. " + Naziv(gde) + "\n" + od.ToString("dd.MM. HH:mm") + " – " + doV.ToString("dd.MM. HH:mm") };
        }

        private GanttTraka TrakaVoznje(int red, VoznjaAuta v)
        {
            bool naPosao = plan.Putovanja.Any(q => q.VoznjaRB == v.RB && (q.Svrha == SvrhaPuta.Dolazak || q.Svrha == SvrhaPuta.Prelaz));
            return new GanttTraka { RedKljuc = red, Od = v.Polazak, Do = v.Dolazak, ZapisID = v.RB, Vrsta = v.VlasnikID.HasValue ? VrstaTrake.BezLokomotive : VrstaTrake.Posao, Boja = v.VlasnikID.HasValue ? BojaPredloga : v.Rucno || v.Zakljucana ? BojaRucno : naPosao ? BojaVoznje : BojaPovratka,
                Tekst = Naziv(v.OdID) + " – " + Naziv(v.DoID) + ", " + v.Putnici.Select(p => p.DeSifra).Distinct().Count() + " os.", Opis = OpisVoznje(v) + "\nSvrha: " + TmpPrikazPrevoza.Svrha(plan, v) };
        }

        // Na gantogramu osoblja: put drugom bojom, a čekanje šrafirano.
        private IEnumerable<GanttTraka> TrakePuta(int sifra)
        {
            foreach (StavkaDana x in TmpPrikazPrevoza.Dan(plan, sifra, NazivStanice).SelectMany(d => d.Stavke).Where(q => q.Put || q.Ceka))
                if (x.Upozorenje) yield return new GanttTraka { RedKljuc = sifra, Od = x.Od, Do = x.Od.AddMinutes(30), ZapisID = x.ZadatakRB, Vrsta = VrstaTrake.BezLokomotive, Boja = ColorTranslator.FromHtml(KontrolaMapePlana.BojaBezTrase), Tekst = "nema prevoza", Opis = x.Sta };
                else yield return new GanttTraka { RedKljuc = sifra, Od = x.Od, Do = x.Do, ZapisID = x.ZadatakRB, Vrsta = x.Ceka ? VrstaTrake.Zauzetost : VrstaTrake.Posao, Boja = x.Ceka ? (Color?)null : BojaPuta, Tekst = x.Sta, Opis = x.Sta + "\n" + x.Od.ToString("dd.MM. HH:mm") + " – " + x.Do.ToString("dd.MM. HH:mm") };
        }

        // ---------- mapa ----------

        private void SlojPrevoza(List<AutoNaMapi> auti, List<VoznjaNaMapi> voznje, object lok)
        {
            if (!chkAutoNaMapi.Checked || koordinate == null || plan == null) return;
            double[] k;
            // Uz izabranu lokomotivu ostaju samo vožnje njenih ljudi.
            HashSet<int> samo = lok == null ? null : new HashSet<int>(plan.Putovanja.Where(q => q.VoznjaRB.HasValue && q.ZadatakRB.HasValue && plan.Zadatak(q.ZadatakRB) != null && plan.Zadatak(q.ZadatakRB).Uloga((int)lok) != null).Select(q => q.VoznjaRB.Value));
            List<VoznjaAuta> v = plan.Voznje.Where(q => samo == null || samo.Contains(q.RB)).ToList();
            foreach (VoznjaAuta x in v)
            {
                List<double[]> t = x.Mesta.Where(m => koordinate.ContainsKey(m.StanicaID)).Select(m => koordinate[m.StanicaID]).ToList();
                if (t.Count > 1) voznje.Add(new VoznjaNaMapi { Tacke = t, Boja = ColorTranslator.ToHtml(x.VlasnikID.HasValue ? BojaPredloga : BojaVoznje), Opis = OpisVoznje(x) });
            }
            foreach (var g in plan.Automobili.Where(a => a.StanicaID.HasValue && a.UPlanu && (samo == null || v.Any(q => q.VoziloID == a.ID))).GroupBy(a => a.StanicaID.Value))
                if (koordinate.TryGetValue(g.Key, out k))
                    auti.Add(new AutoNaMapi { Lat = k[0], Lon = k[1], Naziv = g.Count() == 1 ? g.First().Registracija : g.Count() + " auta", Opis = "Automobili na početku plana: " + Naziv(g.Key) + "\n" + string.Join("\n", g.Select(a => a.Registracija + (a.VremePozicije.HasValue ? ", " + (a.IzvorPozicije == "RUCNO" ? "ručno " : "GPS ") + a.VremePozicije.Value.ToString("dd.MM. HH:mm") : ""))) });
        }

        // ---------- izmene ----------

        private void UrediVoznju(bool nova)
        {
            if (!MozeIzmena()) return;
            VoznjaAuta v = nova ? null : IzabranaVoznja;
            if (!nova && v == null) { EkranOP.Poruka(this, "Izabrati vožnju u spisku."); return; }
            if (plan.Putovanja.Count == 0) { EkranOP.Poruka(this, "Ova verzija nema podatke o prevozu osoblja. Kliknuti „Preračunaj“ ili „" + btnNapravi.Text + "“."); return; }
            using (var d = new DijalogTmpVoznja(ulaz, plan, nova ? new UnosVoznje() : TmpIzmenePrevoza.Unos(plan, v), x => Naziv(x)))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                UnosVoznje n = d.Unos;
                var i = new TmpIzmenePrevoza(planer);
                var _ = PrimeniNaPrevoz(nova ? "Dodata vožnja osoblja" : "Izmenjena vožnja osoblja: " + v.Oznaka + ", " + Naziv(v.OdID) + " – " + Naziv(v.DoID), p => i.Upisi(p, n));
            }
        }

        private void ZakljucajVoznju()
        {
            VoznjaAuta v = IzabranaVoznja;
            if (v == null) { EkranOP.Poruka(this, "Izabrati vožnju u spisku."); return; }
            bool da = !(v.Zakljucana || v.Rucno);
            var i = new TmpIzmenePrevoza(planer);
            var _ = PrimeniNaPrevoz((da ? "Zaključana" : "Otključana") + " vožnja osoblja: " + v.Oznaka + ", " + v.Polazak.ToString("dd.MM. HH:mm"), p => i.Zakljucaj(p, v.RB, da), false);
        }

        // Izmena vožnje ne menja izabranu lokomotivu, pa se ostaje na istom tabu.
        private async Task PrimeniNaPrevoz(string opis, Func<PlanTmp, IshodIzmene> izmena, bool preracun = true)
        {
            await Primeni(opis, p => { IshodIzmene i = izmena(p); i.ZadatakRB = null; return i; }, preracun: preracun);
        }

        private void PromeniMestoSmene()
        {
            if (!MozeIzmena()) return;
            var i = new TmpIzmene(planer);
            ZadatakPlana z = IzabranZadatak;
            List<ZadatakPlana> smene = plan.Zadaci.Where(q => i.MestaSmene(plan, q.RB).Count > 0).OrderBy(q => q.Polazak).ToList();
            if (smene.Count == 0) { EkranOP.Poruka(this, "U planu nema smene mašinovođa na putu."); return; }
            string[] nazivi = smene.Select(q => LokNaziv(q.Vucna) + ", " + q.Polazak.ToString("dd.MM. HH:mm") + ", st. " + Naziv(q.OdID)).ToArray();
            using (var d = new MaliDijalog("Mesto smene mašinovođa"))
            {
                ComboBox smena = d.Izbor("Smena", nazivi), mesto = d.Izbor("Nova stanica (vreme prolaska)");
                Action napuni = () =>
                {
                    ZadatakPlana q = smene[smena.SelectedIndex];
                    mesto.Items.Clear();
                    foreach (KeyValuePair<int, DateTime> m in i.MestaSmene(plan, q.RB)) { mesto.Items.Add(Naziv(m.Key) + ", " + m.Value.ToString("dd.MM. HH:mm")); if (m.Key == q.OdID) mesto.SelectedIndex = mesto.Items.Count - 1; }
                };
                int gde = z == null ? -1 : smene.FindIndex(q => q.RB == z.RB);
                if (gde >= 0) smena.SelectedIndex = gde;
                napuni();
                smena.SelectedIndexChanged += (s, e) => napuni();
                if (!d.Prikazi(this) || mesto.SelectedIndex < 0) return;
                ZadatakPlana izabran = smene[smena.SelectedIndex];
                int st = i.MestaSmene(plan, izabran.RB)[mesto.SelectedIndex].Key;
                if (st == izabran.OdID) return;
                var _ = Primeni("Smena mašinovođa premeštena iz st. " + Naziv(izabran.OdID) + " u st. " + Naziv(st), p => i.MestoSmene(p, izabran.RB, st));
            }
        }

        private void MestoAuta()
        {
            AutoPlana a = IzabranAuto;
            if (a == null) { EkranOP.Poruka(this, "Izabrati automobil u spisku."); return; }
            if (zauzeto) return;
            int st;
            using (var d = new DijalogStanica("Gde je " + a.Registracija, "Stanica u kojoj je (ili će biti) automobil", stanice, a.StanicaID, null, null))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                st = d.StanicaID.Value;
            }
            using (var d = new MaliDijalog(a.Registracija + " – " + Naziv(st)))
            {
                DateTimePicker t = d.Datum("Slobodan od (važi " + ulaz.Parametri.RucnaPozicijaH.ToString("0") + " h umesto GPS-a)", DateTime.Now, true);
                if (!d.Prikazi(this)) return;
                DateTime od = new DateTime(t.Value.Year, t.Value.Month, t.Value.Day, t.Value.Hour, t.Value.Minute, 0);
                double h = ulaz.Parametri.RucnaPozicijaH;
                var _ = PromeniMestoAuta(() => TmpPlanAutoRepo.PostaviMesto(a.ID, a.Registracija, st, Naziv(st), od, h), "Mesto automobila " + a.Registracija + ": " + Naziv(st) + " od " + od.ToString("dd.MM. HH:mm"));
            }
        }

        private void AutoNaGps()
        {
            AutoPlana a = IzabranAuto;
            if (a == null) { EkranOP.Poruka(this, "Izabrati automobil u spisku."); return; }
            if (a.IzvorPozicije != "RUCNO") { EkranOP.Poruka(this, a.Registracija + " nema ručno upisano mesto."); return; }
            var _ = PromeniMestoAuta(() => TmpPlanAutoRepo.UkloniMesto(a.ID, a.Registracija), "Mesto automobila " + a.Registracija + " vraćeno na GPS");
        }

        private Task PromeniMestoAuta(Action upis, string opis) { return PromeniPoziciju(null, upis, opis); }

        // Isto kao kod lokomotive: isključenje je trajno, više izmena zaredom pokreće jedan račun, a on treba samo ako automobil ima vožnju ili se vraća.
        private readonly Dictionary<int, bool> promenjeniAuti = new Dictionary<int, bool>();

        private void PromeniAutoUPlanu(bool saRazlogom)
        {
            AutoPlana a = IzabranAuto;
            if (a == null) { EkranOP.Poruka(this, "Izabrati automobil u spisku."); return; }
            if (!a.Iskljucen && !a.UPlanu && !saRazlogom) { EkranOP.Poruka(this, a.Registracija + " nije u planu: " + a.Razlog + "."); return; }
            string razlog = null;
            bool iskljuci = !a.Iskljucen;
            if (iskljuci)
                using (var d = new MaliDijalog("Isključi " + a.Registracija + " iz plana"))
                {
                    TextBox t = d.Tekst("Razlog (npr. servis, kvar, nije dostupan)");
                    t.MaxLength = 200;
                    if (!d.Prikazi(this)) return;
                    razlog = t.Text;
                }
            kasniLok.Stop();
            string ko = null;
            if (!EkranOP.Izvrsi(this, () => { if (iskljuci) ko = TmpPlanAutoRepo.Iskljuci(a.ID, a.Registracija, razlog); else TmpPlanAutoRepo.Vrati(a.ID, a.Registracija); })) { if (promenjeniAuti.Count + promenjeneLok.Count > 0) kasniLok.Start(); return; }
            if (!promenjeniAuti.ContainsKey(a.ID)) promenjeniAuti[a.ID] = !iskljuci;
            if (iskljuci) a.Iskljuci(ko, DateTime.Now, razlog);
            else { a.Iskljucen = false; a.UPlanu = a.StanicaID.HasValue; a.Razlog = null; }
            PrikaziAutomobile();
            lblStanje.Text = a.Registracija + (iskljuci ? " je isključen iz plana." : " je vraćen u plan.");
            kasniLok.Start();
        }

        // Da li izmene automobila traže nov račun.
        private bool TrazePlanAuti()
        {
            List<AutoPlana> l = promenjeniAuti.Where(x => ulaz != null && ulaz.Automobili.Any(a => a.ID == x.Key && a.Iskljucen != x.Value)).Select(x => ulaz.Automobili.First(a => a.ID == x.Key)).ToList();
            promenjeniAuti.Clear();
            return l.Any(a => racun || !a.Iskljucen || (plan != null && plan.Voznje.Any(v => v.VoziloID == a.ID)));
        }
    }
}
