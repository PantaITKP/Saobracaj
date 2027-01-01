using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // Teretnica (spisak kola CIT 23) koju je agent CimProvera upisao za posao (planiranje.tmpTeretnica i tmpTeretnicaStavke).
    // Bez posla (otvorena iz menija) prikazuje teretnice poslednjih 30 dana, i one koje još nisu povezane sa poslom.
    // v3.2 (PROMPT_v3.2 tačka 4): ISTI izgled i raspored kao prava forma Teretnica (Dokumenta\frmTeretnica) – zaglavlje teretnice
    // (ista polja, isti nazivi, isti redosled), polja izabrane stavke (kola) i tab „Stavke teretnice“ sa istim kolonama.
    // Polja su zaključana (ručne izmene stavki: frmTmpTeretnica.RucneIzmene). U dbo.Teretnica ide samo kroz „Prebaci u teretnicu“ (zahtev 005: teretnica sa brojem
    // JOBS-a; posao koji još nije u JOBS-u se prebacuje zajedno sa njom). Prava forma se ne menja.
    // Podaci agenta (posao, izvor, verzija, referenca, grupa, napomena, izvorni dokument, ključevi, poreklo polja, istorija) su na tabu „Agent“.
    public partial class frmTmpTeretnica : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmTmpTeretnica";
        public bool Pravo { get; }

        private readonly int? jobId;
        private readonly FilterCimTeretnica filter;
        private readonly Button btnPrebaci = EkranOP.Dugme("Prebaci u teretnicu", null);
        // zahtev 008: prava teretnica (tmpTeretnica.TeretnicaID, OP_930) i JOBS posla (tmpJobs.OpJobsID, OP_090) – vidljivo kada veza postoji
        private readonly Button btnOtvoriTeretnicu = EkranOP.Dugme("Otvori teretnicu 000000", null);
        private readonly Button btnOtvoriJobs = EkranOP.Dugme("Otvori JOBS 000000", null);
        private int? prebacenaTeretnica, jobsPosla;
        private bool smePrebacivanje;
        private readonly DataGridView tabela = EkranOP.NovaTabela("ID", "Neispravnost", "OtpravnaID", "UputnaID", "IzvoznaID", "UvoznaID", "Bruto");
        private readonly DataGridView tabAgent = EkranOP.NovaTabela();
        private readonly DataGridView tabAgentStavke = EkranOP.NovaTabela("ID");
        private readonly DataGridView tabDokumenti = EkranOP.NovaTabela("ID");
        private readonly DataGridView tabPoreklo = EkranOP.NovaTabela();
        private readonly DataGridView tabIstorija = EkranOP.NovaTabela();
        private readonly UredjivacReda zaglavlje = new UredjivacReda("Teretnica");
        private readonly UredjivacReda stavkaKola = new UredjivacReda("Stavka · U stanici");
        private readonly UredjivacReda stavkaTezina = new UredjivacReda("Stavka · Težina [ t ] i težina kočna [ t ]");
        private readonly UredjivacReda stavkaStanica = new UredjivacReda("Stavka · Stanica");
        private readonly ComboBox cboTeretnica = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Label lblZbir = new Label { Text = "" };
        private bool puni;

        public frmTmpTeretnica() : this((int?)null) { }

        public frmTmpTeretnica(int? jobId) : this(jobId, FilterCimTeretnica.Sve) { }

        // Zahtev 006: kartica „CIM teretnice“ na modulu Priprema – lista samo teretnica za prebacivanje ili upisanih danas (bez granice od 30 dana).
        internal frmTmpTeretnica(FilterCimTeretnica filter) : this(null, filter) { }

        private frmTmpTeretnica(int? jobId, FilterCimTeretnica filter)
        {
            this.jobId = jobId;
            this.filter = filter;
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
            // zahtev 005: „Prebaci u teretnicu“ – isto pravo kao „Prebaci u JOBS“ na CIM poslovima (unos najava)
            try { smePrebacivanje = Pravo && TmpNajavaRepo.MozeDaUnosiNajave(); } catch (Exception) { smePrebacivanje = false; }
            btnPrebaci.Visible = smePrebacivanje;
            PrikaziVeze(null);
        }

        private IEnumerable<UredjivacReda> PoljaStavke { get { return new[] { stavkaKola, stavkaTezina, stavkaStanica }; } }

        private int? IzabranaTeretnica
        {
            get
            {
                object v = cboTeretnica.SelectedValue;
                return v == null || v == DBNull.Value || v is DataRowView ? (int?)null : Convert.ToInt32(v);
            }
        }

        private async Task Osvezi()
        {
            int? bila = IzabranaTeretnica;
            await EkranOP.Ucitaj(this, () => TmpCimRepo.Teretnice(jobId, filter), t =>
            {
                puni = true;
                cboTeretnica.DisplayMember = "Naziv";
                cboTeretnica.ValueMember = "ID";
                cboTeretnica.DataSource = t;
                puni = false;
                if (t.Rows.Count == 0)
                {
                    Isprazni();
                    lblZbir.Text = jobId.HasValue ? "Za ovaj posao nema teretnice." : filter != FilterCimTeretnica.Sve ? "Nema teretnica: " + KarticePripreme.Natpis(filter) + "."
                        : "Agent u poslednjih 30 dana nije upisao nijednu teretnicu.";
                    return;
                }
                if (bila.HasValue && t.Rows.Cast<DataRow>().Any(r => Convert.ToInt32(r["ID"]) == bila.Value)) cboTeretnica.SelectedValue = bila.Value;
                else cboTeretnica.SelectedIndex = 0;
                var _ = Prikazi();
            });
        }

        private void Isprazni()
        {
            PrikaziVeze(null);
            zaglavlje.Popuni(null);
            foreach (UredjivacReda u in PoljaStavke) u.Popuni(null);
            tabela.DataSource = null;
            tabAgent.DataSource = null; tabAgentStavke.DataSource = null; tabDokumenti.DataSource = null; tabPoreklo.DataSource = null; tabIstorija.DataSource = null;
        }

        private async Task Prikazi()
        {
            int? id = IzabranaTeretnica;
            if (!id.HasValue) return;
            int ter = id.Value;
            await EkranOP.Ucitaj(this, () => Citanje.Sve(ter), d =>
            {
                if (IzabranaTeretnica != ter || stavkaUIzmeni != null) return;   // korisnik je u međuvremenu izabrao drugu teretnicu
                DataRow zag = d.Zaglavlje.Rows.Count > 0 ? d.Zaglavlje.Rows[0] : null;
                prikazanoZaglavlje = zag;
                PrikaziVeze(zag);
                zaglavlje.Popuni(zag);
                foreach (UredjivacReda u in PoljaStavke) u.Popuni(null);
                tabela.DataSource = d.Stavke;
                lblZbir.Text = Zbir(d.Stavke);
                tabAgent.DataSource = PodaciAgenta(zag);
                tabAgentStavke.DataSource = d.AgentStavke;
                tabDokumenti.DataSource = d.Dokumenti;
                tabPoreklo.DataSource = d.Poreklo;
                tabIstorija.DataSource = d.Istorija;
                IzabranaStavka();
            });
        }

        private DataRow prikazanoZaglavlje;

        // Zahtev 005: izabrana tmp teretnica → dbo.Teretnica sa brojem JOBS-a (CimUJobsTok); posle upisa lista se osvežava
        private void PrebaciUTeretnicu()
        {
            if (!smePrebacivanje) { EkranOP.Poruka(this, "Nemate pravo da prebacujete teretnice (isto pravo kao unos najava: forma frmNajava, Upis i Izmena)."); return; }
            if (stavkaUIzmeni != null) { EkranOP.Poruka(this, "Prvo potvrdite ili odustanite od izmene stavke."); return; }
            int? id = IzabranaTeretnica;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite teretnicu."); return; }
            CimUJobsTok.PrebaciTeretnicu(this, id.Value, () => { var _ = Osvezi(); });
        }

        // Zahtev 008: „Otvori teretnicu N“ (prava teretnica u koju je tmp teretnica prebačena) i „Otvori JOBS N“ (JOBS posla teretnice).
        private void PrikaziVeze(DataRow z)
        {
            Func<string, int?> ceo = k => z == null || !z.Table.Columns.Contains(k) || z.IsNull(k) ? (int?)null : Convert.ToInt32(z[k]);
            prebacenaTeretnica = ceo("TeretnicaID");
            jobsPosla = ceo("_OpJobsID");
            btnOtvoriTeretnicu.Visible = prebacenaTeretnica.HasValue;
            if (prebacenaTeretnica.HasValue) btnOtvoriTeretnicu.Text = "Otvori teretnicu " + prebacenaTeretnica.Value;
            btnOtvoriJobs.Visible = jobsPosla.HasValue;
            if (jobsPosla.HasValue) btnOtvoriJobs.Text = "Otvori JOBS " + jobsPosla.Value;
        }

        private void OtvoriJobs()
        {
            if (!jobsPosla.HasValue) return;
            var f = frmOPJobs.ZaPosao(jobsPosla.Value);
            if (f.Pravo) f.Show(); else { f.Dispose(); EkranOP.Poruka(this, "Nemate pravo na ekran JOBS."); }
        }

        // v3.2.3 (C3): izabran dokument na kartici „Dokumenti“, inače dokument iz kog je teretnica nastala – iz foldera posla, podrazumevanim programom
        private void OtvoriDokument()
        {
            DataRow r = tabDokumenti.DataSource == null ? null : EkranOP.Izabran(tabDokumenti);
            string put = r != null && r.Table.Columns.Contains("PutanjaFajla") && !r.IsNull("PutanjaFajla") ? Convert.ToString(r["PutanjaFajla"]) : null;
            if (put == null && r == null && prikazanoZaglavlje != null && prikazanoZaglavlje.Table.Columns.Contains("_DokumentPutanja") && !prikazanoZaglavlje.IsNull("_DokumentPutanja"))
                put = Convert.ToString(prikazanoZaglavlje["_DokumentPutanja"]);
            if (r == null && prikazanoZaglavlje == null) { EkranOP.Poruka(this, "Izaberite teretnicu."); return; }
            frmTmpJobs.OtvoriFajl(this, put);
        }

        // Kao na pravoj formi: izbor reda u tabeli stavki puni polja stavke iznad tabele.
        private void IzabranaStavka()
        {
            if (stavkaUIzmeni != null) return;   // v3.8.2 (APP2): dok traje izmena, prikaz se ne puni ponovo
            DataRow r = EkranOP.Izabran(tabela);
            foreach (UredjivacReda u in PoljaStavke) u.Popuni(r);
        }

        // Zbirovi ispod stavki: broj kola, dužina (m), tara, neto i bruto (t) – jedinice kao dbo.TeretnicaStavke.
        internal static string Zbir(DataTable t)
        {
            Func<string, decimal> suma = k => t.Rows.Cast<DataRow>().Where(r => !r.IsNull(k)).Sum(r => Convert.ToDecimal(r[k]));
            // v3.2.1: vrednost bez podatka (NULL; u stavkama i 0 = „bez podatka“) se ne sabira kao poznata – zbir dobija napomenu „bez podatka za N kola“
            Func<string, int> bez = k => t.Rows.Cast<DataRow>().Count(r => r.IsNull(k) || Convert.ToDecimal(r[k]) == 0m);
            decimal duzina = suma("Dužina"), tara = suma("Tara"), neto = suma("Neto");
            int bezDuzine = bez("Dužina"), bezTare = bez("Tara");
            var c = CultureInfo.GetCultureInfo("sr-Latn-RS");
            string Nap(int n) => n == 0 ? "" : n == t.Rows.Count ? " (bez podatka)" : " (bez podatka za " + n + " kola)";
            return "Ukupno: kola " + t.Rows.Count
                + " · dužina " + (bezDuzine == t.Rows.Count && t.Rows.Count > 0 ? "–" : duzina.ToString("N2", c) + " m") + Nap(bezDuzine)
                + " · tara " + (bezTare == t.Rows.Count && t.Rows.Count > 0 ? "–" : tara.ToString("N3", c) + " t") + Nap(bezTare)
                + " · neto " + neto.ToString("N3", c) + " t"
                + " · bruto " + (bezTare == t.Rows.Count && t.Rows.Count > 0 ? "–" : (tara + neto).ToString("N3", c) + " t" + (bezTare > 0 ? " (delimičan – bez tare za " + bezTare + " kola)" : ""));
        }

        // Kartica „Agent“: kolone tmpTeretnica kojih nema na pravoj formi (podaci agenta), kao par Podatak – Vrednost.
        private static DataTable PodaciAgenta(DataRow z)
        {
            var t = new DataTable();
            t.Columns.Add("Podatak", typeof(string));
            t.Columns.Add("Vrednost", typeof(string));
            if (z == null) return t;
            Func<string, string> v = k => !z.Table.Columns.Contains(k) || z.IsNull(k) ? "" : Convert.ToString(z[k]).Trim();
            Action<string, string> dodaj = (p, s) => t.Rows.Add(p, s);

            dodaj("Posao (tmpJobs)", v("JobID").Length == 0 ? "nije povezana sa poslom" : v("JobID") + (v("_PosaoReferenca").Length > 0 ? " – " + v("_PosaoReferenca") : ""));
            string grupa = v("Grupa");
            dodaj("Grupa posla", grupa == "1" ? "1 – natovarena kola" : grupa == "2" ? "2 – prazna kola / druga roba" : grupa);
            dodaj("Izvor", z.Table.Columns.Contains("Izvor") ? v("Izvor") : "Agent");
            dodaj("Verzija", v("Verzija"));
            dodaj("Referenca (voz / naslov maila)", v("Referenca"));
            dodaj("Korisnik", v("Korisnik"));
            dodaj("Napomena (izvorni fajl i strane)", v("Napomena"));
            dodaj("Izvorni dokument", v("_DokumentFajl") + (v("_DokumentTip").Length > 0 ? " (" + v("_DokumentTip") + ")" : ""));
            dodaj("Ključ spiska", v("KljucSpiska"));
            dodaj("Ključ pošiljke", v("KljucPosiljke"));
            if (z.Table.Columns.Contains("Zamenjena"))
                dodaj("Zamenjena novijim spiskom", v("Zamenjena") == "True" || v("Zamenjena") == "1"
                    ? "da" + (v("ZamenjenaTeretnicaID").Length > 0 ? " – teretnicom " + v("ZamenjenaTeretnicaID") : "") : "ne");
            dodaj("Kreirano / izmenjeno", Vreme(z, "Kreirano") + (Vreme(z, "Izmenjeno").Length > 0 ? " / " + Vreme(z, "Izmenjeno") : ""));
            return t;
        }

        private static string Vreme(DataRow z, string k)
        {
            return !z.Table.Columns.Contains(k) || z.IsNull(k) ? "" : Convert.ToDateTime(z[k]).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
        }

        private sealed class PodaciTeretnice
        {
            internal DataTable Zaglavlje, Stavke, AgentStavke, Dokumenti, Poreklo, Istorija;
        }

        // Samo čitanje planiranje.tmp* (i šifarnika stanica/neispravnosti); forma ništa ne upisuje.
        private static class Citanje
        {
            // Stanica po ID-ju iz planiranje.OP_Stanice (agent od 3.1 upisuje te ID-jeve); ID bez para se prikazuje kao broj.
            private static string Stanica(string alias, string kolona)
            {
                return "ISNULL(RTRIM(" + alias + ".Naziv) + ISNULL(N' (' + NULLIF(RTRIM(" + alias + ".Drzava), N'SRB') + N')', N''), CAST(" + kolona + " AS nvarchar(10)))";
            }

            private static string SpojStanice(string alias, string kolona)
            {
                return "LEFT JOIN planiranje.OP_Stanice " + alias + " ON " + alias + ".ID = " + kolona + " ";
            }

            internal static PodaciTeretnice Sve(int id)
            {
                using (var c = Db.Open())
                {
                    DataRow ima = Db.Table(c, null, "SELECT COL_LENGTH('planiranje.tmpTeretnicaStavke', 'Izvor') AS IzvorS, COL_LENGTH('planiranje.tmpDokument', 'PutanjaFajla') AS Put, " +
                        "COL_LENGTH('planiranje.tmpJobs', 'OpJobsID') AS OpJobs").Rows[0];
                    // zahtev 008: JOBS posla (OP_090) za „Otvori JOBS“
                    string opJobs = ima["OpJobs"] != DBNull.Value ? "j.OpJobsID" : "CAST(NULL AS int)";
                    // v3.2.3 (C3): putanja fajla u folderu posla (OP_925)
                    string put = ima["Put"] != DBNull.Value ? "d.PutanjaFajla" : "CAST(NULL AS nvarchar(500))";
                    bool izvorStavke = ima["IzvorS"] != DBNull.Value;
                    return new PodaciTeretnice
                    {
                        // zaglavlje: sve kolone tmpTeretnica (i opcione Izvor, Grupa, Zamenjena) + nazivi stanica i izvorni dokument
                        Zaglavlje = Db.Table(c, null,
                            "SELECT t.*, " + Stanica("so", "t.StanicaOd") + " AS [_StanicaOd], " + Stanica("sd", "t.StanicaDo") + " AS [_StanicaDo], " +
                            Stanica("sp", "t.StanicaPopisa") + " AS [_StanicaPopisa], d.ImeFajla AS [_DokumentFajl], d.TipDokumenta AS [_DokumentTip], " + put + " AS [_DokumentPutanja], j.Referenca AS [_PosaoReferenca], " + opJobs + " AS [_OpJobsID] " +
                            "FROM planiranje.tmpTeretnica t " + SpojStanice("so", "t.StanicaOd") + SpojStanice("sd", "t.StanicaDo") + SpojStanice("sp", "t.StanicaPopisa") +
                            "LEFT JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID LEFT JOIN planiranje.tmpJobs j ON j.ID = t.JobID WHERE t.ID = @id", "@id", id),
                        // stavke: iste kolone i nazivi kao tabela „Stavke teretnice“ na pravoj formi (bez IDNajave – tmp tabela ga nema)
                        Stavke = Db.Table(c, null,
                            "SELECT s.ID, s.RB, " + Stanica("su", "s.Uvrstena") + " AS [Uvrštena], " +
                            "CASE WHEN s.Otkacena = 1 THEN N'da' ELSE " + Stanica("sk", "s.Otkacena") + " END AS [Otkačena], " +   // agent: Otkacena = 1 (CIT 7 „detached“)
                            "s.BrojKola AS [Broj Kola], s.Serija, s.BrojOsovina AS [Br. osovina], s.Duzina AS [Dužina], s.Tara, s.Neto, s.G, s.P, s.R, s.RR, s.VRNP, " +
                            Stanica("so", "s.Otpravna") + " AS [Otpravna], " + Stanica("sup", "s.Uputna") + " AS [Uputna], s.Reon, s.Primedba, s.RucKoc AS [Ruč. koč], " +
                            Stanica("si", "s.Izvozna") + " AS [Izvozna], " + Stanica("sv", "s.Uvozna") + " AS [Uvozna], s.RID, s.Dokument, " +
                            // v3.8.2 (APP2): šifre stanica i bruto za polja izabrane stavke (kolone su skrivene u tabeli)
                            "s.Otpravna AS [OtpravnaID], s.Uputna AS [UputnaID], s.Izvozna AS [IzvoznaID], s.Uvozna AS [UvoznaID], s.Tara + s.Neto AS [Bruto], " +
                            "n.SifraKvara AS [Sifra kvara], n.Opis AS [Opis kvara], CAST(n.SifraKvara AS nvarchar(50)) + N'/' + CAST(n.Opis AS nvarchar(400)) AS [Neispravnost]" +
                            "FROM planiranje.tmpTeretnicaStavke s " + SpojStanice("su", "s.Uvrstena") + SpojStanice("sk", "s.Otkacena") + SpojStanice("so", "s.Otpravna") +
                            SpojStanice("sup", "s.Uputna") + SpojStanice("si", "s.Izvozna") + SpojStanice("sv", "s.Uvozna") +
                            "LEFT JOIN dbo.AVV_Neispravnosti n ON n.ID = s.SifraKvaraID " +
                            "WHERE s.BrojTeretnice = @id ORDER BY s.RB, s.ID", "@id", id),
                        AgentStavke = Db.Table(c, null,
                            "SELECT s.RB, s.BrojKola AS [Broj kola], d.ImeFajla AS [Izvorni dokument], d.TipDokumenta AS [Tip dokumenta], " +
                            (izvorStavke ? "s.Izvor" : "N'Agent'") + " AS [Izvor], s.ID " +
                            "FROM planiranje.tmpTeretnicaStavke s LEFT JOIN planiranje.tmpDokument d ON d.ID = s.DokumentID " +
                            "WHERE s.BrojTeretnice = @id ORDER BY s.RB, s.ID", "@id", id),
                        Dokumenti = Db.Table(c, null,
                            "SELECT d.ID, d.ImeFajla AS [Fajl], d.TipDokumenta AS [Tip], d.Strane, d.Naslov AS [Naslov maila], d.Posiljalac AS [Pošiljalac], " +
                            "d.Primljeno, d.Sanduce AS [Sanduče], d.UID, d.BrojPrijema AS [Broj prijema], d.Obradjeno AS [Obrađeno], " + put + " AS PutanjaFajla " +
                            "FROM planiranje.tmpDokument d WHERE d.TeretnicaID = @id " +
                            "OR d.ID IN (SELECT t.DokumentID FROM planiranje.tmpTeretnica t WHERE t.ID = @id) " +
                            "OR d.ID IN (SELECT s.DokumentID FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = @id) " +
                            "ORDER BY d.Primljeno DESC, d.ID DESC", "@id", id),
                        Poreklo = Db.Table(c, null,
                            "SELECT p.Kolona, p.Vrednost, p.Rubrika, p.TekstIzDokumenta AS [Tekst iz dokumenta], p.Pouzdanost, p.Kandidati, " +
                            "d.ImeFajla AS [Dokument], p.RucnoIzmenjeno AS [Ručno izmenjeno], p.Izmenjeno " +
                            "FROM planiranje.tmpJobsPolje p LEFT JOIN planiranje.tmpDokument d ON d.ID = p.DokumentID " +
                            "WHERE p.TeretnicaID = @id ORDER BY p.Kolona", "@id", id),
                        Istorija = Db.Table(c, null,
                            "SELECT i.Vreme, i.Kolona, i.StaraVrednost AS [Stara vrednost], i.NovaVrednost AS [Nova vrednost], i.Razlog, i.Napomena, " +
                            "i.JobID AS [Posao], d.ImeFajla AS [Dokument] " +
                            "FROM planiranje.tmpJobsIstorija i LEFT JOIN planiranje.tmpDokument d ON d.ID = i.DokumentID " +
                            "WHERE i.TeretnicaID = @id ORDER BY i.Vreme DESC, i.ID DESC", "@id", id),
                    };
                }
            }
        }
    }
}
