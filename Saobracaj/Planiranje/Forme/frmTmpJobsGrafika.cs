using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Grafički prikaz plana (dorada v6, odeljak 3): mapa u izabranom trenutku, vremenska traka, grafikon pruge i tabla „U ovom trenutku“.
    // Samo prikazuje poslednji učitani plan forme tmpJOBS: ne čita bazu, ne upisuje, ne računa plan i ne menja ga.
    internal sealed class frmTmpJobsGrafika : Form
    {
        // Sve što se iz plana pripremi van UI niti; prikaz ga dalje samo čita.
        private sealed class Podaci
        {
            internal PlanTmp Plan;
            internal string Naslov;
            internal TmpStanje Stanje;
            internal PlanKontekst Kontekst;
            internal DataTable Mreza;
            internal GeometrijaMreze Geometrija;
            internal List<ZatvorUVremenu> Zatvori = new List<ZatvorUVremenu>();
            internal List<PravacPruge> Pravci;
            internal HashSet<int> MestaZaStajanje;
            internal Dictionary<int, bool?> Dvokolosecna;
            internal Func<int, int> Redni;
            internal string Napomena;
            internal string Naziv(int? id) { return id.HasValue ? Kontekst.Naziv(id) : ""; }
        }

        private sealed class StavkaPravca
        {
            internal PravacPruge Pravac;
            internal string Tekst;
            public override string ToString() { return Tekst; }
        }

        private sealed class Stavka
        {
            internal int ID;
            internal string Tekst;
            public override string ToString() { return Tekst; }
        }

        private readonly KontrolaMapeStanja mapa = new KontrolaMapeStanja { Dock = DockStyle.Fill };
        private readonly KontrolaTrakePlana traka = new KontrolaTrakePlana { Dock = DockStyle.Fill };
        private readonly KontrolaGrafikonaPruge grafikon = new KontrolaGrafikonaPruge { Dock = DockStyle.Fill };
        private readonly DataGridView tabla = frmTmpJobsPlan.SlobodnaTabela();
        private readonly TabControl tabovi = new TabControl { Dock = DockStyle.Fill };
        private readonly TrackBar klizac = new TrackBar { Dock = DockStyle.Fill, AutoSize = false, TickFrequency = 60, SmallChange = 5, LargeChange = 60 };
        private readonly Label lblVreme = new Label { Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleCenter };
        private readonly Label lblNapomena = new Label { Dock = DockStyle.Top, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Visible = false };
        private readonly Label lblSusreti = new Label();
        private readonly CheckBox chkZadrzi = new CheckBox { Text = "Zadrži ovaj plan" }, chkSaZadatkom = new CheckBox { Text = "Samo sa zadatkom", Checked = true }, chkAuto = new CheckBox { Text = "Prikaži automobile", Checked = true }, chkOstalo = new CheckBox { Text = "Prikaži ostalo osoblje" };
        private readonly ComboBox cboBrzina = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, cboOJ = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, cboPravac = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox cboOd = NoviIzborStanice(), cboDo = NoviIzborStanice();
        private readonly CheckedListBox listaLok = new CheckedListBox { CheckOnClick = true, BorderStyle = BorderStyle.None, IntegralHeight = false };
        private readonly ToolTip savet = new ToolTip { AutoPopDelay = 20000 };
        private readonly Timer sat = new Timer { Interval = 40 };
        private readonly Stopwatch proteklo = new Stopwatch();
        private Button btnPusti, btnLok, btnPoLok, btnPoLjudima;
        private ToolStripDropDown padLok;
        private SplitContainer podelaDesno, podelaMape;

        private Podaci podaci, cekaju;
        private PrikazGrafike prikaz;
        private IzborGrafike izbor;
        private DateTime vreme;
        private bool pusteno, poLjudima, punjenje, mapaKasni;
        private int redniUcitavanja, tablaPre;
        private readonly HashSet<int> skriveneLok = new HashSet<int>();

        // Dvoklik: plan koji je ovde prikazan, zadatak i lokomotiva; forma tmpJOBS otvara isti zadatak.
        internal event Action<PlanTmp, int, int?> OtvoriZadatak;

        internal frmTmpJobsGrafika()
        {
            Text = "Grafički prikaz plana";
            Font = Theme.Tekstualni(9.5f);
            BackColor = Color.White;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = new Size(Theme.Dp(900), Theme.Dp(560));
            Slozi();
            Povezi();
            PostaviMesto();
        }

        private static ComboBox NoviIzborStanice() { return new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems }; }

        // ---------- raspored ----------

        private void Slozi()
        {
            btnPusti = frmTmpJobsPlan.Dugme("Zaustavi", Pusti, true);
            cboBrzina.Width = Theme.Dp(110);
            foreach (int b in new[] { 5, 15, 30, 60 }) cboBrzina.Items.Add(new Stavka { ID = b, Tekst = b + " min/s" });
            cboBrzina.SelectedIndex = 1;
            cboOJ.Width = Theme.Dp(140);
            btnLok = frmTmpJobsPlan.Dugme("Lokomotive: sve (00 od 00)", () => padLok.Show(btnLok, 0, btnLok.Height));
            btnPoLok = frmTmpJobsPlan.Dugme("Po lokomotivama", () => PoRedovima(false));
            btnPoLjudima = frmTmpJobsPlan.Dugme("Po ljudima", () => PoRedovima(true));
            savet.SetToolTip(cboBrzina, "Koliko minuta plana prođe u jednoj sekundi.");
            savet.SetToolTip(chkZadrzi, "Prozor više ne prati formu tmpJOBS: ostaje na ovom planu dok se kvačica ne skine.");

            FlowLayoutPanel gore = frmTmpJobsPlan.Traka(frmTmpJobsPlan.Dugme("◄ 5 min", () => Pomeri(-5)), btnPusti, frmTmpJobsPlan.Dugme("5 min ►", () => Pomeri(5)), cboBrzina, frmTmpJobsPlan.Dugme("Sada", () => { Zaustavi(); Postavi(DateTime.Now, true); }),
                btnPoLok, btnPoLjudima, btnLok, new Label { Text = "OJ" }, cboOJ, chkSaZadatkom, chkAuto, chkOstalo, chkZadrzi, frmTmpJobsPlan.Dugme("Ceo plan", CeoPlan), frmTmpJobsPlan.Dugme("Sačuvaj sliku", SacuvajSliku), frmTmpJobsPlan.Dugme("Štampaj traku", Stampaj));
            btnPusti.Text = "Pusti";

            var red = new Panel { Dock = DockStyle.Top, Height = Theme.Dp(34), Padding = new Padding(Theme.Dp(6), 0, Theme.Dp(6), 0) };
            lblVreme.Width = Theme.Dp(130);
            lblVreme.Font = Theme.Tekstualni(12f, true);
            lblVreme.ForeColor = Theme.Akcent;
            red.Controls.Add(klizac);
            red.Controls.Add(lblVreme);
            lblNapomena.Height = Theme.Dp(24);
            lblNapomena.BackColor = BojeGrafike.PaznjaPodloga;
            lblNapomena.Padding = new Padding(Theme.Dp(8), 0, 0, 0);

            podelaMape = frmTmpJobsPlan.Podela(Orientation.Horizontal);
            podelaMape.Panel1.Controls.Add(mapa);
            podelaMape.Panel2.Controls.Add(traka);
            var s1 = new TabPage("Mapa i traka") { BackColor = Color.White };
            s1.Controls.Add(podelaMape);

            cboPravac.Width = Theme.Dp(420);
            cboOd.Width = cboDo.Width = Theme.Dp(170);
            var s2 = new TabPage("Grafikon pruge") { BackColor = Color.White };
            s2.Controls.Add(grafikon);
            s2.Controls.Add(frmTmpJobsPlan.Traka(new Label { Text = "Pravac" }, cboPravac, new Label { Text = "ili od" }, cboOd, new Label { Text = "do" }, cboDo, frmTmpJobsPlan.Dugme("Prikaži pravac", ZadatPravac), lblSusreti));
            tabovi.TabPages.AddRange(new[] { s1, s2 });
            ThemeApplier.TabeviNovogIzgleda(tabovi);

            frmTmpJobsPlan.Kolona(tabla, "Lok", "Lok.", 74);
            frmTmpJobsPlan.Kolona(tabla, "Gde", "Gde je", 100, true);
            frmTmpJobsPlan.Kolona(tabla, "Sta", "Šta vozi", 92, true);
            frmTmpJobsPlan.Kolona(tabla, "Ko", "Ko vozi", 88);
            frmTmpJobsPlan.Kolona(tabla, "Dalje", "Sledeće", 118, true);
            podelaDesno = frmTmpJobsPlan.Podela(Orientation.Vertical);
            podelaDesno.FixedPanel = FixedPanel.Panel2;
            podelaDesno.Panel1.Controls.Add(tabovi);
            podelaDesno.Panel2.Controls.Add(frmTmpJobsPlan.Odeljak("U ovom trenutku", null, tabla));

            FlowLayoutPanel legenda = frmTmpJobsPlan.Traka();
            legenda.Dock = DockStyle.Bottom;
            legenda.BackColor = Theme.ZaglavljeTabele;
            Action<Color, string> z = (b, t) => legenda.Controls.Add(new Label { Text = t, ForeColor = b, AutoSize = true, Font = Theme.Tekstualni(9f), Margin = new Padding(Theme.Dp(6), Theme.Dp(2), Theme.Dp(4), Theme.Dp(2)) });
            z(BojeGrafike.Voz, "■ voz");
            z(BojeGrafike.Rezi, "◇ reži (isprekidan okvir)");
            z(Theme.TekstSporedni, "● stoji");
            z(BojeGrafike.Manevra, "▣ manevra i rad u stanici");
            z(BojeGrafike.Auto, "● automobil i broj ljudi");
            z(BojeGrafike.Voz, "▨ putnik u vozu");
            z(Theme.TekstSporedni, "▨ čekanje");
            z(Theme.Tekst, "▼ smena posade");
            z(BojeGrafike.Problem, "● problem: bez mašinovođe, bez povratka, kršenje pravila");
            z(ColorTranslator.FromHtml("#9A7400"), "▲ upozorenje: čeka duže od 2 h, kasni, masa nije proverena");
            z(BojeGrafike.Zatvor, "▬ zatvorena pruga");
            z(BojeGrafike.Kolosek, "▬ zatvoren kolosek");

            Controls.Add(podelaDesno);
            Controls.Add(lblNapomena);
            Controls.Add(red);
            Controls.Add(gore);
            Controls.Add(legenda);

            listaLok.Font = Theme.Tekstualni(9.5f);
            listaLok.Size = new Size(Theme.Dp(190), Theme.Dp(320));
            var sve = new LinkLabel { Text = "Označi sve", Dock = DockStyle.Top, Height = Theme.Dp(24), Font = Theme.Tekstualni(9f), TextAlign = ContentAlignment.MiddleLeft };
            var nijedna = new LinkLabel { Text = "Skini sve", Dock = DockStyle.Top, Height = Theme.Dp(24), Font = Theme.Tekstualni(9f), TextAlign = ContentAlignment.MiddleLeft };
            sve.Click += (s, e) => OznaciSve(true);
            nijedna.Click += (s, e) => OznaciSve(false);
            var okvir = new Panel { Size = new Size(Theme.Dp(190), Theme.Dp(368)), BackColor = Color.White };
            listaLok.Dock = DockStyle.Fill;
            okvir.Controls.Add(listaLok);
            okvir.Controls.Add(nijedna);
            okvir.Controls.Add(sve);
            padLok = new ToolStripDropDown { Padding = Padding.Empty };
            padLok.Items.Add(new ToolStripControlHost(okvir) { AutoSize = false, Size = okvir.Size, Margin = Padding.Empty, Padding = Padding.Empty });
            OznaciPrekidac();
        }

        private void Povezi()
        {
            klizac.ValueChanged += (s, e) => { if (!punjenje && podaci != null) { Zaustavi(); Postavi(podaci.Stanje.Od.AddMinutes(klizac.Value), true); } };
            chkZadrzi.CheckedChanged += (s, e) => { if (!chkZadrzi.Checked && cekaju != null) { Podaci p = cekaju; cekaju = null; PrikaziSigurno(p); } };
            chkSaZadatkom.CheckedChanged += (s, e) => Filtriraj();
            chkAuto.CheckedChanged += (s, e) => Filtriraj();
            chkOstalo.CheckedChanged += (s, e) => Filtriraj();
            cboOJ.SelectedIndexChanged += (s, e) => { if (!punjenje) Filtriraj(); };
            listaLok.ItemCheck += (s, e) =>
            {
                if (punjenje) return;
                int id = ((Stavka)listaLok.Items[e.Index]).ID;
                if (e.NewValue == CheckState.Checked) skriveneLok.Remove(id); else skriveneLok.Add(id);
                Filtriraj();
            };
            cboPravac.SelectedIndexChanged += (s, e) => { if (!punjenje) PrikaziPravac(); };
            tabovi.SelectedIndexChanged += (s, e) => { if (tabovi.SelectedIndex == 1) PrikaziPravac(); };
            foreach (VremenskaKontrola k in new VremenskaKontrola[] { traka, grafikon })
            {
                k.VremeIzabrano += t => { Zaustavi(); Postavi(t, false); };
                k.Izabrano += i => Izaberi(i, false);
                k.Dvoklik += p => Otvori(p.ZadatakRB, p.LokomotivaID);
                k.OznakaIzabrana += o => { Zaustavi(); Postavi(o.Vreme, true); IzaberiOznaku(o); };
            }
            mapa.Izabrano += i => Izaberi(i, true);
            mapa.Dvoklik += DvoklikNaMapi;
            mapa.Taster += k => Taster(k);
            tabla.CellClick += (s, e) => { if (e.RowIndex >= 0) Izaberi(new IzborGrafike(VrstaIzbora.Lokomotiva, (int)tabla.Rows[e.RowIndex].Tag), true); };
            tabla.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) DvoklikNaMapi(new IzborGrafike(VrstaIzbora.Lokomotiva, (int)tabla.Rows[e.RowIndex].Tag)); };
            sat.Tick += (s, e) => Otkucaj();
            FormClosing += (s, e) => Zapamti();
            Disposed += (s, e) => { sat.Dispose(); savet.Dispose(); padLok.Dispose(); };
        }

        // ---------- plan ----------

        // Poziva forma tmpJOBS posle svakog prikaza plana. Priprema ide van UI niti; stariji odgovor se odbacuje.
        internal async void Primi(PlanTmp plan, UlazPlana ulaz, DataTable mreza, Dictionary<int, double[]> koordinate, Func<int, int> redni)
        {
            int moj = ++redniUcitavanja;
            if (plan == null || ulaz == null || mreza == null || koordinate == null) return;
            GeometrijaMreze geo = podaci != null && podaci.Mreza == mreza ? podaci.Geometrija : null;
            Podaci p;
            try { p = await Task.Run(() => Pripremi(plan, ulaz, mreza, koordinate, redni, geo)); }
            catch (Exception ex) { if (!IsDisposed && moj == redniUcitavanja) Napomena("Plan nije mogao da se prikaže: " + ex.Message); return; }
            if (IsDisposed || moj != redniUcitavanja) return;
            if (chkZadrzi.Checked && podaci != null) { cekaju = p; return; }
            PrikaziSigurno(p);
        }

        // Plan koji se ne može prikazati ne sme da obori ni prozor ni formu tmpJOBS.
        private void PrikaziSigurno(Podaci p)
        {
            try { Prikazi(p); }
            catch (Exception ex) { punjenje = false; Napomena("Plan nije mogao da se prikaže: " + ex.Message); }
        }

        private static Podaci Pripremi(PlanTmp plan, UlazPlana ulaz, DataTable mreza, Dictionary<int, double[]> koordinate, Func<int, int> redni, GeometrijaMreze geo)
        {
            // Svoj kontekst: indeksi se prave pri prvom čitanju, a forma u isto vreme može da računa nad svojim.
            PlanKontekst u = ulaz.Kontekst;
            var k = new PlanKontekst { Graf = u.Graf, Veze = u.Veze, Telegrami = u.Telegrami, NaziviStanica = u.NaziviStanica, MestaPruga = u.MestaPruga, PrugeBezZnanja = u.PrugeBezZnanja, Sada = u.Sada };
            var p = new Podaci { Plan = plan, Kontekst = k, Mreza = mreza, Redni = redni, MestaZaStajanje = ulaz.MestaZaStajanje };
            p.Naslov = "Grafički prikaz plana – " + IzvorPlana.Naziv(plan.Izvor) + ", v" + plan.Verzija + (plan.Potvrdjen ? " (potvrđen)" : "") + ", " + plan.Od.ToString("dd.MM.yyyy. HH:mm") + " – " + plan.Do.ToString("dd.MM.yyyy. HH:mm");
            p.Stanje = new TmpStanje(plan, id => k.Naziv(id));
            p.Geometrija = geo ?? new GeometrijaMreze(mreza, koordinate, k.Veze);
            p.Pravci = TmpGrafikonPruge.Pravci(plan);
            if (!p.Stanje.ImaPrevoz) p.Napomena = "Ova verzija plana nema podatke o prevozu osoblja: dolazak, povratak i automobili se ne prikazuju, a sati se računaju od početka rada.";
            var z = new TmpZatvori(k, ulaz.Parametri);
            p.Zatvori = TmpGrafikonPruge.Zatvori(z, p.Stanje.Od, p.Stanje.Do);
            p.Dvokolosecna = k.Veze.GroupBy(v => v.ID).ToDictionary(g => g.Key, g => z.Dvokolosecna(g.First()));
            return p;
        }

        private void Napomena(string t)
        {
            lblNapomena.Text = t ?? "";
            lblNapomena.Visible = !string.IsNullOrEmpty(t);
        }

        private void Prikazi(Podaci p)
        {
            bool prvi = podaci == null;
            podaci = p;
            Text = p.Naslov;
            Napomena(p.Napomena);
            punjenje = true;
            klizac.Maximum = Math.Max(1, (int)(p.Stanje.Do - p.Stanje.Od).TotalMinutes);
            object bio = cboOJ.SelectedItem;
            cboOJ.Items.Clear();
            cboOJ.Items.Add(new Stavka { ID = 0, Tekst = "sve" });
            foreach (Stavka s in p.Stanje.Ljudi.Where(c => c.OJStanicaID.HasValue).Select(c => c.OJStanicaID.Value).Distinct().Select(id => new Stavka { ID = id, Tekst = p.Naziv(id) }).OrderBy(s => s.Tekst, StringComparer.CurrentCulture)) cboOJ.Items.Add(s);
            cboOJ.SelectedIndex = bio == null ? 0 : Math.Max(0, cboOJ.Items.Cast<Stavka>().ToList().FindIndex(s => s.ID == ((Stavka)bio).ID));
            if (prvi || cboOd.Items.Count == 0)
            {
                object[] st = p.Kontekst.Veze.SelectMany(v => new[] { v.A, v.B }).Distinct().Select(id => new Stavka { ID = id, Tekst = p.Naziv(id) }).OrderBy(s => s.Tekst, StringComparer.CurrentCulture).ToArray<object>();
                cboOd.Items.AddRange(st);
                cboDo.Items.AddRange(st);
            }
            // Izabran pravac ostaje i posle izmene plana.
            var pre = cboPravac.SelectedItem as StavkaPravca;
            cboPravac.Items.Clear();
            foreach (PravacPruge x in p.Pravci) cboPravac.Items.Add(new StavkaPravca { Pravac = x, Tekst = NazivPravca(x) + " · " + x.Duzina.ToString("0") + " km · vožnji " + x.Vozova });
            int isti = pre == null ? -1 : cboPravac.Items.Cast<StavkaPravca>().ToList().FindIndex(x => x.Pravac.Stanice.SequenceEqual(pre.Pravac.Stanice));
            if (pre != null && isti < 0 && pre.Pravac.Vozova < 0) { cboPravac.Items.Insert(0, pre); isti = 0; }
            if (cboPravac.Items.Count > 0) cboPravac.SelectedIndex = Math.Max(0, isti);
            punjenje = false;
            traka.PostaviVremena(p.Stanje.Od, p.Stanje.Do);
            grafikon.PostaviVremena(p.Stanje.Od, p.Stanje.Do);
            traka.Oznake = grafikon.Oznake = p.Stanje.Oznake;
            if (!Postoji(izbor)) izbor = default(IzborGrafike);
            if (prvi || vreme < p.Stanje.Od || vreme > p.Stanje.Do) vreme = Ogranici(DateTime.Now);
            Filtriraj();
            Postavi(vreme, true);
        }

        private string NazivPravca(PravacPruge x) { return podaci.Naziv(x.Stanice[0]) + " – " + podaci.Naziv(x.Stanice[x.Stanice.Count - 1]); }

        private bool Postoji(IzborGrafike i)
        {
            switch (i.Vrsta)
            {
                case VrstaIzbora.Lokomotiva: return podaci.Stanje.PoLokomotivi.ContainsKey(i.ID);
                case VrstaIzbora.Covek: return podaci.Stanje.Ljudi.Any(c => c.DeSifra == i.ID);
                case VrstaIzbora.Auto: return podaci.Stanje.Automobili.Any(a => a.Kljuc == i.ID);
                default: return true;
            }
        }

        // ---------- filteri ----------

        private void Filtriraj()
        {
            if (podaci == null || punjenje) return;
            TmpStanje s = podaci.Stanje;
            var oj = cboOJ.SelectedItem as Stavka;
            int ojId = oj == null ? 0 : oj.ID;
            HashSet<int> izOJ = ojId == 0 ? null : new HashSet<int>(s.Ljudi.Where(c => c.OJStanicaID == ojId).Select(c => c.DeSifra));
            List<int> moguce = s.PoLokomotivi.Where(x => !chkSaZadatkom.Checked || x.Value.Any(z => !z.Stajanje)).Select(x => x.Key).ToList();
            var p = new PrikazGrafike { Stanje = s, Naziv = podaci.Naziv, OstaloOsoblje = chkOstalo.Checked };
            moguce = moguce.OrderBy(id => p.Lok(id), StringComparer.Ordinal).ToList();
            p.Lokomotive = moguce.Where(id => !skriveneLok.Contains(id) && (izOJ == null || s.Posada[id].Any(m => izOJ.Contains(m.DeSifra.Value)))).ToList();
            var lok = new HashSet<int>(p.Lokomotive);
            bool deoLok = moguce.Any(skriveneLok.Contains);
            p.Ljudi = s.Ljudi.Where(c => (c.Masinovodja || chkOstalo.Checked) && (izOJ == null || izOJ.Contains(c.DeSifra)) && (!deoLok || c.Delovi.Any(d => d.LokomotivaID.HasValue && lok.Contains(d.LokomotivaID.Value))))
                .OrderBy(c => c.Masinovodja ? 0 : 1).ThenBy(c => podaci.Naziv(c.OJStanicaID), StringComparer.CurrentCulture).ThenBy(c => c.Osoba, StringComparer.CurrentCulture).ToList();
            var ljudi = new HashSet<int>(p.Ljudi.Select(c => c.DeSifra));
            if (chkAuto.Checked) p.Automobili = s.Automobili.Where(a => (a.Voznje.Count > 0 || !chkSaZadatkom.Checked) && (izOJ == null && !deoLok || a.Voznje.Any(v => v.Putnici.Any(q => ljudi.Contains(q.DeSifra))))).ToList();
            prikaz = p;

            punjenje = true;
            listaLok.BeginUpdate();
            // Lista je otvorena dok se u njoj menja: puni se samo kad su lokomotive druge.
            if (!listaLok.Items.Cast<Stavka>().Select(x => x.ID).SequenceEqual(moguce))
            {
                listaLok.Items.Clear();
                foreach (int id in moguce) listaLok.Items.Add(new Stavka { ID = id, Tekst = p.Lok(id) }, !skriveneLok.Contains(id));
            }
            listaLok.EndUpdate();
            punjenje = false;
            btnLok.Text = "Lokomotive: " + (deoLok ? moguce.Count(id => !skriveneLok.Contains(id)) + " od " + moguce.Count : "sve (" + moguce.Count + ")") + " ▾";

            traka.Prikazi(p, poLjudima);
            mapa.Prikazi(p, podaci.Mreza, podaci.Geometrija, podaci.Zatvori);
            if (tabovi.SelectedIndex == 1) PrikaziPravac();
            NapuniTablu();
            Istakni(false);
            Postavi(vreme, false);
        }

        private void OznaciSve(bool da)
        {
            punjenje = true;
            for (int i = 0; i < listaLok.Items.Count; i++)
            {
                int id = ((Stavka)listaLok.Items[i]).ID;
                listaLok.SetItemChecked(i, da);
                if (da) skriveneLok.Remove(id); else skriveneLok.Add(id);
            }
            punjenje = false;
            Filtriraj();
        }

        private void PoRedovima(bool ljudi)
        {
            poLjudima = ljudi;
            OznaciPrekidac();
            if (prikaz == null) return;
            traka.Prikazi(prikaz, ljudi);
            traka.Istakni(izbor, true);
        }

        private void OznaciPrekidac()
        {
            ThemeApplier.StilDugmeta(btnPoLok, !poLjudima);
            ThemeApplier.StilDugmeta(btnPoLjudima, poLjudima);
        }

        // ---------- vreme ----------

        private DateTime Ogranici(DateTime t) { return t < podaci.Stanje.Od ? podaci.Stanje.Od : t > podaci.Stanje.Do ? podaci.Stanje.Do : t; }

        private void Pomeri(int min) { if (podaci == null) return; Zaustavi(); Postavi(vreme.AddMinutes(min), true); }

        private void Pusti()
        {
            if (podaci == null) return;
            if (pusteno) { Zaustavi(); return; }
            if (vreme >= podaci.Stanje.Do) Postavi(podaci.Stanje.Od, true);
            pusteno = true;
            btnPusti.Text = "Zaustavi";
            proteklo.Restart();
            sat.Start();
        }

        private void Zaustavi()
        {
            if (!pusteno) return;
            pusteno = false;
            btnPusti.Text = "Pusti";
            mapaKasni = true;
            NapuniTablu();
        }

        // Linija, klizač i sat odmah; mapa i tabla na sledeći otkucaj, da brzo pomeranje ne zaostaje.
        private void Postavi(DateTime t, bool prati)
        {
            if (podaci == null) return;
            vreme = Ogranici(t);
            traka.PostaviVreme(vreme, prati);
            grafikon.PostaviVreme(vreme, prati);
            lblVreme.Text = vreme.ToString("dd.MM. HH:mm");
            punjenje = true;
            klizac.Value = Math.Max(0, Math.Min(klizac.Maximum, (int)(vreme - podaci.Stanje.Od).TotalMinutes));
            punjenje = false;
            mapaKasni = true;
            sat.Start();
        }

        private void Otkucaj()
        {
            if (pusteno)
            {
                double s = Math.Min(0.5, proteklo.Elapsed.TotalSeconds);
                proteklo.Restart();
                Postavi(vreme.AddMinutes(s * ((Stavka)cboBrzina.SelectedItem).ID), true);
                if (vreme >= podaci.Stanje.Do) Zaustavi();
            }
            if (mapaKasni && prikaz != null)
            {
                mapaKasni = false;
                StanjeUTrenutku x = podaci.Stanje.Stanje(vreme);
                if (tabovi.SelectedIndex == 0) mapa.Postavi(x);
                // Tabla se pri puštanju osvežava četiri puta u sekundi: brže se ne može pročitati.
                if (!pusteno || Math.Abs(Environment.TickCount - tablaPre) >= 250) OsveziTablu(x);
            }
            if (!pusteno && !mapaKasni) sat.Stop();
        }

        // ---------- tabla „U ovom trenutku“ ----------

        private void NapuniTablu()
        {
            if (prikaz == null) return;
            if (!tabla.Rows.Cast<DataGridViewRow>().Select(r => (int)r.Tag).SequenceEqual(prikaz.Lokomotive))
            {
                tabla.Rows.Clear();
                foreach (int id in prikaz.Lokomotive)
                {
                    DataGridViewRow r = tabla.Rows[tabla.Rows.Add(prikaz.Lok(id))];
                    r.Tag = id;
                    r.Cells["Lok"].Style.Font = Theme.Tekstualni(9f, true);
                }
                tabla.ClearSelection();
            }
            OsveziTablu(podaci.Stanje.Stanje(vreme));
        }

        private void OsveziTablu(StanjeUTrenutku x)
        {
            tablaPre = Environment.TickCount;
            Dictionary<int, StanjeLokomotive> d = x.Lokomotive.ToDictionary(s => s.LokomotivaID);
            foreach (DataGridViewRow r in tabla.Rows)
            {
                StanjeLokomotive s = d[(int)r.Tag];
                string gde = s.Mesto.Krece ? prikaz.Naziv(s.Mesto.OdID) + " – " + prikaz.Naziv(s.Mesto.DoID) : s.Mesto.OdID.HasValue ? prikaz.Naziv(s.Mesto.OdID) : "nepoznato";
                string sta = s.PreveziSe ? "prevozi se" : s.Rad == RadLokomotive.Voz ? PrikazGrafike.Kola(s.Zadatak) : s.Rad == RadLokomotive.Rezi ? "reži" : s.Rad == RadLokomotive.Manevra ? "manevra" : "stoji";
                Celija(r, "Gde", gde, null);
                Celija(r, "Sta", sta, s.Rad == RadLokomotive.Voz ? BojeGrafike.Voz : s.Rad == RadLokomotive.Rezi ? BojeGrafike.Rezi : s.Rad == RadLokomotive.Manevra ? BojeGrafike.Manevra : Theme.TekstSporedni);
                Celija(r, "Ko", s.BezVozaca ? "nema" : PrikazGrafike.Prezime(s.Vozac), s.BezVozaca ? BojeGrafike.Problem : Theme.Tekst);
                Celija(r, "Dalje", Sledece(s, x.Vreme), null);
            }
        }

        private static void Celija(DataGridViewRow r, string kolona, string t, Color? boja)
        {
            DataGridViewCell c = r.Cells[kolona];
            if (!Equals(c.Value, t)) { c.Value = t; c.ToolTipText = t; }
            if (boja.HasValue && c.Style.ForeColor != boja.Value) c.Style.ForeColor = boja.Value;
        }

        private string Sledece(StanjeLokomotive s, DateTime t)
        {
            // Nova posada može da preuzme pre polaska ili dolaska.
            MestoOsoblja m = podaci.Stanje.Posada[s.LokomotivaID].FirstOrDefault(q => q.Od > t);
            if (m != null && m.DeSifra != s.VozacID && (!s.SledeceVreme.HasValue || m.Od < s.SledeceVreme.Value)) return m.Od.ToString("HH:mm") + " preuzima " + PrikazGrafike.Prezime(m.Osoba);
            if (!s.SledeceVreme.HasValue) return "nema zadatka";
            return s.SledeceVreme.Value.ToString("HH:mm") + (s.Mesto.Krece ? " stiže: " + prikaz.Naziv(s.Zadatak.DoID) : s.Rad == RadLokomotive.Manevra ? " kraj manevre" : s.Sledeci.Voznja ? " za: " + prikaz.Naziv(s.Sledeci.DoID) : " " + VrstaZadatka.Naziv(s.Sledeci.Vrsta).ToLowerInvariant());
        }

        // ---------- izbor ----------

        private void Izaberi(IzborGrafike i, bool dovedi)
        {
            if (prikaz == null) return;
            izbor = i;
            Istakni(dovedi);
        }

        private void Istakni(bool dovedi)
        {
            traka.Istakni(izbor, dovedi);
            grafikon.Istakni(izbor);
            mapa.Istakni(izbor);
            foreach (DataGridViewRow r in tabla.Rows) r.Selected = izbor.Vrsta == VrstaIzbora.Lokomotiva && (int)r.Tag == izbor.ID;
        }

        private void IzaberiOznaku(OznakaPlana o)
        {
            if (o.DeSifra.HasValue) Izaberi(new IzborGrafike(VrstaIzbora.Covek, o.DeSifra.Value), true);
            else if (o.LokomotivaID.HasValue && podaci.Stanje.PoLokomotivi.ContainsKey(o.LokomotivaID.Value)) Izaberi(new IzborGrafike(VrstaIzbora.Lokomotiva, o.LokomotivaID.Value), true);
        }

        private void DvoklikNaMapi(IzborGrafike i)
        {
            if (podaci == null) return;
            StanjeUTrenutku x = podaci.Stanje.Stanje(vreme);
            if (i.Vrsta == VrstaIzbora.Lokomotiva)
            {
                StanjeLokomotive s = x.Lokomotive.FirstOrDefault(q => q.LokomotivaID == i.ID);
                if (s == null) return;
                ZadatakPlana z = s.Zadatak != null && !s.Zadatak.Stajanje ? s.Zadatak : s.Sledeci ?? podaci.Stanje.PoLokomotivi[i.ID].LastOrDefault(q => !q.Stajanje);
                Otvori(z == null ? (int?)null : z.RB, i.ID);
            }
            else if (i.Vrsta == VrstaIzbora.Covek)
            {
                CovekPlana c = podaci.Stanje.Ljudi.FirstOrDefault(q => q.DeSifra == i.ID);
                DeoDana d = c == null ? null : c.Delovi.Where(q => q.Mesto != null).OrderBy(q => q.Od <= vreme && q.Do > vreme ? 0 : q.Od > vreme ? 1 : 2).ThenBy(q => Math.Abs((q.Od - vreme).TotalMinutes)).FirstOrDefault();
                if (d != null) Otvori(d.Mesto.ZadatakRB, d.LokomotivaID);
            }
            else
            {
                StanjeAuta a = x.Automobili.FirstOrDefault(q => q.Kljuc == i.ID);
                VoznjaAuta v = a == null ? null : a.Voznja ?? podaci.Stanje.Automobili.First(q => q.Kljuc == i.ID).Voznje.OrderBy(q => Math.Abs((q.Polazak - vreme).TotalMinutes)).FirstOrDefault();
                if (v != null) Otvori(podaci.Plan.Putovanja.Where(q => q.VoznjaRB == v.RB && q.ZadatakRB.HasValue).Select(q => q.ZadatakRB).FirstOrDefault(), null);
            }
        }

        private void Otvori(int? rb, int? lok)
        {
            if (rb.HasValue && podaci != null) OtvoriZadatak?.Invoke(podaci.Plan, rb.Value, lok);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            // Dok se kuca naziv stanice ili bira iz liste, strelice pripadaju tom polju.
            Control c = ActiveControl;
            while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
            if (!(c is ComboBox) && Taster(k)) return true;
            return base.ProcessCmdKey(ref msg, k);
        }

        private bool Taster(Keys k)
        {
            switch (k)
            {
                case Keys.Left: Pomeri(-5); return true;
                case Keys.Right: Pomeri(5); return true;
                case Keys.Escape: Izaberi(default(IzborGrafike), false); return true;
                default: return false;
            }
        }

        private void CeoPlan()
        {
            mapa.Uklopi(true);
            traka.CeoPeriod();
            grafikon.CeoPeriod();
        }

        // ---------- grafikon pruge ----------

        private void PrikaziPravac()
        {
            if (prikaz == null) return;
            var x = cboPravac.SelectedItem as StavkaPravca;
            grafikon.Prikazi(prikaz, x == null ? null : x.Pravac, podaci.Zatvori, id => podaci.MestaZaStajanje.Count == 0 || podaci.MestaZaStajanje.Contains(id), v => { bool? d; return podaci.Dvokolosecna.TryGetValue(v, out d) ? d : null; }, podaci.Redni);
            grafikon.Istakni(izbor);
            grafikon.PostaviVreme(vreme, true);
            lblSusreti.Text = grafikon.ZaProveru == 0 ? "" : "Van stanice, proveriti: " + grafikon.ZaProveru;
        }

        private int? Stanica(ComboBox c)
        {
            Stavka s = c.SelectedItem as Stavka ?? c.Items.Cast<Stavka>().FirstOrDefault(q => string.Equals(q.Tekst, c.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
            return s == null ? (int?)null : s.ID;
        }

        private void ZadatPravac()
        {
            if (podaci == null) return;
            int? od = Stanica(cboOd), doS = Stanica(cboDo);
            if (!od.HasValue || !doS.HasValue || od == doS) { EkranOP.Poruka(this, "Izabrati početnu i krajnju stanicu iz spiska."); return; }
            PravacPruge p = TmpGrafikonPruge.Put(podaci.Kontekst.Veze, od.Value, doS.Value);
            if (p == null) { EkranOP.Poruka(this, "Između ovih stanica nema puta u mreži."); return; }
            p.Vozova = -1;      // zadat ručno: ostaje u spisku i kad plan nema takvu rutu
            var s = new StavkaPravca { Pravac = p, Tekst = NazivPravca(p) + " · " + p.Duzina.ToString("0") + " km · zadat" };
            punjenje = true;
            for (int i = cboPravac.Items.Count - 1; i >= 0; i--) if (((StavkaPravca)cboPravac.Items[i]).Pravac.Vozova < 0) cboPravac.Items.RemoveAt(i);
            cboPravac.Items.Insert(0, s);
            cboPravac.SelectedIndex = 0;
            punjenje = false;
            PrikaziPravac();
        }

        // ---------- slika i štampa ----------

        [StructLayout(LayoutKind.Sequential)]
        private struct Okvir { public int L, T, R, B; }

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr h, int sta, out Okvir r, int velicina);

        private string ImeFajla { get { return "Plan " + podaci.Plan.Izvor + " v" + podaci.Plan.Verzija + " " + vreme.ToString("yyyy-MM-dd HHmm"); } }

        // Slika je ono što je na ekranu, sa mapom; pravi se pre nego što se otvori izbor fajla.
        private void SacuvajSliku()
        {
            if (podaci == null) return;
            Zaustavi();
            Refresh();
            Okvir o;
            Rectangle r = DwmGetWindowAttribute(Handle, 9, out o, Marshal.SizeOf(typeof(Okvir))) == 0 && o.R > o.L ? Rectangle.FromLTRB(o.L, o.T, o.R, o.B) : Bounds;
            using (var slika = new Bitmap(r.Width, r.Height))
            {
                if (!EkranOP.Izvrsi(this, () => { using (Graphics g = Graphics.FromImage(slika)) g.CopyFromScreen(r.Location, Point.Empty, r.Size); })) return;
                using (var d = new SaveFileDialog { Filter = "PNG slika|*.png", FileName = ImeFajla + ".png", Title = "Sačuvaj sliku" })
                    if (d.ShowDialog(this) == DialogResult.OK) EkranOP.Izvrsi(this, () => slika.Save(d.FileName, ImageFormat.Png));
            }
        }

        // A3 vodoravno, ceo period u širinu. Štampa se traka, a na drugom tabu grafikon pruge.
        private void Stampaj()
        {
            if (podaci == null || prikaz == null) return;
            EkranOP.Izvrsi(this, () =>
            {
                using (PrintDocument doc = Dokument()) using (var pregled = new PrintPreviewDialog { Document = doc, Width = Theme.Dp(1100), Height = Theme.Dp(800), StartPosition = FormStartPosition.CenterParent, ShowIcon = false })
                {
                    pregled.PrintPreviewControl.Zoom = 0.6;
                    pregled.ShowDialog(this);
                }
            });
        }

        internal PrintDocument Dokument()
        {
            bool pruga = tabovi.SelectedIndex == 1;
            VremenskaKontrola k = pruga ? (VremenskaKontrola)grafikon : traka;
            var doc = new PrintDocument { DocumentName = ImeFajla };
            doc.DefaultPageSettings.PaperSize = doc.PrinterSettings.IsValid ? doc.PrinterSettings.PaperSizes.Cast<PaperSize>().FirstOrDefault(q => q.Kind == PaperKind.A3) ?? new PaperSize("A3", 1169, 1654) : new PaperSize("A3", 1169, 1654);
            doc.DefaultPageSettings.Landscape = true;
            doc.DefaultPageSettings.Margins = new Margins(40, 40, 40, 40);
            List<int> strane = null;
            int i = 0;
            var x = cboPravac.SelectedItem as StavkaPravca;
            string naslov = podaci.Naslov + (pruga && x != null ? " · " + x.Tekst : "");
            doc.BeginPrint += (s, e) => { i = 0; strane = null; };
            doc.PrintPage += (s, e) =>
            {
                // Crta se u sliku od 200 tačaka po inču: isti crtač i ista slova kao na ekranu, samo uvećano.
                Rectangle m = e.MarginBounds;
                int sirina = Theme.Dp(1600), visina = (int)(sirina * (double)m.Height / m.Width), vrh = Theme.Dp(30), dno = Theme.Dp(24);
                if (strane == null) strane = k.Prelomi(visina - vrh - dno);
                float puta = m.Width * 2f / sirina;
                using (var slika = new Bitmap(m.Width * 2, m.Height * 2, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(slika)) using (var fn = new Font(Theme.Tekstualni(9f).FontFamily, Theme.Dp(17), FontStyle.Bold, GraphicsUnit.Pixel)) using (var fl = new Font(Theme.Tekstualni(9f).FontFamily, Theme.Dp(12), FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        g.Clear(Color.White);
                        g.ScaleTransform(puta, puta);
                        k.NacrtajStranu(g, new Rectangle(0, vrh, sirina, visina - vrh - dno), strane, i);
                        g.DrawString(naslov, fn, Brushes.Black, 0, 0);
                        g.DrawString((pruga ? "Isprekidano: reži. Osenčeno: zatvor. Žuti krug: ukrštanje ili sustizanje van stanice, proveriti." : "Puno: voz. Isprekidan okvir: reži. Šrafura: čekanje. Trougao: smena posade. Crveno: bez mašinovođe, bez povratka ili kršenje. Žuto: čeka duže od 2 h, kasni ili masa nije proverena.") + "   Strana " + (i + 1) + " od " + strane.Count, fl, Brushes.DimGray, 0, visina - Theme.Dp(18));
                    }
                    e.Graphics.DrawImage(slika, m);
                }
                e.HasMorePages = ++i < strane.Count;
            };
            return doc;
        }

        // ---------- mesto i veličina prozora (HKCU, samo ovaj korisnik Windows-a) ----------

        private const string Kljuc = @"Software\Saobracaj\Planiranje\GrafickiPrikaz";

        private void PostaviMesto()
        {
            StartPosition = FormStartPosition.Manual;
            Rectangle ekran = Screen.PrimaryScreen.WorkingArea;
            Bounds = new Rectangle(ekran.X + ekran.Width / 20, ekran.Y + ekran.Height / 20, ekran.Width * 9 / 10, ekran.Height * 9 / 10);
            int desno = Theme.Dp(520), dole = 0;
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Kljuc))
                {
                    int[] m = Brojevi(k == null ? null : k.GetValue("Mesto") as string, 5), p = Brojevi(k == null ? null : k.GetValue("Podele") as string, 2);
                    if (m != null)
                    {
                        var r = new Rectangle(m[0], m[1], m[2], m[3]);
                        // Monitor na kom je prozor bio možda više nije priključen.
                        if (Screen.AllScreens.Any(s => { Rectangle v = Rectangle.Intersect(s.WorkingArea, r); return v.Width > 200 && v.Height > 100; })) { Bounds = r; if (m[4] == 1) WindowState = FormWindowState.Maximized; }
                    }
                    if (p != null) { desno = p[0]; dole = p[1]; }
                }
            }
            catch (Exception ex) { OperationalDiagnostics.Write("Grafički prikaz plana – mesto prozora: " + ex.Message); }
            Shown += (s, e) => { frmTmpJobsPlan.Postavi(podelaDesno, podelaDesno.Width - Math.Min(desno, podelaDesno.Width / 2)); frmTmpJobsPlan.Postavi(podelaMape, podelaMape.Height - (dole > 0 ? dole : podelaMape.Height / 2)); };
        }

        private static int[] Brojevi(string t, int koliko)
        {
            int x;
            string[] d = (t ?? "").Split(',');
            return d.Length == koliko && d.All(q => int.TryParse(q, NumberStyles.Integer, CultureInfo.InvariantCulture, out x)) ? d.Select(q => int.Parse(q, CultureInfo.InvariantCulture)).ToArray() : null;
        }

        private void Zapamti()
        {
            try
            {
                Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Kljuc))
                {
                    if (k == null) return;
                    k.SetValue("Mesto", string.Join(",", r.X, r.Y, r.Width, r.Height, WindowState == FormWindowState.Maximized ? 1 : 0));
                    k.SetValue("Podele", (podelaDesno.Width - podelaDesno.SplitterDistance) + "," + (podelaMape.Height - podelaMape.SplitterDistance));
                }
            }
            catch (Exception ex) { OperationalDiagnostics.Write("Grafički prikaz plana – mesto prozora: " + ex.Message); }
        }
    }
}
