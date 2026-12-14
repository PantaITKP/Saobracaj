# Test okruženje – izbor najava i brisanje JOBS-a (dopuna posle commita c451320)

Datum: 10.12.2026 · Repo: `Saobracaj`, grana `master` · Osnova: commit `c451320` („Test okruženje (OP_990 + dugme Test: 5 poslova iz najava)“).

## 1. Šta se dobija

Na ekranu **JOBS** (frmOPJobs) dugme „Test: 5 poslova iz najava“ se menja u dva dugmeta:

| Dugme | Šta radi |
|---|---|
| **Test: izbor najava** | Otvara dijalog sa aktuelnim najavama koje nisu u JOBS-u (period od–do, podrazumevano −30 / +30 dana). Korisnik čekira koje hoće, **bez ograničenja broja**. Nepopunjena najava je siva, kolona „Nedostaje“ kaže šta fali (stanica, predviđeno primanje, bruto, kola, NHM, platilac) i ne može da se čekira. „Napravi taskove za izabrane (N)“ → prenos u JOBS sa današnjim ETD-om, pa ruta, split, lokomotive, radna mesta i radnici (PREDLOZEN, bez maila) i izveštaj. |
| **Test: obriši JOBS i taskove** | Prikaže koliko čega ima, traži potvrdu i u jednoj transakciji briše sve JOBS-ove i taskove sa vezama (isto kao `OP_990_Test_Brisanje.sql`, bez kopije). **dbo.Najava se nikad ne dira**; šifarnici, osoblje i lokomotive ostaju. Brojači taskova i poslova kreću od 1. Može da se pušta koliko god puta. Nepoznata veza (FK) na ove tabele zaustavlja brisanje. |

ETD: prvi posao danas na prvi pun sat posle sledećeg (npr. u 16:41 → 18:00), svaki sledeći +60 min; za više od 12 poslova +30 min.

## 2. Ispravke posle prvog izveštaja (16:17)

1. **Isti radnik na nemogućim mestima** (Obradović na 5 mesta: Sajlovo, Dimitrovgrad, Šid… u par sati). Uzrok: PREDLOZEN zadaci se u Ponudi osoblja ne računaju kao zauzetost (`ZadatakOsobe.Aktivan` = POSLAT/PRIHVACEN). Ispravka: raniji predlozi istog pokretanja ulaze u `OsobljeKontekst.Zadaci` (samo u memoriji) i nova provera `Stize` – između dva mesta iste osobe mora da stigne (km po grafu / `BRZINA_PRAZNE_VOZNJE_KMH`).
2. **Lokacija lokomotiva „nepoznata“**: alat nije čitao GPS. Ispravka: GPS kao u dijalogu „Lokomotive za task“ (`GpsLokomotive.Ucitaj` + `GpsLokacije.Povezi`).
3. Izveštaj ima zbir nepopunjenih mesta po razlogu (npr. „Nema smenu u terminu: 40“).

## 3. Otvorena pitanja (odluka korisnika)

1. **Kratki delovi posle splita**: deonica Sajlovo – NS lokoteretna – NS ranžirna je u mreži neelektrificirana, pa se električni voz deli na 3 taska (kratak dizel task, 2 promene lokomotive). Isto Dimitrovgrad gr. – Dimitrovgrad. Proveriti elektrifikaciju deonica; predlog pravila: umetnut deo kraći od X km se ne deli. Koliko je X?
2. **Radna mesta posle splita rute**: svaki deo dobija punu posadu (2 manevrista, pregledači, vozovođa) i tamo gde se samo menja lokomotiva. Da li deo nastao splitom rute treba vrstu „Promena lokomotive“ (samo mašinovođa, uz dizel i pomoćnik)?

## 4. Izmene u kodu

| Fajl | Izmena |
|---|---|
| `Saobracaj/Planiranje/Forme/DijalogTestNajave.cs` | **NOV** – dijalog za izbor najava (ceo fajl ispod) |
| `Saobracaj/Planiranje/Podaci/TestOkruzenje.cs` | `NapraviZa(lista)`, `ObrisiSve()`, `StanjeZaBrisanje()`, GPS, provera puta radnika (ceo fajl ispod) |
| `Saobracaj/Planiranje/Podaci/JobsRepo.cs` | nova metoda `AktuelneNajave(od, do)` (diff ispod) |
| `Saobracaj/Planiranje/Forme/frmOPJobs.cs` | `TestOkruzenjeNapravi` otvara dijalog; nova `TestOkruzenjeObrisi` (diff ispod) |
| `Saobracaj/Planiranje/Forme/frmOPJobs.NoviIzgled.cs` | dva dugmeta umesto jednog (diff ispod) |
| `Saobracaj/Saobracaj.csproj` | `<Compile Include="Planiranje\Forme\DijalogTestNajave.cs"><SubType>Form</SubType></Compile>` (diff ispod) |

Najbrže: `git apply` diff-a iz odeljka 6 na commit `c451320`, i kopirati oba cela fajla iz odeljka 5. Build: Debug | x64 (sgen je već isključen u c451320).

## 5. Fajlovi (ceo sadržaj)

### `Saobracaj/Planiranje/Forme/DijalogTestNajave.cs`

