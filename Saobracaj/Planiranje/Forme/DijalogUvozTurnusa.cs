using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Uvoz Excel tabele turnusa (ZADATAK_TURNUS_GANTOGRAM.md, odeljak 4): pregled po radniku pre upisa, ručni izbor osobe
    // za nesigurna poklapanja, pa „Upiši izabrane“ dodeljuje turnus D,N,-,- od faze i generiše smene za mesec iz tabele i sledeći.
    // Odsustva i odstupanja od obrasca se samo navode; ne upisuju se kao smene.
    internal sealed class DijalogUvozTurnusa : Form
    {
        private const string Prepoznat = "Prepoznat", Nesiguran = "Nesiguran", NijeNadjen = "Nije nađen";

        private readonly DataGridView tabela = new DataGridView
        {
            Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoGenerateColumns = false
        };
        private readonly Label lblStanje = new Label { Dock = DockStyle.Fill, AutoSize = false };
        private readonly DataTable redovi = new DataTable();
        private TurnusExcelRezultat rezultat;
        private DataTable osobe;
        private int? turnusId;
        private string datoteka;

        internal DijalogUvozTurnusa()
        {
            Text = "Uvoz turnusa iz Excela";
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ClientSize = new Size(Theme.Dp(1350), Theme.Dp(720));
            Font = Theme.Tekstualni(9.5f);
            BackColor = Theme.Pozadina;
            ThemeApplier.StilTabele(tabela);

            redovi.Columns.Add("Upisi", typeof(bool));
            redovi.Columns.Add("Stanica", typeof(string));
            redovi.Columns.Add("Uloga", typeof(string));
            redovi.Columns.Add("ImeExcel", typeof(string));
            redovi.Columns.Add("DeSifra", typeof(int));
            redovi.Columns.Add("PrvaDnevna", typeof(DateTime));
            redovi.Columns.Add("Od", typeof(DateTime));
            redovi.Columns.Add("Turnus", typeof(string));
            redovi.Columns.Add("Status", typeof(string));
            redovi.Columns.Add("Odstupanja", typeof(string));
            redovi.Columns.Add("Odsustva", typeof(string));
            redovi.Columns.Add("Razlike", typeof(string));
            redovi.Columns.Add("Indeks", typeof(int));

            var gore = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(Theme.Dp(8), Theme.Dp(6), Theme.Dp(8), Theme.Dp(4)) };
            var otvori = new Button { Text = "Izaberi Excel…", AutoSize = true };
            var upisi = new Button { Text = "Upiši izabrane", AutoSize = true };
            var kopiraj = new Button { Text = "Kopiraj izveštaj", AutoSize = true };
            otvori.Click += (s, e) => { var _ = Otvori(); };
            upisi.Click += (s, e) => { var _ = Upisi(); };
            kopiraj.Click += (s, e) => { if (rezultat != null) Clipboard.SetText(Izvestaj()); };
            foreach (Button b in new[] { otvori, upisi, kopiraj }) { ThemeApplier.StilDugmeta(b, b == upisi); gore.Controls.Add(b); }
            var opis = new Label
            {
                Dock = DockStyle.Bottom, Height = Theme.Dp(52), ForeColor = Theme.TekstSporedni, Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), 0),
                Text = "Čita se poslednji mesec u listu. Faza: prvi dan sa 12 u gornjem redu; „Od“ je isti dan ciklusa na 1. u mesecu ili ranije, da se generiše ceo mesec. " +
                       "Osoba se bira u koloni „Osoba u bazi“ (nesigurno poklapanje i red sa dva imena traže izbor). Odsustva (G.O., slava, L.P.) i odstupanja se samo navode. " +
                       "„Upiši izabrane“ dodeljuje turnus „D,N,-,-“ od „Od“ i generiše smene za mesec iz tabele i sledeći; ručne smene ostaju."
            };
            var stanje = new Panel { Dock = DockStyle.Bottom, Height = Theme.Dp(46), Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), 0) };
            stanje.Controls.Add(lblStanje);
            Controls.Add(tabela);
            Controls.Add(stanje);
            Controls.Add(opis);
            Controls.Add(gore);
            DefinisiKolone();
            tabela.DataSource = redovi;
            tabela.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (tabela.IsCurrentCellDirty && !(tabela.CurrentCell is DataGridViewTextBoxCell)) tabela.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            // Ručni izbor osobe: red postaje prepoznat i ide u upis.
            tabela.CellValueChanged += (s, e) =>
            {
                if (e.RowIndex < 0 || tabela.Columns[e.ColumnIndex].DataPropertyName != "DeSifra") return;
                DataRow r = ((DataRowView)tabela.Rows[e.RowIndex].DataBoundItem).Row;
                if (r.IsNull("DeSifra")) return;
                r["Status"] = Prepoznat + " (ručno)";
                r["Upisi"] = true;
                r["Razlike"] = Razlike(rezultat.Radnici[(int)r["Indeks"]], (int)r["DeSifra"]);
            };
            tabela.DataError += (s, e) => { e.ThrowException = false; };
            tabela.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || tabela.Columns[e.ColumnIndex].DataPropertyName != "Status") return;
                string v = Convert.ToString(e.Value);
                e.CellStyle.ForeColor = v.StartsWith(Prepoznat) ? Color.DarkGreen : v == NijeNadjen ? Color.Firebrick : Color.DarkGoldenrod;
            };
            Shown += (s, e) => { var _ = Otvori(); };
        }

        private void DefinisiKolone()
        {
            Func<string, string, int, DataGridViewTextBoxColumn> tekst = (ime, naslov, sirina) =>
                new DataGridViewTextBoxColumn { Name = ime, DataPropertyName = ime, HeaderText = naslov, Width = Theme.Dp(sirina), ReadOnly = true };
            tabela.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Upisi", DataPropertyName = "Upisi", HeaderText = "Upiši", Width = Theme.Dp(50) });
            tabela.Columns.Add(tekst("Stanica", "Stanica", 90));
            tabela.Columns.Add(tekst("Uloga", "Uloga", 95));
            tabela.Columns.Add(tekst("ImeExcel", "Ime iz Excela", 190));
            tabela.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "DeSifra", DataPropertyName = "DeSifra", HeaderText = "Osoba u bazi", Width = Theme.Dp(190),
                DisplayMember = "Prikaz", ValueMember = "DeSifra", FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing
            });
            DataGridViewTextBoxColumn prva = tekst("PrvaDnevna", "Prva dnevna", 80), od = tekst("Od", "Od (faza)", 80);
            prva.DefaultCellStyle.Format = od.DefaultCellStyle.Format = "dd.MM.yyyy";
            tabela.Columns.Add(prva);
            tabela.Columns.Add(od);
            tabela.Columns.Add(tekst("Turnus", "Turnus", 70));
            tabela.Columns.Add(tekst("Status", "Status", 110));
            tabela.Columns.Add(tekst("Odstupanja", "Odstupanja", 220));
            tabela.Columns.Add(tekst("Odsustva", "Odsustva i pregledi", 190));
            tabela.Columns.Add(tekst("Razlike", "Serije / stanica", 260));
            foreach (string k in new[] { "Odstupanja", "Odsustva", "Razlike" }) tabela.Columns[k].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            tabela.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        }

        private sealed class Ucitano
        {
            internal TurnusExcelRezultat Rezultat;
            internal DataTable Osobe;
            internal DataTable Serije;
            internal DataTable Dodele;
            internal int? TurnusID;
        }

        private DataTable serije, dodele;

        private async Task Otvori()
        {
            using (var d = new OpenFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", Title = "Tabela turnusa (npr. NOVEMBAR 2026 OJ.xlsx)" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                datoteka = d.FileName;
            }
            string put = datoteka;
            lblStanje.Text = "Čitam " + Path.GetFileName(put) + "...";
            await EkranOP.Ucitaj(this, () =>
            {
                TurnusExcelRezultat r;
                using (var m = new MemoryStream(XlsxCitac.ProcitajBajtove(put))) r = TurnusExcel.Procitaj(XlsxCitac.Procitaj(m));
                return new Ucitano
                {
                    Rezultat = r, Osobe = TurnusiRepo.OsobeZaUvoz(), Serije = TurnusiRepo.SerijeOsoba(), Dodele = TurnusiRepo.OtvoreneDodele(),
                    TurnusID = TurnusiRepo.SaObrascem(TurnusExcel.Obrazac)
                };
            }, p => Prikazi(p));
        }

        private void Prikazi(Ucitano p)
        {
            rezultat = p.Rezultat;
            osobe = p.Osobe;
            serije = p.Serije;
            dodele = p.Dodele;
            turnusId = p.TurnusID;
            DataTable izbor = osobe.Copy();
            izbor.Columns.Add("Prikaz", typeof(string), "Naziv + ' (' + DeSifra + ISNULL(', ' + Stanica, '') + ')'");
            ((DataGridViewComboBoxColumn)tabela.Columns["DeSifra"]).DataSource = izbor;
            redovi.Rows.Clear();
            for (int i = 0; i < rezultat.Radnici.Count; i++)
            {
                TurnusExcelRadnik r = rezultat.Radnici[i];
                string status;
                int? osoba = Upari(r, out status);
                string vec = osoba.HasValue && r.Od.HasValue && IstaFaza(osoba.Value, r.Od.Value) ? " · već dodeljen u istoj fazi" : "";
                redovi.Rows.Add(status == Prepoznat && r.Od.HasValue && vec.Length == 0, r.Stanica, r.Uloga == TurnusExcel.UlogaPomocnik ? "Pomoćnik" : "Mašinovođa", r.Ime,
                    (object)osoba ?? DBNull.Value, (object)r.PrvaDnevna ?? DBNull.Value, (object)r.Od ?? DBNull.Value, TurnusExcel.Obrazac, status + vec,
                    string.Join("; ", r.Odstupanja), string.Join("; ", r.Odsustva), osoba.HasValue ? Razlike(r, osoba.Value) : "", i);
            }
            int prepoznato = redovi.Rows.Cast<DataRow>().Count(x => ((string)x["Status"]).StartsWith(Prepoznat));
            lblStanje.Text = Path.GetFileName(datoteka) + ": " + Mesec() + " · stanice: " + string.Join(", ", rezultat.Stanice) + " · radnika " + rezultat.Radnici.Count
                + " (prepoznato " + prepoznato + ")" + (turnusId.HasValue ? "" : " · NEMA turnusa sa obrascem D,N,-,- (pokrenite OP_053)")
                + (rezultat.Upozorenja.Count > 0 ? "\n" + string.Join(" ", rezultat.Upozorenja) : "");
        }

        private string Mesec() { return rezultat.Godina == 0 ? "mesec nije prepoznat" : rezultat.PrviDan.ToString("MM.yyyy."); }

        // Ime iz Excela je „Prezime Ime“, kao u Delavci. Tačno poklapanje (razmaci, velika slova, ćirilica) je prepoznato;
        // bez kvačica, obrnut redosled ili više osoba istog imena je nesigurno (predlog), a red sa dva imena uvek traži izbor.
        private int? Upari(TurnusExcelRadnik r, out string status)
        {
            if (r.DvaImena) { status = Nesiguran + " (dva imena)"; return null; }
            List<DataRow> tacno = osobe.Rows.Cast<DataRow>().Where(o => TurnusExcel.Normalizuj(Convert.ToString(o["Naziv"])) == TurnusExcel.Normalizuj(r.Ime)).ToList();
            if (tacno.Count == 1) { status = Prepoznat; return Convert.ToInt32(tacno[0]["DeSifra"]); }
            if (tacno.Count > 1)
            {
                // Više zaposlenih istog imena: predlaže se aktivan sa ulogom iz tabele.
                DataRow pr = tacno.FirstOrDefault(o => (bool)o["Aktivan"] && (bool)o[r.Uloga == TurnusExcel.UlogaPomocnik ? "Pomocnik" : "Masinovodja"]);
                status = Nesiguran + " (" + tacno.Count + " osobe)";
                return pr == null ? (int?)null : Convert.ToInt32(pr["DeSifra"]);
            }
            string bez = TurnusExcel.Bez(r.Ime);
            string[] delovi = bez.Split(' ');
            string obrnuto = delovi.Length == 2 ? delovi[1] + " " + delovi[0] : null;
            List<DataRow> slicno = osobe.Rows.Cast<DataRow>().Where(o => { string n = TurnusExcel.Bez(Convert.ToString(o["Naziv"])); return n == bez || n == obrnuto; }).ToList();
            if (slicno.Count > 0) { status = Nesiguran; return Convert.ToInt32(slicno[0]["DeSifra"]); }
            status = NijeNadjen;
            return null;
        }

        // Važeća dodela turnusa sa istim obrascem čiji ciklus pada na isti dan.
        private bool IstaFaza(int deSifra, DateTime od)
        {
            return IstaFaza(dodele, deSifra, od);
        }

        // Razlike se samo prijavljuju: položene serije iz Excela prema kvalifikacijama i stanica bloka prema matičnoj stanici.
        private string Razlike(TurnusExcelRadnik r, int deSifra)
        {
            var l = new List<string>();
            DataRow o = osobe.Rows.Cast<DataRow>().FirstOrDefault(x => Convert.ToInt32(x["DeSifra"]) == deSifra);
            string maticna = o == null || o.IsNull("Stanica") ? "" : Convert.ToString(o["Stanica"]);
            string blok = TurnusExcel.Bez(r.Stanica), baza = TurnusExcel.Bez(maticna);
            if (baza.Length == 0) l.Add("nema matične stanice u bazi");
            else if (!baza.StartsWith(blok) && !blok.StartsWith(baza)) l.Add("matična u bazi: " + maticna);
            bool sveDizel;
            List<string> izExcela = TurnusExcel.OznakeSerija(r.Serije, out sveDizel);
            var uBazi = new HashSet<string>(serije.Rows.Cast<DataRow>().Where(x => !x.IsNull("DeSifra") && Convert.ToInt32(x["DeSifra"]) == deSifra).Select(x => Convert.ToString(x["Oznaka"])));
            var ocekivano = new HashSet<string>(izExcela);
            if (sveDizel) foreach (DataRow x in serije.Rows.Cast<DataRow>().Where(x => x.IsNull("DeSifra"))) ocekivano.Add(Convert.ToString(x["Oznaka"]));
            List<string> fale = ocekivano.Where(s => !uBazi.Contains(s)).OrderBy(s => s).ToList();
            List<string> visak = uBazi.Where(s => !ocekivano.Contains(s)).OrderBy(s => s).ToList();
            if (r.Serije.Length == 0) l.Add("u Excelu nema položenih serija");
            else
            {
                if (fale.Count > 0) l.Add("serije iz Excela kojih nema u bazi: " + string.Join(", ", fale));
                if (visak.Count > 0) l.Add("u bazi i: " + string.Join(", ", visak));
            }
            return string.Join("; ", l);
        }

        private async Task Upisi()
        {
            if (rezultat == null) return;
            tabela.EndEdit();
            if (!turnusId.HasValue) { EkranOP.Poruka(this, "U bazi nema aktivnog turnusa sa obrascem „D,N,-,-“. Pokrenite skriptu OP_053 ili ga dodajte na ekranu Turnusi."); return; }
            List<DataRow> izabrani = redovi.Rows.Cast<DataRow>().Where(r => r["Upisi"] is bool && (bool)r["Upisi"]).ToList();
            List<DataRow> bezOsobe = izabrani.Where(r => r.IsNull("DeSifra") || r.IsNull("Od")).ToList();
            if (izabrani.Count == 0) { EkranOP.Poruka(this, "Nijedan red nije čekiran za upis."); return; }
            if (bezOsobe.Count > 0) { EkranOP.Poruka(this, "Za ove redove izaberite osobu u bazi ili ih odčekirajte:\n\n" + string.Join("\n", bezOsobe.Select(r => r["ImeExcel"]).Take(15))); return; }
            var dupli = izabrani.GroupBy(r => (int)r["DeSifra"]).Where(g => g.Count() > 1).Select(g => string.Join(" / ", g.Select(r => r["ImeExcel"]))).ToList();
            if (dupli.Count > 0) { EkranOP.Poruka(this, "Ista osoba je izabrana za više redova:\n\n" + string.Join("\n", dupli)); return; }
            if (!EkranOP.Potvrdi(this, "Dodeliti turnus „" + TurnusExcel.Obrazac + "“ za " + izabrani.Count + " radnika i generisati smene za " + rezultat.PrviDan.ToString("MM.yyyy.") + " i sledeći mesec?")) return;

            var stavke = izabrani.Select(r => new { DeSifra = (int)r["DeSifra"], Od = (DateTime)r["Od"], Ime = (string)r["ImeExcel"] }).ToList();
            int turnus = turnusId.Value;
            DateTime prvi = rezultat.PrviDan, poslednji = rezultat.PrviDan.AddMonths(2).AddDays(-1);
            await EkranOP.Ucitaj(this, () =>
            {
                var napomene = new List<string>();
                DataTable sve = TurnusiRepo.OtvoreneDodele();
                foreach (var s in stavke)
                {
                    if (IstaFaza(sve, s.DeSifra, s.Od)) { napomene.Add(s.Ime + ": već ima isti turnus u istoj fazi."); continue; }
                    // Otvorena dodela koja počinje istog dana ili kasnije se ne bi zatvorila (TurnusiRepo.Dodeli),
                    // pa nova počinje ceo broj ciklusa posle nje.
                    DateTime od = s.Od;
                    DateTime? kasnija = sve.Rows.Cast<DataRow>().Where(d => Convert.ToInt32(d["DeSifra"]) == s.DeSifra && d.IsNull("Do")).Select(d => (DateTime?)Convert.ToDateTime(d["Od"])).Max();
                    while (kasnija.HasValue && od <= kasnija.Value) od = od.AddDays(4);
                    if (od != s.Od) napomene.Add(s.Ime + ": dodela od " + od.ToString("dd.MM.yyyy") + " (postojeća počinje " + kasnija.Value.ToString("dd.MM.yyyy") + ").");
                    TurnusiRepo.Dodeli(s.DeSifra, turnus, od, null);
                }
                int smena = TurnusiRepo.GenerisiSmene(prvi, poslednji, stavke.Select(s => s.DeSifra).ToList());
                return new { Smena = smena, Napomene = napomene };
            }, x =>
            {
                foreach (DataRow r in izabrani) { r["Upisi"] = false; r["Status"] = Prepoznat + " · upisano"; }
                EkranOP.Poruka(this, "Turnus je dodeljen za " + (stavke.Count - x.Napomene.Count(n => n.Contains("već ima"))) + " radnika; upisano smena: " + x.Smena + ". Ručne smene nisu menjane."
                    + (x.Napomene.Count > 0 ? "\n\n" + string.Join("\n", x.Napomene) : ""));
            });
        }

        private static bool IstaFaza(DataTable dodele, int deSifra, DateTime od)
        {
            return dodele.Rows.Cast<DataRow>().Any(d => Convert.ToInt32(d["DeSifra"]) == deSifra && Convert.ToString(d["Obrazac"]).Trim() == TurnusExcel.Obrazac
                && (((od - Convert.ToDateTime(d["Od"])).Days % 4) + 4) % 4 == 0);
        }

        // Izveštaj za proveru: po radniku status, faza, odstupanja, odsustva i razlike.
        private string Izvestaj()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Uvoz turnusa: " + Path.GetFileName(datoteka) + " · " + Mesec() + " · stanice: " + string.Join(", ", rezultat.Stanice));
            foreach (string u in rezultat.Upozorenja) sb.AppendLine("Upozorenje: " + u);
            foreach (DataRow r in redovi.Rows)
            {
                string osoba = r.IsNull("DeSifra") ? "–" : Convert.ToString(r["DeSifra"]);
                sb.AppendLine(string.Join("\t", r["Stanica"], r["Uloga"], r["ImeExcel"], osoba, r.IsNull("Od") ? "" : ((DateTime)r["Od"]).ToString("dd.MM.yyyy"),
                    r["Status"], r["Odstupanja"], r["Odsustva"], r["Razlike"]));
            }
            return sb.ToString();
        }
    }
}
