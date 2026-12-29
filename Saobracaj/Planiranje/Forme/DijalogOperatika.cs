using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // „Zalepi plan“: levo tekst, desno šta je program razumeo. Čitanje ništa ne upisuje; plan se pravi tek posle potvrde korisnika.
    internal sealed class DijalogOperatika : Form
    {
        private sealed class RedPregleda
        {
            internal StavkaTeksta X;
            internal ZadatakTeksta Z;
            internal List<PorukaTeksta> Poruke = new List<PorukaTeksta>();
        }

        private static readonly Color PodlogaNeprepoznato = ColorTranslator.FromHtml("#FAD7D2"), PodlogaIzbora = ColorTranslator.FromHtml("#BFD6EF"), PodlogaDruga = ColorTranslator.FromHtml("#DCE9F7"), Crvena = ColorTranslator.FromHtml("#B3261E");
        private readonly UlazPlana ulaz;
        private readonly DataTable stanice;
        private readonly Func<int?, string> naziv;
        private readonly IDictionary<int, string> genitivi;
        private readonly DateTime? pocetakTeksta;
        private readonly List<IspravkaTeksta> ispravke;
        private readonly HashSet<int> procitani = new HashSet<int>();
        private SifarnikOperatike sifarnik;
        private PregledOperatike pregled;
        private string greska;
        private bool cita, ponovo, puni;
        private string izabran;         // ključ izabrane stavke

        private readonly DateTimePicker dtpPocetak = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy HH:mm" };
        private readonly CheckBox chkSamo = new CheckBox { Text = "Samo ono što treba proveriti", AutoSize = true };
        private readonly TekstSaMestima txt = new TekstSaMestima { Dock = DockStyle.Fill };
        private readonly DataGridView tab;
        private readonly Label lblZbir = new Label { Dock = DockStyle.Top, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft }, lblDatum = new Label { AutoSize = true, Visible = false };
        private readonly FlowLayoutPanel poruke = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = false, FlowDirection = FlowDirection.TopDown, BackColor = Color.White };
        private readonly Button btnPlaner, btnIspravi, btnStanica, btnMasa, btnNapomena, btnVrati, btnPlaniraj;
        private readonly Timer kasni = new Timer { Interval = 700 };
        private readonly SplitContainer podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical }, desno = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2 };

        internal PregledOperatike Pregled { get { return pregled; } }
        // Uz plan ide poslednja ispravka za svako mesto.
        internal List<IspravkaTeksta> Ispravke { get { return ispravke.GroupBy(x => x.Vrsta + "|" + x.Kljuc).Select(g => g.Last()).ToList(); } }
        internal DateTime Pocetak { get { DateTime t = dtpPocetak.Value; return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0); } }

        internal DijalogOperatika(UlazPlana u, IDictionary<int, string> gen, DataTable st, Func<int?, string> nazivStanice, TekstPlana stari)
        {
            ulaz = u;
            genitivi = gen;
            stanice = st;
            naziv = nazivStanice;
            ispravke = stari == null ? new List<IspravkaTeksta>() : stari.Ispravke.ToList();
            pocetakTeksta = stari == null ? (DateTime?)null : stari.Pocetak;

            Text = "Plan-Operatika: tekst plana";
            Font = Theme.Tekstualni(9.5f);
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = ShowInTaskbar = false;
            Rectangle ekran = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Theme.Dp(1420), ekran.Width - Theme.Dp(60)), Math.Min(Theme.Dp(820), ekran.Height - Theme.Dp(90)));
            MinimumSize = new Size(Theme.Dp(900), Theme.Dp(520));

            dtpPocetak.Value = DateTime.Now;
            dtpPocetak.MinDate = DateTime.Today;
            dtpPocetak.MaxDate = DateTime.Today.AddDays(14);
            dtpPocetak.Width = Theme.Dp(170);
            lblDatum.ForeColor = Crvena;
            ThemeApplier.StilCheckBoxa(chkSamo);
            btnPlaner = Dugme("Uzmi poslednji plan iz Planera", UzmiIzPlanera);
            FlowLayoutPanel vrh = Traka(Dugme("Nalepi iz klipborda", () => { txt.SelectAll(); txt.Nalepi(); }), btnPlaner, Dugme("Obriši tekst", Obrisi), new Label { Text = "Početak plana", AutoSize = true }, dtpPocetak, lblDatum);
            vrh.Dock = DockStyle.Top;

            tab = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, ReadOnly = true, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                RowHeadersVisible = false, AutoGenerateColumns = false, ShowCellToolTips = true, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells
            };
            ThemeApplier.StilTabele(tab);
            Kolona("Tekst", "Tekst", 46);
            Kolona("Zadatak", "Program je razumeo", 54);
            Kolona("Masa", "Masa", 22);
            Kolona("Stanje", "Stanje", 0);

            btnIspravi = Dugme("Ispravi…", Ispravi);
            btnStanica = Dugme("Stanica…", IzaberiStanicu);
            btnMasa = Dugme("Masa…", UpisiMasu);
            btnNapomena = Dugme("Označi kao napomenu", Napomena);
            btnVrati = Dugme("Vrati poslednju ispravku", () => { if (ispravke.Count == 0) return; ispravke.RemoveAt(ispravke.Count - 1); Procitaj(); });
            FlowLayoutPanel radnje = Traka(btnIspravi, btnStanica, btnMasa, btnNapomena, btnVrati, chkSamo);
            radnje.Dock = DockStyle.Top;

            btnPlaniraj = Dugme("Planiraj osoblje i trase", () => { var _ = Planiraj(); }, true);
            Button odustani = Dugme("Odustani", Close);
            FlowLayoutPanel dno = Traka(btnPlaniraj, odustani);
            dno.Dock = DockStyle.Bottom;
            dno.FlowDirection = FlowDirection.RightToLeft;
            CancelButton = odustani;

            lblZbir.Height = Theme.Dp(26);
            lblZbir.Font = Theme.Tekstualni(9.5f, true);
            podela.Panel1.Controls.Add(txt);
            podela.Panel1.Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(4), Theme.Dp(4));
            desno.Panel1.Controls.Add(tab);
            desno.Panel1.Controls.Add(radnje);
            desno.Panel1.Controls.Add(lblZbir);
            poruke.Padding = new Padding(Theme.Dp(6));
            desno.Panel2.Controls.Add(poruke);
            podela.BackColor = desno.BackColor = Theme.Pozadina2;
            podela.Panel1.BackColor = podela.Panel2.BackColor = desno.Panel1.BackColor = desno.Panel2.BackColor = Color.White;
            podela.Panel2.Controls.Add(desno);
            Controls.Add(podela);
            Controls.Add(vrh);
            Controls.Add(dno);

            if (stari != null) txt.Text = stari.Tekst;
            txt.TextChanged += (s, e) => { if (txt.Boji || (pregled != null && txt.Text == pregled.Tekst)) return; kasni.Stop(); kasni.Start(); Stanje(); };
            txt.KlikNaZnak += IzTeksta;
            dtpPocetak.ValueChanged += (s, e) => { kasni.Stop(); kasni.Start(); Stanje(); };
            kasni.Tick += (s, e) => { kasni.Stop(); Procitaj(); };
            chkSamo.CheckedChanged += (s, e) => PrikaziRedove();
            tab.SelectionChanged += (s, e) => { RedPregleda r = Red; if (puni || r == null) return; izabran = r.X.Kljuc; Izabrano(true); };
            tab.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Ispravi(); };
            poruke.Resize += (s, e) => { foreach (Control c in poruke.Controls) c.MaximumSize = new Size(SirinaPoruke, 0); };
            Shown += (s, e) =>
            {
                podela.SplitterDistance = podela.Width * 38 / 100;
                desno.SplitterDistance = Math.Max(Theme.Dp(200), desno.Height - Theme.Dp(190));
                Procitaj();
            };
            FormClosing += (s, e) => kasni.Stop();
            Disposed += (s, e) => kasni.Dispose();
            Stanje();
        }

        private int SirinaPoruke { get { return Math.Max(Theme.Dp(200), poruke.ClientSize.Width - Theme.Dp(30)); } }

        private static Button Dugme(string tekst, Action klik, bool glavno = false)
        {
            Button b = EkranOP.Dugme(tekst, (s, e) => klik());
            ThemeApplier.StilDugmeta(b, glavno);
            b.Height = Theme.Dp(28);
            b.Width = TextRenderer.MeasureText(tekst, Theme.Tekstualni(9f, true)).Width + Theme.Dp(22);
            return b;
        }

        private static FlowLayoutPanel Traka(params Control[] c)
        {
            var t = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(Theme.Dp(6), Theme.Dp(3), Theme.Dp(6), Theme.Dp(3)) };
            foreach (Control x in c) x.Margin = new Padding(Theme.Dp(3), x is Label || x is CheckBox ? Theme.Dp(8) : Theme.Dp(3), Theme.Dp(4), Theme.Dp(2));
            t.Controls.AddRange(c);
            return t;
        }

        private void Kolona(string ime, string naslov, int udeo)
        {
            var k = new DataGridViewTextBoxColumn { Name = ime, HeaderText = naslov, SortMode = DataGridViewColumnSortMode.NotSortable, Width = Theme.Dp(104) };
            if (udeo > 0) { k.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; k.FillWeight = udeo; }
            k.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            k.DefaultCellStyle.Alignment = DataGridViewContentAlignment.TopLeft;
            tab.Columns.Add(k);
        }

        // ---------- čitanje ----------

        private bool Zastarelo { get { return pregled == null || pregled.Tekst != txt.Text || pregled.Pocetak != Pocetak; } }

        private async void Procitaj() { await Citaj(); }

        // Jedno čitanje u jednom trenutku; izmena za vreme čitanja traži još jedno.
        private async Task Citaj()
        {
            if (cita) { ponovo = true; return; }
            cita = true;
            try
            {
                do
                {
                    ponovo = false;
                    string t = txt.Text;
                    DateTime p = Pocetak;
                    List<IspravkaTeksta> isp = Ispravke;
                    try
                    {
                        PregledOperatike r = await Task.Run(() =>
                        {
                            if (sifarnik == null) sifarnik = TmpPlanOperatikaRepo.Sifarnik(ulaz, genitivi);
                            return TmpPlanOperatikaRepo.Procitaj(t, p, sifarnik, isp, procitani);
                        });
                        if (IsDisposed) return;
                        pregled = r;
                        greska = null;
                    }
                    catch (Exception ex) { if (IsDisposed) return; greska = ex.Message; }
                }
                while (ponovo);
            }
            finally { cita = false; }
            PrikaziRedove();
        }

        private void Stanje()
        {
            bool datum = pocetakTeksta.HasValue && pocetakTeksta.Value.Date != Pocetak.Date;
            lblDatum.Visible = datum;
            if (datum) lblDatum.Text = "Tekst je planiran " + pocetakTeksta.Value.ToString("dd.MM.") + "; „sutra“ i sati se sada računaju od " + Pocetak.ToString("dd.MM.");
            if (greska != null) lblZbir.Text = "Tekst nije pročitan: " + greska;
            else if (txt.TextLength == 0) lblZbir.Text = "Nalepiti tekst plana levo (Ctrl+V).";
            else if (Zastarelo) lblZbir.Text = "Čitanje teksta…";
            else lblZbir.Text = "Prepoznato " + pregled.Prepoznato + " · proveriti " + pregled.Proveriti + " · nije prepoznato " + pregled.Neprepoznato.Count + " · lokomotiva " + pregled.Lokomotive.Count + " · vozova " + pregled.Vozovi.Count + (pregled.Sukobi.Count > 0 ? " · " + string.Join(" ", pregled.Sukobi) : "");
            lblZbir.ForeColor = greska != null || (pregled != null && pregled.Neprepoznato.Count > 0) ? Crvena : Theme.Tekst;
            btnPlaniraj.Enabled = greska == null && txt.TextLength > 0;
            RedPregleda x = Red;
            PasusTeksta ps = x == null ? null : pregled.Pasusi[x.X.Pasus - 1];
            btnIspravi.Enabled = btnNapomena.Enabled = ps != null;
            btnNapomena.Text = x != null && x.X.Stanje == StanjeStavke.Napomena && Isp(VrstaIspravke.Napomena, x.X.Kljuc) ? "Nije napomena" : "Označi kao napomenu";
            btnStanica.Enabled = x != null && Mesta(x.X).Count > 0;
            btnMasa.Enabled = x != null && x.Z != null && x.Z.Masa != null;
            btnVrati.Enabled = ispravke.Count > 0;
        }

        private bool Isp(string vrsta, string kljuc) { return ispravke.Any(q => q.Vrsta == vrsta && q.Kljuc == kljuc); }
        // U SelectionChanged posle izbora iz koda CurrentRow još pokazuje prethodni red.
        private RedPregleda Red { get { return tab.SelectedRows.Count == 1 ? tab.SelectedRows[0].Tag as RedPregleda : null; } }
        private static List<MestoTeksta> Mesta(StavkaTeksta x) { return new[] { x.Iz, x.Via, x.Do }.Where(m => m != null && !string.IsNullOrEmpty(m.Tekst)).ToList(); }

        // ---------- prikaz ----------

        private static string NazivStanja(StanjeStavke s) { return s == StanjeStavke.Prepoznato ? "prepoznato" : s == StanjeStavke.Proveriti ? "proveriti" : s == StanjeStavke.Neprepoznato ? "nije prepoznato" : s == StanjeStavke.Napomena ? "napomena" : "piše program"; }

        private string OpisZadatka(ZadatakTeksta z, PasusTeksta p)
        {
            Func<int, string> lok = id => { LokomotivaPlana l = ulaz.Lokomotive.FirstOrDefault(q => q.ID == id); return l == null ? "?" : l.Oznaka; };
            var d = new List<string> { VrstaZadatka.Naziv(z.Vrsta) + " " + naziv(z.OdID) + (z.DoID.HasValue && z.DoID != z.OdID ? " – " + naziv(z.DoID) : "") + (z.ViaID.HasValue ? " preko st. " + naziv(z.ViaID) : "") };
            foreach (VozTeksta v in z.Vozovi) d.Add(v.Najava == null ? v.Naziv + ", bez najave" : "najava " + v.Najava.ID);
            var deo = new List<string>();
            if (z.Lokomotive.Count > 1) deo.Add("lok. " + string.Join(" + ", z.Lokomotive.Select(l => lok(l.LokomotivaID))));
            if (z.Najranije.HasValue) deo.Add("od " + z.Najranije.Value.ToString("dd.MM. HH:mm"));
            if (z.Kraj.HasValue) deo.Add("do " + z.Kraj.Value.ToString("dd.MM. HH:mm"));
            if (z.NaPoziv) deo.Add("na poziv");
            if (z.PoPotrebi) deo.Add("po potrebi");
            if (z.Carina) deo.Add("carina");
            return string.Join(" · ", d.Concat(deo));
        }

        private void PrikaziRedove()
        {
            puni = true;
            int vrh = tab.FirstDisplayedScrollingRowIndex;
            tab.Rows.Clear();
            DataGridViewRow cilj = null;
            if (pregled != null)
                foreach (PasusTeksta p in pregled.Pasusi)
                {
                    bool naslov = false;
                    foreach (StavkaTeksta x in p.Stavke.Where(q => q.Tekst != null && q.Tekst.Trim().Length > 0))
                    {
                        if (chkSamo.Checked && x.Stanje != StanjeStavke.Proveriti && x.Stanje != StanjeStavke.Neprepoznato && x.Kljuc != izabran) continue;
                        if (!naslov)
                        {
                            naslov = true;
                            DataGridViewRow n = tab.Rows[tab.Rows.Add(p.Loks.Count == 0 ? "Van pasusa lokomotive" : p.Naslov, "", "", "")];
                            n.DefaultCellStyle.BackColor = n.DefaultCellStyle.SelectionBackColor = Theme.Pozadina2;
                            n.DefaultCellStyle.SelectionForeColor = Theme.Tekst;
                            n.DefaultCellStyle.Font = Theme.Tekstualni(9.5f, true);
                        }
                        ZadatakTeksta z = pregled.Zadaci.FirstOrDefault(q => q.Ima(x));
                        var r = new RedPregleda { X = x, Z = z };
                        List<PorukaTeksta> np;
                        if (z != null) r.Poruke.AddRange(z.Poruke);
                        if (pregled.Neprepoznato.TryGetValue(x, out np)) r.Poruke.AddRange(np);
                        string opis = z != null ? OpisZadatka(z, p) + (z.Izvor != x ? "\n(isto što i u pasusu " + pregled.Pasusi[z.Izvor.Pasus - 1].Naslov + ")" : "") : x.Stanje == StanjeStavke.Program ? "rečenica koju piše program; računa se ponovo" : x.Stanje == StanjeStavke.Napomena ? "nije zadatak" : "";
                        string m = string.Join("\n", r.Poruke.Where(q => q.Trazi).Select(q => q.Tekst));
                        DataGridViewRow g = tab.Rows[tab.Rows.Add(x.Tekst.Trim().Replace("\n", " "), opis + (m.Length > 0 ? (opis.Length > 0 ? "\n" : "") + m : ""), z == null || z.Masa == null ? "" : z.Masa.T.HasValue || z.Masa.NajmanjeT.HasValue ? z.Masa.Kratko + "\n" + z.Masa.Opis : z.Masa.Kratko, NazivStanja(x.Stanje))];
                        if (z != null && z.Masa != null)
                        {
                            g.Cells["Masa"].ToolTipText = z.Masa.Kratko + ": " + z.Masa.Opis;
                            if (!z.Masa.T.HasValue) g.Cells["Masa"].Style.BackColor = PregledTekstaPlana.PodlogaUpozorenja;
                        }
                        g.Tag = r;
                        if (x.Stanje == StanjeStavke.Proveriti) g.Cells["Stanje"].Style.BackColor = g.Cells["Zadatak"].Style.BackColor = PregledTekstaPlana.PodlogaUpozorenja;
                        else if (x.Stanje == StanjeStavke.Neprepoznato) g.DefaultCellStyle.BackColor = PodlogaNeprepoznato;
                        else if (x.Stanje != StanjeStavke.Prepoznato) g.DefaultCellStyle.ForeColor = Theme.TekstSporedni;
                        g.DefaultCellStyle.SelectionBackColor = PodlogaIzbora;
                        g.DefaultCellStyle.SelectionForeColor = Theme.Tekst;
                        if (x.Kljuc == izabran) cilj = g;
                    }
                }
            tab.ClearSelection();
            if (vrh >= 0 && vrh < tab.Rows.Count) tab.FirstDisplayedScrollingRowIndex = vrh;
            if (cilj != null) { tab.CurrentCell = cilj.Cells[0]; cilj.Selected = true; } else if (tab.Rows.Count > 0) tab.CurrentCell = null;
            puni = false;
            Izabrano(false);
        }

        private void Izabrano(bool pokazi)
        {
            Stanje();
            RedPregleda r = Red;
            if (!Zastarelo) txt.Oboji(Boje(r), pokazi && r != null ? r.X.Od : (int?)null);
            poruke.SuspendLayout();
            foreach (Control c in poruke.Controls.Cast<Control>().ToList()) c.Dispose();
            poruke.Controls.Clear();
            if (r != null)
            {
                Poruka("„" + r.X.Tekst.Trim().Replace("\n", " ") + "“", true, Theme.Tekst);
                if (r.Poruke.Count == 0) Poruka(r.X.Stanje == StanjeStavke.Prepoznato ? "Nema napomena." : "Ne ulazi u plan.", false, Theme.TekstSporedni);
                foreach (PorukaTeksta p in r.Poruke)
                {
                    Poruka(p.Tekst, false, p.Trazi ? Crvena : Theme.Tekst);
                    for (int i = 0; i < p.Izbori.Count; i++)
                    {
                        IzborTeksta q = p.Izbori[i];
                        var l = new LinkLabel { Text = "→ " + q.Naziv + (i == 0 && p.Trazi && p.Izbori.Count > 1 ? " (predlog)" : ""), AutoSize = true, MaximumSize = new Size(SirinaPoruke, 0), Margin = new Padding(Theme.Dp(14), 0, 0, Theme.Dp(4)), LinkColor = Theme.Akcent };
                        l.LinkClicked += (s, e) => { ispravke.Add(q.Ispravka); Procitaj(); };
                        poruke.Controls.Add(l);
                    }
                }
            }
            poruke.ResumeLayout();
        }

        private void Poruka(string tekst, bool jako, Color boja) { poruke.Controls.Add(new Label { Text = tekst, AutoSize = true, MaximumSize = new Size(SirinaPoruke, 0), Font = Theme.Tekstualni(9.5f, jako), ForeColor = boja, Margin = new Padding(0, 0, 0, Theme.Dp(4)), UseMnemonic = false }); }

        private IEnumerable<MestoUTekstu> Boje(RedPregleda r)
        {
            foreach (StavkaTeksta x in pregled.Stavke)
                yield return new MestoUTekstu { Od = x.Od, Duzina = x.Duzina, Podloga = x.Stanje == StanjeStavke.Proveriti ? PregledTekstaPlana.PodlogaUpozorenja : x.Stanje == StanjeStavke.Neprepoznato ? PodlogaNeprepoznato : Color.Empty, Slova = x.Stanje == StanjeStavke.Napomena || x.Stanje == StanjeStavke.Program ? Theme.TekstSporedni : Color.Empty };
            if (r == null) yield break;
            // Isti zadatak u drugom pasusu i mesto na koje se odnosi poruka.
            foreach (StavkaTeksta x in (r.Z == null ? new StavkaTeksta[0] : new[] { r.Z.Izvor, r.Z.Drugi }.Concat(r.Z.Ostali)).Concat(r.Poruke.Select(p => p.Drugo)).Where(q => q != null && q != r.X)) yield return new MestoUTekstu { Od = x.Od, Duzina = x.Duzina, Podloga = PodlogaDruga };
            yield return new MestoUTekstu { Od = r.X.Od, Duzina = r.X.Duzina, Podloga = PodlogaIzbora };
        }

        // Klik u tekstu bira zadatak desno.
        private void IzTeksta(int znak)
        {
            if (Zastarelo) return;
            StavkaTeksta x = pregled.Stavke.LastOrDefault(q => q.Od <= znak && znak <= q.Od + q.Duzina);
            DataGridViewRow g = x == null ? null : tab.Rows.Cast<DataGridViewRow>().FirstOrDefault(q => q.Tag is RedPregleda && ((RedPregleda)q.Tag).X == x);
            if (g == null) return;
            puni = true;
            tab.CurrentCell = g.Cells[0];
            g.Selected = true;
            puni = false;
            izabran = x.Kljuc;
            Izabrano(false);
        }

        // ---------- plan iz Planera ----------

        // Samo upisuje tekst u polje, isto kao kad ga korisnik nalepi; u Planeru se ništa ne menja.
        private async void UzmiIzPlanera()
        {
            btnPlaner.Enabled = false;
            try
            {
                string t = await Task.Run(() => PlanRepository.Load().Text);
                if (IsDisposed) return;
                if (string.IsNullOrWhiteSpace(t)) { EkranOP.Poruka(this, "Poslednji plan u Planeru nema teksta."); return; }
                txt.SelectAll();
                txt.SelectedText = t;
            }
            catch (Exception ex) { if (!IsDisposed) EkranOP.Poruka(this, "Plan iz Planera nije učitan: " + ex.Message); }
            finally { if (!IsDisposed) btnPlaner.Enabled = true; }
        }

        // ---------- ispravke ----------

        private void Obrisi()
        {
            if (txt.TextLength > 0 && !EkranOP.Potvrdi(this, "Obrisati tekst i ispravke uz njega? Sačuvane verzije plana ostaju.")) return;
            ispravke.Clear();
            izabran = null;
            txt.Clear();
        }

        private async void Ispravi()
        {
            RedPregleda r = Red;
            if (r == null || Zastarelo) return;
            PasusTeksta p = pregled.Pasusi[r.X.Pasus - 1];
            if (p.Loks.Count == 0) { EkranOP.Poruka(this, "Ovaj deo nije u pasusu lokomotive, pa se ne zna ko ga vozi. U tekstu levo ispred njega upisati broj lokomotive i crticu, na primer „185.681 – …“, ili ga označiti kao napomenu."); return; }
            string novo;
            using (var d = new MaliDijalog("Ispravka za " + p.Naslov))
            {
                d.ClientSize = new Size(Theme.Dp(760), d.ClientSize.Height);
                TextBox t = d.Tekst("Kako program da pročita ovaj deo (nalepljen tekst ostaje isti)\nPrimeri: Iz Vrčina ide reži do Pančevo varoši · Iz Niša prevlači 20 Ea tov. (ID 1826) do Preševa · Raspremljena u st. Resnik do sutra u 06h");
                string bilo = ispravke.Where(q => q.Vrsta == VrstaIspravke.Stavka && q.Kljuc == r.X.Kljuc).Select(q => q.Vrednost).LastOrDefault();
                t.Text = bilo ?? r.X.Tekst.Trim().Replace("\n", " ");
                t.MaxLength = 1000;
                if (!d.Prikazi(this)) return;
                novo = t.Text.Trim();
            }
            if (novo.Length == 0) return;
            ispravke.RemoveAll(q => q.Vrsta == VrstaIspravke.Napomena && q.Kljuc == r.X.Kljuc);
            ispravke.Add(new IspravkaTeksta { Vrsta = VrstaIspravke.Stavka, Kljuc = r.X.Kljuc, Vrednost = novo });
            await Citaj();
            if (IsDisposed || pregled == null) return;
            StavkaTeksta x = pregled.Stavke.FirstOrDefault(q => q.Kljuc == r.X.Kljuc);
            if (x != null && x.Stanje == StanjeStavke.Neprepoznato) EkranOP.Poruka(this, "Program ni ovako ne prepoznaje zadatak. Napisati ga kao u primerima: „Iz … ide reži do …“ ili „Iz … prevlači … do …“.");
        }

        private void IzaberiStanicu()
        {
            RedPregleda r = Red;
            if (r == null || Zastarelo) return;
            List<MestoTeksta> l = Mesta(r.X);
            var m = new ContextMenuStrip();
            foreach (MestoTeksta q in l) { MestoTeksta x = q; m.Items.Add("„" + x.Tekst + "“" + (x.ID.HasValue ? " (sada " + naziv(x.ID) + ")" : " (nije prepoznato)"), null, (s, e) => Stanica(x)); }
            m.Show(btnStanica, new Point(0, btnStanica.Height));
        }

        // Ručna masa važi za sve delove puta istog voza i ostaje uz plan.
        private void UpisiMasu()
        {
            RedPregleda r = Red;
            if (r == null || r.Z == null || r.Z.Masa == null || Zastarelo) return;
            string k = r.Z.Masa.Kljuc;
            string bilo = ispravke.Where(q => q.Vrsta == VrstaIspravke.Masa && q.Kljuc == k).Select(q => q.Vrednost).LastOrDefault(), novo;
            while (true)
            {
                using (var d = new MaliDijalog("Masa voza " + string.Join(" + ", r.Z.Vozovi.Select(v => v.Naziv))))
                {
                    d.ClientSize = new Size(Theme.Dp(560), d.ClientSize.Height);
                    TextBox t = d.Tekst("Bruto masa kola u tonama, bez lokomotiva (npr. 1450). Prazno: važi tekst ili najava.\nSada: " + r.Z.Masa.Kratko + ", " + r.Z.Masa.Opis);
                    t.Text = bilo ?? "";
                    t.MaxLength = 12;
                    if (!d.Prikazi(this)) return;
                    novo = t.Text.Trim();
                }
                decimal? masa = TmpOperatikaTekst.BrojMase(novo);
                if (novo.Length == 0 || (masa >= 10 && masa <= 8000)) break;
                EkranOP.Poruka(this, "„" + novo + "“ nije masa voza. Upisati broj tona od 10 do 8000, na primer 1450.");
                bilo = novo;
            }
            ispravke.RemoveAll(q => q.Vrsta == VrstaIspravke.Masa && q.Kljuc == k);
            if (novo.Length > 0) ispravke.Add(new IspravkaTeksta { Vrsta = VrstaIspravke.Masa, Kljuc = k, Vrednost = novo });
            Procitaj();
        }

        private void Stanica(MestoTeksta m)
        {
            using (var d = new DijalogStanica("Stanica za „" + m.Tekst + "“", "Stanica (pamti se i za sledeće tekstove)", stanice, m.ID, null, null))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string k = TmpOperatikaStanice.Kljuc(m.Tekst);
                ispravke.Add(new IspravkaTeksta { Vrsta = VrstaIspravke.Stanica, Kljuc = k, Vrednost = d.StanicaID.Value.ToString(CultureInfo.InvariantCulture), Pamti = !k.Contains("/") });
            }
            Procitaj();
        }

        private void Napomena()
        {
            RedPregleda r = Red;
            if (r == null || Zastarelo) return;
            if (ispravke.RemoveAll(q => q.Vrsta == VrstaIspravke.Napomena && q.Kljuc == r.X.Kljuc) == 0)
            {
                if (r.Z != null && !EkranOP.Potvrdi(this, "Ovo je zadatak: " + OpisZadatka(r.Z, null) + ".\n\nOznačiti ga kao napomenu? Tada ne ulazi u plan.")) return;
                ispravke.Add(new IspravkaTeksta { Vrsta = VrstaIspravke.Napomena, Kljuc = r.X.Kljuc });
            }
            Procitaj();
        }

        // ---------- potvrda ----------

        private async Task Planiraj()
        {
            kasni.Stop();
            btnPlaniraj.Enabled = false;
            while (Zastarelo && greska == null) { await Citaj(); if (IsDisposed) return; if (cita) await Task.Delay(50); }
            Stanje();
            if (greska != null) { EkranOP.Poruka(this, "Tekst nije pročitan: " + greska); return; }
            if (pregled.Zadaci.Count(z => z.Vrsta != VrstaZadatka.Rasprema) == 0) { EkranOP.Poruka(this, "U tekstu nema nijednog zadatka lokomotive."); return; }
            List<StavkaTeksta> van = pregled.Neprepoznato.Keys.ToList();
            if (van.Count > 0)
            {
                Func<string, string> kratko = s => { s = s.Trim().Replace("\n", " "); return s.Length > 110 ? s.Substring(0, 109) + "…" : s; };
                if (!EkranOP.Potvrdi(this, "Ovo nije prepoznato i NEĆE ući u plan (" + van.Count + "):\n\n" + string.Join("\n", van.Take(15).Select(x => "• " + (pregled.Pasusi[x.Pasus - 1].Loks.Count == 0 ? "" : pregled.Pasusi[x.Pasus - 1].Naslov + ": ") + kratko(x.Tekst))) + (van.Count > 15 ? "\n… i još " + (van.Count - 15) : "") + "\n\nNastaviti bez toga?")) return;
            }
            if (pregled.Proveriti > 0 && !EkranOP.Potvrdi(this, "Zadataka za proveru: " + pregled.Proveriti + ". Gde nije ništa izabrano, važi ono što piše u koloni „Program je razumeo“.\n\nNapraviti plan?")) return;
            DialogResult = DialogResult.OK;
        }
    }
}