```csharp
using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // Test okruženje: aktuelne najave koje nisu u JOBS-u (uneta ili predviđena u periodu); korisnik čekira koje hoće, bez ograničenja broja.
    // Najava kojoj nešto nedostaje (stanica, predviđeno primanje, bruto, kola, NHM, platilac) se vidi, ali ne može da se izabere.
    // Najave se samo čitaju (dbo.Najava se ne menja); izabrane se prenose u JOBS i za njih se prave taskovi (TestOkruzenje.NapraviZa).
    internal sealed class DijalogTestNajave : Form
    {
        private const string KolonaIzbor = "Izabrana";
        private readonly DateTimePicker dtOd = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly DateTimePicker dtDo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly DataGridView tabela = new DataGridView
        {
            Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            BackgroundColor = Color.White
        };
        private readonly Label lblStanje = new Label { AutoSize = true, Margin = new Padding(12, 8, 0, 0) };
        private readonly Button btnNapravi = new Button { Text = "Napravi taskove za izabrane", AutoSize = true };
        private DataTable podaci;

        internal List<int> Izabrane { get; private set; }

        internal DijalogTestNajave()
        {
            Text = "Test okruženje – izbor najava";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Width = 1250;
            Height = 720;
            dtOd.Value = DateTime.Today.AddDays(-30);
            dtDo.Value = DateTime.Today.AddDays(30);

            var gore = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6) };
            var btnPrikazi = new Button { Text = "Prikaži", AutoSize = true };
            var btnSve = new Button { Text = "Označi sve popunjene", AutoSize = true };
            var btnNista = new Button { Text = "Poništi izbor", AutoSize = true };
            btnPrikazi.Click += (s, e) => Ucitaj();
            btnSve.Click += (s, e) => Oznaci(true);
            btnNista.Click += (s, e) => Oznaci(false);
            gore.Controls.Add(new Label { Text = "Najave unete ili predviđene od", AutoSize = true, Margin = new Padding(0, 8, 4, 0) });
            gore.Controls.Add(dtOd);
            gore.Controls.Add(new Label { Text = "do", AutoSize = true, Margin = new Padding(6, 8, 4, 0) });
            gore.Controls.Add(dtDo);
            gore.Controls.Add(btnPrikazi);
            gore.Controls.Add(btnSve);
            gore.Controls.Add(btnNista);
            gore.Controls.Add(lblStanje);

            var dole = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
            var btnOdustani = new Button { Text = "Odustani", AutoSize = true, DialogResult = DialogResult.Cancel };
            btnNapravi.Click += (s, e) => Potvrdi();
            dole.Controls.Add(btnOdustani);
            dole.Controls.Add(btnNapravi);
            dole.Controls.Add(new Label
            {
                AutoSize = true, Margin = new Padding(0, 8, 12, 0), ForeColor = Color.DimGray,
                Text = "ETD: danas od " + TestOkruzenje.PrviEtd(DateTime.Now).ToString("HH:mm") + ", svaki sledeći posao 1 h kasnije (preko 12 poslova 30 min). Najave se ne menjaju."
            });
            CancelButton = btnOdustani;

            tabela.CellBeginEdit += (s, e) => { if (!MozeIzbor(e.RowIndex)) e.Cancel = true; };
            tabela.CurrentCellDirtyStateChanged += (s, e) => { if (tabela.IsCurrentCellDirty) tabela.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            tabela.CellValueChanged += (s, e) => PrikaziStanje();
            tabela.CellFormatting += (s, e) =>
            {
                if (e.RowIndex >= 0 && !MozeIzbor(e.RowIndex)) e.CellStyle.ForeColor = Color.Gray;
            };
            tabela.DataBindingComplete += (s, e) =>
            {
                foreach (DataGridViewColumn c in tabela.Columns) c.ReadOnly = c.Name != KolonaIzbor;
                if (tabela.Columns.Contains("Nedostaje")) tabela.Columns["Nedostaje"].DefaultCellStyle.ForeColor = Color.Firebrick;
                if (tabela.Columns.Contains("Predvidjeno")) { tabela.Columns["Predvidjeno"].HeaderText = "Predviđeno primanje"; tabela.Columns["Predvidjeno"].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm"; }
                if (tabela.Columns.Contains("Bruto")) tabela.Columns["Bruto"].DefaultCellStyle.Format = "#,##0.#";
                if (tabela.Columns.Contains("BrojNajave")) tabela.Columns["BrojNajave"].HeaderText = "Broj najave";
                if (tabela.Columns.Contains("BrojKola")) tabela.Columns["BrojKola"].HeaderText = "Kola";
                if (tabela.Columns.Contains(KolonaIzbor)) tabela.Columns[KolonaIzbor].HeaderText = "✓";
            };

            Controls.Add(tabela);
            Controls.Add(dole);
            Controls.Add(gore);
            Shown += (s, e) => Ucitaj();
        }

        private bool MozeIzbor(int red)
        {
            if (red < 0 || red >= tabela.Rows.Count) return false;
            var v = tabela.Rows[red].DataBoundItem as DataRowView;
            return v != null && string.IsNullOrEmpty(Convert.ToString(v["Nedostaje"]));
        }

        private void Ucitaj()
        {
            if (dtDo.Value.Date < dtOd.Value.Date) { MessageBox.Show(this, "Datum do mora biti posle datuma od.", Text); return; }
            Cursor = Cursors.WaitCursor;
            try
            {
                DataTable t = JobsRepo.AktuelneNajave(dtOd.Value, dtDo.Value);
                var izbor = new DataColumn(KolonaIzbor, typeof(bool)) { DefaultValue = false };
                t.Columns.Add(izbor);
                izbor.SetOrdinal(0);
                foreach (DataRow r in t.Rows) r[KolonaIzbor] = false;
                podaci = t;
                tabela.DataSource = t;
                PrikaziStanje();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { Cursor = Cursors.Default; }
        }

        private void Oznaci(bool da)
        {
            if (podaci == null) return;
            tabela.EndEdit();
            foreach (DataRow r in podaci.Rows)
                r[KolonaIzbor] = da && string.IsNullOrEmpty(Convert.ToString(r["Nedostaje"]));
            PrikaziStanje();
        }

        private List<int> Cekirane()
        {
            if (podaci == null) return new List<int>();
            return podaci.Rows.Cast<DataRow>()
                .Where(r => r[KolonaIzbor] is bool && (bool)r[KolonaIzbor] && string.IsNullOrEmpty(Convert.ToString(r["Nedostaje"])))
                .Select(r => Convert.ToInt32(r["ID"])).ToList();
        }

        private void PrikaziStanje()
        {
            if (podaci == null) return;
            int ukupno = podaci.Rows.Count, popunjenih = podaci.Rows.Cast<DataRow>().Count(r => string.IsNullOrEmpty(Convert.ToString(r["Nedostaje"])));
            int izabrano = Cekirane().Count;
            lblStanje.Text = "Najava: " + ukupno + " · popunjenih: " + popunjenih + " · izabrano: " + izabrano;
            btnNapravi.Text = "Napravi taskove za izabrane (" + izabrano + ")";
            btnNapravi.Enabled = izabrano > 0;
        }

        private void Potvrdi()
        {
            tabela.EndEdit();
            List<int> lista = Cekirane();
            if (lista.Count == 0) { MessageBox.Show(this, "Čekirajte bar jednu popunjenu najavu.", Text); return; }
            if (MessageBox.Show(this, "Izabrano najava: " + lista.Count + ".\n\nPrenose se u JOBS sa današnjim ETD-om, pa se za svaki posao automatski biraju ruta, split, lokomotive, "
                    + "radna mesta i radnici (zadatak PREDLOŽEN, mail se ne šalje). Najave se ne menjaju.\n\nNastaviti?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Izabrane = lista;
            DialogResult = DialogResult.OK;
        }
    }
}
```

### `Saobracaj/Planiranje/Podaci/TestOkruzenje.cs`

