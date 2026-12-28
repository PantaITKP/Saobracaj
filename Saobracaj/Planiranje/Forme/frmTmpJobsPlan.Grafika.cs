using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Mapa plana i gantogrami. Crtaju se tek kad se njihov tab otvori, a posle svake izmene plana ponovo.
    public partial class frmTmpJobsPlan
    {
        // Deo putovanja jednog zadatka: jedna trasa ili deo bez trase (zahtev za ad hoc trasu).
        private sealed class DeoPutovanja
        {
            internal ZadatakPlana Z;
            internal DeoPuta Deo;
            internal DateTime Od, Do;
            internal List<int> Veze = new List<int>();
            // Zahtev za ad hoc trasu kome deo pripada; uzastopni delovi istog voza bez trase su jedan zahtev.
            internal Zahtev AdHoc;
        }

        private sealed class Zahtev
        {
            internal int OdID, DoID;
            internal decimal Km;
            internal DateTime Polazak;
            internal readonly List<ZadatakPlana> Zadaci = new List<ZadatakPlana>();
        }

        private static readonly Color BojaPredloga = ColorTranslator.FromHtml("#B26A00"), BojaRucno = ColorTranslator.FromHtml("#7B3FA0"), BojaSmene = ColorTranslator.FromHtml("#4F8FD9"), BojaManevre = ColorTranslator.FromHtml("#00796B");
        private readonly TabPage stranaMapa = new TabPage("Mapa plana"), stranaGantLok = new TabPage("Gantogram lokomotiva"), stranaGantOsoblje = new TabPage("Gantogram osoblja");
        private readonly KontrolaMapePlana mapa = new KontrolaMapePlana();
        private readonly GanttPanel gantLok = new GanttPanel { Dock = DockStyle.Fill, UrediSmene = true, NaslovImena = "Lokomotiva" };
        private readonly GanttPanel gantOsoblje = new GanttPanel { Dock = DockStyle.Fill, UrediSmene = true, NaslovImena = "Radnik" };
        private readonly ComboBox cboMapaLok = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, cboMapaPosao = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly CheckBox chkSamoUPlanu = new CheckBox { Text = "Samo radnici koji su u planu", Checked = true };
        private readonly DataGridView tabPutovanja = SlobodnaTabela();
        private readonly HashSet<TabPage> zastarelo = new HashSet<TabPage>();
        private List<DeoPutovanja> putovanja = new List<DeoPutovanja>();
        private DataTable mreza;
        private Dictionary<int, double[]> koordinate;
        private SplitContainer podelaMape;
        private bool punjenjeMape;

        private static Label Znacenje(Color boja, string tekst)
        {
            return new Label { Text = "■ " + tekst, ForeColor = boja, AutoSize = true, Font = Theme.Tekstualni(9f), Margin = new Padding(Theme.Dp(8), Theme.Dp(8), 0, 0) };
        }

        private static FlowLayoutPanel Sa(FlowLayoutPanel t, params Control[] jos)
        {
            t.Controls.AddRange(jos);
            return t;
        }

        private void NapraviTaboveGrafike()
        {
            // Mapa levo, spisak putovanja desno.
            cboMapaLok.Width = Theme.Dp(130);
            cboMapaPosao.Width = Theme.Dp(120);
            Kolona(tabPutovanja, "Lok", "Lok.", 66);
            Kolona(tabPutovanja, "Rb", "Br.", 38);
            Kolona(tabPutovanja, "Deo", "Deo puta", 130, true);
            Kolona(tabPutovanja, "Trasa", "Trasa", 120);
            Kolona(tabPutovanja, "Vreme", "Vreme", 112);
            Kolona(tabPutovanja, "Posao", "Posao", 62);
            Kolona(tabPutovanja, "Km", "Km", 44);
            podelaMape = Podela(Orientation.Vertical);
            podelaMape.Panel1.Controls.Add(Odeljak("Mapa plana", Sa(Traka(new Label { Text = "Lokomotiva" }, cboMapaLok, new Label { Text = "Posao" }, cboMapaPosao, chkAutoNaMapi),
                Znacenje(Theme.TekstSporedni, "puna linija: voz"), Znacenje(Theme.TekstSporedni, "isprekidana: reži"), Znacenje(ColorTranslator.FromHtml(KontrolaMapePlana.BojaBezTrase), "nedostaje trasa"),
                Znacenje(ColorTranslator.FromHtml(KontrolaMapePlana.BojaZatvora), "zatvorena pruga"), Znacenje(ColorTranslator.FromHtml(KontrolaMapePlana.BojaKoloseka), "zatvoren kolosek"), Znacenje(BojaVoznje, "tačkasta: vožnja osoblja automobilom")), mapa));
            podelaMape.Panel2.Controls.Add(Odeljak("Putovanja", Traka(Dugme("Kopiraj ad hoc zahteve", KopirajAdHoc)), tabPutovanja));
            stranaMapa.Controls.Add(podelaMape);
            podelaMape.SizeChanged += (s, e) => Postavi(podelaMape, podelaMape.Width - Math.Max(Theme.Dp(580), podelaMape.Width * 34 / 100));
            chkAutoNaMapi.CheckedChanged += (s, e) => { if (mapa.Ucitana) PrikaziMapu(false); };
            cboMapaLok.SelectionChangeCommitted += (s, e) => PrikaziMapu(true);
            cboMapaPosao.SelectionChangeCommitted += (s, e) => PrikaziMapu(true);
            tabPutovanja.SelectionChanged += (s, e) =>
            {
                if (punjenjeMape || biranje || tabPutovanja.CurrentRow == null || !(tabPutovanja.CurrentRow.Tag is int)) return;
                IzaberiPutovanje((int)tabPutovanja.CurrentRow.Tag, true);
            };
            mapa.KliknutDeo += i => IzaberiPutovanje(i, false);

            stranaGantLok.Controls.Add(Odeljak("Lokomotive: prevlačenje menja vreme ili lokomotivu, razvlačenje trajanje, dvoklik otvara task", Sa(Traka(), Znacenje(ColorTranslator.FromHtml("#417EB4"), "prevoz"), Znacenje(BojaPredloga, "reži (isprekidan okvir)"),
                Znacenje(BojaManevre, "manevra"), Znacenje(Theme.TekstSporedni, "čekanje (šrafura)"), Znacenje(Color.FromArgb(110, 160, 126), "raspremljena"), Znacenje(ColorTranslator.FromHtml("#E0A800"), "žuti okvir: kršenje pravila")), gantLok));
            gantLok.NazivReda = id => plan == null || plan.Lok(id) == null ? "" : plan.Lok(id).Oznaka;
            gantLok.ProveraVucenja = ProveraNaGantogramu;
            gantLok.IzmenjenaTraka += PomeriTraku;
            gantLok.KlikTraka += IzaberiTraku;
            gantLok.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left && !zauzeto && gantLok.Izabrane.Count == 1) IzaberiTraku(gantLok.Izabrane[0]); };
            gantLok.DvoklikTraka += t => { IzaberiTraku(t); if (IzabranZadatak != null && !IzabranZadatak.Stajanje) IzmeniTask(); };
            gantLok.DesniKlikTraka += (t, p) => { IzaberiTraku(t); meniTaska.Show(gantLok, p); };

            podelaGantOsoblja = Podela(Orientation.Vertical);
            stranaGantOsoblje.Controls.Add(podelaGantOsoblja);
            podelaGantOsoblja.SizeChanged += (s, e) => Postavi(podelaGantOsoblja, podelaGantOsoblja.Width - Math.Max(Theme.Dp(360), podelaGantOsoblja.Width * 24 / 100));
            podelaGantOsoblja.Panel2.Controls.Add(Odeljak("Ceo dan jedne osobe", Traka(lblDanGant), tabDanGant));
            podelaGantOsoblja.Panel1.Controls.Add(Odeljak("Osoblje: smena iz turnusa je u pozadini, a zadaci iz plana preko nje", Sa(Traka(chkSamoUPlanu), Znacenje(BojaSmene, "smena iz turnusa"), Znacenje(ColorTranslator.FromHtml("#417EB4"), "redovni"), Znacenje(BojaPuta, "put"), Znacenje(Theme.TekstSporedni, "čekanje (šrafura)"),
                Znacenje(BojaPredloga, "predlog: na poziv ili dežurstvo"), Znacenje(BojaRucno, "ručno izabran"), Znacenje(Theme.TekstSporedni, "isprekidan okvir, na dnu: nedostaje")), gantOsoblje));
            chkSamoUPlanu.CheckedChanged += (s, e) => PrikaziGantOsoblja();
            gantOsoblje.KlikTraka += t => { IzaberiTraku(t); if (t.RedKljuc > 0) PrikaziDan(t.RedKljuc); };
            gantOsoblje.DvoklikTraka += t => { IzaberiTraku(t); if (IzabranZadatak != null) IzmeniTask(); };

            tabovi.SelectedIndexChanged += (s, e) => PrikaziOtvorenuGrafiku();
        }

        private void OsveziGrafiku()
        {
            foreach (TabPage t in new[] { stranaMapa, stranaGantLok, stranaGantOsoblje, stranaGantAuto }) zastarelo.Add(t);
            PrikaziOtvorenuGrafiku();
        }

        private void PrikaziOtvorenuGrafiku()
        {
            TabPage t = tabovi.SelectedTab;
            if (t == null || ulaz == null || !zastarelo.Remove(t)) return;
            if (t == stranaMapa) { SloziPutovanja(); PrikaziMapu(!mapa.Ucitana); }
            else if (t == stranaGantLok) PrikaziGantLok();
            else if (t == stranaGantOsoblje) PrikaziGantOsoblja();
            else if (t == stranaGantAuto) PrikaziGantAuto();
        }

        // ---------- mapa ----------

        // ---------- „Grafički prikaz plana“ (poseban prozor) ----------

        private frmTmpJobsGrafika grafika;

        // Jedan prozor; bez vlasnika, da može iza ove forme i na drugi monitor, a zatvara se zajedno sa njom.
        private void OtvoriGrafickiPrikaz()
        {
            if (plan == null) { EkranOP.Poruka(this, "Prvo napraviti plan."); return; }
            if (grafika == null || grafika.IsDisposed)
            {
                grafika = new frmTmpJobsGrafika { Icon = Icon };
                grafika.OtvoriZadatak += OtvoriIzGrafike;
                grafika.Show();
                PosaljiGrafickom();
                return;
            }
            if (grafika.WindowState == FormWindowState.Minimized) grafika.WindowState = FormWindowState.Normal;
            grafika.Activate();
        }

        private void PosaljiGrafickom()
        {
            if (grafika == null || grafika.IsDisposed || plan == null) return;
            Dictionary<int, int> r = redniLok;
            grafika.Primi(plan, ulaz, mreza, koordinate, id => { int n; return r.TryGetValue(id, out n) ? n : id; });
        }

        private void OtvoriIzGrafike(PlanTmp p, int rb, int? lok)
        {
            if (p != plan) { EkranOP.Poruka(grafika, "U prozoru je zadržana druga verzija plana (" + IzvorPlana.Naziv(p.Izvor) + ", v" + p.Verzija + "). Na formi izabrati tu verziju, pa ponoviti."); return; }
            tabovi.SelectedTab = stranaPlan;
            Izaberi(rb, lok, null);
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        private void SloziPutovanja()
        {
            putovanja = new List<DeoPutovanja>();
            if (plan == null) return;
            foreach (ZadatakPlana z in plan.Zadaci.Where(x => x.Voznja && x.OdID != x.DoID).OrderBy(x => x.Vucna.HasValue ? RedniLok(x.Vucna.Value) : 999).ThenBy(x => x.Polazak))
            {
                List<KeyValuePair<int, DateTime>> p = z.Prolasci();
                int i = 0;
                foreach (DeoPuta d in z.Delovi.Count > 0 ? z.Delovi : new List<DeoPuta> { new DeoPuta { OdID = z.OdID, DoID = z.DoID, Km = z.Km, ZeljeniPolazak = z.Polazak } })
                {
                    var x = new DeoPutovanja { Z = z, Deo = d, Od = p[i].Value };
                    while (i < z.Deonice.Count)
                    {
                        x.Veze.Add(z.Deonice[i].VezaID);
                        if (z.Deonice[i++].DoID == d.DoID) break;
                    }
                    x.Do = p[i].Value;
                    if (d.BezTrase) DodajUZahtev(x, putovanja.LastOrDefault());
                    putovanja.Add(x);
                }
            }
        }

        private static void DodajUZahtev(DeoPutovanja x, DeoPutovanja pre)
        {
            bool isti = pre != null && pre.AdHoc != null && pre.Deo.DoID == x.Deo.OdID && pre.Z.Vucna == x.Z.Vucna && Math.Abs((x.Od - pre.Do).TotalMinutes) < 1
                && (pre.Z == x.Z || (pre.Z.Vrsta == VrstaZadatka.Prevoz && x.Z.Vrsta == VrstaZadatka.Prevoz && pre.Z.Poslovi.Any(a => x.Z.Poslovi.Any(b => a.Kljuc == b.Kljuc && a.Deo == b.Deo))));
            x.AdHoc = isti ? pre.AdHoc : new Zahtev { OdID = x.Deo.OdID, Polazak = x.Deo.ZeljeniPolazak ?? x.Od };
            x.AdHoc.DoID = x.Deo.DoID;
            x.AdHoc.Km += x.Deo.Km;
            if (!x.AdHoc.Zadaci.Contains(x.Z)) x.AdHoc.Zadaci.Add(x.Z);
        }

        private string NatpisZahteva(Zahtev a) { return "Nedostaje trasa – zatražiti ad hoc: od st. " + Naziv(a.OdID) + " do st. " + Naziv(a.DoID); }

        private string LokNaziv(int? id)
        {
            LokomotivaPlana l = id.HasValue && plan != null ? plan.Lok(id.Value) : null;
            return l == null ? "" : l.Oznaka;
        }

        private string OpisPutovanja(DeoPutovanja x)
        {
            string deo = "od st. " + Naziv(x.Deo.OdID) + " do st. " + Naziv(x.Deo.DoID);
            return (x.AdHoc != null ? NatpisZahteva(x.AdHoc) + "\n" + x.AdHoc.Km.ToString("0.#") + " km, željeni polazak " + x.AdHoc.Polazak.ToString("dd.MM. HH:mm")
                    : "Trasa " + x.Deo.TrasaBroj + ": " + deo + "\n" + x.Deo.Km.ToString("0.#") + " km, " + x.Od.ToString("dd.MM. HH:mm") + " – " + x.Do.ToString("dd.MM. HH:mm"))
                + "\nLokomotiva " + string.Join(" + ", x.Z.Lokomotive.Select(l => LokNaziv(l.LokomotivaID) + (l.Uloga == UlogaLok.PreveziSe ? " (prevozi se)" : ""))) + (x.Z.Vrsta == VrstaZadatka.Rezi ? ", reži" : "")
                + (x.Z.Poslovi.Count > 0 ? "\nPosao " + string.Join(", ", x.Z.Poslovi.Select(j => j.Prikaz + (j.Delova > 1 ? " deo " + j.Deo + "/" + j.Delova : ""))) : "");
        }

        private static object Izbor(ComboBox c) { return c.SelectedIndex <= 0 || c.SelectedItem == null ? null : ((KeyValuePair<string, object>)c.SelectedItem).Value; }

        private static void Napuni(ComboBox c, string sve, IEnumerable<KeyValuePair<string, object>> stavke)
        {
            object bilo = Izbor(c);
            c.BeginUpdate();
            c.DisplayMember = "Key";
            c.Items.Clear();
            c.Items.Add(new KeyValuePair<string, object>(sve, null));
            foreach (KeyValuePair<string, object> s in stavke) c.Items.Add(s);
            c.SelectedIndex = 0;
            for (int i = 1; bilo != null && i < c.Items.Count; i++) if (bilo.Equals(((KeyValuePair<string, object>)c.Items[i]).Value)) c.SelectedIndex = i;
            c.EndUpdate();
        }

        private void PrikaziMapu(bool zumiraj)
        {
            if (ulaz == null) return;
            if (!mapa.Ucitana && mreza != null) mapa.Prikazi(mreza);
            punjenjeMape = true;
            Napuni(cboMapaLok, "sve", putovanja.SelectMany(x => x.Z.Lokomotive).Select(l => l.LokomotivaID).Distinct().OrderBy(RedniLok).Select(l => new KeyValuePair<string, object>(LokNaziv(l), l)));
            Napuni(cboMapaPosao, "svi", putovanja.SelectMany(x => x.Z.Poslovi).GroupBy(j => j.Kljuc).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new KeyValuePair<string, object>(g.First().Prikaz, g.Key)));
            object lok = Izbor(cboMapaLok), posao = Izbor(cboMapaPosao);
            Func<DeoPutovanja, bool> vidi = x => (lok == null || x.Z.Uloga((int)lok) != null) && (posao == null || x.Z.Poslovi.Any(j => j.Kljuc == (string)posao));

            // Redni broj vožnje svake lokomotive: broj na stanici polaska, a poslednja stanica dobija sledeći broj.
            var brojevi = new Dictionary<int, Dictionary<int, List<int>>>();
            var rb = new Dictionary<int, Dictionary<int, int>>();
            foreach (LokomotivaPlana l in plan == null ? new List<LokomotivaPlana>() : plan.Lokomotive)
            {
                List<ZadatakPlana> z = plan.ZaLok(l.ID).Where(q => q.Voznja && q.OdID != q.DoID).ToList();
                rb[l.ID] = z.Select((q, i) => new { q.RB, i }).ToDictionary(q => q.RB, q => q.i + 1);
                bool prikazi = (lok == null || (int)lok == l.ID) && (posao == null || z.Any(q => q.Poslovi.Any(j => j.Kljuc == (string)posao)));
                if (!prikazi || z.Count == 0) continue;
                for (int i = 0; i <= z.Count; i++)
                {
                    if (posao != null && !(i < z.Count && z[i].Poslovi.Any(j => j.Kljuc == (string)posao)) && !(i > 0 && z[i - 1].Poslovi.Any(j => j.Kljuc == (string)posao))) continue;
                    int st = i < z.Count ? z[i].OdID : z[z.Count - 1].DoID;
                    Dictionary<int, List<int>> s;
                    if (!brojevi.TryGetValue(st, out s)) brojevi[st] = s = new Dictionary<int, List<int>>();
                    List<int> b;
                    if (!s.TryGetValue(l.ID, out b)) s[l.ID] = b = new List<int>();
                    b.Add(i + 1);
                }
            }

            var delovi = new List<DeoNaMapi>();
            tabPutovanja.Rows.Clear();
            for (int i = 0; i < putovanja.Count; i++)
            {
                DeoPutovanja x = putovanja[i];
                if (!vidi(x)) continue;
                int boja = lok != null ? (int)lok : x.Z.Vucna ?? 0, n = 0;
                delovi.Add(new DeoNaMapi { Indeks = i, Veze = x.Veze, Boja = BojeLokomotiva.Html(RedniLok(boja)), Rezi = x.Z.Vrsta == VrstaZadatka.Rezi, BezTrase = x.Deo.BezTrase, Opis = OpisPutovanja(x),
                    Natpis = x.AdHoc != null ? NatpisZahteva(x.AdHoc) : x.Deo.TrasaBroj + ": " + Naziv(x.Deo.OdID) + " – " + Naziv(x.Deo.DoID) });
                Dictionary<int, int> r;
                if (rb.TryGetValue(boja, out r)) r.TryGetValue(x.Z.RB, out n);
                DataGridViewRow red = tabPutovanja.Rows[tabPutovanja.Rows.Add(LokNaziv(boja), n == 0 ? "" : n.ToString(), Naziv(x.Deo.OdID) + " – " + Naziv(x.Deo.DoID), x.AdHoc != null ? "ad hoc od " + Naziv(x.AdHoc.OdID) + " do " + Naziv(x.AdHoc.DoID) : x.Deo.TrasaBroj,
                    x.Od.ToString("dd. HH:mm") + "–" + x.Do.ToString("HH:mm"), x.Z.Vrsta == VrstaZadatka.Rezi ? "reži" : string.Join(", ", x.Z.Poslovi.Select(j => j.Prikaz)), x.Deo.Km.ToString("0"))];
                red.Tag = i;
                red.Cells["Lok"].Style.ForeColor = red.Cells["Lok"].Style.SelectionForeColor = BojeLokomotiva.Boja(RedniLok(boja));
                if (x.Deo.BezTrase) red.Cells["Trasa"].Style.ForeColor = red.Cells["Trasa"].Style.SelectionForeColor = ColorTranslator.FromHtml(KontrolaMapePlana.BojaBezTrase);
                string opis = Prelomi(OpisPutovanja(x), 110);
                foreach (DataGridViewCell c in red.Cells) c.ToolTipText = opis;
            }
            tabPutovanja.ClearSelection();
            punjenjeMape = false;

            var znakovi = new List<ZnakNaMapi>();
            foreach (KeyValuePair<int, Dictionary<int, List<int>>> s in brojevi)
            {
                double[] k;
                if (koordinate == null || !koordinate.TryGetValue(s.Key, out k)) continue;
                List<KeyValuePair<int, List<int>>> l = s.Value.OrderBy(q => RedniLok(q.Key)).ToList();
                znakovi.Add(new ZnakNaMapi { Lat = k[0], Lon = k[1], Brojevi = l.Select(q => new KeyValuePair<string, string>(BojeLokomotiva.Html(RedniLok(q.Key)), string.Join("·", q.Value))).ToList(),
                    Opis = Naziv(s.Key) + "\n" + string.Join("\n", l.Select(q => LokNaziv(q.Key) + ": " + string.Join(", ", q.Value) + ".")) });
            }
            var loks = new List<LokNaMapi>();
            foreach (IGrouping<int, LokomotivaPlana> g in ulaz.Lokomotive.Where(l => l.StanicaID.HasValue && (lok == null ? posao == null ? l.UPlanu : putovanja.Any(x => vidi(x) && x.Z.Uloga(l.ID) != null) : (int)lok == l.ID)).GroupBy(l => l.StanicaID.Value))
            {
                double[] k;
                if (koordinate == null || !koordinate.TryGetValue(g.Key, out k)) continue;
                List<LokomotivaPlana> l = g.OrderBy(x => RedniLok(x.ID)).ToList();
                loks.Add(new LokNaMapi { Lat = k[0], Lon = k[1], Naziv = l.Count > 2 ? l[0].Oznaka + " +" + (l.Count - 1) : string.Join(", ", l.Select(x => x.Oznaka)), Boja = BojeLokomotiva.Html(RedniLok(l[0].ID)),
                    Opis = "Trenutna pozicija: " + Naziv(g.Key) + "\n" + string.Join("\n", l.Select(x => x.Oznaka + ": " + x.OpisPozicije())) });
            }
            // Više telegrama na istoj deonici: jedan znak, a ceo zatvor je jači.
            var zatvori = plan == null || planer == null ? new List<ZatvorPlanaNaMapi>() : planer.Mreza.Zatvori.UPeriodu(plan.Od, plan.Do).GroupBy(z => z.VezaID).Select(g => new ZatvorPlanaNaMapi { VezaID = g.Key, Ceo = g.Any(z => z.Ceo),
                Opis = NazivVeze(g.Key) + "\n" + string.Join("\n", g.Select(z => z.Opis).Distinct()) }).ToList();
            var auti = new List<AutoNaMapi>();
            var voznje = new List<VoznjaNaMapi>();
            if (posao == null) SlojPrevoza(auti, voznje, lok);
            mapa.Crtaj(delovi, znakovi, loks, zatvori, lok != null || posao != null, zumiraj, auti, voznje);
            OznaciPutovanje(izabranRB, false);
        }

        private string NazivVeze(int veza)
        {
            VezaMreze v = ulaz.Kontekst.Veze.FirstOrDefault(x => x.ID == veza);
            return v == null ? "" : Naziv(v.A) + " – " + Naziv(v.B);
        }

        private void IzaberiPutovanje(int i, bool zumiraj)
        {
            if (i < 0 || i >= putovanja.Count) return;
            ZadatakPlana z = putovanja[i].Z;
            punjenjeMape = true;
            Izaberi(z.RB, z.Vucna, null);
            foreach (DataGridViewRow r in tabPutovanja.Rows) if (Equals(r.Tag, i)) { tabPutovanja.CurrentCell = r.Cells["Lok"]; r.Selected = true; }
            punjenjeMape = false;
            mapa.Istakni(new[] { i }, zumiraj);
        }

        private void OznaciPutovanje(int? rb, bool pomeri)
        {
            if (!mapa.Ucitana) return;
            List<int> l = Enumerable.Range(0, putovanja.Count).Where(i => rb.HasValue && putovanja[i].Z.RB == rb.Value).ToList();
            bool bilo = punjenjeMape;
            punjenjeMape = true;
            DataGridViewRow r = l.Count == 0 ? null : tabPutovanja.Rows.Cast<DataGridViewRow>().FirstOrDefault(q => Equals(q.Tag, l[0]));
            if (r == null) tabPutovanja.ClearSelection();
            else { tabPutovanja.CurrentCell = r.Cells["Lok"]; r.Selected = true; }
            punjenjeMape = bilo;
            mapa.Istakni(l, pomeri);
        }

        private void IzabranoNaGrafici(int? rb) { if (!punjenjeMape) OznaciPutovanje(rb, false); }

        // Spisak zahteva za sve delove plana bez trase; ništa se ne šalje i ne upisuje.
        private string AdHocZahtevi()
        {
            return string.Join(Environment.NewLine, putovanja.Where(x => x.AdHoc != null).Select(x => x.AdHoc).Distinct().OrderBy(a => a.Polazak).Select((a, i) =>
            {
                ZadatakPlana z = a.Zadaci[0];
                bool rezi = z.Vrsta == VrstaZadatka.Rezi;
                decimal? masa = a.Zadaci.Max(q => q.MasaT), duzina = a.Zadaci.Max(q => q.DuzinaM);
                return (i + 1) + ". od st. " + Naziv(a.OdID) + " do st. " + Naziv(a.DoID) + ", " + a.Km.ToString("0.#") + " km, željeni polazak " + a.Polazak.ToString("dd.MM.yyyy. HH:mm") + ", "
                    + string.Join(" + ", a.Zadaci.SelectMany(q => q.Lokomotive).Select(l => l.LokomotivaID).Distinct().Select(l => LokNaziv(l))) + (rezi ? ", reži" : ", posao " + string.Join(", ", z.Poslovi.Select(j => j.Prikaz)))
                    + (!rezi && masa.HasValue ? ", " + masa.Value.ToString("0") + " t" : "") + (!rezi && duzina.HasValue ? ", " + duzina.Value.ToString("0") + " m" : "");
            }));
        }

        private void KopirajAdHoc()
        {
            if (plan == null) { EkranOP.Poruka(this, "Prvo napraviti plan."); return; }
            int n = putovanja.Where(x => x.AdHoc != null).Select(x => x.AdHoc).Distinct().Count();
            if (n == 0) { EkranOP.Poruka(this, "Svi delovi putovanja imaju trasu."); return; }
            if (EkranOP.Izvrsi(this, () => Clipboard.SetText(AdHocZahtevi()))) lblStanje.Text = "Kopirano ad hoc zahteva: " + n + " (ceo plan).";
        }

        // ---------- gantogrami ----------

        private static DateTime CeoSat(DateTime t) { return new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0); }

        private DateTime KrajGantograma() { return CeoSat(new[] { plan.Do }.Concat(plan.Zadaci.Where(z => !z.Stajanje).Select(z => z.Kraj)).Max()).AddHours(1); }

        private void PrikaziGantLok()
        {
            var redovi = new List<GanttRed>();
            var trake = new List<GanttTraka>();
            if (plan == null) { gantLok.Prikazi(DateTime.Now, DateTime.Now.AddDays(1), true, redovi, trake); return; }
            var krsi = new HashSet<int>(plan.Problemi.Where(x => x.Vrsta == VrstaProblema.Krsenje && x.ZadatakRB.HasValue && x.Razlog != "osoba na dva mesta").Select(x => x.ZadatakRB.Value));
            foreach (LokomotivaPlana l in plan.Lokomotive.OrderBy(x => x.Oznaka, StringComparer.Ordinal))
            {
                List<ZadatakPlana> zadaci = plan.ZaLok(l.ID).ToList();
                if (!l.UPlanu && zadaci.Count == 0) continue;
                redovi.Add(new GanttRed { Kljuc = l.ID, Naslov = l.Oznaka, Podnaslov = Naziv(l.StanicaID) });
                foreach (ZadatakPlana z in zadaci)
                {
                    string relacija = Naziv(z.OdID) + (z.DoID != z.OdID ? " – " + Naziv(z.DoID) : ""), poslovi = string.Join(", ", z.Poslovi.Select(j => j.Prikaz));
                    bool vozi = z.Uloga(l.ID) != UlogaLok.PreveziSe;
                    var t = new GanttTraka { RedKljuc = l.ID, Od = z.Polazak, Do = z.Dolazak, ZapisID = z.RB, Opis = OpisZadatka(z.RB) + (poslovi.Length > 0 ? "\nPosao " + poslovi : ""), Konflikt = krsi.Contains(z.RB), Izvor = z.Fiksan ? "R" : null };
                    t.Pomerljiva = t.Razvlacljiva = !plan.Potvrdjen && (z.Vrsta == VrstaZadatka.Prevoz || z.Vrsta == VrstaZadatka.Manevra || z.Fiksan);
                    switch (z.Vrsta)
                    {
                        case VrstaZadatka.Prevoz: t.Vrsta = vozi ? VrstaTrake.Posao : VrstaTrake.Nacrt; t.Tekst = vozi ? poslovi + " " + relacija : "u vozu " + relacija; break;
                        case VrstaZadatka.Rezi: t.Vrsta = VrstaTrake.BezLokomotive; t.Boja = BojaPredloga; t.Tekst = "reži " + relacija; break;
                        case VrstaZadatka.Manevra: t.Boja = BojaManevre; t.Tekst = "manevra " + relacija; break;
                        case VrstaZadatka.Rasprema: t.Vrsta = VrstaTrake.Dostupnost; t.Tekst = "raspremljena, " + relacija; break;
                        default: t.Vrsta = VrstaTrake.Zauzetost; t.Tekst = VrstaZadatka.Naziv(z.Vrsta).ToLowerInvariant() + ", " + relacija; break;
                    }
                    trake.Add(t);
                }
            }
            gantLok.Prikazi(CeoSat(plan.Od), KrajGantograma(), true, redovi, trake);
        }

        private string ProveraNaGantogramu(GanttTraka t, int? red, DateTime od, DateTime doV)
        {
            ZadatakPlana z = plan == null || !t.ZapisID.HasValue ? null : plan.Zadatak(t.ZapisID);
            if (z == null) return null;
            int lok = red ?? t.RedKljuc.Value;
            LokomotivaPlana l = plan.Lok(lok);
            if (l != null && !l.UPlanu) return l.Oznaka + " nije u planu: " + l.Razlog;
            if (z.KolaOd.HasValue && od < z.KolaOd.Value) return "Kola su spremna od " + z.KolaOd.Value.ToString("dd.MM. HH:mm") + ".";
            ZadatakPlana d = plan.ZaLok(lok).FirstOrDefault(q => q != z && !q.Stajanje && q.Vrsta != VrstaZadatka.Rezi && q.Polazak < doV && q.SlobodnaOd(lok) > od);
            return d == null ? null : "Preklapa se sa: " + OpisKratko(d) + ". Vremena se pomeraju.";
        }

        private void PomeriTraku(GanttTraka t, int? red, DateTime od, DateTime doV, bool ctrl)
        {
            ZadatakPlana z = plan == null || !t.ZapisID.HasValue ? null : plan.Zadatak(t.ZapisID);
            if (z == null || !t.RedKljuc.HasValue || !MozeIzmena()) return;
            int rb = z.RB, sa = t.RedKljuc.Value;
            bool isto = Math.Abs((doV - od - (t.Do - t.Od)).TotalMinutes) < 1;
            int? trajanje = isto ? (int?)null : Math.Max(1, (int)Math.Round((doV - od).TotalMinutes));
            TmpIzmene i = new TmpIzmene(planer);
            var _ = Primeni("Pomeren task: " + OpisKratko(z) + (red.HasValue ? " na " + LokNaziv(red) : ""), p => i.Pomeri(p, rb, sa, red, od, trajanje), trazeno: od);
        }

        private void IzaberiTraku(GanttTraka t) { if (t.ZapisID.HasValue) Izaberi(t.ZapisID, plan.Zadatak(t.ZapisID) == null ? null : plan.Zadatak(t.ZapisID).Vucna, null); }

        // Uz prikaz prevoza se vidi samo rad: pauza lokomotive posle dolaska je čekanje ili već povratak.
        private DateTime KrajRada(MestoOsoblja m)
        {
            ZadatakPlana z = plan.Putovanja.Count == 0 ? null : plan.Zadatak(m.ZadatakRB);
            return z != null && z.Dolazak > m.Od && z.Dolazak < m.Do ? z.Dolazak : m.Do;
        }

        private void PrikaziGantOsoblja()
        {
            var redovi = new List<GanttRed>();
            var trake = new List<GanttTraka>();
            if (plan == null) { gantOsoblje.Prikazi(DateTime.Now, DateTime.Now.AddDays(1), true, redovi, trake); return; }
            DateTime od = CeoSat(plan.Od), doV = plan.Putovanja.Count == 0 ? KrajGantograma() : CeoSat(new[] { KrajGantograma() }.Concat(plan.Putovanja.Select(q => q.Dolazak.AddHours(1))).Max());
            Func<MestoOsoblja, string> opis = m =>
            {
                ZadatakPlana z = plan.Zadatak(m.ZadatakRB);
                return MestoOsoblja.NazivUloge(m.Uloga) + ", " + m.Od.ToString("dd.MM. HH:mm") + " – " + m.Do.ToString("dd.MM. HH:mm") + (z == null ? "" : "\n" + OpisKratko(z) + (z.Vucna.HasValue ? ", lok. " + LokNaziv(z.Vucna) : ""))
                    + (m.Nedostaje ? "\nNEDOSTAJE: " + m.Razlog : "\n" + IzvorOsobe.Naziv(m.Izvor) + (m.OJStanicaID.HasValue ? ", OJ " + Naziv(m.OJStanicaID) + (m.UdaljenostKm > 0 ? " (" + m.UdaljenostKm.Value.ToString("0") + " km)" : "") : "") + (m.SmenaDo.HasValue ? ", smena do " + m.SmenaDo.Value.ToString("dd.MM. HH:mm") : ""));
            };
            ILookup<int, MestoOsoblja> rad = plan.Osoblje.Where(m => m.DeSifra.HasValue).ToLookup(m => m.DeSifra.Value);
            List<RadnikTmp> radnici = ulaz.Osoblje == null ? new List<RadnikTmp>() : ulaz.Osoblje.Radnici.Where(r => r.Do > od && r.Od < doV).ToList();
            var osobe = radnici.Select(r => new { r.Osoba.DeSifra, r.Osoba.Naziv, r.OJ }).Concat(rad.Select(g => new { DeSifra = g.Key, Naziv = g.First().Osoba, OJ = g.First().OJStanicaID })).GroupBy(x => x.DeSifra).Select(g => g.First())
                .Where(x => !chkSamoUPlanu.Checked || rad.Contains(x.DeSifra)).OrderBy(x => Naziv(x.OJ), StringComparer.CurrentCulture).ThenBy(x => x.Naziv, StringComparer.CurrentCulture);
            foreach (var x in osobe)
            {
                redovi.Add(new GanttRed { Kljuc = x.DeSifra, Naslov = x.Naziv, Podnaslov = "OJ " + (x.OJ.HasValue ? Naziv(x.OJ) : "nije upisana") });
                foreach (RadnikTmp r in radnici.Where(q => q.Osoba.DeSifra == x.DeSifra))
                    trake.Add(new GanttTraka { RedKljuc = x.DeSifra, Od = r.Od, Do = r.Do, Vrsta = VrstaTrake.Period, Boja = r.Redovni ? BojaSmene : BojaPredloga, Tekst = r.Redovni ? "" : IzvorOsobe.Naziv(r.Izvor), Opis = (r.Redovni ? "Smena iz turnusa" : IzvorOsobe.Naziv(r.Izvor)) + " " + r.Od.ToString("dd.MM. HH:mm") + " – " + r.Do.ToString("dd.MM. HH:mm") });
                trake.AddRange(TrakePuta(x.DeSifra));
                foreach (MestoOsoblja m in rad[x.DeSifra])
                    trake.Add(new GanttTraka { RedKljuc = x.DeSifra, Od = m.Od, Do = KrajRada(m), ZapisID = m.ZadatakRB, Vrsta = VrstaTrake.Posao, Boja = m.Izvor == IzvorOsobe.Rucno ? BojaRucno : m.Izvor == IzvorOsobe.Turnus ? (Color?)null : BojaPredloga,
                        Tekst = MestoOsoblja.NazivUloge(m.Uloga) + " " + Naziv(m.StanicaOdID) + (m.StanicaDoID != m.StanicaOdID ? " – " + Naziv(m.StanicaDoID) : ""), Opis = m.Osoba + ": " + opis(m) });
            }
            // Nepopunjena mesta po ulozi su na dnu, da ne potisnu radnike sa ekrana.
            int uloga = 0;
            foreach (IGrouping<string, MestoOsoblja> g in plan.Osoblje.Where(m => m.Nedostaje).GroupBy(m => m.Uloga).OrderByDescending(g => g.Key == PonudaOsoblja.UlogaMasinovodja).ThenBy(g => g.Key))
            {
                int k = -(++uloga);
                redovi.Add(new GanttRed { Kljuc = k, Naslov = "Nedostaje: " + g.Count(), Podnaslov = MestoOsoblja.NazivUloge(g.Key), Zbirni = true });
                trake.AddRange(g.Select(m => new GanttTraka { RedKljuc = k, Od = m.Od, Do = m.Do, ZapisID = m.ZadatakRB, Vrsta = VrstaTrake.BezLokomotive, Boja = Theme.TekstSporedni, Tekst = Naziv(m.StanicaOdID), Opis = opis(m) }));
            }
            gantOsoblje.Prikazi(od, doV, true, redovi, trake);
        }
    }
}
