using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    // Zajednički pribor ekrana planiranja: tabela sa filterima, čitanje van UI niti i poruke o greškama.
    internal static class EkranOP
    {
        private static readonly HashSet<string> SkriveneKolone = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "RowVer" };

        internal static DataGridView NovaTabela(params string[] skrivene)
        {
            var g = new DataGridView
            {
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                RowHeadersVisible = false
            };
            ThemeApplier.StilTabele(g);
            GridTitles.Configure(g, false);
            var filter = new GridColumnFilters(g);
            var kolone = new HashSet<string>(skrivene, StringComparer.OrdinalIgnoreCase);
            g.DataBindingComplete += filter.Bound;
            g.DataBindingComplete += (s, e) =>
            {
                GridTitles.Apply(g);
                foreach (DataGridViewColumn c in g.Columns)
                    if (SkriveneKolone.Contains(c.Name) || kolone.Contains(c.Name) || c.ValueType == typeof(byte[]))
                        c.Visible = false;
            };
            g.ColumnHeaderMouseClick += filter.Header;
            return g;
        }

        internal static Button Dugme(string tekst, EventHandler klik)
        {
            var b = new Button { Text = tekst };
            b.Click += klik;
            return b;
        }

        // Čitanje ide van UI niti, a forma ostaje živa dok traje (pravilo 10).
        // Broj učitavanja u toku po formi: prikaz često pokreće novo učitavanje (osvežavanje posle upisa),
        // pa kursor „čekam“ ostaje dok se ne završi poslednje.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form, StrongBox<int>> uToku = new System.Runtime.CompilerServices.ConditionalWeakTable<Form, StrongBox<int>>();

        private sealed class StrongBox<TV> { internal TV Value; }

        internal static bool UcitavaSe(Form forma)
        {
            StrongBox<int> b;
            return uToku.TryGetValue(forma, out b) && b.Value > 0;
        }

        internal static async Task Ucitaj<T>(Form forma, Func<T> citaj, Action<T> prikazi)
        {
            StrongBox<int> broj = uToku.GetValue(forma, f => new StrongBox<int>());
            try
            {
                broj.Value++;
                forma.UseWaitCursor = true;
                T rezultat = await Task.Run(citaj);
                if (!forma.IsDisposed) prikazi(rezultat);
            }
            catch (Exception ex)
            {
                if (!forma.IsDisposed) Greska(forma, ex);
            }
            finally
            {
                broj.Value--;
                if (!forma.IsDisposed && broj.Value <= 0) forma.UseWaitCursor = false;
            }
        }

        internal static bool Izvrsi(Form forma, Action radnja)
        {
            try
            {
                radnja();
                return true;
            }
            catch (Exception ex)
            {
                Greska(forma, ex);
                return false;
            }
        }

        internal static void Greska(Form forma, Exception ex)
        {
            MessageBox.Show(forma, ex.Message, forma.Text, MessageBoxButtons.OK, ex is DBConcurrencyException ? MessageBoxIcon.Warning : MessageBoxIcon.Error);
        }

        internal static void Poruka(Form forma, string tekst)
        {
            MessageBox.Show(forma, tekst, forma.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        internal static bool Potvrdi(Form forma, string tekst)
        {
            return MessageBox.Show(forma, tekst, forma.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        // „Aktivan za planiranje“ na tasku (OP_045), sa ekrana JOBS i Taskovi: neaktivan task se vidi, ali ne ulazi u gantograme
        // ni u Ponudu osoblja, ne lansira se i ne dobija lokomotive ni osoblje.
        internal static async Task PromeniAktivanTask(Form forma, Modeli.TaskOP t, Action posle)
        {
            bool aktivan = !t.AktivanPlan;
            if (!aktivan && !Potvrdi(forma, "Task " + t.ID + " više neće biti aktivan za planiranje: neće ulaziti u gantograme ni u Ponudu osoblja, "
                + "neće moći da se lansira i neće mu se dodeljivati lokomotive ni osoblje. Nastaviti?")) return;
            await Ucitaj(forma, () => { Podaci.TaskRepo.PostaviAktivan(t, aktivan); return true; }, _ => posle());
        }

        internal static DataRow Izabran(DataGridView g)
        {
            // U SelectionChanged posle izbora iz koda CurrentRow još pokazuje prethodni red.
            DataGridViewRow izabran = g.SelectedRows.Count == 1 ? g.SelectedRows[0] : g.CurrentRow;
            var red = izabran?.DataBoundItem as DataRowView;
            return red?.Row;
        }

        private const int NajviseCvorova = 4;

        // Deo bez trase je predlog „od stanice do stanice“: kroz čvorove u kojima ruta prelazi na drugu prugu.
        // Kratko: samo prva i poslednja stanica dela, bez čvorova.
        internal static string TekstDela(DeoKombinacije d, RezultatRute ruta, IDictionary<int, string> nazivi, bool kratko)
        {
            Func<int, string> naziv = id => { string n; return nazivi.TryGetValue(id, out n) ? n : "?"; };
            string od = naziv(d.OdID), doS = naziv(d.DoID);
            if (d.Trasa != null)
                return d.Trasa.Broj + " " + od + " – " + doS + (d.Trasa.MaxMasaT.HasValue ? " (" + d.Trasa.MaxMasaT.Value.ToString("0.#") + " t)" : "") + (d.DrugihTrasa > 0 ? " +" + d.DrugihTrasa : "");
            if (kratko) return "BEZ TRASE " + od + " – " + doS + " (" + d.Km.ToString("N1") + " km)";
            var cvorovi = new List<string>();
            int pocetak = ruta.Deonice.FindIndex(x => x.OdID == d.OdID), kraj = ruta.Deonice.FindIndex(x => x.DoID == d.DoID);
            for (int i = pocetak; pocetak >= 0 && i < kraj; i++)
                if (ruta.Deonice[i].PrugaID != ruta.Deonice[i + 1].PrugaID) cvorovi.Add(naziv(ruta.Deonice[i].DoID));
            string preko = cvorovi.Count == 0 ? "" : " preko " + string.Join(", ", cvorovi.Take(NajviseCvorova)) + (cvorovi.Count > NajviseCvorova ? " i još " + (cvorovi.Count - NajviseCvorova) : "");
            return "BEZ TRASE " + od + " – " + doS + preko + " (" + d.Km.ToString("N1") + " km)";
        }

        internal static DataTable TabelaKombinacija(IList<KombinacijaTrasa> lista, IDictionary<int, string> nazivi, bool kratko = false)
        {
            var t = new DataTable();
            t.Columns.Add("RB", typeof(int));
            foreach (string k in new[] { "Ruta", "Kombinacija trasa", "Trasa", "Ruta km", "Elektrifikacija", "Bez trase km", "Zastoji", "Max masa t", "Max dužina m" }) t.Columns.Add(k);
            for (int i = 0; i < lista.Count; i++)
            {
                KombinacijaTrasa k = lista[i];
                t.Rows.Add(i, k.RutaRB.HasValue ? "Ruta " + k.RutaRB.Value : "Lanac trasa", string.Join("  →  ", k.Delovi.Select(d => TekstDela(d, k.Ruta, nazivi, kratko))), k.BrojTrasa, k.Ruta.Km.ToString("N1"),
                    Elektrifikacija(k.Ruta), k.KmBezTrase.ToString("N1"), k.Ruta.Zastoji.Count == 0 ? "nema" : string.Join("; ", k.Ruta.Zastoji.Select(z => z.Tekst)),
                    k.NajmanjaMasa.HasValue ? k.NajmanjaMasa.Value.ToString("0.#") : "–", k.NajmanjaDuzina.HasValue ? k.NajmanjaDuzina.Value.ToString("0.#") : "–");
            }
            return t;
        }

        // Elektrifikacija rute po deonicama mreže: Da, Ne ili Delimično, uz km bez kontaktne mreže i nepoznate km.
        internal static string Elektrifikacija(RezultatRute r)
        {
            string tekst = PregledPruga.Elektrifikacija(r.KmElektro, r.KmDizel, r.KmNepoznato);
            var dodaci = new List<string>();
            if (r.KmElektro > 0 && r.KmDizel > 0) dodaci.Add("bez mreže " + r.KmDizel.ToString("N1") + " km");
            if (r.KmNepoznato > 0 && (r.KmElektro > 0 || r.KmDizel > 0)) dodaci.Add("nepoznato " + r.KmNepoznato.ToString("N1") + " km");
            return dodaci.Count == 0 ? tekst : tekst.Split(',')[0] + " (" + string.Join(", ", dodaci) + ")";
        }

        // Tekst trasa traži širinu i prelazi u novi red.
        internal static void StilKombinacija(DataGridView g)
        {
            g.DataBindingComplete += (s, e) =>
            {
                g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
                if (g.Columns.Contains("Kombinacija trasa"))
                {
                    DataGridViewColumn tekst = g.Columns["Kombinacija trasa"];
                    tekst.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                    tekst.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
                }
                g.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCells);
            };
        }

        // Strana taba: kartica gore, tabela ispod; visina kartice prati širinu strane.
        internal static void Strana(TabPage strana, KarticaPolja kartica, Control tabela)
        {
            tabela.Dock = DockStyle.Fill;
            strana.Controls.Add(tabela);
            kartica.Dock = DockStyle.Top;
            strana.Controls.Add(kartica);
            EventHandler rasporedi = (s, e) =>
            {
                if (strana.ClientSize.Width > 0)
                    kartica.Height = kartica.Rasporedi(strana.ClientSize.Width);
            };
            strana.Resize += rasporedi;
            strana.HandleCreated += rasporedi;
        }
    }

    // Polja jednog reda: pune se iz izabranog reda tabele, a čitaju pri čuvanju.
    internal sealed class UredjivacReda
    {
        private readonly Dictionary<string, Control> polja = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, object> podrazumevano = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        internal KarticaPolja Kartica { get; }
        internal DataRow Red { get; private set; }

        internal UredjivacReda(string naslov)
        {
            Kartica = new KarticaPolja(naslov);
        }

        private static Label Oznaka(string natpis)
        {
            return new Label { Text = natpis };
        }

        internal UredjivacReda Tekst(string kolona, string natpis, bool siroko = false, int visina = 0)
        {
            var t = new TextBox { Multiline = visina > 0 };
            polja[kolona] = t;
            Kartica.Polje(Oznaka(natpis), t, siroko, visina: visina);
            return this;
        }

        internal UredjivacReda Broj(string kolona, string natpis, int decimala = 2, decimal maks = 99999999m)
        {
            var n = new NumericUpDown { DecimalPlaces = decimala, Minimum = -maks, Maximum = maks, ThousandsSeparator = false };
            polja[kolona] = n;
            Kartica.Polje(Oznaka(natpis), n);
            return this;
        }

        // Prazno polje znači NULL, zato se decimalni broj unosi kao tekst.
        internal UredjivacReda BrojPrazno(string kolona, string natpis)
        {
            var t = new TextBox();
            t.Tag = "broj";
            polja[kolona] = t;
            Kartica.Polje(Oznaka(natpis), t);
            return this;
        }

        internal UredjivacReda Datum(string kolona, string natpis, bool saVremenom = false, bool moguPrazno = false)
        {
            var d = new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom,
                CustomFormat = saVremenom ? "dd.MM.yyyy HH:mm" : "dd.MM.yyyy",
                ShowCheckBox = moguPrazno
            };
            // DateTimePicker sa kvadratićem je podrazumevano čekiran (danas); polje koje može biti prazno počinje prazno.
            if (moguPrazno) d.Checked = false;
            polja[kolona] = d;
            Kartica.Polje(Oznaka(natpis), d);
            return this;
        }

        internal UredjivacReda Izbor(string kolona, string natpis, bool siroko = false)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            polja[kolona] = c;
            Kartica.Polje(Oznaka(natpis), c, siroko);
            return this;
        }

        // Duga lista (stanice): dok se kuca, ispod polja se otvara lista predloga koji sadrže otkucani tekst bilo gde u nazivu
        // (bez razlike u kvačicama i veličini slova). Lista vezana za podatke se ne filtrira, jer ComboBox tada puca na
        // zastarelom indeksu izbora. Strelice i Enter ili klik biraju predlog; pri izlasku iz polja bira se stavka sa tim
        // nazivom, pa prvi predlog; bez pogotka ostaje prethodni izbor.
        internal UredjivacReda IzborSaPretragom(string kolona, string natpis, bool siroko = false)
        {
            Izbor(kolona, natpis, siroko);
            var c = (ComboBox)polja[kolona];
            c.DropDownStyle = ComboBoxStyle.DropDown;
            var lista = new ListaPredloga { Visible = false, IntegralHeight = false, Font = c.Font };
            object pre = null;
            Action zatvori = () => lista.Visible = false;
            Action<object> izaberi = id =>
            {
                zatvori();
                c.SelectedValue = id;
                c.SelectionStart = c.Text.Length;
            };
            lista.Izabrano += (s, e) =>
            {
                var p = lista.SelectedItem as Predlog;
                if (p != null) izaberi(p.ID);
            };
            c.Enter += (s, e) => pre = c.SelectedValue;
            c.TextUpdate += (s, e) =>
            {
                List<Predlog> pogodci = Predlozi(c, c.Text);
                Form forma = c.FindForm();
                if (pogodci.Count == 0 || forma == null) { zatvori(); return; }
                if (lista.Parent != forma) forma.Controls.Add(lista);
                lista.BeginUpdate();
                lista.Items.Clear();
                lista.Items.AddRange(pogodci.ToArray());
                lista.SelectedIndex = 0;
                lista.EndUpdate();
                Point mesto = forma.PointToClient(c.PointToScreen(new Point(0, c.Height)));
                lista.SetBounds(mesto.X, mesto.Y, Math.Max(c.Width, Theme.Dp(260)), Math.Min(pogodci.Count, 12) * lista.ItemHeight + Theme.Dp(4));
                lista.Visible = true;
                lista.BringToFront();
            };
            c.KeyDown += (s, e) =>
            {
                if (!lista.Visible) return;
                if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
                {
                    int i = lista.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : -1);
                    lista.SelectedIndex = Math.Max(0, Math.Min(lista.Items.Count - 1, i));
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    izaberi(((Predlog)lista.SelectedItem).ID);
                    e.Handled = e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    zatvori();
                    e.Handled = e.SuppressKeyPress = true;
                }
            };
            c.Leave += (s, e) =>
            {
                zatvori();
                var izvor = c.DataSource as DataTable;
                if (izvor == null) return;
                string tekst = BezKvacica(c.Text.Trim());
                object izbor = pre;
                if (c.SelectedIndex >= 0 && BezKvacica(c.GetItemText(c.SelectedItem).Trim()) == tekst)
                    izbor = c.SelectedValue;
                else
                {
                    DataRow tacan = izvor.Rows.Cast<DataRow>().FirstOrDefault(r => BezKvacica(Convert.ToString(r[c.DisplayMember]).Trim()) == tekst);
                    if (tacan != null) izbor = tacan[c.ValueMember];
                    else
                    {
                        List<Predlog> pogodci = Predlozi(c, tekst);
                        if (pogodci.Count > 0) izbor = pogodci[0].ID;
                    }
                }
                if (izbor == null) c.SelectedIndex = -1; else c.SelectedValue = izbor;
            };
            return this;
        }

        // Predlozi za izbor sa pretragom: prvo nazivi koji počinju tekstom, pa ostali, u redosledu izvora.
        private static List<Predlog> Predlozi(ComboBox c, string tekst)
        {
            var izvor = c.DataSource as DataTable;
            string trazi = BezKvacica(tekst.Trim());
            if (izvor == null || trazi.Length == 0) return new List<Predlog>();
            // I bez razmaka: šifra NHM „29051100“ nalazi „2905 11 00 · ...“.
            string traziSpojeno = trazi.Replace(" ", "");
            return izvor.Rows.Cast<DataRow>()
                .Select(r => new Predlog { Naziv = Convert.ToString(r[c.DisplayMember]).Trim(), ID = r[c.ValueMember] })
                .Where(p => p.Naziv.Length > 0 && (BezKvacica(p.Naziv).Contains(trazi) || BezKvacica(p.Naziv).Replace(" ", "").Contains(traziSpojeno)))
                .OrderBy(p => BezKvacica(p.Naziv).StartsWith(trazi) ? 0 : 1)
                .ToList();
        }

        private static string BezKvacica(string tekst)
        {
            return tekst.ToLowerInvariant().Replace('š', 's').Replace('đ', 'd').Replace('č', 'c').Replace('ć', 'c').Replace('ž', 'z');
        }

        private sealed class Predlog
        {
            internal string Naziv;
            internal object ID;
            public override string ToString() => Naziv;
        }

        // Lista predloga ne uzima fokus: klik bira predlog, a kursor ostaje u polju za kucanje.
        private sealed class ListaPredloga : ListBox
        {
            internal event EventHandler Izabrano;

            internal ListaPredloga()
            {
                SetStyle(ControlStyles.Selectable, false);
            }

            protected override void WndProc(ref Message m)
            {
                const int WM_LBUTTONDOWN = 0x201, WM_LBUTTONDBLCLK = 0x203;
                if (m.Msg == WM_LBUTTONDOWN || m.Msg == WM_LBUTTONDBLCLK)
                {
                    int lp = m.LParam.ToInt32();
                    int i = IndexFromPoint(new Point((short)(lp & 0xFFFF), (short)(lp >> 16)));
                    if (i >= 0)
                    {
                        SelectedIndex = i;
                        Izabrano?.Invoke(this, EventArgs.Empty);
                    }
                    return;
                }
                base.WndProc(ref m);
            }
        }

        internal UredjivacReda IzborVrednosti(string kolona, string natpis, params string[] vrednosti)
        {
            Izbor(kolona, natpis);
            ((ComboBox)polja[kolona]).Items.AddRange(vrednosti.Cast<object>().ToArray());
            return this;
        }

        internal void IzvorIzbora(string kolona, DataTable izvor, string prikaz, string vrednost, bool moguPrazno)
        {
            var kopija = izvor.Copy();
            if (moguPrazno)
            {
                DataRow prazan = kopija.NewRow();
                prazan[prikaz] = "";
                kopija.Rows.InsertAt(prazan, 0);
            }
            var c = (ComboBox)polja[kolona];
            c.DisplayMember = prikaz;
            c.ValueMember = vrednost;
            c.DataSource = kopija;
        }

        internal UredjivacReda Cekiranja(params string[] koloneINatpisi)
        {
            var lista = new List<CheckBox>();
            for (int i = 0; i + 1 < koloneINatpisi.Length; i += 2)
            {
                var c = new CheckBox { Text = koloneINatpisi[i + 1] };
                polja[koloneINatpisi[i]] = c;
                lista.Add(c);
            }
            Kartica.Cekiranja(lista.ToArray());
            return this;
        }

        internal UredjivacReda Dugmad(params Control[] dugmad)
        {
            Kartica.Dugmad(dugmad);
            return this;
        }

        // Vrednost koju polje dobija kod novog reda.
        internal void Omoguci(string kolona, bool moze)
        {
            polja[kolona].Enabled = moze;
        }

        // Polje koje se samo prikazuje.
        internal UredjivacReda Prikaz(string kolona, string natpis)
        {
            Tekst(kolona, natpis);
            ((TextBox)polja[kolona]).ReadOnly = true;
            return this;
        }

        internal UredjivacReda Podrazumevano(string kolona, object vrednost)
        {
            podrazumevano[kolona] = vrednost;
            return this;
        }

        internal void Isprazni()
        {
            Red = null;
            Ocisti();
            foreach (KeyValuePair<string, object> p in podrazumevano)
            {
                var ch = polja[p.Key] as CheckBox;
                if (ch != null) ch.Checked = (bool)p.Value;
                var n = polja[p.Key] as NumericUpDown;
                if (n != null) n.Value = Convert.ToDecimal(p.Value);
                var k = polja[p.Key] as ComboBox;
                if (k != null) k.SelectedItem = p.Value;
            }
        }

        private void Ocisti()
        {
            foreach (Control c in polja.Values)
            {
                var t = c as TextBox;
                if (t != null) t.Text = "";
                var n = c as NumericUpDown;
                if (n != null) n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, 0));
                var d = c as DateTimePicker;
                if (d != null) { d.Value = DateTime.Today; if (d.ShowCheckBox) d.Checked = false; }
                var k = c as ComboBox;
                if (k != null) k.SelectedIndex = k.Items.Count > 0 ? 0 : -1;
                var ch = c as CheckBox;
                if (ch != null) ch.Checked = false;
            }
        }

        internal void Popuni(DataRow red)
        {
            Isprazni();
            Red = red;
            if (red == null) return;
            Ocisti();
            foreach (KeyValuePair<string, Control> p in polja)
            {
                if (!red.Table.Columns.Contains(p.Key)) continue;
                object v = red[p.Key];
                bool prazno = v == DBNull.Value;
                var t = p.Value as TextBox;
                if (t != null) t.Text = prazno ? "" : (v is decimal || v is double ? Convert.ToString(v, CultureInfo.CurrentCulture) : Convert.ToString(v).TrimEnd());
                var n = p.Value as NumericUpDown;
                if (n != null) n.Value = prazno ? 0 : Math.Max(n.Minimum, Math.Min(n.Maximum, Convert.ToDecimal(v)));
                var d = p.Value as DateTimePicker;
                if (d != null)
                {
                    if (!prazno) d.Value = Convert.ToDateTime(v);
                    if (d.ShowCheckBox) d.Checked = !prazno;
                }
                var k = p.Value as ComboBox;
                if (k != null)
                {
                    if (k.DataSource != null) { if (prazno) k.SelectedIndex = k.Items.Count > 0 ? 0 : -1; else k.SelectedValue = v; }
                    else k.SelectedItem = prazno ? null : Convert.ToString(v).Trim();
                }
                var ch = p.Value as CheckBox;
                if (ch != null) ch.Checked = !prazno && Convert.ToBoolean(v);
            }
        }

        internal string Tekst(string kolona)
        {
            Control c = polja[kolona];
            var k = c as ComboBox;
            if (k != null) return k.SelectedItem as string ?? "";
            string s = c.Text.Trim();
            return s;
        }

        // Prazan tekst u bazi postaje NULL.
        internal string TekstIliNull(string kolona)
        {
            string s = Tekst(kolona);
            return s.Length == 0 ? null : s;
        }

        internal decimal Decimal(string kolona)
        {
            return ((NumericUpDown)polja[kolona]).Value;
        }

        internal int CeoBroj(string kolona)
        {
            return (int)((NumericUpDown)polja[kolona]).Value;
        }

        internal decimal? DecimalIliNull(string kolona, string natpis)
        {
            string s = polja[kolona].Text.Trim();
            if (s.Length == 0) return null;
            // U srpskim podešavanjima tačka razdvaja hiljade, pa bi se „50.5“ pročitalo kao 505. Jedna tačka bez zareza je
            // decimalni zarez, osim kad liči na hiljade: iza nje tačno tri cifre, a ispred 1–3 cifre bez vodeće nule
            // („1.200“ ostaje 1200; „0.500“ i „0.6667“ su decimalni).
            int tacka = s.IndexOf('.');
            string ceo = tacka < 0 ? "" : s.Substring(0, tacka).TrimStart('-', '+');
            bool hiljade = tacka >= 0 && s.Length - tacka - 1 == 3 && ceo.Length >= 1 && ceo.Length <= 3 && ceo[0] != '0';
            if (s.IndexOf(',') < 0 && s.Count(z => z == '.') == 1 && !hiljade
                && CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator == ",")
                s = s.Replace('.', ',');
            decimal v;
            if (decimal.TryParse(s, NumberStyles.Number, CultureInfo.CurrentCulture, out v)
                || decimal.TryParse(s.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out v))
                return v;
            throw new FormatException("Polje „" + natpis + "“ mora biti broj.");
        }

        internal double? DoubleIliNull(string kolona, string natpis)
        {
            decimal? v = DecimalIliNull(kolona, natpis);
            return v.HasValue ? (double?)v.Value : null;
        }

        // Kontrola polja, kad forma treba sama da reaguje na izbor.
        internal Control Polje(string kolona)
        {
            return polja[kolona];
        }

        internal void IzaberiID(string kolona, int? id)
        {
            ((ComboBox)polja[kolona]).SelectedValue = id.HasValue ? (object)id.Value : DBNull.Value;
        }

        internal int? IzabranID(string kolona)
        {
            object v = ((ComboBox)polja[kolona]).SelectedValue;
            return v == null || v == DBNull.Value ? (int?)null : Convert.ToInt32(v);
        }

        internal DateTime DatumVreme(string kolona)
        {
            return ((DateTimePicker)polja[kolona]).Value;
        }

        internal DateTime? DatumIliNull(string kolona)
        {
            var d = (DateTimePicker)polja[kolona];
            return d.ShowCheckBox && !d.Checked ? (DateTime?)null : d.Value;
        }

        internal bool Cek(string kolona)
        {
            return ((CheckBox)polja[kolona]).Checked;
        }

        internal byte[] RowVer
        {
            get { return Red == null || !Red.Table.Columns.Contains("RowVer") || Red.IsNull("RowVer") ? null : (byte[])Red["RowVer"]; }
        }

        internal int? ID
        {
            get { return Red == null || !Red.Table.Columns.Contains("ID") ? (int?)null : Convert.ToInt32(Red["ID"]); }
        }
    }
}
