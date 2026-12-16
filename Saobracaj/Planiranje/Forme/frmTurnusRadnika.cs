using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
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
    // Osoblje → desni klik → „Turnus radnika…“ (KP-26-12-12): generisani plan jednog radnika po mesecima – kalendar meseca (iste boje i oznake
    // kao gantogram na Turnusima), tabela po danima i sažetak. Nemodalan, jedan prozor po radniku. Samo pregled; izuzetak je potvrda
    // današnje smene (isti servis kao Osoblje i Turnusi). Osvežava se na PotvrdaSmene.Promenjeno, ObavestenjePlana.Promenjen i pri
    // aktiviranju (najviše jednom u 5 s). Čita samo jednog radnika i jedan mesec (± 31 dan za ograničenja i kod kuće).
    public sealed class frmTurnusRadnika : Saobracaj.Tema.BaseForm
    {
        private static readonly CultureInfo Srpski = CultureInfo.GetCultureInfo("sr-Latn-RS");
        private static readonly Color BojaUpozorenja = ColorTranslator.FromHtml("#F08C00");
        private static readonly Dictionary<int, frmTurnusRadnika> otvoreni = new Dictionary<int, frmTurnusRadnika>();
        private const string Uputstvo = "Samo pregled – izmene se rade na formi Turnusi; izuzetak je potvrda današnje smene (skidanje traži razlog). " +
                                        "Klik na dan označava red u tabeli i obrnuto; tooltip dana: smena, status, odsustvo, poslednje promene.";

        private readonly int deSifra;
        private PlanRadnika plan;
        private DateTime mesec;
        private DateTime? trazeniDan;
        private int verzija;
        private DateTime poslednjeCitanje = DateTime.MinValue;
        private bool punim, sinhronizujem;
        private readonly Timer odlozeno = new Timer { Interval = 400 };
        private Font podebljanRed;

        private readonly Label lblRadnik = new Label();
        private readonly Label lblTurnus = new Label();
        private readonly Label lblNapomena = new Label();
        private readonly ComboBox cmbMesec = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
        private readonly Button btnPrethodni = EkranOP.Dugme("◀", null);
        private readonly Button btnSledeci = EkranOP.Dugme("▶", null);
        private readonly CheckBox chkPotvrda = new CheckBox { Text = "Današnja smena potvrđena", AutoSize = true };
        private readonly ToolTip savet = new ToolTip();
        private readonly KalendarTurnusa kalendar = new KalendarTurnusa { Dock = DockStyle.Fill };
        private readonly DataGridView tabela = EkranOP.NovaTabela("DatumKljuc", "Tip", "Ods", "Prosao");
        private readonly RichTextBox sazetak = new RichTextBox { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Color.White, DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical };

        private sealed class StavkaMeseca
        {
            internal DateTime Mesec;
            internal bool ImaPlan;
            public override string ToString() { return Srpski.DateTimeFormat.GetMonthName(Mesec.Month) + " " + Mesec.Year + (ImaPlan ? "" : " (bez plana)"); }
        }

        private frmTurnusRadnika(int deSifra)
        {
            this.deSifra = deSifra;
            Text = "Turnus radnika";
            StartPosition = FormStartPosition.CenterScreen;
            NapraviIzgled();
            PotvrdaSmene.Promenjeno += PotvrdaPromenjena;
            ObavestenjePlana.Promenjen += PlanPromenjen;
            FormClosed += (s, e) =>
            {
                PotvrdaSmene.Promenjeno -= PotvrdaPromenjena;
                ObavestenjePlana.Promenjen -= PlanPromenjen;
                odlozeno.Stop();
                odlozeno.Dispose();
                savet.Dispose();
                if (podebljanRed != null) podebljanRed.Dispose();
                frmTurnusRadnika f;
                if (otvoreni.TryGetValue(deSifra, out f) && f == this) otvoreni.Remove(deSifra);
            };
            odlozeno.Tick += (s, e) => { odlozeno.Stop(); if (!IsDisposed) { var _ = Osvezi(); } };
            // Aktiviranje prozora: ponovo iz baze, najviše jednom u 5 s (kao Turnusi i Osoblje).
            Activated += (s, e) =>
            {
                if (plan == null || EkranOP.UcitavaSe(this) || (DateTime.Now - poslednjeCitanje).TotalSeconds < 5) return;
                var _ = Osvezi();
            };
        }

        // ---------- Otvaranje ----------

        // Jedan prozor po radniku (ponovni klik ga aktivira). Bez plana: poruka i ponuda Turnusi → Generisanje za matičnu stanicu.
        internal static async Task Otvori(Form vlasnik, int deSifra, DateTime? dan)
        {
            frmTurnusRadnika f;
            if (otvoreni.TryGetValue(deSifra, out f) && !f.IsDisposed)
            {
                if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
                f.Activate();
                if (dan.HasValue) f.IdiNaDan(dan.Value);
                return;
            }
            DateTime danas = DateTime.Today;
            DateTime m = PrviUMesecu(dan ?? danas);
            PlanRadnika p = null;
            await EkranOP.Ucitaj(vlasnik, () =>
            {
                PlanRadnika x = TurnusPlanRepo.ZaRadnika(deSifra, m);
                // Mesec bez plana (a radnik ima plan u drugim mesecima): najbliži mesec sa planom.
                if (x.ImaPlan && !x.Meseci.Contains(m))
                {
                    DateTime najblizi = x.Meseci.OrderBy(k => Math.Abs((k - m).TotalDays)).First();
                    x = TurnusPlanRepo.ZaRadnika(deSifra, najblizi);
                }
                return x;
            }, x => p = x);
            if (p == null || vlasnik.IsDisposed) return;
            if (!p.ImaSemu) { EkranOP.Poruka(vlasnik, TurnusPlanRepo.PorukaSema); return; }
            if (!p.ImaPlan)
            {
                string zasto = !p.TurnusID.HasValue ? " Radnik nema turnus (Osoblje → kolona „Turnus“)." : "";
                if (!p.MaticnaID.HasValue)
                {
                    EkranOP.Poruka(vlasnik, "Za radnika nema generisanog plana turnusa (" + p.Naziv + ")." + zasto + " Radnik nema matičnu stanicu.");
                    return;
                }
                if (EkranOP.Potvrdi(vlasnik, "Za radnika nema generisanog plana turnusa (" + p.Naziv + ")." + zasto +
                                             "\n\nOtvoriti Turnusi → Generisanje za njegovu matičnu stanicu „" + p.Maticna + "“?"))
                    OtvoriNaTurnusima(vlasnik, p.MaticnaID.Value, danas, deSifra, danas);
                return;
            }
            if (otvoreni.TryGetValue(deSifra, out f) && !f.IsDisposed) { f.Activate(); return; }   // dvoklik dok se učitavalo
            f = new frmTurnusRadnika(deSifra);
            otvoreni[deSifra] = f;
            f.trazeniDan = dan ?? (p.Mesec == PrviUMesecu(danas) ? danas : (DateTime?)null);
            f.Prikazi(p);
            f.Show(vlasnik);
        }

        // Turnusi → Generisanje (tekući i budući mesec) ili Pregled (prošli mesec) za stanicu; radnik se označava. Otvorena forma Turnusi se koristi.
        internal static void OtvoriNaTurnusima(Form vlasnik, int stanicaId, DateTime mesec, int deSifra, DateTime dan)
        {
            frmOPTurnusi t = Application.OpenForms.OfType<frmOPTurnusi>().FirstOrDefault(x => !x.IsDisposed);
            if (t != null)
            {
                if (t.WindowState == FormWindowState.Minimized) t.WindowState = FormWindowState.Normal;
                t.Activate();
                t.OtvoriPlanRadnika(stanicaId, mesec, deSifra, dan);
                return;
            }
            t = new frmOPTurnusi();
            frmOPTurnusi nova = t;
            nova.Shown += (s, e) => nova.OtvoriPlanRadnika(stanicaId, mesec, deSifra, dan);
            nova.Show(vlasnik);
        }

        private static DateTime PrviUMesecu(DateTime d) { return new DateTime(d.Year, d.Month, 1); }

        // ---------- Izgled ----------

        private void NapraviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Osoblje", "Turnus radnika", null);
            var kart = new KarticaPolja("Radnik i mesec");
            kart.Tekst(lblRadnik);
            kart.Tekst(lblTurnus);
            // Jedan red: mesec ◀ ▶, dugmad, potvrda današnje smene (poslednja – tekst joj se menja).
            kart.Dugmad(btnPrethodni, cmbMesec, btnSledeci,
                        EkranOP.Dugme("Otvori na Turnusima", (s, e) => OtvoriNaTurnusimaIzProzora()),
                        EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }),
                        EkranOP.Dugme("Štampa / PDF", (s, e) => Stampaj()),
                        chkPotvrda);
            cmbMesec.Width = Theme.Dp(170);
            chkPotvrda.AutoSize = false;
            chkPotvrda.Width = Theme.Dp(340);
            // Napomena o promeni stanice / turnusa u mesecu (narandžasto); bez nje – uputstvo.
            kart.Tekst(lblNapomena);
            btnPrethodni.Click += (s, e) => PomeriMesec(-1);
            btnSledeci.Click += (s, e) => PomeriMesec(1);
            savet.SetToolTip(btnPrethodni, "Prethodni mesec");
            savet.SetToolTip(btnSledeci, "Sledeći mesec");
            cmbMesec.SelectedIndexChanged += (s, e) =>
            {
                if (punim) return;
                var m = cmbMesec.SelectedItem as StavkaMeseca;
                if (m == null || m.Mesec == mesec) return;
                mesec = m.Mesec;
                var _ = Osvezi();
            };
            chkPotvrda.CheckedChanged += (s, e) => { if (!punim) PromeniPotvrdu(chkPotvrda.Checked); };

            kalendar.PraznaPoruka = "Za ovaj mesec nema plana.";
            kalendar.DanIzabran += d => { if (!sinhronizujem) IzaberiRed(d); };
            tabela.SelectionChanged += (s, e) =>
            {
                if (sinhronizujem) return;
                DataRow r = EkranOP.Izabran(tabela);
                if (r == null) return;
                sinhronizujem = true;
                try { kalendar.Izaberi(Convert.ToDateTime(r["DatumKljuc"])); }
                finally { sinhronizujem = false; }
            };
            tabela.CellFormatting += FormatirajRed;
            tabela.DataBindingComplete += (s, e) =>
            {
                if (tabela.Columns.Contains("Stanica plana")) tabela.Columns["Stanica plana"].Visible = plan != null && PromenaUMesecu(plan) != null;
                foreach (DataGridViewColumn c in tabela.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
                if (tabela.Columns.Contains("Od–Do")) tabela.Columns["Od–Do"].Width = Theme.Dp(120);
                if (tabela.Columns.Contains("Ko je menjao")) tabela.Columns["Ko je menjao"].Width = Theme.Dp(260);
                if (tabela.Columns.Contains("Razlog / napomena")) tabela.Columns["Razlog / napomena"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            };

            var kal = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            kal.Controls.Add(kalendar);
            kal.Controls.Add(new LegendaPlana { Dock = DockStyle.Bottom, Height = Theme.Dp(66) });
            var dole = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            tabela.Dock = DockStyle.Fill;
            sazetak.Dock = DockStyle.Bottom;
            sazetak.Height = Theme.Dp(104);
            sazetak.Font = Theme.Tekstualni(9f);
            dole.Controls.Add(tabela);
            dole.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = Theme.Dp(6), BackColor = Theme.Pozadina });
            dole.Controls.Add(sazetak);
            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = Theme.Dp(6) };
            podela.Panel1.Controls.Add(kal);
            podela.Panel2.Controls.Add(dole);

            var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Pozadina };
            kart.Dock = DockStyle.Top;
            p.Controls.Add(podela);
            p.Controls.Add(kart);
            p.Resize += (s, e) => { if (p.ClientSize.Width > 0) kart.Height = kart.Rasporedi(p.ClientSize.Width); };
            izgled.Zavrsi(p, 1150, 960);
            Shown += (s, e) =>
            {
                if (podela.Height > Theme.Dp(300)) podela.SplitterDistance = (int)(podela.Height * 0.55);
                if (trazeniDan.HasValue) { IzaberiRed(trazeniDan.Value); kalendar.Izaberi(trazeniDan.Value); trazeniDan = null; }
            };
        }

        // ---------- Čitanje i prikaz ----------

        private async Task Osvezi()
        {
            int ver = ++verzija;
            DateTime m = mesec;
            poslednjeCitanje = DateTime.Now;
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.ZaRadnika(deSifra, m), p =>
            {
                if (ver != verzija || IsDisposed) return;
                Prikazi(p);
            });
        }

        private void Prikazi(PlanRadnika p)
        {
            plan = p;
            mesec = p.Mesec;
            poslednjeCitanje = DateTime.Now;
            DateTime danas = DateTime.Today, od = p.Mesec, @do = p.Mesec.AddMonths(1);
            Text = "Turnus radnika – " + p.Naziv;
            TurnusDef t = TurnusMeseca(p);
            TurnusDef tekuci = null;
            if (p.TurnusID.HasValue && p.Podaci != null) p.Podaci.Turnusi.TryGetValue(p.TurnusID.Value, out tekuci);

            // Zaglavlje.
            lblRadnik.Text = p.Naziv + " · šifra " + p.DeSifra + " · matična stanica: " + (p.Maticna ?? "–") + " · OJ: " + (p.OJ ?? "–") +
                             (p.Aktivan ? "" : " · NEAKTIVAN") + (p.Teren == null ? "" : " · " + p.Teren);
            lblTurnus.Text = "Turnus: " + (tekuci == null ? "bez turnusa" : tekuci.Naziv) +
                             (tekuci != null && tekuci.MesecSmena.HasValue
                                 ? " · mesečno pravilo: najmanje " + tekuci.MesecSmena + " " + TurnusStavke.Mnozina(tekuci.MesecSmena.Value, "smena", "smene", "smena") +
                                   " u mesecu" : tekuci != null ? " · bez mesečnog pravila" : "") +
                             (tekuci != null && tekuci.JeKodKuce ? " · kod kuće jednom mesečno" : "");
            string promena = PromenaUMesecu(p);
            lblNapomena.Text = promena ?? Uputstvo;
            lblNapomena.ForeColor = promena != null ? BojaUpozorenja : Theme.TekstSporedni;

            // Meseci: svi sa planom radnika + tekući.
            punim = true;
            try
            {
                var meseci = new SortedSet<DateTime>(p.Meseci) { PrviUMesecu(danas), p.Mesec };
                cmbMesec.Items.Clear();
                foreach (DateTime m in meseci) cmbMesec.Items.Add(new StavkaMeseca { Mesec = m, ImaPlan = p.Meseci.Contains(m) });
                cmbMesec.SelectedItem = cmbMesec.Items.Cast<StavkaMeseca>().First(x => x.Mesec == p.Mesec);
                btnPrethodni.Enabled = cmbMesec.SelectedIndex > 0;
                btnSledeci.Enabled = cmbMesec.SelectedIndex < cmbMesec.Items.Count - 1;

                // Potvrda današnje smene (bez obzira na izabrani mesec).
                string zasto = PotvrdaSmene.ZastoNeMoze(p.Danas, danas);
                bool potvrdjeno = p.Danas != null && p.Danas.Status == TurnusPlan.Potvrdjeno;
                chkPotvrda.Text = "Današnja smena potvrđena (" + danas.ToString("dd.MM.") + (p.Danas == null ? "" : ", " + p.Danas.Tekst) + ")";
                chkPotvrda.Checked = potvrdjeno;
                chkPotvrda.Enabled = p.Danas != null && (potvrdjeno || zasto == null);
                savet.SetToolTip(chkPotvrda, potvrdjeno ? "Potvrđeno – odčekiranje skida potvrdu (uz razlog). Isto se vidi na Osoblju i Turnusima."
                                            : zasto ?? "Čekiranje potvrđuje današnju smenu (isto kao kolona „Potvrđena“ na Osoblju).");
            }
            finally { punim = false; }

            // Ćelije (isti postupak kao Turnusi → Pregled: ograničenja nad stvarnim planom, odsustva, zahtevi, ručno).
            var celije = new Dictionary<DateTime, CelijaPlana>();
            List<BlokKodKuce> blokovi = new List<BlokKodKuce>();
            if (p.Podaci != null)
            {
                RedPlanaTurnusa red = frmOPTurnusi.Redovi(p.Podaci, od, @do, false, DateTime.Now).FirstOrDefault();
                if (red != null) celije = red.Dani;
                blokovi = frmOPTurnusi.BlokoviPlana(t, p.Podaci.Dani);
                foreach (var c in celije)
                {
                    string pr;
                    if (p.Promene.TryGetValue(c.Key, out pr)) c.Value.Promene = pr;
                    BlokKodKuce b = blokovi.FirstOrDefault(x => x.Pocetak <= c.Key && x.Kraj >= c.Key);
                    c.Value.KodKuce = b == null ? null
                        : "Kod kuće " + b.Pocetak.ToString("dd.MM.") + "–" + b.Kraj.ToString("dd.MM.") + " – pripada mesecu " + KodKuce.NazivMeseca(b.KljucMeseca).TrimEnd('.') +
                          " (" + b.Dana + " " + TurnusStavke.Mnozina(b.Dana, "dan", "dana", "dana") + ").";
                    // Dan u planu druge matične stanice (radnik je menjao stanicu tokom meseca).
                    DanPlana dp = p.Podaci.Dani.FirstOrDefault(x => x.ID == c.Value.PlanID);
                    string st;
                    if (dp != null && dp.StanicaID.HasValue && dp.StanicaID != p.MaticnaID && p.Stanice.TryGetValue(dp.StanicaID.Value, out st))
                        c.Value.Opis = "Plan stanice: " + st + "\n" + c.Value.Opis;
                }
            }
            DateTime? izabran = kalendar.Izabran;
            kalendar.Postavi(od, danas, celije);
            PopuniTabelu(p, celije);
            PopuniSazetak(p, t, celije, blokovi);
            DateTime? cilj = trazeniDan.HasValue && IsHandleCreated ? trazeniDan : izabran;
            if (IsHandleCreated) trazeniDan = null;
            if (cilj.HasValue && cilj.Value >= od && cilj.Value < @do) { kalendar.Izaberi(cilj.Value); IzaberiRed(cilj.Value); }
        }

        // Turnus za ograničenja i kod kuće: iz plana meseca (kao repo), inače tekući.
        private static TurnusDef TurnusMeseca(PlanRadnika p)
        {
            if (p.Podaci == null || p.Podaci.Radnici.Count == 0 || !p.Podaci.Radnici[0].TurnusID.HasValue) return null;
            TurnusDef t;
            return p.Podaci.Turnusi.TryGetValue(p.Podaci.Radnici[0].TurnusID.Value, out t) ? t : null;
        }

        // Napomena zaglavlja: plan meseca je za drugu matičnu stanicu ili drugi turnus (po danima) – null ako nije.
        private static string PromenaUMesecu(PlanRadnika p)
        {
            if (p.Podaci == null) return null;
            List<DanPlana> dani = p.Podaci.Dani.Where(x => x.Datum >= p.Mesec && x.Datum < p.Mesec.AddMonths(1)).OrderBy(x => x.Datum).ToList();
            if (dani.Count == 0) return null;
            var delovi = new List<string>();
            List<Tuple<int?, DateTime, DateTime>> st = Nizovi(dani, x => x.StanicaID);
            if (st.Count > 1 || (st.Count == 1 && st[0].Item1 != p.MaticnaID))
                delovi.Add("stanica plana: " + string.Join(", ", st.Select(x => NazivStanice(p, x.Item1) + " " + Period(x.Item2, x.Item3)).ToArray()));
            List<Tuple<int?, DateTime, DateTime>> tr = Nizovi(dani, x => (int?)x.TurnusID);
            if (tr.Count > 1 || (tr.Count == 1 && tr[0].Item1 != p.TurnusID))
                delovi.Add("turnus u planu: " + string.Join(", ", tr.Select(x => NazivTurnusa(p, x.Item1) + " " + Period(x.Item2, x.Item3)).ToArray()));
            return delovi.Count == 0 ? null : "Promena tokom meseca – prikazuje se plan po danima (" + string.Join("; ", delovi.ToArray()) + ").";
        }

        private static List<Tuple<int?, DateTime, DateTime>> Nizovi(List<DanPlana> dani, Func<DanPlana, int?> kljuc)
        {
            var l = new List<Tuple<int?, DateTime, DateTime>>();
            foreach (DanPlana d in dani)
            {
                int? k = kljuc(d);
                if (l.Count > 0 && l[l.Count - 1].Item1 == k) l[l.Count - 1] = Tuple.Create(k, l[l.Count - 1].Item2, d.Datum);
                else l.Add(Tuple.Create(k, d.Datum, d.Datum));
            }
            return l;
        }

        private static string Period(DateTime a, DateTime b) { return a == b ? a.ToString("dd.MM.") : a.ToString("dd.") + "–" + b.ToString("dd.MM."); }

        private static string NazivStanice(PlanRadnika p, int? id)
        {
            string n;
            return id.HasValue && p.Stanice.TryGetValue(id.Value, out n) ? n : id.HasValue ? "stanica " + id : "(bez stanice)";
        }

        private static string NazivTurnusa(PlanRadnika p, int? id)
        {
            TurnusDef t;
            return id.HasValue && p.Podaci.Turnusi.TryGetValue(id.Value, out t) ? t.Naziv : id.HasValue ? "turnus " + id : "(bez turnusa)";
        }

        private void PopuniTabelu(PlanRadnika p, Dictionary<DateTime, CelijaPlana> celije)
        {
            var t = new DataTable();
            t.Columns.Add("DatumKljuc", typeof(DateTime));
            t.Columns.Add("Tip", typeof(string));
            t.Columns.Add("Ods", typeof(string));
            t.Columns.Add("Prosao", typeof(bool));
            foreach (string k in new[] { "Datum", "Dan", "Smena", "Od–Do", "Status", "Odsustvo", "Stanica plana", "Ko je menjao", "Razlog / napomena" })
                t.Columns.Add(k, typeof(string));
            DateTime danas = DateTime.Today;
            Dictionary<int, DanPlana> poId = p.Podaci == null ? new Dictionary<int, DanPlana>() : p.Podaci.Dani.ToDictionary(x => x.ID);
            for (DateTime d = p.Mesec; d < p.Mesec.AddMonths(1); d = d.AddDays(1))
            {
                CelijaPlana c;
                DanPlana dp = null;
                if (celije.TryGetValue(d, out c)) poId.TryGetValue(c.PlanID, out dp);
                DataRow r = t.NewRow();
                r["DatumKljuc"] = d;
                r["Prosao"] = d < danas;
                r["Datum"] = d.ToString("dd.MM.yyyy.");
                r["Dan"] = d.ToString("ddd", Srpski);
                if (dp == null)
                {
                    r["Smena"] = "bez plana";
                    t.Rows.Add(r);
                    continue;
                }
                r["Tip"] = dp.Status == TurnusPlan.Otkazano ? "X" : c.BezVarijante ? "I" : dp.Tip.ToString();
                r["Ods"] = dp.Odsustvo != null && dp.Status != TurnusPlan.Otkazano ? dp.Odsustvo : (object)DBNull.Value;
                r["Smena"] = c.BezVarijante ? "Dan ili noć (bez izbora)" : TurnusPlan.Tekst(dp.Tip, dp.PraviloTip == 'I' ? 'X' : dp.PraviloTip, dp.Varijanta, TurnusPlan.Planirano, dp.Od, dp.Do);
                r["Od–Do"] = dp.Od.HasValue && dp.Do.HasValue ? dp.Od.Value.ToString("HH:mm") + "–" + dp.Do.Value.ToString("HH:mm") + (dp.Do.Value.Date > dp.Od.Value.Date ? " (+1)" : "") : "";
                r["Status"] = dp.Status == TurnusPlan.Potvrdjeno ? "Potvrđeno" : dp.Status == TurnusPlan.Otkazano ? "Otkazano" : "Planirano";
                string ods = dp.Odsustvo != null ? TurnusPlan.NazivOdsustva(dp.Odsustvo) ?? dp.Odsustvo : null;
                if (dp.Odsustvo == TurnusPlan.Slava)
                {
                    // OP_068: „Krsna slava: Nikoljdan“ (naziv iz evidencije odsustava, izvor SLAVA).
                    List<OdsustvoRadnika> evd = null;
                    if (p.Podaci != null) p.Podaci.Odsustva.TryGetValue(p.DeSifra, out evd);
                    ods = TurnusPlan.TekstSlave((evd ?? new List<OdsustvoRadnika>()).FirstOrDefault(o => o.Kod == TurnusPlan.Slava && o.Pokriva(d))) ?? "Krsna slava";
                }
                if (ods == null && c.Zahtevano != null) ods = (TurnusPlan.NazivOdsustva(c.Zahtevano) ?? c.Zahtevano) + " – zahtevano";
                if (c.Lekarski != null) ods = (ods == null ? "" : ods + "; ") + c.Lekarski;
                if (c.KodKuce != null && dp.Odsustvo == null) ods = (ods == null ? "" : ods + "; ") + "kod kuće";
                r["Odsustvo"] = ods ?? "";
                r["Stanica plana"] = NazivStanice(p, dp.StanicaID);
                PromenaDana pd;
                p.Poslednja.TryGetValue(d, out pd);
                string ko = TurnusPlan.NazivUloge(dp.Uloga) + (string.IsNullOrWhiteSpace(dp.Izmenio) ? "" : " · " + dp.Izmenio.Trim());
                if (pd != null && (pd.Radnja == PotvrdaSmene.RadnjaPotvrda || pd.Radnja == PotvrdaSmene.RadnjaSkinuta))
                    ko += " · " + PotvrdaSmene.NazivRadnje(pd.Radnja) + ": " + pd.Ko + (pd.Forma == null ? "" : " (" + pd.Forma + ")");
                r["Ko je menjao"] = ko;
                var razlog = new List<string>();
                if (pd != null && !string.IsNullOrWhiteSpace(pd.Razlog)) razlog.Add(pd.Razlog.Trim());
                if (!string.IsNullOrWhiteSpace(dp.Napomena)) razlog.Add(dp.Napomena.Trim());
                r["Razlog / napomena"] = string.Join(" · ", razlog.ToArray());
                t.Rows.Add(r);
            }
            sinhronizujem = true;
            try
            {
                tabela.DataSource = t;
                tabela.ClearSelection();
            }
            finally { sinhronizujem = false; }
        }

        private void FormatirajRed(object s, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var drv = tabela.Rows[e.RowIndex].DataBoundItem as DataRowView;
            if (drv == null) return;
            DataRow r = drv.Row;
            DateTime d = Convert.ToDateTime(r["DatumKljuc"]);
            if (d == DateTime.Today) e.CellStyle.Font = podebljanRed ?? (podebljanRed = new Font(tabela.Font, FontStyle.Bold));
            else if (Convert.ToBoolean(r["Prosao"])) e.CellStyle.ForeColor = Theme.TekstSporedni;
            string kolona = tabela.Columns[e.ColumnIndex].Name;
            if (kolona == "Smena" && !r.IsNull("Tip"))
            {
                string ods = r.IsNull("Ods") ? null : Convert.ToString(r["Ods"]).Trim();
                char tip = Convert.ToString(r["Tip"])[0];
                Color b = ods == TurnusPlan.Slava ? PlanTurnusaPanel.BojaSL : ods != null ? PlanTurnusaPanel.BojaOdsustva(ods) : tip == 'X' ? ColorTranslator.FromHtml("#F6C9C9") : tip == 'I' ? ColorTranslator.FromHtml("#FFF3C4") : PrikazTurnusa.Boja(tip);
                e.CellStyle.BackColor = e.CellStyle.SelectionBackColor = b;
                e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = b.GetBrightness() < 0.45f ? Color.White : Theme.Tekst;
            }
            if (kolona == "Status")
            {
                string st = Convert.ToString(r["Status"]);
                if (st == "Potvrđeno") e.CellStyle.ForeColor = ColorTranslator.FromHtml("#1E8E3E");
                else if (st == "Otkazano") e.CellStyle.ForeColor = ColorTranslator.FromHtml("#D0302F");
            }
        }

        // Sažetak meseca: smene prema minimumu, dnevne / noćne, sati, kod kuće, odsustva, otkazano, prekršaji.
        private void PopuniSazetak(PlanRadnika p, TurnusDef t, Dictionary<DateTime, CelijaPlana> celije, List<BlokKodKuce> blokovi)
        {
            sazetak.Clear();
            DateTime od = p.Mesec, @do = p.Mesec.AddMonths(1);
            List<DanPlana> uMesecu = p.Podaci == null ? new List<DanPlana>() : p.Podaci.Dani.Where(d => d.Datum >= od && d.Datum < @do).ToList();
            string naziv = Srpski.DateTimeFormat.GetMonthName(od.Month) + " " + od.Year;
            if (uMesecu.Count == 0) { Red("Za " + naziv + " nema plana.", Theme.TekstSporedni, true); return; }
            List<DanPlana> smene = uMesecu.Where(d => d.JeSmena && d.Status != TurnusPlan.Otkazano).ToList();
            int dnevnih = smene.Count(d => d.Tip == 'D'), nocnih = smene.Count(d => d.Tip == 'N');
            double sati = smene.Sum(d => (d.Do.Value - d.Od.Value).TotalHours);
            int otkazano = uMesecu.Count(d => d.PraviloBroji && (d.Tip == 'D' || d.Tip == 'N') && d.Od.HasValue && d.Status == TurnusPlan.Otkazano);
            List<OdsustvoRadnika> evidencija = null;
            if (p.Podaci != null) p.Podaci.Odsustva.TryGetValue(p.DeSifra, out evidencija);
            MinimumMeseca mm = TurnusPlanRepo.MinimumMeseca(t, od, uMesecu, evidencija);
            int? min = mm == null ? (int?)null : mm.Minimum;
            // OP_077: zbir kao u evidenciji – noćna 0,5 u danu početka i 0,5 u sledećem danu (i noćna poslednjeg dana prethodnog meseca).
            decimal zbir = TurnusPlanRepo.SmenaMeseca(p.Podaci.Dani, od);
            bool ispod = min.HasValue && zbir < min.Value;
            Red(naziv + ": smena " + TurnusPlan.Broj(zbir) + (mm != null ? " / minimum " + mm.Minimum + (mm.Umanjen ? " (" + mm.Obrazlozenje + ")" : "") : " (bez mesečnog pravila)") +
                (ispod ? " – ISPOD MINIMUMA" : "") +
                " · dnevnih " + dnevnih + ", noćnih " + nocnih + " · sati rada " + sati.ToString("0.#", Srpski) +
                (uMesecu.Count < DateTime.DaysInMonth(od.Year, od.Month) ? " · plan ima " + uMesecu.Count + " od " + DateTime.DaysInMonth(od.Year, od.Month) + " dana" : ""),
                ispod ? BojaUpozorenja : Theme.Tekst, true);
            if (t != null && t.JeKodKuce)
            {
                List<BlokKodKuce> b = blokovi.Where(x => x.Pocetak < @do && x.Kraj >= od).ToList();
                Red(b.Count == 0 ? "Kod kuće: nema bloka u ovom mesecu."
                    : "Kod kuće: " + string.Join("; ", b.Select(x => x.Pocetak.ToString("dd.MM.") + "–" + x.Kraj.ToString("dd.MM.") + " (" + x.Dana + " d, pripada mesecu " +
                                                                    KodKuce.NazivMeseca(x.KljucMeseca).TrimEnd('.') + ")").ToArray()),
                    b.Count(x => x.Pocetak >= od) == 1 ? Theme.Tekst : BojaUpozorenja, false);
            }
            var poVrsti = uMesecu.Where(d => d.Odsustvo != null).GroupBy(d => d.Odsustvo).OrderBy(g => g.Key)
                .Select(g => (TurnusPlan.NazivOdsustva(g.Key) ?? g.Key) + " " + g.Count()).ToList();
            int zahtevano = celije.Count(c => c.Value.Zahtevano != null);
            Red("Odsustva: " + (poVrsti.Count == 0 ? "nema" : string.Join(", ", poVrsti.ToArray()) + " (dana)") +
                (zahtevano > 0 ? " · zahtevano (čeka odobrenje): " + zahtevano + " d" : "") + " · otkazanih smena: " + otkazano, Theme.Tekst, false);
            List<string> prekrsaji = celije.Where(c => c.Value.Upozorenja.Count > 0).OrderBy(c => c.Key)
                .Select(c => c.Key.ToString("dd.MM.") + ": " + string.Join("; ", c.Value.Upozorenja.Distinct().ToArray())).ToList();
            if (prekrsaji.Count > 0)
            {
                Red("Prekršaji ograničenja (" + prekrsaji.Count + "):", BojaUpozorenja, true);
                foreach (string x in prekrsaji) Red("  " + x, BojaUpozorenja, false);
            }
            else Red("Prekršaja ograničenja nema.", Theme.TekstSporedni, false);
            sazetak.SelectionStart = 0;
            sazetak.ScrollToCaret();
        }

        private void Red(string tekst, Color boja, bool podebljano)
        {
            sazetak.SelectionStart = sazetak.TextLength;
            sazetak.SelectionLength = 0;
            sazetak.SelectionColor = boja;
            sazetak.SelectionFont = new Font(sazetak.Font, podebljano ? FontStyle.Bold : FontStyle.Regular);
            sazetak.AppendText((sazetak.TextLength > 0 ? "\n" : "") + tekst);
        }

        // ---------- Izbor dana i meseca ----------

        private void IzaberiRed(DateTime d)
        {
            foreach (DataGridViewRow r in tabela.Rows)
            {
                var drv = r.DataBoundItem as DataRowView;
                if (drv == null || Convert.ToDateTime(drv.Row["DatumKljuc"]) != d.Date) continue;
                sinhronizujem = true;
                try
                {
                    tabela.CurrentCell = r.Cells["Datum"];
                    r.Selected = true;
                    if (r.Index < tabela.FirstDisplayedScrollingRowIndex || r.Index >= tabela.FirstDisplayedScrollingRowIndex + tabela.DisplayedRowCount(false))
                        tabela.FirstDisplayedScrollingRowIndex = Math.Max(0, r.Index - 2);
                }
                catch (InvalidOperationException) { }
                finally { sinhronizujem = false; }
                return;
            }
        }

        private void IdiNaDan(DateTime d)
        {
            if (PrviUMesecu(d) == mesec) { kalendar.Izaberi(d); IzaberiRed(d); return; }
            mesec = PrviUMesecu(d);
            trazeniDan = d;
            var _ = Osvezi();
        }

        private void PomeriMesec(int smer)
        {
            int i = cmbMesec.SelectedIndex + smer;
            if (i >= 0 && i < cmbMesec.Items.Count) cmbMesec.SelectedIndex = i;
        }

        // ---------- Obaveštenja ----------

        private void PotvrdaPromenjena(int de, DateTime datum)
        {
            if (de == deSifra) ZakaziOsvezavanje();
        }

        private void PlanPromenjen(int? de)
        {
            if (!de.HasValue || de.Value == deSifra) ZakaziOsvezavanje();
        }

        // Obaveštenje može doći sa pozadinske niti; više obaveštenja zaredom = jedno čitanje.
        private void ZakaziOsvezavanje()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed) return;
                    odlozeno.Stop();
                    odlozeno.Start();
                }));
            }
            catch (InvalidOperationException) { }
        }

        // ---------- Potvrda današnje smene ----------

        private void PromeniPotvrdu(bool potvrdi)
        {
            // Checkbox se vraća dok baza ne potvrdi; posle upisa stiže PotvrdaSmene.Promenjeno i prozor se osvežava.
            punim = true;
            chkPotvrda.Checked = !potvrdi;
            punim = false;
            DateTime danas = DateTime.Today;
            if (potvrdi)
            {
                var _ = EkranOP.Ucitaj(this, () => TurnusPlanRepo.PotvrdiDanas(deSifra, ObavestenjePlana.FormaTurnusRadnika, danas), d => { });
                return;
            }
            string razlog = DijalogRazloga.Pitaj(this, Font, "Skini potvrdu", "Skidanje potvrde današnje smene – " + (plan == null ? "" : plan.Naziv) + ".\nRazlog (obavezno):");
            if (razlog == null) return;
            var __ = EkranOP.Ucitaj(this, () => TurnusPlanRepo.SkiniPotvrdu(deSifra, razlog, ObavestenjePlana.FormaTurnusRadnika, danas), d => { });
        }

        // ---------- Turnusi ----------

        private void OtvoriNaTurnusimaIzProzora()
        {
            if (plan == null) return;
            DateTime danas = DateTime.Today;
            DateTime dan = kalendar.Izabran ?? (PrviUMesecu(danas) == mesec ? danas : mesec);
            DanPlana dp = plan.Podaci == null ? null : plan.Podaci.Dani.FirstOrDefault(x => x.Datum == dan) ?? plan.Podaci.Dani.FirstOrDefault(x => x.Datum >= mesec && x.Datum < mesec.AddMonths(1));
            int? stanica = dp != null && dp.StanicaID.HasValue ? dp.StanicaID : plan.MaticnaID;
            if (!stanica.HasValue) { EkranOP.Poruka(this, "Radnik nema matičnu stanicu."); return; }
            OtvoriNaTurnusima(Owner ?? this, stanica.Value, mesec, deSifra, dan);
        }

        // ---------- Štampa / PDF (PrintPreviewDialog, kao predpregled ponude; PDF preko štampača „Microsoft Print to PDF“) ----------

        private void Stampaj()
        {
            if (plan == null) return;
            var doc = new PrintDocument { DocumentName = "Turnus radnika " + plan.Naziv + " " + mesec.ToString("MM.yyyy") };
            doc.DefaultPageSettings.Landscape = true;
            doc.DefaultPageSettings.Margins = new Margins(40, 40, 40, 40);
            int strana = 0;
            doc.BeginPrint += (s, e) => strana = 0;
            doc.PrintPage += (s, e) =>
            {
                if (strana == 0) StampajKalendar(e.Graphics, e.MarginBounds);
                else StampajTabelu(e.Graphics, e.MarginBounds);
                strana++;
                e.HasMorePages = strana < 2;
            };
            try
            {
                using (var dlg = new PrintPreviewDialog { Document = doc, WindowState = FormWindowState.Maximized, UseAntiAlias = true, Text = "Predpregled – " + Text })
                    dlg.ShowDialog(this);
            }
            catch (Exception ex) { EkranOP.Greska(this, ex); }
        }

        private string NaslovStampe()
        {
            return "Turnus radnika – " + plan.Naziv + " (" + plan.DeSifra + ") – " + Srpski.DateTimeFormat.GetMonthName(mesec.Month) + " " + mesec.Year;
        }

        private void StampajKalendar(Graphics g, Rectangle m)
        {
            int y = m.Top;
            using (var naslov = new Font("Arial", 13f, FontStyle.Bold))
            using (var f = new Font("Arial", 8.5f))
            {
                g.DrawString(NaslovStampe(), naslov, Brushes.Black, m.Left, y);
                y += 26;
                foreach (string t in new[] { lblRadnik.Text, lblTurnus.Text, PromenaUMesecu(plan) }.Where(x => !string.IsNullOrEmpty(x)))
                {
                    g.DrawString(t, f, Brushes.Black, new RectangleF(m.Left, y, m.Width, 16));
                    y += 16;
                }
                y += 4;
                string[] sazetakLinije = sazetak.Text.Split('\n');
                int visinaSazetka = Math.Min(sazetakLinije.Length, 9) * 15 + 6;
                var oblast = new Rectangle(m.Left, y, m.Width, m.Bottom - y - visinaSazetka);
                // Kalendar se crta na sliku (isti crtež kao na ekranu) pa smanjuje na stranu.
                int sw = Math.Max(900, kalendar.Width), sh = Math.Max(1, (int)(sw * (double)oblast.Height / oblast.Width));
                using (var bmp = new Bitmap(sw, sh))
                {
                    using (Graphics bg = Graphics.FromImage(bmp)) kalendar.Nacrtaj(bg, new Rectangle(0, 0, sw, sh));
                    g.DrawImage(bmp, oblast);
                }
                y = oblast.Bottom + 6;
                foreach (string t in sazetakLinije.Take(9))
                {
                    g.DrawString(t, f, Brushes.Black, new RectangleF(m.Left, y, m.Width, 15));
                    y += 15;
                }
            }
        }

        private void StampajTabelu(Graphics g, Rectangle m)
        {
            var t = tabela.DataSource as DataTable;
            if (t == null) return;
            string[] kolone = { "Datum", "Dan", "Smena", "Od–Do", "Status", "Odsustvo", "Ko je menjao", "Razlog / napomena" };
            float[] sirine = { 75, 35, 125, 105, 70, 140, 170, 0 };
            sirine[sirine.Length - 1] = Math.Max(80, m.Width - sirine.Sum());
            int y = m.Top;
            using (var naslov = new Font("Arial", 11f, FontStyle.Bold))
            using (var zag = new Font("Arial", 8f, FontStyle.Bold))
            using (var f = new Font("Arial", 7.5f))
            using (var linija = new Pen(Color.Silver))
            {
                g.DrawString(NaslovStampe() + " – po danima", naslov, Brushes.Black, m.Left, y);
                y += 24;
                float x = m.Left;
                for (int i = 0; i < kolone.Length; i++) { g.DrawString(kolone[i], zag, Brushes.Black, new RectangleF(x, y, sirine[i], 14)); x += sirine[i]; }
                y += 16;
                g.DrawLine(Pens.Black, m.Left, y - 1, m.Right, y - 1);
                int visina = Math.Max(12, Math.Min(17, (m.Bottom - y) / Math.Max(1, t.Rows.Count)));
                var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                foreach (DataRow r in t.Rows)
                {
                    x = m.Left;
                    for (int i = 0; i < kolone.Length; i++) { g.DrawString(Convert.ToString(r[kolone[i]]), f, Brushes.Black, new RectangleF(x, y, sirine[i] - 4, visina), format); x += sirine[i]; }
                    y += visina;
                    g.DrawLine(linija, m.Left, y - 1, m.Right, y - 1);
                }
            }
        }
    }
}