```csharp
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Izveštaj jednog pravljenja test okruženja: redovi za prikaz i brojači.
    internal sealed class TestIzvestaj
    {
        internal readonly List<string> Redovi = new List<string>();
        internal readonly List<string> Problemi = new List<string>();
        internal int Poslova, Taskova, Splitova, Lokomotiva, Mesta, Radnika;
        // Zašto radno mesto nije popunjeno (razlog prvog u ponudi) → broj mesta.
        internal readonly Dictionary<string, int> RazloziRadnika = new Dictionary<string, int>();

        internal void Red(string s) { Redovi.Add(s); }

        internal void Problem(string s)
        {
            Redovi.Add("   ! " + s);
            Problemi.Add(s);
        }

        internal string Tekst()
        {
            var sb = new StringBuilder();
            sb.AppendLine("TEST OKRUŽENJE · " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
            sb.AppendLine("JOBS: " + Poslova + " · taskova: " + Taskova + " (split: " + Splitova + ") · lokomotiva dodeljeno: " + Lokomotiva
                + " · radnih mesta dodato: " + Mesta + " · radnika predloženo: " + Radnika + " · problema: " + Problemi.Count);
            if (RazloziRadnika.Count > 0)
                sb.AppendLine("Nepopunjena radna mesta po razlogu: " + string.Join("; ", RazloziRadnika.OrderByDescending(x => x.Value).Select(x => x.Key + ": " + x.Value)));
            sb.AppendLine();
            foreach (string r in Redovi) sb.AppendLine(r);
            if (Problemi.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("ŠTA NIJE MOGLO AUTOMATSKI (" + Problemi.Count + "):");
                foreach (string p in Problemi) sb.AppendLine(" - " + p);
            }
            return sb.ToString();
        }
    }

    // Test okruženje, korak 2 (korak 1 je SQL OP_990_Test_Brisanje.sql): poslednje popunjene najave postaju JOBS sa današnjim ETD-om,
    // pa se za svaki posao automatski, istim pravilima kao na ekranima, prave taskovi:
    //   1. početni task po pravcu (JobsRepo.NapraviPocetneTaskove),
    //   2. ruta: najkraća ruta sa trasama na svim deonicama, inače najkraća (isti račun kao „Izbor rute“),
    //   3. split: predlog bez izmena (promena elektrifikacije, bruto po najmanjoj masi trasa – kao „Predlog splita“),
    //   4. lokomotive: prva slobodna iz ponude za task, vuča prema ruti, stiže na vreme (kao „Dodaj vučnu“),
    //   5. radna mesta po pravilima vrste taska (OP_054; dopuna posle lokomotive, npr. pomoćnik uz dizel),
    //   6. radnici: prvi kandidat iz Ponude osoblja koji prolazi; zadatak je PREDLOZEN (ništa se ne šalje mailom).
    // Svaki korak je u svojoj transakciji (postojeće metode); greška jednog taska se upisuje u izveštaj, a ostali se nastavljaju.
    internal static class TestOkruzenje
    {
        internal const int PodrazumevanoPoslova = 5;
        private const decimal RazlikaRuteKm = 20m;
        private const int NajviseRuta = 5;

        // Prvi posao kreće 1–2 sata od sada (pun sat), svaki sledeći sat kasnije; ne pre 08:00.
        internal static DateTime PrviEtd(DateTime sada)
        {
            DateTime p = new DateTime(sada.Year, sada.Month, sada.Day, sada.Hour, 0, 0).AddHours(2);
            DateTime jutro = sada.Date.AddHours(8);
            return p < jutro ? jutro : p;
        }

        internal static int KorakMin(int poslova)
        {
            return poslova > 12 ? 30 : 60;
        }

        // ---------- Brisanje (isto kao OP_990_Test_Brisanje.sql, bez kopije) ----------

        // Redosled brisanja; Brise = false: briše se kaskadno sa roditeljem, ovde je samo zbog brojanja.
        private static readonly string[] TabeleBrisanja =
        {
            "OP_Zadatak:1", "OP_TaskVeza:1", "OP_PlanVerzijaStavka:1", "OP_PlanVerzija:1",
            "OP_TaskOsoblje:0", "OP_TaskLokomotiva:0", "OP_TaskStanica:0", "OP_TaskNajava:0", "OP_Task:1",
            "OP_PosaoLokomotiva:0", "OP_PosaoRuta:0", "OP_PosaoDogadjaj:0", "OP_Posao:1",
            "OP_JobsDokument:0", "OP_PonudaJob:0", "OP_Jobs:1", "OP_JobsLog:1"
        };

        private static List<string> PostojeceTabele(SqlConnection c, SqlTransaction tx)
        {
            var lista = new List<string>();
            foreach (string x in TabeleBrisanja)
            {
                string tab = x.Split(':')[0];
                if (!Db.Table(c, tx, "SELECT OBJECT_ID(N'planiranje." + tab + "', N'U') AS id").Rows[0].IsNull("id")) lista.Add(tab);
            }
            return lista;
        }

        private static Dictionary<string, int> Brojevi(SqlConnection c, SqlTransaction tx, IEnumerable<string> tabele)
        {
            var rez = new Dictionary<string, int>();
            foreach (string tab in tabele)
                rez[tab] = Convert.ToInt32(Db.Table(c, tx, "SELECT COUNT(*) AS n FROM planiranje." + tab).Rows[0]["n"]);
            return rez;
        }

        // Šta bi se obrisalo (za potvrdu pre brisanja).
        internal static string StanjeZaBrisanje()
        {
            using (var c = Db.Open())
            {
                Dictionary<string, int> n = Brojevi(c, null, PostojeceTabele(c, null));
                Func<string, int> b = k => n.ContainsKey(k) ? n[k] : 0;
                return "JOBS: " + b("OP_Jobs") + ", poslova (pravaca): " + b("OP_Posao") + ", taskova: " + b("OP_Task")
                    + ", lokomotiva na taskovima: " + b("OP_TaskLokomotiva") + ", radnih mesta: " + b("OP_TaskOsoblje")
                    + ", zadataka radnika: " + b("OP_Zadatak") + ", LOG JOBS-a: " + b("OP_JobsLog") + ".";
        }
        }

        // Briše sve JOBS-ove i taskove sa svim vezama (lokomotive, radna mesta, zadaci, rute, događaji, snimci plana);
        // šifarnici, osoblje, lokomotive, ponude, tmp* i dbo ostaju. Sve u jednoj transakciji; brojači kreću ispočetka.
        internal static string ObrisiSve()
        {
            using (var c = Db.Open())
            {
                List<string> tabele;
                Dictionary<string, int> pre;
                using (var tx = c.BeginTransaction())
                {
                    try
                    {
                        Db.Lock(c, tx, "OP_JobsPrenos");
                        tabele = PostojeceTabele(c, tx);
                        // Nova veza na ove tabele (iz tabele van liste) zaustavlja brisanje, kao u OP_990.
                        DataTableProvera(c, tx, tabele);
                        pre = Brojevi(c, tx, tabele);
                        foreach (string x in TabeleBrisanja)
                        {
                            string tab = x.Split(':')[0];
                            if (x.EndsWith(":1") && tabele.Contains(tab))
                                using (var cmd = Db.Command(c, tx, "DELETE planiranje." + tab))
                                {
                                    cmd.CommandTimeout = 300;
                                    cmd.ExecuteNonQuery();
                                }
                        }
                        Dictionary<string, int> posle = Brojevi(c, tx, tabele);
                        string ostalo = string.Join(", ", posle.Where(p => p.Value != 0).Select(p => p.Key + " " + p.Value));
                        if (ostalo.Length > 0) throw new InvalidOperationException("Posle brisanja nisu prazne: " + ostalo + ". Ništa nije obrisano.");
                        tx.Commit();
                    }
                    catch { tx.Rollback(); throw; }
                }
                // Brojači posle COMMIT-a, samo za tabele koje su imale redove (sledeći broj je RESEED + 1).
                var napomene = new List<string>();
                foreach (string[] r in new[] { new[] { "OP_Task", "0" }, new[] { "OP_Posao", "0" }, new[] { "OP_Jobs", "999999" }, new[] { "OP_Zadatak", "0" }, new[] { "OP_TaskOsoblje", "0" } })
                {
                    int n;
                    if (!pre.TryGetValue(r[0], out n) || n == 0) continue;
                    try
                    {
                        using (var cmd = Db.Command(c, null, "DBCC CHECKIDENT (N'planiranje." + r[0] + "', RESEED, " + r[1] + ") WITH NO_INFOMSGS"))
                            cmd.ExecuteNonQuery();
                    }
                    catch (Exception ex) { napomene.Add("brojač " + r[0] + " nije vraćen (" + ex.Message + ")"); }
                }
                return "Obrisano: " + string.Join(", ", pre.Where(p => p.Value > 0).Select(p => p.Key + " " + p.Value))
                    + (pre.All(p => p.Value == 0) ? "ništa (sve je već prazno)" : "") + "."
                    + (napomene.Count > 0 ? "\n" + string.Join("\n", napomene) : "\nTaskovi kreću od 1.");
            }
        }

        private static void DataTableProvera(SqlConnection c, SqlTransaction tx, List<string> tabele)
        {
            string lista = string.Join(",", tabele.Select(t => "N'" + t + "'"));
            var strani = Db.Table(c, tx,
                "SELECT SCHEMA_NAME(o.schema_id) + N'.' + o.name + N' -> ' + r.name AS Veza FROM sys.foreign_keys fk " +
                "JOIN sys.objects o ON o.object_id = fk.parent_object_id JOIN sys.objects r ON r.object_id = fk.referenced_object_id " +
                "WHERE SCHEMA_NAME(r.schema_id) = N'planiranje' AND r.name IN (" + lista + ") " +
                "AND NOT (SCHEMA_NAME(o.schema_id) = N'planiranje' AND o.name IN (" + lista + "))").Rows;
            if (strani.Count > 0)
                throw new InvalidOperationException("Postoji veza koju brisanje ne poznaje: " + string.Join("; ", strani.Cast<System.Data.DataRow>().Select(r => Convert.ToString(r["Veza"])))
                    + ". Ništa nije obrisano.");
        }

        internal static TestIzvestaj Napravi(int broj)
        {
            var iz = new TestIzvestaj();
            List<int> najave = JobsRepo.PoslednjePopunjeneNajave(broj);
            if (najave.Count == 0)
            {
                iz.Problem("Nema popunjenih najava koje još nisu u JOBS-u. Prvo pokrenuti OP_990_Test_Brisanje.sql (@Potvrdi = 1).");
                return iz;
            }
            if (najave.Count < broj) iz.Problem("Nađeno je samo " + najave.Count + " popunjenih najava (traženo " + broj + ").");
            return NapraviZa(najave, iz);
        }

        // Izabrane najave (dijalog „Test: izbor najava“) – broj nije ograničen.
        internal static TestIzvestaj NapraviZa(IList<int> izabrane, TestIzvestaj iz = null)
        {
            if (iz == null) iz = new TestIzvestaj();
            if (izabrane == null || izabrane.Count == 0) { iz.Problem("Nije izabrana nijedna najava."); return iz; }

            // Najstarija od izabranih kreće prva.
            List<int> najave = izabrane.Distinct().OrderBy(x => x).ToList();
            DateTime prvi = PrviEtd(DateTime.Now);
            var etd = new Dictionary<int, DateTime>();
            // Razmak sat vremena; za više od 12 poslova pola sata, da bi što više ostalo u istom danu.
            int korakMin = KorakMin(najave.Count);
            for (int i = 0; i < najave.Count; i++) etd[najave[i]] = prvi.AddMinutes(i * korakMin);
            int[] n = JobsRepo.PrenesiNajave(DateTime.Today, najave, etd);
            iz.Poslova = n[0];
            iz.Red("Najave prenete u JOBS: " + string.Join(", ", najave) + " (preneto " + n[0] + (n[1] > 0 ? ", preskočeno " + n[1] : "") + ").");

            var kontekst = new Dictionary<DateTime, PlanKontekst>();
            Func<DateTime, PlanKontekst> plan = d =>
            {
                PlanKontekst k;
                if (!kontekst.TryGetValue(d.Date, out k)) { k = PlanRepo.Ucitaj(d.Date.AddDays(-1), d.Date.AddDays(7)); kontekst[d.Date] = k; }
                return k;
            };
            var trase = new Dictionary<DateTime, List<TrasaZaRutu>>();

            // 1–3: početni taskovi, ruta i split, posao po posao.
            foreach (int job in najave)
            {
                iz.Red("");
                iz.Red("JOBS " + job + " · ETD " + etd[job].ToString("dd.MM.yyyy HH:mm"));
                try
                {
                    foreach (string p in JobsRepo.NapraviPocetneTaskove(job)) iz.Red("   " + p);
                }
                catch (Exception ex) { iz.Problem("JOBS " + job + ": početni taskovi – " + ex.Message); continue; }

                foreach (TaskOP t in TaskRepo.ZaNajavu(job, false).OrderBy(x => x.Od ?? DateTime.MaxValue).ToList())
                {
                    try { Ruta(iz, job, t, plan, trase); }
                    catch (Exception ex) { iz.Problem("Task " + t.ID + ": ruta – " + ex.Message); }
                }
                foreach (TaskOP t in TaskRepo.ZaNajavu(job, false).OrderBy(x => x.Od ?? DateTime.MaxValue).ToList())
                {
                    try { Split(iz, job, t.ID, plan); }
                    catch (Exception ex) { iz.Problem("Task " + t.ID + ": split – " + ex.Message); }
                }
            }

            List<TaskOP> taskovi = najave.SelectMany(j => TaskRepo.ZaNajavu(j, false)).Where(t => t.Status != StatusTaska.Storniran)
                .OrderBy(t => t.Od ?? DateTime.MaxValue).ThenBy(t => t.ID).ToList();
            iz.Taskova = taskovi.Count;

            // 4: lokomotive, po vremenu polaska svih taskova (zauzetost prethodnih se vidi).
            iz.Red("");
            iz.Red("LOKOMOTIVE");
            // GPS kao u dijalogu „Lokomotive za task“: pozicije se čitaju jednom, a vezuju za stanicu mreže po tasku.
            List<GpsLokacija> gpsTacke = null;
            Dictionary<int, double[]> koordinate = null;
            try
            {
                gpsTacke = GpsLokomotive.Ucitaj().Where(x => x.ImaPoziciju).Select(x => new GpsLokacija
                {
                    Oznaka = x.Oznaka, Lat = x.Lat.Value, Lon = x.Lon.Value, Vreme = x.Vreme, Brzina = x.Brzina
                }).ToList();
                koordinate = StaniceRepo.Koordinate();
                iz.Red("   GPS: pozicija za " + gpsTacke.Count + " lokomotiva.");
            }
            catch (Exception ex) { iz.Problem("GPS lokomotiva nije pročitan (" + ex.Message + "): lokacija je samo matična, ručna ili kraj prethodnog taska."); }
            foreach (TaskOP t in taskovi)
            {
                try { Lokomotiva(iz, t.ID, plan, gpsTacke, koordinate); }
                catch (Exception ex) { iz.Problem("Task " + t.ID + ": lokomotiva – " + ex.Message); }
            }

            // 5: radna mesta (dopuna po pravilima posle lokomotive).
            iz.Red("");
            iz.Red("RADNA MESTA");
            PravilaOsoblja pravila = null;
            try { pravila = TaskVrsteRepo.Ucitaj(); }
            catch (Exception ex) { iz.Problem("Pravila radnih mesta: " + ex.Message); }
            if (pravila == null) iz.Problem("Nema pravila radnih mesta (skripta OP_054_TaskOsobljeAuto.sql).");
            else
                foreach (TaskOP t in taskovi)
                {
                    try { Mesta(iz, t.ID, pravila); }
                    catch (Exception ex) { iz.Problem("Task " + t.ID + ": radna mesta – " + ex.Message); }
                }

            // 6: radnici (PREDLOZEN).
            iz.Red("");
            iz.Red("RADNICI (zadatak PREDLOZEN, bez slanja)");
            var izbor = new List<IzabranRadnik>();
            foreach (TaskOP t in taskovi)
            {
                try { Radnici(iz, t.ID, izbor); }
                catch (Exception ex) { iz.Problem("Task " + t.ID + ": radnici – " + ex.Message); }
            }
            return iz;
        }

        // ---------- 2. Ruta ----------

        private static void Ruta(TestIzvestaj iz, int job, TaskOP t, Func<DateTime, PlanKontekst> plan, Dictionary<DateTime, List<TrasaZaRutu>> trase)
        {
            if (!t.Otvoren) return;
            if (!TaskPravila.BezRute(t)) { iz.Red("   Task " + t.ID + ": ruta već postoji (" + t.Km.ToString("N1") + " km)."); return; }
            DateTime datum = (t.ETD ?? DateTime.Today).Date;
            PlanKontekst k = plan(datum);
            List<TrasaZaRutu> tr;
            if (!trase.TryGetValue(datum, out tr)) { tr = TraseRepo.IzRedaVoznje(datum); trase[datum] = tr; }
            if (!tr.Any(z => z.ID < 0)) throw new InvalidOperationException("nema uvezenog reda vožnje (DispMain) – rute nemaju trase.");
            List<KombinacijaTrasa> rute = Rute(k, t, datum, tr);
            if (rute.Count == 0) throw new InvalidOperationException("između " + k.Naziv(t.OdID) + " i " + k.Naziv(t.DoID) + " nema pruge.");
            KombinacijaTrasa x = rute.FirstOrDefault(r => r.KmBezTrase == 0) ?? rute[0];
            int rb = rute.IndexOf(x) + 1;
            var stanice = new List<int> { x.Ruta.Deonice[0].OdID };
            stanice.AddRange(x.Ruta.Deonice.Select(d => d.DoID));
            string opis = "Test: ruta " + rb + " od " + rute.Count + " (" + x.Ruta.Km.ToString("N1") + " km, trasa " + x.BrojTrasa
                + (x.KmBezTrase > 0 ? ", bez trase " + x.KmBezTrase.ToString("N1") + " km" : "") + "): " + string.Join(" → ", stanice.Select(s => k.Naziv(s)));
            TaskOP novi = TaskPravila.SaRutom(t, x, opis);
            TaskRepo.PromeniRutu(t, novi);
            JobsRepo.Zapisi(job, "RUTA", "Task " + t.ID + ": " + opis + ".");
            iz.Red("   Task " + t.ID + ": " + opis);
            if (x.KmBezTrase > 0) iz.Problem("Task " + t.ID + ": nijedna ruta nema trase na svim deonicama – izabrana najkraća, bez trase " + x.KmBezTrase.ToString("N1") + " km.");
        }

        // Isti račun kao na ekranu Izbor rute (frmOPIzborRute.Rute): alternative od najkraće, jedna po putanji.
        private static List<KombinacijaTrasa> Rute(PlanKontekst k, TaskOP t, DateTime datum, List<TrasaZaRutu> trase)
        {
            var z = new ZahtevRute { OdID = t.OdID, DoID = t.DoID, DuzinaM = t.DuzinaM, Datum = datum, BrojAlternativa = 3 };
            RuteSaZastojima rez = Rutiranje.IzracunajSaZastojima(k, z);
            Rutiranje.ZadrziRazlicite(k, rez, z, RazlikaRuteKm, NajviseRuta);
            List<KombinacijaTrasa> sve = KombinacijeTrasa.SaZastojima(k, rez, z, trase, t.BrutoT > 0 ? t.BrutoT : (decimal?)null);
            var poPutu = new List<KombinacijaTrasa>();
            var vidjeno = new HashSet<string>();
            foreach (KombinacijaTrasa x in sve)
                if (x.Ruta.Deonice.Count > 0 && vidjeno.Add(string.Join(",", x.Ruta.Deonice.Select(d => d.VezaID)))) poPutu.Add(x);
            return poPutu.OrderBy(x => x.Ruta.Km).ThenBy(x => x.KmBezTrase).ToList();
        }

        // ---------- 3. Split ----------

        private static void Split(TestIzvestaj iz, int job, int taskId, Func<DateTime, PlanKontekst> plan)
        {
            TaskOP t = TaskRepo.Jedan(taskId);
            if (t == null || !t.Otvoren || TaskPravila.BezRute(t)) return;
            PlanKontekst k = plan((t.ETD ?? DateTime.Today).Date);
            Dictionary<int, TrasaZaRutu> podaci = new Dictionary<int, TrasaZaRutu>();
            try { podaci = TraseRepo.ZaTask(t.Stanice.Where(s => s.TrasaID.HasValue).Select(s => s.TrasaID.Value)); }
            catch (Exception) { }
            Func<int, decimal?> masa = id =>
            {
                TrasaZaRutu tr;
                if (podaci.TryGetValue(id, out tr)) return tr.MaxMasaT;
                TrasaOP o = k.Trase.FirstOrDefault(x => x.ID == id);
                return o != null ? o.MaxMasaT : null;
            };
            Func<int, int, bool?> elektro = (a, b) =>
            {
                VezaMreze v = k.Veze.FirstOrDefault(x => (x.A == a && x.B == b) || (x.A == b && x.B == a));
                return v != null ? v.Elektrificirana : null;
            };

            List<int> mesta = PredlogSplita.PromeneElektrifikacije(t, elektro);
            var granice = new List<int> { 0 };
            granice.AddRange(mesta);
            granice.Add(t.Stanice.Count - 1);
            bool brutoSeDeli = t.Najave.Count == 1;
            var brutoPoDelu = new List<List<decimal>>();
            for (int i = 0; i + 1 < granice.Count; i++)
                brutoPoDelu.Add(brutoSeDeli ? PredlogSplita.DeloviBruta(t.BrutoT, PredlogSplita.NajmanjaMasa(t, granice[i], granice[i + 1], masa)) : new List<decimal> { t.BrutoT });
            if (mesta.Count == 0 && brutoPoDelu.All(b => b.Count < 2))
            {
                iz.Red("   Task " + t.ID + ": bez splita (elektrifikacija se ne menja, bruto " + t.BrutoT.ToString("#,##0.#") + " t staje u trase).");
                return;
            }
            List<TaskOP> delovi = PredlogSplita.Podeli(t, mesta, brutoPoDelu, false);
            string vrsta = mesta.Count > 0 ? NastanakTaska.SplitRute : NastanakTaska.SplitBruto;
            List<int> novi = TaskRepo.Zameni(new[] { t }, delovi, vrsta);
            iz.Splitova++;
            string opis = NastanakTaska.Naziv(vrsta) + " taska " + t.ID + " → " + string.Join(", ", novi)
                + (mesta.Count > 0 ? " (elektrifikacija se menja u: " + string.Join(", ", mesta.Select(i => k.Naziv(t.Stanice[i].StanicaID))) + ")" : "")
                + "; bruto delova: " + string.Join(" | ", brutoPoDelu.Select(b => PredlogSplita.Tekst(b))) + " t";
            JobsRepo.Zapisi(job, "TASK", "Test: " + opis + ".");
            iz.Red("   " + opis);
        }

        // ---------- 4. Lokomotive ----------

        private static void Lokomotiva(TestIzvestaj iz, int taskId, Func<DateTime, PlanKontekst> plan, List<GpsLokacija> gpsTacke, Dictionary<int, double[]> koordinate)
        {
            TaskOP t = TaskRepo.Jedan(taskId);
            if (t == null || !t.Otvoren || !t.AktivanPlan) return;
            if (t.Lokomotive.Count > 0) { iz.Red("   Task " + t.ID + ": već ima " + TaskRepo.OpisLokomotiva(t.Lokomotive) + "."); return; }
            if (!t.Od.HasValue) throw new InvalidOperationException("task nema ETD.");
            PlanKontekst k = plan(t.Od.Value.Date);
            List<TaskOP> svi = TaskRepo.ZaPeriod(t.Od.Value.Date.AddDays(-2), t.Od.Value.Date.AddDays(3), false);
            IDictionary<int, GpsLokacija> gps = null;
            if (gpsTacke != null && koordinate != null)
                try { gps = GpsLokacije.Povezi(k.Lokomotive, gpsTacke, koordinate, k.Graf.Rastojanja(t.OdID).Keys); }
                catch (Exception) { gps = null; }
            List<KandidatTaska> ponuda = PonudaLokomotivaTaska.Izracunaj(k, t, svi, gps, DateTime.Now);
            KandidatTaska c = ponuda.FirstOrDefault(x => !x.Zauzeta && x.VucaOdgovara && x.Km.HasValue && x.KasniMin == 0);
            string napomena = null;
            if (c == null)
            {
                c = ponuda.FirstOrDefault(x => !x.Zauzeta && x.VucaOdgovara) ?? ponuda.FirstOrDefault(x => !x.Zauzeta);
                if (c != null)
                    napomena = !c.VucaOdgovara ? "vuča ne odgovara ruti (" + c.NapomenaVuce + ")"
                        : !c.Km.HasValue ? "lokacija lokomotive nije poznata"
                        : "kasni " + c.KasniMin + " min";
            }
            if (c == null) throw new InvalidOperationException("nema slobodne lokomotive u terminu.");
            var nove = new List<TaskLokomotiva> { new TaskLokomotiva { LokomotivaID = c.Lokomotiva.ID, Broj = c.Lokomotiva.Broj, Uloga = TaskLokomotiva.Vucna } };
            List<string> upozorenja = TaskRepo.SacuvajLokomotive(t, nove);
            iz.Lokomotiva++;
            iz.Red("   Task " + t.ID + " (" + k.Naziv(t.OdID) + " – " + k.Naziv(t.DoID) + ", ETD " + t.Od.Value.ToString("dd.MM. HH:mm") + "): vučna " + c.Lokomotiva.Broj
                + " (" + (c.Lokomotiva.Vuca == "E" ? "EL" : c.Lokomotiva.Vuca == "D" ? "DZ" : "?") + ", " + c.Lokacija + ", " + (c.Km.HasValue ? c.Km.Value.ToString("N0") + " km" : "km ?") + ")");
            if (napomena != null) iz.Problem("Task " + t.ID + ": lokomotiva " + c.Lokomotiva.Broj + " – " + napomena + ".");
            foreach (string u in upozorenja ?? new List<string>()) iz.Red("     " + u);
        }

        // ---------- 5. Radna mesta ----------

        private static void Mesta(TestIzvestaj iz, int taskId, PravilaOsoblja pravila)
        {
            TaskOP t = TaskRepo.Jedan(taskId);
            if (t == null || !t.AktivanPlan || (t.Status != StatusTaska.Otvoren && t.Status != StatusTaska.Lansiran)) return;
            string vrsta = RadnaMestaTaska.Vrsta(t, pravila);
            if (vrsta == null) { iz.Problem("Task " + t.ID + ": vrsta taska se ne može predložiti."); return; }
            var preskoceno = new List<string>();
            List<TaskOsoba> nova = RadnaMestaTaska.Predlog(t, vrsta, pravila, preskoceno).Where(x => x.Ukljuceno).Select(x => x.Mesto).ToList();
            if (nova.Count > 0)
            {
                TaskRepo.PopuniOsoblje(t, vrsta, nova);
                iz.Mesta += nova.Count;
            }
            TaskOP posle = TaskRepo.Jedan(taskId) ?? t;
            iz.Red("   Task " + t.ID + " · " + pravila.NazivVrste(vrsta) + ": " + posle.Osoblje.Count + " mesta ("
                + string.Join(", ", posle.Osoblje.GroupBy(o => o.Uloga).Select(g => TaskOsoba.NazivUloge(g.Key) + (g.Count() > 1 ? " ×" + g.Count() : ""))) + ")"
                + (nova.Count > 0 ? ", dodato sada: " + nova.Count : ""));
            foreach (string p in preskoceno) iz.Red("     " + p);
        }

        // ---------- 6. Radnici ----------

        private sealed class IzabranRadnik
        {
            internal int DeSifra;
            internal int PosaoID;
            internal string Uloga;
            internal DateTime Od;
            internal DateTime Do;
            internal int StanicaID;      // gde rad počinje
            internal int KrajStanicaID;  // gde je osoba kad završi (posada voza: krajnja stanica taska)
            internal int TaskID;
        }

        // Posada voza (vozi se sa taskom) završava u krajnjoj stanici; ostali ostaju u stanici radnog mesta.
        private static bool VoziSaTaskom(string uloga)
        {
            return uloga == PonudaOsoblja.UlogaMasinovodja || uloga == PonudaOsoblja.UlogaPomocnik || uloga == PonudaOsoblja.UlogaVozovodja;
        }

        // Ista osoba može na više mesta samo ako između njih stigne (prazna vožnja, parametar BRZINA_PRAZNE_VOZNJE_KMH).
        // PREDLOZEN zadaci se u Ponudi osoblja ne računaju kao zauzetost, pa ovu proveru radi test okruženje.
        private static bool Stize(PlanKontekst k, List<IzabranRadnik> izbor, int deSifra, int stanica, int kraj, DateTime od, DateTime doVreme)
        {
            decimal brzina = k.Parametar("BRZINA_PRAZNE_VOZNJE_KMH", od, null, null, null, 50);
            foreach (IzabranRadnik z in izbor.Where(x => x.DeSifra == deSifra))
            {
                if (z.Od < doVreme && z.Do > od) return false;
                bool posle = z.Do <= od;
                int a = posle ? z.KrajStanicaID : kraj, b = posle ? stanica : z.StanicaID;
                double razmakMin = posle ? (od - z.Do).TotalMinutes : (z.Od - doVreme).TotalMinutes;
                if (a == b) continue;
                decimal km;
                if (!k.Graf.Rastojanja(a).TryGetValue(b, out km)) return false;
                double putMin = brzina > 0 ? (double)(km / brzina * 60) : 0;
                if (putMin > razmakMin) return false;
            }
            return true;
        }

        private static void Radnici(TestIzvestaj iz, int taskId, List<IzabranRadnik> izbor)
        {
            TaskOP t = TaskRepo.Jedan(taskId);
            if (t == null || !t.AktivanPlan || t.Osoblje.Count == 0) return;
            int? posao = t.Najave.Select(n => n.PosaoID).FirstOrDefault(x => x.HasValue);
            if (!posao.HasValue) throw new InvalidOperationException("task nije vezan za posao.");
            DateTime baza = (t.Od ?? DateTime.Today).Date;
            PlanKontekst k = PlanRepo.Ucitaj(baza.AddDays(-1), baza.AddDays(7));
            OsobljeKontekst o = ZadatakRepo.Kontekst(k, baza.AddDays(-1), baza.AddDays(7));
            // Ranije predlozi ovog pokretanja ulaze u ponudu kao zauzetost (samo u memoriji), da bi se videli lokacija i preklapanje.
            foreach (IzabranRadnik z in izbor.Where(x => x.TaskID != taskId))
                o.Zadaci.Add(new ZadatakOsobe
                {
                    DeSifra = z.DeSifra, PosaoID = z.PosaoID, TaskID = z.TaskID, Uloga = z.Uloga, Status = "POSLAT",
                    StanicaID = z.StanicaID, PredajaStanicaID = z.KrajStanicaID, Od = z.Od, Do = z.Do
                });
            List<ZadatakOsobe> postojeci = ZadatakRepo.ZaTask(taskId);

            // Termini kao u Ponudi osoblja za task (frmOPPonudaOsoblja.PripremiTask).
            Func<TerminPosla> osnova = () =>
            {
                var x = new TerminPosla
                {
                    PosaoID = posao.Value, TaskID = taskId, BrojNajave = t.OznakaNajava,
                    Prijem = t.Od ?? baza, Polazak = t.Od ?? baza, Dolazak = t.ETA ?? t.Do ?? baza, Predaja = t.Do ?? baza, PrijemID = t.OdID, PredajaID = t.DoID
                };
                x.Lokomotive.AddRange(t.Lokomotive.Select(l => l.LokomotivaID));
                for (int i = 1; i < t.Stanice.Count; i++) x.DodajDeonicu(t.Stanice[i].PrugaID, t.Stanice[i - 1].StanicaID, t.Stanice[i].StanicaID);
                return x;
            };
            var glavna = new Dictionary<string, TaskOsoba>();
            foreach (TaskOsoba m in t.Osoblje.Where(x => !x.LokomotivaID.HasValue && !PonudaOsoblja.OstaloMesto(x)))
                if (!glavna.ContainsKey(m.Uloga)) glavna[m.Uloga] = m;
            TaskOsoba mas, pri, pre;
            glavna.TryGetValue(PonudaOsoblja.UlogaMasinovodja, out mas);
            glavna.TryGetValue(PonudaOsoblja.UlogaPrijem, out pri);
            glavna.TryGetValue(PonudaOsoblja.UlogaPredaja, out pre);
            TerminPosla tm = osnova(), tp = osnova(), td = osnova();
            tm.Lokomotive.RemoveAll(l => t.Osoblje.Any(x => x.LokomotivaID == l));
            if (mas != null)
            {
                tm.PrijemID = mas.StanicaID; tm.Polazak = mas.Od; tm.Predaja = mas.Do;
                tm.Prijem = pri != null && pri.StanicaID == mas.StanicaID ? pri.Od : mas.Od;
            }
            if (pri != null) { tp.PrijemID = pri.StanicaID; tp.Prijem = pri.Od; tp.Polazak = pri.Do; }
            if (pre != null) { td.PredajaID = pre.StanicaID; td.Dolazak = pre.Od; td.Predaja = pre.Do; td.Prijem = pre.Od; }

            var delovi = new List<string>();
            foreach (TaskOsoba m in t.Osoblje.OrderBy(x => Array.IndexOf(TaskOsoba.Uloge, x.Uloga)).ThenBy(x => x.Od))
            {
                if (postojeci.Any(z => z.TaskOsobljeID == m.ID && (z.Status == "PREDLOZEN" || z.Status == "POSLAT" || z.Status == "PRIHVACEN")))
                {
                    delovi.Add(TaskOsoba.NazivUloge(m.Uloga) + ": već ima zadatak");
                    continue;
                }
                List<KandidatOsoba> lista;
                if (m.LokomotivaID.HasValue) lista = PonudaOsoblja.ZaMasinovodjuLokomotive(o, osnova(), m);
                else if (m == mas) lista = PonudaOsoblja.Masinovodje(o, tm);
                else if (m == pri) lista = PonudaOsoblja.Pregledaci(o, tp, PonudaOsoblja.UlogaPrijem);
                else if (m == pre) lista = PonudaOsoblja.Pregledaci(o, td, PonudaOsoblja.UlogaPredaja);
                else lista = PonudaOsoblja.ZaMesto(o, tm, m.Uloga, m.StanicaID, m.Od, m.Do, m.ID);

                KandidatOsoba c = null;
                DateTime od = m.Od, doVreme = m.Do;
                int kraj = VoziSaTaskom(m.Uloga) ? t.DoID : m.StanicaID;
                foreach (KandidatOsoba x in lista)
                {
                    if (!x.Prolazi || PonudaOsoblja.JePrevoz(x.Uloga)) continue;
                    DateTime xOd = x.TerminOd.HasValue && x.TerminOd.Value < m.Od ? x.TerminOd.Value : m.Od;
                    // Ista osoba ne sme na dva mesta ako između njih ne stigne, ni dva puta u istoj ulozi istog posla (jedinstven indeks zadatka).
                    if (!Stize(k, izbor, x.Osoba.DeSifra, m.StanicaID, kraj, xOd, doVreme)) continue;
                    if (izbor.Any(z => z.DeSifra == x.Osoba.DeSifra && z.PosaoID == posao.Value && z.Uloga == m.Uloga)) continue;
                    c = x;
                    od = xOd;
                    break;
                }
                if (c == null)
                {
                    KandidatOsoba prvi = lista.FirstOrDefault();
                    string razlog = prvi == null ? "Ponuda prazna"
                        : prvi.Ocena != null && prvi.Ocena.StartsWith("Nije na lokaciji") ? "Nije na lokaciji, nema AUTO ni prevoz"
                        : string.IsNullOrEmpty(prvi.Zauzetost) || prvi.Zauzetost == "Slobodan" ? prvi.Ocena : prvi.Zauzetost;
                    int n;
                    iz.RazloziRadnika.TryGetValue(razlog ?? "?", out n);
                    iz.RazloziRadnika[razlog ?? "?"] = n + 1;
                    iz.Problem("Task " + t.ID + ": " + TaskOsoba.NazivUloge(m.Uloga) + " (" + k.Naziv(m.StanicaID) + ", " + m.Od.ToString("dd.MM. HH:mm") + ") – nema kandidata koji prolazi"
                        + (prvi != null ? " (prvi u ponudi: " + prvi.Osoba.Naziv + " – " + prvi.Ocena + (string.IsNullOrEmpty(prvi.Zauzetost) ? "" : ", " + prvi.Zauzetost) + ")" : ", ponuda je prazna") + ".");
                    delovi.Add(TaskOsoba.NazivUloge(m.Uloga) + ": –");
                    continue;
                }
                if (doVreme <= od) { iz.Problem("Task " + t.ID + ": " + TaskOsoba.NazivUloge(m.Uloga) + " – kraj mesta nije posle početka."); continue; }
                UpisiPredlog(posao.Value, t.ID, m, c, od, doVreme);
                izbor.Add(new IzabranRadnik { DeSifra = c.Osoba.DeSifra, PosaoID = posao.Value, Uloga = m.Uloga, Od = od, Do = doVreme, StanicaID = m.StanicaID, KrajStanicaID = kraj, TaskID = t.ID });
                iz.Radnika++;
                delovi.Add(TaskOsoba.NazivUloge(m.Uloga) + ": " + c.Osoba.Naziv + (c.NaPutu ? " (dolazi AUTO-m)" : ""));
            }
            iz.Red("   Task " + t.ID + ": " + string.Join("; ", delovi));
        }

        // Zadatak PREDLOZEN za radno mesto taska: ne šalje se mail, a u Ponudi osoblja se vidi i može poslati ručno.
        private static void UpisiPredlog(int posaoId, int taskId, TaskOsoba m, KandidatOsoba c, DateTime od, DateTime doVreme)
        {
            using (SqlConnection cn = Db.Open())
            using (SqlTransaction tx = cn.BeginTransaction())
            {
                try
                {
                    Db.Lock(cn, tx, "OP_Osoba_" + c.Osoba.DeSifra);
                    using (var cmd = Db.Command(cn, tx,
                        "INSERT planiranje.OP_Zadatak (PosaoID, TaskID, TaskOsobljeID, DeSifra, Uloga, StanicaID, Od, Do, Status, NapomenaZaOsobu) " +
                        "VALUES (@p, @t, @to, @d, @u, @s, @od, @do, N'PREDLOZEN', @n)",
                        "@p", posaoId, "@t", taskId, "@to", m.ID, "@d", c.Osoba.DeSifra, "@u", m.Uloga, "@s", m.StanicaID, "@od", od, "@do", doVreme,
                        "@n", (object)(c.Napomena ?? m.Napomena)))
                        cmd.ExecuteNonQuery();
                    DogadjajRepo.Upisi(cn, tx, posaoId, "ZADATAK_PREDLOZEN", "Task " + taskId + ": test okruženje je predložilo " + c.Osoba.Naziv + " (" + TaskOsoba.NazivUloge(m.Uloga) + ").");
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }
    }
}
```

