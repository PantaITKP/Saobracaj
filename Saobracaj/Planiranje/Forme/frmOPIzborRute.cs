using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Ruta taska i izbor rute NA TASKU (JOBS: dvoklik na task ili desni klik „Izaberi rutu“; ekran Taskovi: „Prikaži rutu“).
    // Mapa prikazuje rutu koju task sada ima; na otvorenom tasku se može izabrati druga.
    // Alternativne rute između početne i krajnje stanice taska kao na Google mapama (isti račun kao na ekranu Mreža i stanice),
    // od najkraće do najduže, sa trasama iz reda vožnje koji koristi DispMain (TraseRepo.IzRedaVoznje) za bruto i dužinu taska.
    // Deo rute bez trase je crven, uz poruku da za njega treba tražiti trasu. Izabrana ruta se upisuje u isti task
    // (TaskRepo.PromeniRutu: broj taska, lokomotive i osoblje ostaju), pa delovi posle splita mogu imati različite rute.
    internal sealed class frmOPIzborRute : BaseForm
    {
        private const decimal RazlikaRuteKm = 20m;
        private const int NajviseRuta = 5;
        private static readonly Color BojaBezTrase = ColorTranslator.FromHtml("#C62828");
        private static readonly Color BojaTrase = ColorTranslator.FromHtml("#2F6B4F");

        private sealed class Podaci
        {
            internal TaskOP Task;
            internal DateTime Datum;
            internal List<KombinacijaTrasa> Rute = new List<KombinacijaTrasa>();
            internal Dictionary<int, string> Nazivi = new Dictionary<int, string>();
            // Ruta koju task sada ima (ista putanja), ako je među ponuđenim.
            internal int? Trenutna;
            // Razlog zbog kog se ruta ne može izabrati; null = može.
            internal string Napomena;
            // Deonice rute koju task sada ima; crta se i kad nije među ponuđenim rutama.
            internal List<int> VezeTaska = new List<int>();
        }

        private readonly int taskId;
        private readonly KontrolaMape mapa = new KontrolaMape { Dock = DockStyle.Fill };
        private readonly DataGridView tabRute = EkranOP.NovaTabela("RB", "BezKm");
        private readonly RichTextBox txtTrase = new RichTextBox { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Color.White, DetectUrls = false };
        private readonly Label lblTask = new Label();
        private readonly Label lblIzbor = new Label();
        private readonly Button btnSacuvaj = new Button { Text = "Sačuvaj rutu na tasku" };
        private Podaci d;
        private int? izbor;
        private bool punjenje;

        private frmOPIzborRute(int taskId)
        {
            this.taskId = taskId;
            Text = "Ruta taska " + taskId;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            PrimeniIzgled();
        }

        // Otvara izbor rute za task; true kad je nova ruta upisana.
        internal static bool Izaberi(IWin32Window vlasnik, int taskId)
        {
            using (var f = new frmOPIzborRute(taskId))
                return f.ShowDialog(vlasnik) == DialogResult.OK;
        }

        // ---------- Izgled ----------

        private static FlowLayoutPanel Traka(params Control[] stavke)
        {
            var t = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(0, Theme.Dp(2), 0, Theme.Dp(2)) };
            foreach (Control c in stavke)
            {
                var b = c as Button;
                if (b != null)
                {
                    ThemeApplier.StilDugmeta(b, b == stavke[0]);
                    b.Height = Theme.Dp(30);
                    b.Width = TextRenderer.MeasureText(b.Text, Theme.Tekstualni(9f, true)).Width + Theme.Dp(24);
                    b.Margin = new Padding(0, Theme.Dp(2), Theme.Dp(6), Theme.Dp(2));
                }
                t.Controls.Add(c);
            }
            return t;
        }

        private static Label Naslov(string tekst)
        {
            return new Label { Text = tekst, Dock = DockStyle.Top, Height = Theme.Dp(24), Font = Theme.Tekstualni(10f, true), ForeColor = Theme.Tekst };
        }

        private void PrimeniIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Planiranje / Taskovi", "Ruta taska " + taskId, null);

            lblTask.Dock = DockStyle.Top;
            lblTask.Height = Theme.Dp(62);
            lblTask.Font = Theme.Tekstualni(9f);
            lblTask.ForeColor = Theme.TekstSporedni;
            lblTask.Padding = new Padding(Theme.Dp(8), Theme.Dp(6), Theme.Dp(8), 0);
            lblTask.Text = "Računam rute...";

            tabRute.SelectionChanged += (s, e) => RutaIzTabele();
            tabRute.DataBindingComplete += (s, e) =>
            {
                tabRute.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
                OznaciIzbor();
            };
            tabRute.CellFormatting += BojaRute;
            txtTrase.Font = Theme.Tekstualni(9.5f);

            var rute = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), Theme.Dp(4)) };
            tabRute.Dock = DockStyle.Fill;
            rute.Controls.Add(tabRute);
            rute.Controls.Add(Naslov("Rute (od najkraće do najduže)"));
            var trase = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), Theme.Dp(4)), BackColor = Color.White };
            txtTrase.Dock = DockStyle.Fill;
            trase.Controls.Add(txtTrase);
            trase.Controls.Add(Naslov("Trase izabrane rute"));
            var levoPodela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = Theme.Dp(6), BackColor = Theme.Pozadina2 };
            levoPodela.Panel1.BackColor = Color.White;
            levoPodela.Panel2.BackColor = Color.White;
            levoPodela.Panel1.Controls.Add(rute);
            levoPodela.Panel2.Controls.Add(trase);

            lblIzbor.Dock = DockStyle.Top;
            lblIzbor.AutoSize = false;
            lblIzbor.Height = Theme.Dp(44);
            lblIzbor.Font = Theme.Tekstualni(9f, true);
            lblIzbor.ForeColor = Theme.Tekst;
            lblIzbor.Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), 0);
            btnSacuvaj.Click += (s, e) => { var _ = Sacuvaj(); };
            btnSacuvaj.Enabled = false;
            FlowLayoutPanel dugmad = Traka(btnSacuvaj, EkranOP.Dugme("Otkaži", (s, e) => Close()));
            dugmad.Dock = DockStyle.Bottom;
            dugmad.Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), Theme.Dp(6));
            var dno = new Panel { Dock = DockStyle.Bottom, Height = Theme.Dp(96), BackColor = Theme.Pozadina };
            dno.Controls.Add(lblIzbor);
            dno.Controls.Add(dugmad);

            var levo = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            levo.Controls.Add(levoPodela);
            levo.Controls.Add(lblTask);
            levo.Controls.Add(dno);

            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = Theme.Dp(6), BackColor = Theme.Pozadina2 };
            podela.Panel1.Controls.Add(levo);
            podela.Panel2.Controls.Add(mapa);
            mapa.RutaIzabrana += RutaSaMape;

            Load += (s, e) => { var _ = Ucitaj(); };
            Shown += (s, e) =>
            {
                try
                {
                    podela.SplitterDistance = (int)(podela.Width * 0.44);
                    levoPodela.SplitterDistance = (int)(levoPodela.Height * 0.5);
                }
                catch (InvalidOperationException) { }
            };
            izgled.Zavrsi(podela, 1500, 900);
            // Ceo prostor ispod naslova: levo izbor, desno mapa.
            izgled.PrikaziDelove(false, true, 0);
        }

        // ---------- Učitavanje ----------

        private async Task Ucitaj()
        {
            int id = taskId;
            await EkranOP.Ucitaj(this, () => new { Stanice = StaniceRepo.Sve(false), Veze = StaniceRepo.Veze(), Podaci = Pripremi(id) }, x =>
            {
                d = x.Podaci;
                izbor = d.Trenutna;
                IskljuciSlojeve(mapa);
                mapa.Prikazi(x.Stanice, x.Veze);
                Prikazi();
            });
            if (!IsDisposed && !mapa.Ucitana) mapa.PrikaziUcitavanje(false);
        }

        // Za izbor i prikaz rute je dovoljna mreža; telegrami (zatvori) ostaju, da se vidi koja deonica je zatvorena.
        // Isto koristi panel Ruta na ekranu Taskovi.
        internal static void IskljuciSlojeve(KontrolaMape mapa)
        {
            var iskljuci = new HashSet<string> { "Lokomotive", "Vozila", "Stanje na mreži", "Najave" };
            foreach (CheckBox c in SveKontrole(mapa).OfType<CheckBox>())
                if (iskljuci.Contains(c.Text)) c.Checked = false;
        }

        private static IEnumerable<Control> SveKontrole(Control roditelj)
        {
            foreach (Control c in roditelj.Controls)
            {
                yield return c;
                foreach (Control x in SveKontrole(c)) yield return x;
            }
        }

        // Deonice mreže (ID veze, isti kao na mapi) između susednih stanica rute taska; prazno kad task nema rutu.
        internal static List<int> VezeTaska(TaskOP t, IList<VezaMreze> veze)
        {
            var rez = new List<int>();
            if (t == null || veze == null || TaskPravila.BezRute(t)) return rez;
            for (int i = 1; i < t.Stanice.Count; i++)
            {
                int a = t.Stanice[i - 1].StanicaID, b = t.Stanice[i].StanicaID;
                VezaMreze v = veze.FirstOrDefault(x => (x.A == a && x.B == b) || (x.A == b && x.B == a));
                if (v != null) rez.Add(v.ID);
            }
            return rez;
        }

        // Van UI niti: task, rute između njegovih stanica i trase za njegov bruto i dužinu.
        private static Podaci Pripremi(int taskId)
        {
            TaskOP t = TaskRepo.Jedan(taskId);
            if (t == null) throw new InvalidOperationException("Task " + taskId + " više ne postoji ili je storniran.");
            int? posaoId = t.Najave.Select(n => n.PosaoID).FirstOrDefault(x => x.HasValue);
            PosaoPlan posao = posaoId.HasValue ? PlanRepo.Posao(posaoId.Value) : null;
            var p = new Podaci { Task = t, Datum = (t.ETD ?? (posao != null ? posao.Prijem : DateTime.Today)).Date };
            PlanKontekst k = PlanRepo.Ucitaj(p.Datum, p.Datum.AddDays(7));
            p.Nazivi = new Dictionary<int, string>(k.NaziviStanica);
            List<TrasaZaRutu> trase = TraseRepo.IzRedaVoznje(p.Datum);
            if (!trase.Any(x => x.ID < 0)) throw new InvalidOperationException("Planer prvo treba da uveze red vožnje (isti red vožnje koristi DispMain).");
            p.Rute = Rute(k, t, p.Datum, trase);
            p.VezeTaska = VezeTaska(t, k.Veze);
            if (!TaskPravila.BezRute(t))
            {
                List<int> sada = t.Stanice.Select(s => s.StanicaID).ToList();
                int i = p.Rute.FindIndex(x => new[] { x.Ruta.Deonice[0].OdID }.Concat(x.Ruta.Deonice.Select(z => z.DoID)).SequenceEqual(sada));
                if (i >= 0) p.Trenutna = i;
            }
            if (!t.Otvoren) p.Napomena = "Task je " + StatusTaska.Naziv(t.Status).ToLowerInvariant() + ": ruta se menja samo na otvorenom tasku.";
            else if (p.Rute.Count == 0) p.Napomena = "Između stanica taska nema pruge.";
            return p;
        }

        // Alternativne rute kao na ekranu Mreža i stanice, sa najboljom kombinacijom trasa za svaku; lanac trasa preko mreže je ruta više.
        // Ista putanja se nudi jednom (bolja kombinacija trasa), a redosled je po km.
        private static List<KombinacijaTrasa> Rute(PlanKontekst k, TaskOP t, DateTime datum, List<TrasaZaRutu> trase)
        {
            var z = new ZahtevRute { OdID = t.OdID, DoID = t.DoID, DuzinaM = t.DuzinaM, Datum = datum, BrojAlternativa = 3 };
            RuteSaZastojima rez = Rutiranje.IzracunajSaZastojima(k, z);
            Rutiranje.ZadrziRazlicite(k, rez, z, RazlikaRuteKm, NajviseRuta);
            List<KombinacijaTrasa> sve = KombinacijeTrasa.SaZastojima(k, rez, z, trase, t.BrutoT > 0 ? t.BrutoT : (decimal?)null);
            var poPutu = new List<KombinacijaTrasa>();
            var vidjeno = new HashSet<string>();
            foreach (KombinacijaTrasa x in sve)
                if (vidjeno.Add(string.Join(",", x.Ruta.Deonice.Select(z2 => z2.VezaID)))) poPutu.Add(x);
            return poPutu.OrderBy(x => x.Ruta.Km).ThenBy(x => x.KmBezTrase).ToList();
        }

        // ---------- Prikaz ----------

        private string Naziv(int id)
        {
            string n;
            return d != null && d.Nazivi.TryGetValue(id, out n) ? n : id.ToString();
        }

        private void Prikazi()
        {
            TaskOP t = d.Task;
            var tab = new DataTable();
            tab.Columns.Add("RB", typeof(int));
            tab.Columns.Add("BezKm", typeof(decimal));
            foreach (string k in new[] { "Ruta", "Km", "Razlika km", "Trase", "Bez trase km", "Elektrifikacija", "Zastoji" }) tab.Columns.Add(k);
            for (int i = 0; i < d.Rute.Count; i++)
            {
                KombinacijaTrasa x = d.Rute[i];
                int bez = x.Delovi.Count(z => z.Trasa == null);
                tab.Rows.Add(i, x.KmBezTrase, NazivRute(x, i) + (d.Trenutna == i ? " (sada)" : ""), x.Ruta.Km.ToString("N1"), i == 0 ? "" : (x.Ruta.Km - d.Rute[0].Ruta.Km).ToString("+#,0.0;-#,0.0"),
                    bez == 0 ? "sve trase (" + x.BrojTrasa + ")" : "TRAŽITI TRASU: " + bez + (bez == 1 ? " deo" : " dela") + (x.BrojTrasa > 0 ? " · trasa " + x.BrojTrasa : ""),
                    x.KmBezTrase.ToString("N1"), EkranOP.Elektrifikacija(x.Ruta), x.Ruta.Zastoji.Count == 0 ? "nema" : string.Join("; ", x.Ruta.Zastoji.Select(z => z.Tekst)));
            }
            punjenje = true;
            try { tabRute.DataSource = tab; }
            finally { punjenje = false; }
            OznaciIzbor();

            var opis = new List<string>
            {
                "Task " + t.ID + " · " + Naziv(t.OdID) + " – " + Naziv(t.DoID) + " · najava " + t.OznakaNajava
                    + (t.ETD.HasValue ? " · ETD " + t.ETD.Value.ToString("dd.MM.yyyy HH:mm") : ""),
                "Bruto " + t.BrutoT.ToString("#,##0.#") + " t · " + t.BrojKola + " kola" + (t.DuzinaM.HasValue ? " · dužina " + t.DuzinaM.Value.ToString("#,##0.#") + " m" : "")
                    + " · sada: " + (TaskPravila.BezRute(t) ? "ruta nije izabrana" : t.Km.ToString("N1") + " km") + " · ruta: " + d.Rute.Count
            };
            if (d.Napomena != null) opis.Add(d.Napomena);
            else opis.Add((d.Trenutna == null && d.VezeTaska.Count > 0 ? "Ruta taska (zeleno) nije među ponuđenim. " : "")
                + "Kliknite rutu u tabeli ili na mapi da je promenite. Trase su za bruto i dužinu ovog taska.");
            lblTask.Text = string.Join(Environment.NewLine, opis);
            lblTask.ForeColor = d.Napomena != null ? BojaBezTrase : Theme.TekstSporedni;
            PrikaziRutu(true);
        }

        private static string NazivRute(KombinacijaTrasa x, int i)
        {
            return "Ruta " + (i + 1) + (x.RutaRB.HasValue ? "" : " (lanac trasa)");
        }

        private void OznaciIzbor()
        {
            if (punjenje || d == null) return;
            punjenje = true;
            try
            {
                tabRute.ClearSelection();
                if (!izbor.HasValue) return;
                foreach (DataGridViewRow red in tabRute.Rows)
                {
                    var v = red.DataBoundItem as DataRowView;
                    if (v == null || Convert.ToInt32(v["RB"]) != izbor.Value) continue;
                    red.Selected = true;
                    tabRute.CurrentCell = red.Cells.Cast<DataGridViewCell>().FirstOrDefault(c => c.Visible);
                    break;
                }
            }
            finally { punjenje = false; }
        }

        private void RutaIzTabele()
        {
            if (punjenje || d == null || tabRute.SelectedRows.Count != 1) return;
            var v = tabRute.SelectedRows[0].DataBoundItem as DataRowView;
            if (v == null) return;
            Izaberi(Convert.ToInt32(v["RB"]));
        }

        // Klik na rutu na mapi: indeks je redni broj u listi ruta (isti kao RB u tabeli).
        private void RutaSaMape(int indeks)
        {
            if (d == null || indeks < 0 || indeks >= d.Rute.Count) return;
            Izaberi(indeks);
        }

        private void Izaberi(int indeks)
        {
            if (d.Napomena != null)
            {
                EkranOP.Poruka(this, d.Napomena);
                OznaciIzbor();
                return;
            }
            izbor = indeks;
            OznaciIzbor();
            PrikaziRutu(false);
        }

        private void PrikaziRutu(bool zumiraj)
        {
            PrikaziTrase();
            CrtajNaMapi(zumiraj);
            OsveziIzbor();
        }

        // Spisak trasa izabrane rute; deo bez trase je crven, sa porukom da za njega treba tražiti trasu.
        private void PrikaziTrase()
        {
            txtTrase.Clear();
            if (d == null) return;
            if (!izbor.HasValue)
            {
                Red(d.Rute.Count == 0 ? (d.Napomena ?? "Nema rute.") : "Izaberite rutu u tabeli ili klikom na mapi.", Theme.TekstSporedni, false);
                return;
            }
            int i = izbor.Value;
            KombinacijaTrasa x = d.Rute[i];
            Red(NazivRute(x, i) + " · " + x.Ruta.Km.ToString("N1") + " km" + (i > 0 ? " (" + (x.Ruta.Km - d.Rute[0].Ruta.Km).ToString("+#,0.0;-#,0.0") + " km od najkraće)" : " (najkraća)")
                + " · elektrifikacija: " + EkranOP.Elektrifikacija(x.Ruta), Theme.Tekst, true);
            Red("", Theme.Tekst, false);
            int rb = 0;
            foreach (DeoKombinacije z in x.Delovi)
            {
                rb++;
                string tekst = EkranOP.TekstDela(z, x.Ruta, d.Nazivi, false);
                if (z.Trasa != null) Red(rb + ". Trasa " + tekst + " · " + z.Km.ToString("N1") + " km", BojaTrase, false);
                else Red(rb + ". " + tekst + "  →  TRAŽITI TRASU za ovaj deo", BojaBezTrase, true);
            }
            int bez = x.Delovi.Count(z => z.Trasa == null);
            Red("", Theme.Tekst, false);
            if (bez == 0) Red("Za celu rutu postoje trase (" + x.BrojTrasa + ").", BojaTrase, true);
            else Red("Bez trase: " + bez + (bez == 1 ? " deo" : " dela") + ", ukupno " + x.KmBezTrase.ToString("N1") + " km. Za te delove zatražite trasu; na mapi su označeni sa „!“.", BojaBezTrase, true);
            if (x.NajmanjaMasa.HasValue || x.NajmanjaDuzina.HasValue)
                Red("Trase dozvoljavaju najviše " + (x.NajmanjaMasa.HasValue ? x.NajmanjaMasa.Value.ToString("#,##0.#") + " t" : "–")
                    + (x.NajmanjaDuzina.HasValue ? " i " + x.NajmanjaDuzina.Value.ToString("#,##0.#") + " m" : "") + ".", Theme.TekstSporedni, false);
            if (x.Ruta.Zastoji.Count > 0)
            {
                Red("", Theme.Tekst, false);
                Red("Zastoji (samo obaveštenje):", Theme.Tekst, true);
                foreach (ZastojRute z in x.Ruta.Zastoji) Red("• " + z.Tekst, Theme.TekstSporedni, false);
            }
            txtTrase.SelectionStart = 0;
            txtTrase.ScrollToCaret();
        }

        private void Red(string tekst, Color boja, bool podebljano)
        {
            txtTrase.SelectionStart = txtTrase.TextLength;
            txtTrase.SelectionLength = 0;
            txtTrase.SelectionColor = boja;
            txtTrase.SelectionFont = Theme.Tekstualni(9.5f, podebljano);
            txtTrase.AppendText(tekst + Environment.NewLine);
        }

        private void BojaRute(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0) return;
            string kolona = tabRute.Columns[e.ColumnIndex].Name;
            if (kolona != "Trase" && kolona != "Bez trase km") return;
            var v = tabRute.Rows[e.RowIndex].DataBoundItem as DataRowView;
            if (v == null) return;
            bool bez = Convert.ToDecimal(v["BezKm"]) > 0;
            e.CellStyle.ForeColor = bez ? BojaBezTrase : BojaTrase;
            e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
            e.CellStyle.Font = Theme.Tekstualni(9f, true);
        }

        // Sve rute sivoplavo, izabrana zeleno; krajevi taska i delovi bez trase su označeni na stanicama.
        private void CrtajNaMapi(bool zumiraj)
        {
            if (d == null || d.Rute.Count == 0)
            {
                NaMapi(() => mapa.CrtajAlternative(null, -1, false));
                NaMapi(() => mapa.CrtajRute(null, null, false));
                NaMapi(() => mapa.OznaciTacke(new List<Tuple<int, string, string>>()));
                return;
            }
            var alternative = d.Rute.Select((x, i) =>
            {
                decimal bez = x.KmBezTrase;
                string natpis = NazivRute(x, i) + " · " + x.Ruta.Km.ToString("N0") + " km" + (bez > 0 ? " · bez trase " + bez.ToString("N0") + " km" : " · sve trase");
                string opis = NazivRute(x, i) + ": " + x.Ruta.Km.ToString("N1") + " km, trasa " + x.BrojTrasa + (bez > 0 ? ", bez trase " + bez.ToString("N1") + " km" : "") + ". Klik bira rutu.";
                return Tuple.Create(natpis, opis, x.Ruta.Deonice.Select(z => z.VezaID).ToList());
            }).ToList();
            // Bez izbora zeleno je ruta koju task sada ima.
            List<int> sada = d.VezeTaska;
            if (!izbor.HasValue) NaMapi(() => mapa.CrtajRute(null, sada.Count > 0 ? sada : null, false));
            int izabrana = izbor ?? -1;
            NaMapi(() => mapa.CrtajAlternative(alternative, izabrana, zumiraj));

            var tacke = new List<Tuple<int, string, string>>
            {
                Tuple.Create(d.Task.OdID, "Od", "#9B2030"),
                Tuple.Create(d.Task.DoID, "Do", "#9B2030")
            };
            if (izbor.HasValue)
                foreach (DeoKombinacije z in d.Rute[izbor.Value].Delovi.Where(z => z.Trasa == null))
                {
                    tacke.Add(Tuple.Create(z.OdID, "!", "#C62828"));
                    tacke.Add(Tuple.Create(z.DoID, "!", "#C62828"));
                }
            NaMapi(() => mapa.OznaciTacke(tacke));
        }

        // Dok se stranica mape učitava, mapa baca InvalidCastException; crtež je zapamćen i ponavlja se kad se stranica učita.
        private static void NaMapi(Action crtanje)
        {
            try { crtanje(); }
            catch (InvalidCastException) { }
        }

        private void OsveziIzbor()
        {
            if (d == null) { lblIzbor.Text = ""; btnSacuvaj.Enabled = false; return; }
            string stanje;
            if (izbor.HasValue)
            {
                KombinacijaTrasa x = d.Rute[izbor.Value];
                stanje = NazivRute(x, izbor.Value) + " · " + x.Ruta.Km.ToString("N1") + " km" + (x.KmBezTrase > 0 ? " · bez trase " + x.KmBezTrase.ToString("N1") + " km" : " · sve trase")
                    + (izbor == d.Trenutna ? " (task već ima ovu rutu)" : "");
            }
            else stanje = d.Napomena != null ? "ruta se ne bira" : "ruta nije izabrana";
            lblIzbor.Text = "Task " + d.Task.ID + ": " + stanje;
            btnSacuvaj.Enabled = d.Napomena == null && izbor.HasValue && izbor != d.Trenutna;
        }

        // ---------- Upis ----------

        private string OpisRute(int i)
        {
            KombinacijaTrasa x = d.Rute[i];
            return NazivRute(x, i) + " (" + x.Ruta.Km.ToString("N1") + " km): " + string.Join(" → ", x.Delovi.Select(z => EkranOP.TekstDela(z, x.Ruta, d.Nazivi, true)));
        }

        private async Task Sacuvaj()
        {
            if (d == null || !izbor.HasValue) return;
            KombinacijaTrasa x = d.Rute[izbor.Value];
            string opis = OpisRute(izbor.Value);
            TaskOP stari = d.Task, novi;
            try { novi = TaskPravila.SaRutom(stari, x, opis); }
            catch (Exception ex) { EkranOP.Greska(this, ex); return; }
            if (stari.Lokomotive.Count > 0 && novi.ETA != stari.ETA
                && !EkranOP.Potvrdi(this, "Task ima lokomotive (" + TaskRepo.OpisLokomotiva(stari.Lokomotive) + "). Nova ruta menja ETA na "
                    + (novi.ETA.HasValue ? novi.ETA.Value.ToString("dd.MM. HH:mm") : "–") + ". Sačuvati?")) return;
            btnSacuvaj.Enabled = false;
            // Rezi vožnja nema JOBS: ruta se upisuje bez zapisa u LOG JOBS-a i bez zahteva za ad hoc trasu.
            int jobId = stari.Najave.Select(n => n.NajavaID).FirstOrDefault();
            // Za delove bez trase zahtev za ad hoc trasu se pravi odmah, posle upisa rute.
            await EkranOP.Ucitaj(this, () =>
            {
                TaskRepo.PromeniRutu(stari, novi);
                if (stari.Najave.Count == 0) return new List<string>();
                JobsRepo.Zapisi(jobId, "RUTA", "Task " + stari.ID + ": " + opis + ".");
                List<string> adHoc = TraseRepo.ZatraziAdHocZaTask(novi, x, Naziv);
                if (adHoc.Count > 0) JobsRepo.Zapisi(jobId, "ADHOC", "Task " + stari.ID + ", ad hoc trasa: " + string.Join("; ", adHoc) + ".");
                return adHoc;
            }, adHoc =>
            {
                if (adHoc.Count > 0)
                    EkranOP.Poruka(this, "Ruta je upisana u task " + stari.ID + ".\n\nBez trase " + x.KmBezTrase.ToString("N1") + " km. Zahtev za ad hoc trasu:\n• "
                        + string.Join("\n• ", adHoc) + "\n\nZahtevi su na listi Operativa → Zahtevi za ad hoc trasu.");
                DialogResult = DialogResult.OK;
                Close();
            });
            if (!IsDisposed) OsveziIzbor();
        }
    }
}
