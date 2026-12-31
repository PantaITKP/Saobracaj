using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // JOBS (Zadatak 14): posao koji zamenjuje najavu. Po čuvanju se za svaki pravac pravi posao i početni task (bez rute);
    // ruta i trase se biraju na tasku (Izbor rute), pa delovi posle splita mogu imati različite rute.
    public partial class frmOPJobs : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPJobs";
        public bool Pravo { get; }

        private readonly UredjivacReda poljaOpste = new UredjivacReda("Opšti podaci");
        private readonly UredjivacReda poljaRelacija = new UredjivacReda("Relacija");
        private readonly UredjivacReda poljaRoba1 = new UredjivacReda("Podaci o robi · pravac 1");
        private readonly UredjivacReda poljaRoba2 = new UredjivacReda("Podaci o robi · pravac 2");
        // Syncfusion tabela sa Excel filterom (kao TerminalPriv u SaobracajMTA); ključ reda je šifra posla.
        private readonly TabelaSaFilterom tabelaJobs = new TabelaSaFilterom("Sifra");
        private readonly DataGridView tabTaskovi = EkranOP.NovaTabela();
        private readonly CheckBox chkSvi = new CheckBox { Text = "Svi JOBS" };
        private readonly ComboBox cboTaskovi = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Label lblStanje = new Label();
        private readonly Label lblTaskovi = new Label { Text = "Izaberite posao." };

        private bool punjenje;
        private Dictionary<int, string> naziviStanica = new Dictionary<int, string>();
        private DataTable stavkePonude;     // PonudeRepo.StavkeZaJob
        private int? stavkaZaNovi;          // „Napravi Job iz stavke“ na ekranu Ponude
        private int? vezanaStavka;          // stavka ponude prikazanog posla, kako je pročitana iz baze
        private int? posaoZaPrikaz;         // Dashboard, dvoklik na posao: prikazuje se posle učitavanja šifarnika
        private bool arhiva;                // JOBS arhiva: lista samo predatih i otkazanih (kao Najave arhiva)

        public frmOPJobs()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        // Kartica Jobs na ekranu Transport: lista odmah filtrirana po taskovima.
        internal frmOPJobs(FilterJobsTaskova taskovi) : this()
        {
            cboTaskovi.SelectedIndex = (int)taskovi;
        }

        // Ekran Ponude, „Napravi Job iz stavke“: nov posao sa unapred izabranom stavkom ponude.
        internal frmOPJobs(int ponudaStavkaId) : this()
        {
            stavkaZaNovi = ponudaStavkaId;
        }

        // Dashboard, dvoklik na posao: ekran otvoren i postavljen na taj posao.
        internal static frmOPJobs ZaPosao(int id)
        {
            return new frmOPJobs { posaoZaPrikaz = id };
        }

        // Priprema / Najave, „JOBS arhiva“: isti ekran, lista samo predatih i otkazanih poslova (kao Najave arhiva).
        internal static frmOPJobs Arhiva()
        {
            var f = new frmOPJobs { arhiva = true, Text = "JOBS arhiva" };
            f.chkSvi.Visible = false;
            return f;
        }

        private FilterJobsTaskova FilterTaskova => cboTaskovi.SelectedIndex < 0 ? FilterJobsTaskova.Svi : (FilterJobsTaskova)cboTaskovi.SelectedIndex;

        private IEnumerable<UredjivacReda> SvaPolja { get { return new[] { poljaOpste, poljaRelacija, poljaRoba1, poljaRoba2 }; } }

        private async Task UcitajSifarnike()
        {
            await EkranOP.Ucitaj(this, () => new { S = JobsRepo.Sifarnici(), N = JobsRepo.NaziviStanica(), P = PonudeRepo.StavkeZaJob() }, d =>
            {
                naziviStanica = d.N;
                stavkePonude = d.P;
                poljaOpste.IzvorIzbora("PlatilacID", d.S.Partneri, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("PonPPonZap", JobsRepo.StavkePonudeErp(null, null), "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("OrganizatorID", d.S.Partneri, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("TipPrevozaID", d.S.TipoviPrevoza, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("OtpravnaID", d.S.Stanice, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("UputnaID", d.S.Stanice, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("Status", d.S.Statusi, "Naziv", "ID", false);
                poljaRelacija.IzvorIzbora("PreuzimaOdID", d.S.Prevoznici, "Naziv", "ID", true);
                poljaRelacija.IzvorIzbora("PredajeOperateruID", d.S.Partneri, "Naziv", "ID", true);
                poljaRelacija.IzvorIzbora("Stanica1ID", d.S.Stanice, "Naziv", "ID", true);
                poljaRelacija.IzvorIzbora("Stanica2ID", d.S.Stanice, "Naziv", "ID", true);
                poljaRelacija.IzvorIzbora("Stanica3ID", d.S.Stanice, "Naziv", "ID", true);
                poljaRoba1.IzvorIzbora("NHM1", d.S.NHM, "Naziv", "ID", true);
                poljaRoba2.IzvorIzbora("NHM2", d.S.NHM, "Naziv", "ID", true);
                poljaRoba1.IzvorIzbora("SerijaKola1", d.S.SerijeKola, "Naziv", "ID", true);
                poljaRoba2.IzvorIzbora("SerijaKola2", d.S.SerijeKola, "Naziv", "ID", true);
                Novi();
                if (d.S.Upozorenje != null) EkranOP.Poruka(this, d.S.Upozorenje);
                if (stavkaZaNovi.HasValue)
                {
                    // „Napravi Job“ sa ekrana Ponude: polja iz stavke, a veza sa stavkom (OP_PonudaJob) se čuva uz posao.
                    if (PrimeniStavku(stavkaZaNovi)) vezanaStavka = stavkaZaNovi;
                    else EkranOP.Poruka(this, "Stavka ponude se ne nudi za Job: ponuda nije spremna ili upisana, ili stavka čeka artikal.");
                    stavkaZaNovi = null;
                }
                int? posao = posaoZaPrikaz;
                posaoZaPrikaz = null;
                var _ = posao.HasValue ? PrikaziPosao(posao.Value) : Osvezi();
            });
        }

        private async Task PrikaziPosao(int id)
        {
            await Osvezi(id);
            await Prikazi(id);
        }

        // Stavka ponude popunjava platioca, stanice (preko veze sa dbo.stanice), NHM i bruto; korisnik ih posle može promeniti.
        // Bruto ide u pravac koji je pun; prazan pravac ostaje bez robe.
        // Vraća false kad stavka nije među onima koje se nude za Job.
        private bool PrimeniStavku(int? id)
        {
            if (!id.HasValue || stavkePonude == null || !stavkePonude.Columns.Contains("PonudaID")) return false;
            DataRow r = stavkePonude.Rows.Cast<DataRow>().FirstOrDefault(x => Convert.ToInt32(x["ID"]) == id.Value);
            if (r == null) return false;
            Func<string, int?> ceo = k => r.IsNull(k) ? (int?)null : Convert.ToInt32(r[k]);
            bool dvaPravca = !r.IsNull("Stanica2");
            var bez = new List<string>();
            if (!ceo("Stanica1Largo").HasValue) bez.Add(Convert.ToString(r["Stanica1"]));
            if (dvaPravca && !ceo("Stanica2Largo").HasValue) bez.Add(Convert.ToString(r["Stanica2"]));
            if (!ceo("Stanica3Largo").HasValue) bez.Add(Convert.ToString(r["Stanica3"]));
            poljaOpste.IzaberiID("PlatilacID", ceo("PlatilacID"));
            poljaRelacija.IzaberiID("Stanica1ID", ceo("Stanica1Largo"));
            poljaRelacija.IzaberiID("Stanica2ID", dvaPravca ? ceo("Stanica2Largo") : null);
            poljaRelacija.IzaberiID("Stanica3ID", ceo("Stanica3Largo"));
            OmoguciPravac2();
            bool puno1 = r.IsNull("Pravac1Puno") || Convert.ToBoolean(r["Pravac1Puno"]);
            bool puno2 = dvaPravca && !r.IsNull("Pravac2Puno") && Convert.ToBoolean(r["Pravac2Puno"]);
            string masa = Convert.ToString(r["MasaT"]);
            poljaRoba1.IzaberiID("NHM1", puno1 ? ceo("NHMID") : null);
            poljaRoba1.Polje("Bruto1").Text = puno1 ? masa : "";
            poljaRoba2.IzaberiID("NHM2", puno2 ? ceo("NHMID") : null);
            poljaRoba2.Polje("Bruto2").Text = puno2 ? masa : "";
            var poruke = new List<string>();
            if (bez.Count > 0) poruke.Add("Stanica " + string.Join(", ", bez) + " iz ponude nije povezana sa šifarnikom stanica (dbo.stanice), pa nije popunjena. Povežite je na ekranu Registar ili je izaberite ručno.");
            if (!r.IsNull("NHM") && r.IsNull("NHMID")) poruke.Add("NHM " + r["NHM"] + " iz ponude nije u šifarniku NHM, pa nije popunjen.");
            if (poruke.Count > 0) EkranOP.Poruka(this, string.Join(Environment.NewLine, poruke));
            PlatilacPromenjen();
            return true;
        }

        // Platilac za koga je učitana lista stavki ponude (ERP); druga vrednost u polju Platilac znači novu listu.
        private int? platilacStavki;

        private void PlatilacPromenjen()
        {
            int? pl = poljaOpste.IzabranID("PlatilacID");
            if (pl == platilacStavki) return;
            var _ = UcitajStavkeErp(pl, null);
        }

        // Stavke ponuda platioca (dbo.Ponudba / PonudbaPostav); bez platioca lista je prazna. zap: stavka koja ostaje izabrana.
        private async Task UcitajStavkeErp(int? platilac, int? zap)
        {
            platilacStavki = platilac;
            poljaOpste.IzvorIzbora("PonPPonZap", JobsRepo.StavkePonudeErp(null, null), "Naziv", "ID", true);
            if (!platilac.HasValue) return;
            await EkranOP.Ucitaj(this, () => JobsRepo.StavkePonudeErp(platilac, zap), t =>
            {
                // Odgovor za platioca koji je u međuvremenu promenjen se odbacuje.
                if (platilacStavki != platilac) return;
                poljaOpste.IzvorIzbora("PonPPonZap", t, "Naziv", "ID", true);
                poljaOpste.IzaberiID("PonPPonZap", zap);
            });
        }

        // Upozorenje, ne zabrana (pitanje 6 specifikacije ponuda): bruto posla veći od mase u stavci ponude.
        private bool ProveriMasuPonude(JobOP j)
        {
            if (!j.PonudaStavkaID.HasValue || stavkePonude == null || !stavkePonude.Columns.Contains("MasaT")) return true;
            DataRow r = stavkePonude.Rows.Cast<DataRow>().FirstOrDefault(x => Convert.ToInt32(x["ID"]) == j.PonudaStavkaID.Value);
            if (r == null) return true;
            decimal masa = Convert.ToDecimal(r["MasaT"]);
            decimal bruto = Math.Max(j.Roba1.Bruto ?? 0, j.Stanica2ID.HasValue ? j.Roba2.Bruto ?? 0 : 0);
            return bruto <= masa || EkranOP.Potvrdi(this, "Bruto je veći od mase u stavci ponude (" + bruto.ToString("0.###") + " t, a u ponudi " + masa.ToString("0.###") + " t). Sačuvati ipak?");
        }

        private async Task Osvezi(int? izaberi = null)
        {
            bool svi = chkSvi.Checked, arh = arhiva;
            FilterJobsTaskova taskovi = FilterTaskova;
            int? trenutni = izaberi ?? poljaOpste.ID;
            // Platilac se filtrira u tabeli (Excel filter kolone Platilac) ili dugmetom „Filtriraj po platiocu“.
            int? platilac = filterPlatilac;
            string opisPlatioca = OpisFilteraPlatioca;
            await EkranOP.Ucitaj(this, () => JobsRepo.Lista(svi, platilac, taskovi, arh), t =>
            {
                tabelaJobs.Prikazi(t, trenutni);
                lblStanje.Text = "Poslova: " + t.Rows.Count + (arh ? " (arhiva: predati i otkazani)" : svi ? " (svi)" : " (bez predatih)")
                    + (taskovi == FilterJobsTaskova.BezTaskova ? " · bez taskova" : taskovi == FilterJobsTaskova.SaTaskovima ? " · sa taskovima" : "")
                    + opisPlatioca;
            });
        }

        private async Task Prikazi(int id)
        {
            await EkranOP.Ucitaj(this, () =>
            {
                DataRow red = JobsRepo.Jedan(id);
                // Stavke ponuda platioca posla, sa već izabranom stavkom (i kad postoji novija ista).
                Func<string, int?> ceo = k => red == null || !red.Table.Columns.Contains(k) || red.IsNull(k) ? (int?)null : Convert.ToInt32(red[k]);
                int? pl = ceo("PlatilacID");
                return new { Red = red, Taskovi = TaskRepo.ZaNajavu(id, false), Pravci = JobsRepo.Pravci(id), Platilac = pl, Stavke = JobsRepo.StavkePonudeErp(pl, ceo("PonPPonZap")) };
            }, d =>
            {
                if (d.Red == null) { EkranOP.Poruka(this, "Posao " + id + " više ne postoji."); return; }
                // Lista pre popunjavanja polja, da bi sačuvana stavka bila izabrana.
                platilacStavki = d.Platilac;
                poljaOpste.IzvorIzbora("PonPPonZap", d.Stavke, "Naziv", "ID", true);
                ObezbediSeriju(poljaRoba1, "SerijaKola1", d.Red);
                ObezbediSeriju(poljaRoba2, "SerijaKola2", d.Red);
                foreach (UredjivacReda p in SvaPolja) p.Popuni(d.Red);
                vezanaStavka = d.Red.Table.Columns.Contains("PonudaStavkaID") && !d.Red.IsNull("PonudaStavkaID") ? Convert.ToInt32(d.Red["PonudaStavkaID"]) : (int?)null;
                PrikaziTaskove(id, d.Taskovi, d.Pravci);
                OmoguciPravac2();
            });
        }

        private void PrikaziTaskove(int id, List<TaskOP> taskovi, DataTable pravci)
        {
            Dictionary<int, int> pravacPosla = pravci.Rows.Cast<DataRow>().ToDictionary(r => Convert.ToInt32(r["ID"]), r => Convert.ToInt32(r["RBDeonice"]));
            var t = new DataTable();
            t.Columns.Add("Pravac", typeof(int));
            t.Columns.Add(KolonaAktivan, typeof(bool));
            foreach (string k in new[] { "Redosled", "Task", "Od", "Do", "Km", "Bruto t", "ETD", "ETA", "Kašnjenje", "Status", "Lokomotive" }) t.Columns.Add(k);
            Func<int, string> naziv = s => { string n; return naziviStanica.TryGetValue(s, out n) ? n : s.ToString(); };
            prikazaniTaskovi = taskovi.ToDictionary(x => x.ID);
            foreach (var x in taskovi.SelectMany(tk => tk.Najave.Where(n => n.NajavaID == id).Select(n => new { T = tk, N = n }))
                .OrderBy(x => x.N.PosaoID.HasValue && pravacPosla.ContainsKey(x.N.PosaoID.Value) ? pravacPosla[x.N.PosaoID.Value] : 9)
                .ThenBy(x => x.N.KmOd).ThenBy(x => x.N.RBDela))
                t.Rows.Add(x.N.PosaoID.HasValue && pravacPosla.ContainsKey(x.N.PosaoID.Value) ? (object)pravacPosla[x.N.PosaoID.Value] : DBNull.Value, x.T.AktivanPlan,
                    TaskPravila.Redosled(x.N.DeoRute, x.N.DelovaBruto, x.N.RBDela), x.T.ID, naziv(x.T.OdID), naziv(x.T.DoID),
                    x.T.Km.ToString("#,##0.0"), x.T.BrutoT.ToString("#,##0.#"), Vreme(x.T.ETD), Vreme(x.T.ETA), x.T.KasnjenjeMin > 0 ? "+" + x.T.KasnjenjeMin + " min" : "", StatusTaska.Naziv(x.T.Status), TaskRepo.OpisLokomotiva(x.T.Lokomotive));
            tabTaskovi.DataSource = t;
            lblTaskovi.Text = "Posao " + id + " · pravaca: " + pravci.Rows.Count + " · taskova: " + taskovi.Count;
        }

        private static string Vreme(DateTime? v)
        {
            return v.HasValue ? v.Value.ToString("dd.MM. HH:mm") : "";
        }

        private void Novi()
        {
            foreach (UredjivacReda p in SvaPolja) p.Isprazni();
            vezanaStavka = null;
            platilacStavki = null;
            poljaOpste.IzvorIzbora("PonPPonZap", JobsRepo.StavkePonudeErp(null, null), "Naziv", "ID", true);
            poljaOpste.IzaberiID("Status", 1);
            tabTaskovi.DataSource = null;
            lblTaskovi.Text = "Nov posao: taskovi se prave posle čuvanja.";
            OmoguciPravac2();
        }

        // Roba drugog pravca se unosi samo kad postoji stanica istovara (2).
        private void OmoguciPravac2()
        {
            bool ima = poljaRelacija.IzabranID("Stanica2ID").HasValue;
            foreach (string k in new[] { "NHM2", "Bruto2", "BrojKola2", "SerijaKola2", "Duzina2", "Neto2", "RIDBroj2", "OMBroj2" }) poljaRoba2.Omoguci(k, ima);
        }

        private static int? CeoIliNull(UredjivacReda u, string kolona, string natpis)
        {
            decimal? v = u.DecimalIliNull(kolona, natpis);
            if (!v.HasValue) return null;
            if (v.Value != Math.Truncate(v.Value)) throw new FormatException("Polje „" + natpis + "“ mora biti ceo broj.");
            return (int)v.Value;
        }

        // Serija koje nema u dbo.VagoniSerije (stara najava, ugašena serija) dodaje se u listu, da se čuvanjem ne izgubi.
        private static void ObezbediSeriju(UredjivacReda u, string kolona, DataRow red)
        {
            if (!red.Table.Columns.Contains(kolona) || red.IsNull(kolona)) return;
            string s = Convert.ToString(red[kolona]).Trim();
            var t = ((ComboBox)u.Polje(kolona)).DataSource as DataTable;
            if (s.Length == 0 || t == null || t.Rows.Cast<DataRow>().Any(r => string.Equals(Convert.ToString(r["ID"]).Trim(), s, StringComparison.OrdinalIgnoreCase))) return;
            t.Rows.Add(s, s);
        }

        private static string Serija(UredjivacReda u, string kolona)
        {
            string s = ((ComboBox)u.Polje(kolona)).SelectedValue as string;
            return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        }

        private RobaPravca Roba(UredjivacReda u, int i)
        {
            return new RobaPravca
            {
                NHM = u.IzabranID("NHM" + i),
                Bruto = u.DecimalIliNull("Bruto" + i, "Bruto " + i),
                BrojKola = CeoIliNull(u, "BrojKola" + i, "Broj kola " + i),
                SerijaKola = Serija(u, "SerijaKola" + i),
                Duzina = u.DecimalIliNull("Duzina" + i, "Dužina " + i),
                Neto = u.DecimalIliNull("Neto" + i, "Neto težina " + i),
                RIDBroj = u.TekstIliNull("RIDBroj" + i),
                OMBroj = u.TekstIliNull("OMBroj" + i)
            };
        }

        private JobOP IzPolja()
        {
            return new JobOP
            {
                ID = poljaOpste.ID ?? 0,
                RowVer = poljaOpste.RowVer,
                PlatilacID = poljaOpste.IzabranID("PlatilacID"),
                OrganizatorID = poljaOpste.IzabranID("OrganizatorID"),
                TipPrevozaID = poljaOpste.IzabranID("TipPrevozaID"),
                OtpravnaID = poljaOpste.IzabranID("OtpravnaID"),
                UputnaID = poljaOpste.IzabranID("UputnaID"),
                Status = poljaOpste.IzabranID("Status") ?? 1,
                Napomena = poljaOpste.TekstIliNull("Napomena"),
                PreuzimaOdID = poljaRelacija.IzabranID("PreuzimaOdID"),
                PredajeOperateruID = poljaRelacija.IzabranID("PredajeOperateruID"),
                Stanica1ID = poljaRelacija.IzabranID("Stanica1ID") ?? 0,
                Stanica2ID = poljaRelacija.IzabranID("Stanica2ID"),
                Stanica3ID = poljaRelacija.IzabranID("Stanica3ID") ?? 0,
                ETD = poljaRelacija.DatumIliNull("ETD"),
                Roba1 = Roba(poljaRoba1, 1),
                Roba2 = Roba(poljaRoba2, 2),
                // Stara veza sa ekranom Ponude se ne bira na ekranu: ostaje kakva je pročitana (ili iz „Napravi Job“).
                PonudaStavkaID = vezanaStavka,
                PonPPonZap = poljaOpste.IzabranID("PonPPonZap")
            };
        }

        private async Task Sacuvaj()
        {
            JobOP j;
            try { j = IzPolja(); }
            catch (Exception ex) { EkranOP.Greska(this, ex); return; }
            if (!j.ETD.HasValue && !EkranOP.Potvrdi(this, "Posao nema ETD, pa se taskovi ne mogu napraviti. Sačuvati ipak?")) return;
            if (!ProveriMasuPonude(j)) return;
            var napomene = new List<string>();
            await EkranOP.Ucitaj(this, () =>
            {
                int id = JobsRepo.Sacuvaj(j, napomene);
                // Po jedan početni task za svaki pravac bez taska; ruta i trase se biraju na tasku (Izbor rute).
                List<string> taskovi = j.ETD.HasValue ? JobsRepo.NapraviPocetneTaskove(id) : new List<string>();
                return new { Id = id, Taskovi = taskovi };
            }, d =>
            {
                var _ = Osvezi(d.Id);
                var __ = Prikazi(d.Id);
                EkranOP.Poruka(this, "Posao " + d.Id + " je sačuvan." + (napomene.Count > 0 ? "\n\n" + string.Join("\n", napomene) : "")
                    + (d.Taskovi.Count > 0 ? "\n\n" + string.Join("\n", d.Taskovi) + "\n\nRuta i trase: dvoklik na task u tabeli taskova (ili desni klik na posao → Izaberi rutu)." : ""));
            });
        }

        // Izbor rute je na tasku: task izabran u tabeli taskova, a kad pravac ima jedan otvoren task, taj.
        // Posao bez taskova (stari JOBS, prenete najave) prvo dobija početne taskove.
        private async Task IzaberiRutu(bool izTabeleTaskova = false)
        {
            int? id = izTabeleTaskova ? poljaOpste.ID : tabelaJobs.Izabran ?? poljaOpste.ID;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao u tabeli."); return; }
            if (id != poljaOpste.ID) { await Prikazi(id.Value); if (id != poljaOpste.ID) return; }
            List<TaskOP> otvoreni = prikazaniTaskovi.Values.Where(t => t.Otvoren).ToList();
            TaskOP izabran = null;
            DataRow red = EkranOP.Izabran(tabTaskovi);
            if (red != null) prikazaniTaskovi.TryGetValue(Convert.ToInt32(red["Task"]), out izabran);
            TaskOP task = izTabeleTaskova || otvoreni.Count != 1 ? izabran : otvoreni[0];
            if (task == null && prikazaniTaskovi.Count == 0)
            {
                if (!EkranOP.Potvrdi(this, "Posao " + id + " nema taskove. Napraviti početne taskove (po jedan za svaki pravac), pa izabrati rutu?")) return;
                List<string> poruke = null;
                await EkranOP.Ucitaj(this, () => JobsRepo.NapraviPocetneTaskove(id.Value), p => poruke = p);
                if (poruke == null) return;
                await Prikazi(id.Value);
                var _ = Osvezi(id);
                otvoreni = prikazaniTaskovi.Values.Where(t => t.Otvoren).ToList();
                if (otvoreni.Count != 1) { EkranOP.Poruka(this, string.Join("\n", poruke) + "\n\nIzaberite task u tabeli taskova (dvoklik) za izbor rute."); return; }
                task = otvoreni[0];
            }
            if (task == null) { EkranOP.Poruka(this, "Izaberite task u tabeli „Taskovi izabranog posla“ (dvoklik bira rutu)."); return; }
            if (!task.Otvoren) { EkranOP.Poruka(this, "Task " + task.ID + " je " + StatusTaska.Naziv(task.Status).ToLowerInvariant() + ": ruta se menja samo na otvorenom tasku."); return; }
            if (frmOPIzborRute.Izaberi(this, task.ID))
            {
                var _ = Osvezi(id);
                var __ = Prikazi(id.Value);
            }
        }

        // Dokumentacija posla (kao dokumenta najave): fajlovi po vrsti, uz dokumenta izvorne najave.
        private void OtvoriDokumentaciju()
        {
            int? id = tabelaJobs.Izabran ?? poljaOpste.ID;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao u tabeli."); return; }
            using (var f = new frmOPJobsDokumenta(id.Value)) f.ShowDialog(this);
        }

        private async Task Obrisi()
        {
            int? id = poljaOpste.ID;
            byte[] rv = poljaOpste.RowVer;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao."); return; }
            if (!EkranOP.Potvrdi(this, "Obrisati posao " + id + "? Poslovi njegovih pravaca se otkazuju.")) return;
            await EkranOP.Ucitaj(this, () => { JobsRepo.Obrisi(id.Value, rv); return true; }, _ =>
            {
                Novi();
                var __ = Osvezi();
            });
        }

        // ---- Taskovi izabranog posla: Aktivan za planiranje (OP_045) ----

        private const string KolonaAktivan = "Aktivan za planiranje";
        private Dictionary<int, TaskOP> prikazaniTaskovi = new Dictionary<int, TaskOP>();

        // Klik na čekiranje u tabeli taskova menja polje na tasku i ponovo čita posao.
        private void KlikNaTask(DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || tabTaskovi.Columns[e.ColumnIndex].Name != KolonaAktivan || EkranOP.UcitavaSe(this)) return;
            var red = tabTaskovi.Rows[e.RowIndex].DataBoundItem as DataRowView;
            TaskOP t;
            if (red == null || !prikazaniTaskovi.TryGetValue(Convert.ToInt32(red["Task"]), out t)) return;
            int? posao = poljaOpste.ID;
            var _ = EkranOP.PromeniAktivanTask(this, t, () => { if (posao.HasValue) { var __ = Prikazi(posao.Value); } });
        }

        private void PrikaziLog()
        {
            int? id = poljaOpste.ID;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao."); return; }
            DataTable t;
            try { t = JobsRepo.LogZa(id.Value); }
            catch (Exception ex) { EkranOP.Greska(this, ex); return; }
            PrikaziLogTabelu("LOG · posao " + id, t);
        }

        private void PrikaziLogTabelu(string naslov, DataTable t)
        {
            using (var f = new Form { Text = naslov, StartPosition = FormStartPosition.CenterParent, ClientSize = new System.Drawing.Size(Saobracaj.Tema.Theme.Dp(900), Saobracaj.Tema.Theme.Dp(420)), MinimizeBox = false })
            {
                DataGridView g = EkranOP.NovaTabela();
                g.Dock = DockStyle.Fill;
                g.DataBindingComplete += (s, e) =>
                {
                    g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
                    if (g.Columns.Contains("Opis")) { g.Columns["Opis"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; g.Columns["Opis"].DefaultCellStyle.WrapMode = DataGridViewTriState.True; }
                    g.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCells);
                };
                f.Controls.Add(g);
                f.Shown += (s, e) => g.DataSource = t;
                f.ShowDialog(this);
            }
        }

        // Privremeno: najave od datuma prelaze u JOBS; posao dobija sledeći broj JOBS-a, broj najave ostaje u „Iz najave“.
        private async Task PrenesiNajave()
        {
            DateTime od;
            using (var dlg = new MaliDijalog("Prenos najava u JOBS"))
            {
                DateTimePicker d = dlg.Datum("Najave unete ili predviđene od", DateTime.Today.AddDays(-30));
                if (!dlg.Prikazi(this)) return;
                od = d.Value.Date;
            }
            if (!EkranOP.Potvrdi(this, "Preneti u JOBS najave unete ili predviđene od " + od.ToString("dd.MM.yyyy") + "?\n\nSvaka najava dobija sledeći broj JOBS-a (broj najave ostaje u koloni „Iz najave“) i ima jedan pravac (otpravna → uputna). Već prenete se preskaču.")) return;
            await EkranOP.Ucitaj(this, () => JobsRepo.PrenesiNajave(od), n =>
            {
                EkranOP.Poruka(this, "Preneto najava: " + n[0] + "." + (n[1] > 0 ? "\nPreskočeno (bez dve različite stanice): " + n[1] + "." : "") +
                    "\n\nPočetni taskovi prenete najave: desni klik na posao → Izaberi rutu.");
                var _ = Osvezi();
            });
        }

        // Test okruženje: korisnik bira aktuelne najave (bez ograničenja broja); izabrane idu u JOBS sa današnjim ETD-om,
        // pa automatski ruta, split, lokomotive, radna mesta i predlog radnika (PREDLOZEN, bez slanja mailova). Najave se ne menjaju.
        private async Task TestOkruzenjeNapravi()
        {
            // Pravilo 8.19: pre planiranja trenutna stanica aktivnih lokomotiva čiji se GPS ne može pročitati.
            if (!await TrenutneStaniceLokomotiva()) return;
            List<int> izabrane;
            using (var dlg = new DijalogTestNajave())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Izabrane == null) return;
                izabrane = dlg.Izabrane;
            }
            await EkranOP.Ucitaj(this, () => TestOkruzenje.NapraviZa(izabrane), iz =>
            {
                PrikaziTekst("Test okruženje – izveštaj", iz.Tekst());
                var _ = Osvezi();
            });
        }

        // Spisak aktivnih lokomotiva u planiranju bez GPS pozicije; korisnik unosi ili menja trenutnu stanicu i potvrđuje.
        // false: odustao ili greška (planiranje se ne pokreće). Kad sve imaju GPS, prozor se ne prikazuje.
        private async Task<bool> TrenutneStaniceLokomotiva()
        {
            DataTable bez = null, stanice = null;
            string napomena = null;
            bool imaKolonu = false;
            await EkranOP.Ucitaj(this, () =>
            {
                string n;
                bool k;
                DataTable t = LokomotiveRepo.BezGps(out n, out k);
                return new { T = t, N = n, K = k, S = t.Rows.Count > 0 ? StaniceRepo.ZaRutu() : null };
            }, d => { bez = d.T; napomena = d.N; imaKolonu = d.K; stanice = d.S; });
            if (bez == null) return false;
            if (bez.Rows.Count == 0) return true;
            List<KeyValuePair<int, int?>> izmene;
            using (var dlg = new DijalogTrenutnaStanica(bez, stanice, napomena, imaKolonu))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                izmene = dlg.Izmene();
            }
            if (!imaKolonu || izmene.Count == 0) return true;
            bool upisano = false;
            await EkranOP.Ucitaj(this, () => { LokomotiveRepo.SacuvajTrenutne(izmene); return true; }, _ => upisano = true);
            return upisano;
        }

        // Test okruženje: briše SVE JOBS-ove i taskove sa vezama (lokomotive, radna mesta, zadaci, rute, događaji, LOG JOBS-a).
        // Najave (dbo.Najava), šifarnici, osoblje i lokomotive ostaju. Može da se pušta koliko god puta.
        private async Task TestOkruzenjeObrisi()
        {
            string stanje;
            try { stanje = TestOkruzenje.StanjeZaBrisanje(); }
            catch (Exception ex) { EkranOP.Greska(this, ex); return; }
            if (!EkranOP.Potvrdi(this, "TEST OKRUŽENJE – BRISANJE\n\nBrišu se SVI JOBS-ovi i taskovi sa vezama:\n" + stanje
                + "\n\nNajave, šifarnici, osoblje i lokomotive ostaju. Puštene najave se zaboravljaju, pa se sve mogu ponovo pustiti. Brisanje se ne može vratiti (kopiju pravi samo skripta OP_990).\n\nObrisati?")) return;
            await EkranOP.Ucitaj(this, () => TestOkruzenje.ObrisiSve(), poruka =>
            {
                TestOkruzenje.ZaboraviPustene();
                Novi();
                EkranOP.Poruka(this, poruka);
                var _ = Osvezi();
            });
        }

        private void PrikaziTekst(string naslov, string tekst)
        {
            using (var f = new Form { Text = naslov, StartPosition = FormStartPosition.CenterParent, Width = 1100, Height = 750, ShowInTaskbar = false })
            {
                var txt = new TextBox
                {
                    Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill,
                    Font = new System.Drawing.Font("Consolas", 9.5f), Text = tekst.Replace("\r\n", "\n").Replace("\n", "\r\n")
                };
                f.Controls.Add(txt);
                f.Shown += (s, e) => { txt.SelectionStart = 0; txt.SelectionLength = 0; };
                f.ShowDialog(this);
            }
        }

        // Gantogram taskova posla: pomeranje ETD-a prevlačenjem, vremena i unos kašnjenja; posle izmena posao se čita ponovo.
        private void OtvoriGantogram()
        {
            int? id = tabelaJobs.Izabran ?? poljaOpste.ID;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao u tabeli."); return; }
            bool izmenjeno;
            using (var f = new frmOPGantogramJobs(id.Value))
            {
                f.ShowDialog(this);
                izmenjeno = f.Izmenjeno;
            }
            if (izmenjeno && id == poljaOpste.ID) { var _ = Prikazi(id.Value); }
        }

        // Gantogram zauzetosti lokomotiva ili osoblja, nedelju dana od danas (kao sa Osoblja); forma sama čita plan i taskove.
        private void OtvoriGantogramZauzetosti(frmOPGanttTaskova.Vrsta v)
        {
            var f = new frmOPGanttTaskova(v, DateTime.Today, DateTime.Today.AddDays(7), null, null, null);
            f.Show(this);
        }

        private void OtvoriTaskove()
        {
            var f = new frmOPTaskovi();
            if (f.Pravo) f.Show(); else f.Dispose();
        }
    }
}