## 6. Diff izmenjenih fajlova (prema c451320)

```diff
diff --git a/Saobracaj/Planiranje/Forme/frmOPJobs.NoviIzgled.cs b/Saobracaj/Planiranje/Forme/frmOPJobs.NoviIzgled.cs
index 46a37ae..1082dff 100644
--- a/Saobracaj/Planiranje/Forme/frmOPJobs.NoviIzgled.cs
+++ b/Saobracaj/Planiranje/Forme/frmOPJobs.NoviIzgled.cs
@@ -103,7 +103,8 @@ namespace Saobracaj.Planiranje.Forme
                 EkranOP.Dugme("LOG", (s, e) => PrikaziLog()),
                 EkranOP.Dugme("Taskovi", (s, e) => OtvoriTaskove()),
                 EkranOP.Dugme("Prenesi najave u JOBS (privremeno)", (s, e) => { var _ = PrenesiNajave(); }),
-                EkranOP.Dugme("Test: 5 poslova iz najava", (s, e) => { var _ = TestOkruzenjeNapravi(); }),
+                EkranOP.Dugme("Test: izbor najava", (s, e) => { var _ = TestOkruzenjeNapravi(); }),
+                EkranOP.Dugme("Test: obriši JOBS i taskove", (s, e) => { var _ = TestOkruzenjeObrisi(); }),
                 lblStanje);
             chkSvi.CheckedChanged += (s, e) => { var _ = Osvezi(); };
             // Redosled stavki prati FilterJobsTaskova.
diff --git a/Saobracaj/Planiranje/Forme/frmOPJobs.cs b/Saobracaj/Planiranje/Forme/frmOPJobs.cs
index a37f94e..b582e8e 100644
--- a/Saobracaj/Planiranje/Forme/frmOPJobs.cs
+++ b/Saobracaj/Planiranje/Forme/frmOPJobs.cs
@@ -441,22 +441,39 @@ namespace Saobracaj.Planiranje.Forme
             });
         }
 
-        // Test okruženje (korak 2, posle SQL OP_990_Test_Brisanje.sql): 5 poslednjih popunjenih najava u JOBS sa današnjim ETD-om,
-        // pa automatski ruta, split, lokomotive, radna mesta i predlog radnika (PREDLOZEN, bez slanja mailova).
+        // Test okruženje: korisnik bira aktuelne najave (bez ograničenja broja); izabrane idu u JOBS sa današnjim ETD-om,
+        // pa automatski ruta, split, lokomotive, radna mesta i predlog radnika (PREDLOZEN, bez slanja mailova). Najave se ne menjaju.
         private async Task TestOkruzenjeNapravi()
         {
-            int broj = TestOkruzenje.PodrazumevanoPoslova;
-            if (!EkranOP.Potvrdi(this, "TEST OKRUŽENJE\n\nPrenose se " + broj + " poslednjih popunjenih najava koje nisu u JOBS-u, sa ETD-om od "
-                + TestOkruzenje.PrviEtd(DateTime.Now).ToString("dd.MM.yyyy HH:mm") + " (svaki sledeći posao sat kasnije).\n"
-                + "Za svaki posao se automatski biraju ruta, split, lokomotive, radna mesta i radnici (zadatak PREDLOŽEN, mail se ne šalje).\n\n"
-                + "Pre toga treba pokrenuti OP_990_Test_Brisanje.sql. Nastaviti?")) return;
-            await EkranOP.Ucitaj(this, () => TestOkruzenje.Napravi(broj), iz =>
+            List<int> izabrane;
+            using (var dlg = new DijalogTestNajave())
+            {
+                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Izabrane == null) return;
+                izabrane = dlg.Izabrane;
+            }
+            await EkranOP.Ucitaj(this, () => TestOkruzenje.NapraviZa(izabrane), iz =>
             {
                 PrikaziTekst("Test okruženje – izveštaj", iz.Tekst());
                 var _ = Osvezi();
             });
         }
 
+        // Test okruženje: briše SVE JOBS-ove i taskove sa vezama (lokomotive, radna mesta, zadaci, rute, događaji, LOG JOBS-a).
+        // Najave (dbo.Najava), šifarnici, osoblje i lokomotive ostaju. Može da se pušta koliko god puta.
+        private async Task TestOkruzenjeObrisi()
+        {
+            string stanje;
+            try { stanje = TestOkruzenje.StanjeZaBrisanje(); }
+            catch (Exception ex) { EkranOP.Greska(this, ex); return; }
+            if (!EkranOP.Potvrdi(this, "TEST OKRUŽENJE – BRISANJE\n\nBrišu se SVI JOBS-ovi i taskovi sa vezama:\n" + stanje
+                + "\n\nNajave, šifarnici, osoblje i lokomotive ostaju. Brisanje se ne može vratiti (kopiju pravi samo skripta OP_990).\n\nObrisati?")) return;
+            await EkranOP.Ucitaj(this, () => TestOkruzenje.ObrisiSve(), poruka =>
+            {
+                EkranOP.Poruka(this, poruka);
+                var _ = Osvezi();
+            });
+        }
+
         private void PrikaziTekst(string naslov, string tekst)
         {
             using (var f = new Form { Text = naslov, StartPosition = FormStartPosition.CenterParent, Width = 1100, Height = 750, ShowInTaskbar = false })
diff --git a/Saobracaj/Planiranje/Podaci/JobsRepo.cs b/Saobracaj/Planiranje/Podaci/JobsRepo.cs
index d96a4d1..eae7293 100644
--- a/Saobracaj/Planiranje/Podaci/JobsRepo.cs
+++ b/Saobracaj/Planiranje/Podaci/JobsRepo.cs
@@ -432,6 +432,43 @@ namespace Saobracaj.Planiranje.Podaci
 
         private const string NijePreneta = "NOT EXISTS (SELECT 1 FROM planiranje.OP_Jobs j WHERE j.ID = n.ID OR j.IzvornaNajavaID = n.ID)";
 
+        // Test okruženje: aktuelne najave koje nisu u JOBS-u (uneta ili predviđena u periodu), sa merodavnim stanicama i oznakama
+        // šta nedostaje za prenos (Nedostaje prazno = najava je popunjena i može da se izabere).
+        internal static DataTable AktuelneNajave(DateTime od, DateTime doDatuma)
+        {
+            DataTable t;
+            using (var c = Db.Open())
+                t = Db.Table(c, null,
+                    "SELECT x.ID, n.BrojNajave, RTRIM(a.Opis) AS Otpravna, RTRIM(b.Opis) AS Uputna, " +
+                    "CASE WHEN n.PredvidjenoPrimanje < '19500101' THEN NULL ELSE n.PredvidjenoPrimanje END AS Predvidjeno, " +
+                    "n.Tezina AS Bruto, n.BrojKola, RTRIM(p.PaNaziv) AS Platilac, x.S1, x.S3, n.RobaNHM, n.Platilac AS PlatilacID, " +
+                    "CASE WHEN EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.IzvorniID = x.S1) THEN 1 ELSE 0 END AS ImaS1, " +
+                    "CASE WHEN EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.IzvorniID = x.S3) THEN 1 ELSE 0 END AS ImaS3 " +
+                    "FROM (" + MerodavneNajave + "WHERE ((n.PredvidjenoPrimanje >= @od AND n.PredvidjenoPrimanje < @do) OR (n.DatumUnosa >= @od AND n.DatumUnosa < @do)) AND " + NijePreneta + ") x " +
+                    "JOIN dbo.Najava n ON n.ID = x.ID " +
+                    "LEFT JOIN dbo.Partnerji p ON p.PaSifra = n.Platilac " +
+                    "LEFT JOIN dbo.stanice a ON a.ID = x.S1 LEFT JOIN dbo.stanice b ON b.ID = x.S3 " +
+                    "ORDER BY x.ID DESC",
+                    "@od", od.Date, "@do", doDatuma.Date.AddDays(1));
+            t.Columns.Add("Nedostaje", typeof(string));
+            foreach (DataRow r in t.Rows)
+            {
+                var fali = new List<string>();
+                int s1 = r.IsNull("S1") ? 0 : Convert.ToInt32(r["S1"]), s3 = r.IsNull("S3") ? 0 : Convert.ToInt32(r["S3"]);
+                if (s1 <= 0 || s3 <= 0) fali.Add("stanica");
+                else if (s1 == s3) fali.Add("ista otpravna i uputna");
+                else if (Convert.ToInt32(r["ImaS1"]) == 0 || Convert.ToInt32(r["ImaS3"]) == 0) fali.Add("stanica nije u planiranju");
+                if (r.IsNull("Predvidjeno")) fali.Add("predviđeno primanje");
+                if (r.IsNull("Bruto") || Convert.ToDecimal(r["Bruto"]) <= 0) fali.Add("bruto");
+                if (r.IsNull("BrojKola") || Convert.ToInt32(r["BrojKola"]) <= 0) fali.Add("broj kola");
+                if (r.IsNull("RobaNHM") || Convert.ToInt32(r["RobaNHM"]) == 0) fali.Add("NHM");
+                if (r.IsNull("PlatilacID") || Convert.ToInt32(r["PlatilacID"]) == 0) fali.Add("platilac");
+                r["Nedostaje"] = string.Join(", ", fali);
+            }
+            foreach (string k in new[] { "S1", "S3", "RobaNHM", "PlatilacID", "ImaS1", "ImaS3" }) t.Columns.Remove(k);
+            return t;
+        }
+
         // Test okruženje: poslednje (po broju) popunjene najave koje još nisu u JOBS-u – relacija sa dve različite stanice
         // koje postoje u planiranju, predviđeno primanje, bruto, broj kola, roba (NHM) i platilac.
         internal static List<int> PoslednjePopunjeneNajave(int broj)
diff --git a/Saobracaj/Saobracaj.csproj b/Saobracaj/Saobracaj.csproj
index ba6e7a0..902bed5 100644
--- a/Saobracaj/Saobracaj.csproj
+++ b/Saobracaj/Saobracaj.csproj
@@ -2460,6 +2460,9 @@
     <Compile Include="Planiranje\Modeli\PonudaStavka.cs" />
     <Compile Include="Planiranje\Podaci\JobsRepo.cs" />
     <Compile Include="Planiranje\Podaci\TestOkruzenje.cs" />
+    <Compile Include="Planiranje\Forme\DijalogTestNajave.cs">
+      <SubType>Form</SubType>
+    </Compile>
     <Compile Include="Planiranje\Forme\frmOPJobs.cs">
       <SubType>Form</SubType>
     </Compile>
```
