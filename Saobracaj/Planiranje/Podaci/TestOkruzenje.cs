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

        // ---------- Već puštene najave (brisanje JOBS-a i taskova ih zaboravlja) ----------
        // Lokalno, po korisniku Windowsa (%AppData%\Saobracaj\TestPusteneNajave.txt): red „ID najave;dd.MM.yyyy HH:mm“.

        private static string FajlPustenih => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Saobracaj", "TestPusteneNajave.txt");

        // ID najave → kada je poslednji put puštena u JOBS.
        internal static Dictionary<int, DateTime> PusteneNajave()
        {
            var rez = new Dictionary<int, DateTime>();
            try
            {
                if (!System.IO.File.Exists(FajlPustenih)) return rez;
                foreach (string red in System.IO.File.ReadAllLines(FajlPustenih))
                {
                    string[] d = red.Split(';');
                    int id;
                    DateTime kada;
                    if (d.Length < 2 || !int.TryParse(d[0], out id)
                        || !DateTime.TryParseExact(d[1], "dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out kada)) continue;
                    rez[id] = kada;
                }
            }
            catch (Exception) { }
            return rez;
        }

        internal static void ZapamtiPustene(IEnumerable<int> najave)
        {
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FajlPustenih));
                string sada = DateTime.Now.ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
                System.IO.File.AppendAllLines(FajlPustenih, najave.Select(id => id + ";" + sada));
            }
            catch (Exception) { }
        }

        internal static void ZaboraviPustene()
        {
            try { if (System.IO.File.Exists(FajlPustenih)) System.IO.File.Delete(FajlPustenih); }
            catch (Exception) { }
        }

        // ---------- Brisanje (isto kao OP_990_Test_Brisanje.sql, bez kopije) ----------

        // Redosled brisanja; Brise = false: briše se kaskadno sa roditeljem, ovde je samo zbog brojanja.
        private static readonly string[] TabeleBrisanja =
        {
            "OP_Zadatak:1", "OP_TaskVeza:1", "OP_RezijskaVoznja:1", "OP_PlanVerzijaStavka:1", "OP_PlanVerzija:1",
            "OP_TaskOsoblje:0", "OP_TaskLokomotiva:0", "OP_TaskStanica:0", "OP_TaskNajava:0", "OP_TaskKasnjenje:0", "OP_Task:1",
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
                foreach (string[] r in new[] { new[] { "OP_Task", "0" }, new[] { "OP_Posao", "0" }, new[] { "OP_Jobs", "270000" }, new[] { "OP_Zadatak", "0" }, new[] { "OP_TaskOsoblje", "0" } })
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
            // Preneta najava dobija sledeći broj JOBS-a; dalje se radi sa brojevima poslova.
            var brojevi = new Dictionary<int, int>();
            int[] n = JobsRepo.PrenesiNajave(DateTime.Today, najave, etd, brojevi);
            ZapamtiPustene(najave);
            iz.Poslova = n[0];
            iz.Red("Najave prenete u JOBS: " + string.Join(", ", najave.Where(brojevi.ContainsKey).Select(x => x + " → " + brojevi[x]))
                + " (preneto " + n[0] + (n[1] > 0 ? ", preskočeno " + n[1] : "") + ").");
            List<int> poslovi = najave.Where(brojevi.ContainsKey).Select(x => brojevi[x]).ToList();
            var etdPosla = najave.Where(brojevi.ContainsKey).ToDictionary(x => brojevi[x], x => etd[x]);

            var kontekst = new Dictionary<DateTime, PlanKontekst>();
            Func<DateTime, PlanKontekst> plan = d =>
            {
                PlanKontekst k;
                if (!kontekst.TryGetValue(d.Date, out k)) { k = PlanRepo.Ucitaj(d.Date.AddDays(-1), d.Date.AddDays(7)); kontekst[d.Date] = k; }
                return k;
            };
            var trase = new Dictionary<DateTime, List<TrasaZaRutu>>();

            // 1–3: početni taskovi, ruta i split, posao po posao.
            foreach (int job in poslovi)
            {
                iz.Red("");
                iz.Red("JOBS " + job + " · ETD " + etdPosla[job].ToString("dd.MM.yyyy HH:mm"));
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

            List<TaskOP> taskovi = poslovi.SelectMany(j => TaskRepo.ZaNajavu(j, false)).Where(t => t.Status != StatusTaska.Storniran)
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
            // Pravilo F: plan lokomotiva za sve taskove odjednom (lokomotiva nastavlja tamo gde je završila prethodni posao).
            LanacLokomotiva.Plan lanac = null;
            try
            {
                TaskOP prviTask = taskovi.FirstOrDefault(x => x.Od.HasValue);
                if (prviTask != null)
                {
                    PlanKontekst kp = plan(prviTask.Od.Value.Date);
                    List<TaskOP> sviPeriod = TaskRepo.ZaPeriod(prviTask.Od.Value.Date.AddDays(-2), prviTask.Od.Value.Date.AddDays(3), false);
                    IDictionary<int, GpsLokacija> gpsPlan = null;
                    if (gpsTacke != null && koordinate != null)
                        try { gpsPlan = GpsLokacije.Povezi(kp.Lokomotive, gpsTacke.Select(KopijaGps).ToList(), koordinate, kp.Graf.Rastojanja(prviTask.OdID).Keys); }
                        catch (Exception) { gpsPlan = null; }
                    lanac = LanacLokomotiva.Napravi(kp, taskovi, sviPeriod, gpsPlan, DateTime.Now);
                    iz.Red("   Plan lanca (pravilo F): " + lanac.Lokomotiva.Count + " od " + taskovi.Count + " taskova, rezi vožnji " + lanac.Rezija
                        + " (" + lanac.RezijaKm.ToString("N0") + " km).");
                }
            }
            catch (Exception ex) { iz.Problem("Plan lanca lokomotiva (pravilo F) nije napravljen (" + ex.Message + "): bira se task po task (pravilo D)."); lanac = null; }
            foreach (TaskOP t in taskovi)
            {
                try { Lokomotiva(iz, t.ID, plan, gpsTacke, koordinate, lanac); }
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

            // 6: radnici (PREDLOZEN): prvo smene, pa raspored (odluka 13.12.2026); ostala mesta (potisak, manevra, ostali) kao do sada.
            iz.Red("");
            iz.Red("RADNICI – prvo smene, pa raspored (zadatak PREDLOZEN, bez slanja)");
            var izbor = new List<IzabranRadnik>();
            HashSet<int> obradjena = new HashSet<int>();
            try { obradjena = PoSmenama(iz, taskovi.Select(t => t.ID).ToList(), izbor); }
            catch (Exception ex) { iz.Problem("Raspored po smenama nije urađen (" + ex.Message + "): radnici se biraju mesto po mesto."); }
            foreach (TaskOP t in taskovi)
            {
                try { Radnici(iz, t.ID, izbor, obradjena); }
                catch (Exception ex) { iz.Problem("Task " + t.ID + ": radnici – " + ex.Message); }
            }
            return iz;
        }

        // ---------- 6a. Smene pa raspored ----------

        // Taskovi testa (sa svežim radnim mestima) i njihove rezi vožnje; vraća radna mesta koja su obrađena ovde.
        private static HashSet<int> PoSmenama(TestIzvestaj iz, List<int> ids, List<IzabranRadnik> izbor)
        {
            var obradjena = new HashSet<int>();
            List<TaskOP> taskovi = ids.Select(TaskRepo.Jedan).Where(t => t != null && t.AktivanPlan && t.Od.HasValue).ToList();
            if (taskovi.Count == 0) return obradjena;
            // Bez OP_075 isti radnik ne može na dva taska istog posla u istoj ulozi (stari indeks UX_OP_Zadatak_Aktivan), a parametri i
            // oznaka „samo pregled“ ne postoje: raspored radi, ali deo predloga se ne upiše.
            using (var c = Db.Open())
            {
                bool novIndeks = Convert.ToInt32(Db.Table(c, null,
                    "SELECT COUNT(*) AS n FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id " +
                    "JOIN sys.columns k ON k.object_id = ic.object_id AND k.column_id = ic.column_id " +
                    "WHERE i.name = N'UX_OP_Zadatak_Aktivan' AND i.object_id = OBJECT_ID(N'planiranje.OP_Zadatak') AND k.name = N'TaskID'").Rows[0]["n"]) > 0;
                if (!novIndeks)
                    iz.Problem("Skripta OP_075_Ispravke_TestOkruzenja.sql nije puštena (upis): isti radnik ne može na dva taska istog posla, nema parametara smena ni oznake „samo pregled“. Pustiti OP_075 sa -Potvrdi.");
            }
            DateTime baza = taskovi.Min(t => t.Od.Value).Date;
            var skup = new HashSet<int>(taskovi.Select(t => t.ID));
            // Rezi vožnje taskova testa: mašinovođa vozi lokomotivu do voza, pa voz.
            List<TaskOP> rezije = TaskRepo.ZaPeriod(baza.AddDays(-1), baza.AddDays(3), false)
                .Where(t => t.Rezija && t.RezijaZaTaskID.HasValue && skup.Contains(t.RezijaZaTaskID.Value) && t.Status != StatusTaska.Storniran).ToList();
            var posaoTaska = new Dictionary<int, int>();
            foreach (TaskOP t in taskovi)
            {
                int? p = t.Najave.Select(n => n.PosaoID).FirstOrDefault(x => x.HasValue);
                if (p.HasValue) posaoTaska[t.ID] = p.Value;
            }
            foreach (TaskOP r in rezije)
                if (posaoTaska.ContainsKey(r.RezijaZaTaskID.Value)) posaoTaska[r.ID] = posaoTaska[r.RezijaZaTaskID.Value];
            List<TaskOP> svi = taskovi.Concat(rezije).Where(t => posaoTaska.ContainsKey(t.ID)).ToList();

            PlanKontekst k = PlanRepo.Ucitaj(baza.AddDays(-1), baza.AddDays(7));
            foreach (string kljuc in SmeneOsoblja.KljuceviParametara) k.Parametri[kljuc] = ParametriRepo.ZaKljuc(kljuc);
            OsobljeKontekst o = ZadatakRepo.Kontekst(k, baza.AddDays(-1), baza.AddDays(7));
            // Test: plan raspoloživosti (smene, turnusi) nije unet, pa je svaki radnik raspoloživ ceo period (kao u koraku Radnici).
            foreach (OsobaPlan x in o.Osobe)
                o.Smene.Add(new SmenaOsobe { DeSifra = x.DeSifra, Datum = baza.AddDays(-1), Vrsta = "TEST", Od = baza.AddDays(-2), Do = baza.AddDays(9), Izvor = "TEST" });
            var preskoci = new HashSet<int>();
            foreach (TaskOP t in svi)
                foreach (ZadatakOsobe z in ZadatakRepo.ZaTask(t.ID).Where(z => z.TaskOsobljeID.HasValue && (z.Status == "PREDLOZEN" || z.Status == "POSLAT" || z.Status == "PRIHVACEN")))
                    preskoci.Add(z.TaskOsobljeID.Value);

            SmeneOsoblja.Rezultat rez = SmeneOsoblja.Napravi(o, svi, preskoci);
            foreach (string struka in SmeneOsoblja.Struke)
            {
                List<SmeneOsoblja.Smena> sm = rez.Smene.Where(s => s.Struka == struka).OrderBy(s => s.Od).ToList();
                if (sm.Count == 0) continue;
                iz.Red("   " + struka + ": smena " + sm.Count + ", pokriveno " + sm.Count(s => s.Osoba != null) + ", nedostaje " + sm.Count(s => s.Osoba == null)
                    + " (smena do " + SmeneOsoblja.MaxSatiSmene(k, struka, baza).ToString("0.#") + " h)");
                foreach (SmeneOsoblja.Smena s in sm)
                {
                    string ko = s.Osoba == null ? "NEDOSTAJE – " + s.Razlog
                        : s.Osoba.Naziv + " (" + s.Osoba.DeSifra + ", " + k.Naziv(s.Osoba.PolaznaNa(s.Od)) + (s.Stalni ? ", stalni na čvoru" : ", put " + s.PutMin + " min") + ")";
                    iz.Red("     " + s.Od.ToString("dd.MM. HH:mm") + "–" + s.Do.ToString("dd.MM. HH:mm") + " · " + ko + " · "
                        + string.Join(" → ", s.Blokovi.Select(b => k.Naziv(b.StanicaID) + " " + b.Od.ToString("HH:mm") + "–" + b.Do.ToString("HH:mm")
                            + " (task " + string.Join(", ", b.Mesta.Select(m => m.Task.ID).Distinct()) + ")")));
                    if (s.Osoba == null)
                    {
                        string razlog = struka + ": " + s.Razlog;
                        int n;
                        iz.RazloziRadnika.TryGetValue(razlog, out n);
                        iz.RazloziRadnika[razlog] = n + 1;
                        iz.Problem("Nedostaje " + struka.ToLowerInvariant() + ": " + k.Naziv(s.PocetakID) + " " + s.Od.ToString("dd.MM. HH:mm") + "–" + s.Do.ToString("HH:mm") + " – " + s.Razlog + ".");
                        foreach (SmeneOsoblja.Mesto m in s.Mesta) obradjena.Add(m.RadnoMesto.ID);
                        continue;
                    }
                    string napomena = "Smena " + s.Od.ToString("dd.MM. HH:mm") + "–" + s.Do.ToString("dd.MM. HH:mm") + ": "
                        + string.Join(", ", s.Mesta.Select(m => "task " + m.Task.ID).Distinct());
                    if (napomena.Length > 400) napomena = napomena.Substring(0, 399) + "…";
                    var c = new KandidatOsoba { Osoba = s.Osoba, Napomena = napomena };
                    foreach (SmeneOsoblja.Mesto m in s.Mesta)
                    {
                        try
                        {
                            UpisiPredlog(posaoTaska[m.Task.ID], m.Task.ID, m.RadnoMesto, c, m.Od, m.Do);
                            izbor.Add(new IzabranRadnik { DeSifra = s.Osoba.DeSifra, PosaoID = posaoTaska[m.Task.ID], Uloga = m.RadnoMesto.Uloga, Od = m.Od, Do = m.Do, StanicaID = m.StanicaID, KrajStanicaID = m.KrajID, TaskID = m.Task.ID });
                            iz.Radnika++;
                        }
                        catch (Exception ex) { iz.Problem("Task " + m.Task.ID + ": " + TaskOsoba.NazivUloge(m.RadnoMesto.Uloga) + " – predlog nije upisan (" + ex.Message + ")."); }
                        obradjena.Add(m.RadnoMesto.ID);
                    }
                }
            }
            return obradjena;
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

        // GPS tačka se vezuje za stanicu po tasku, pa svaki poziv dobija svoju kopiju.
        private static GpsLokacija KopijaGps(GpsLokacija x)
        {
            return new GpsLokacija { Oznaka = x.Oznaka, Lat = x.Lat, Lon = x.Lon, Vreme = x.Vreme, Brzina = x.Brzina };
        }

        private static void Lokomotiva(TestIzvestaj iz, int taskId, Func<DateTime, PlanKontekst> plan, List<GpsLokacija> gpsTacke, Dictionary<int, double[]> koordinate,
            LanacLokomotiva.Plan lanac = null)
        {
            TaskOP t = TaskRepo.Jedan(taskId);
            if (t == null || !t.Otvoren || !t.AktivanPlan) return;
            if (t.Lokomotive.Count > 0) { iz.Red("   Task " + t.ID + ": već ima " + TaskRepo.OpisLokomotiva(t.Lokomotive) + "."); return; }
            if (!t.Od.HasValue) throw new InvalidOperationException("task nema ETD.");
            PlanKontekst k = plan(t.Od.Value.Date);
            List<TaskOP> svi = TaskRepo.ZaPeriod(t.Od.Value.Date.AddDays(-2), t.Od.Value.Date.AddDays(3), false);
            IDictionary<int, GpsLokacija> gps = null;
            if (gpsTacke != null && koordinate != null)
                try { gps = GpsLokacije.Povezi(k.Lokomotive, gpsTacke.Select(KopijaGps).ToList(), koordinate, k.Graf.Rastojanja(t.OdID).Keys); }
                catch (Exception) { gps = null; }
            List<KandidatTaska> ponuda = PonudaLokomotivaTaska.Izracunaj(k, t, svi, gps, DateTime.Now);
            KandidatTaska c = null;
            string izLanca = null;
            int planirana;
            // Pravilo F: lokomotiva iz plana lanca, ako je i sada slobodna i sme na ovu rutu (dizel sme i na EL rutu).
            if (lanac != null && lanac.Lokomotiva.TryGetValue(t.ID, out planirana))
            {
                c = ponuda.FirstOrDefault(x => x.Lokomotiva.ID == planirana && !x.Zauzeta && x.Km.HasValue && (x.VucaOdgovara || x.Lokomotiva.Vuca == "D"));
                string opis;
                lanac.Opis.TryGetValue(t.ID, out opis);
                if (c != null) izLanca = "lanac: " + opis;
                else iz.Problem("Task " + t.ID + ": lokomotiva iz plana lanca (" + opis + ") sada nije slobodna – bira se po pravilu D.");
            }
            if (c == null) c = ponuda.FirstOrDefault(x => !x.Zauzeta && x.VucaOdgovara && x.Km.HasValue && x.KasniMin == 0);
            string napomena = null;
            if (c != null && !c.VucaOdgovara) napomena = "vuča ne odgovara ruti (" + c.NapomenaVuce + ")" + (c.Lokomotiva.Vuca == "D" ? ", dizel nema zamenu pod mrežom" : "");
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
            // Lokomotiva iz druge stanice dolazi rezi vožnjom (kao na ekranu Taskovi); kad stiže posle polaska, ETD taska se pomera na njen dolazak.
            var pre = new List<string>();
            RezijskaVoznjaOP r = !t.Rezija ? TaskRepo.PripremiReziVoznju(k, t, c, pre) : null;
            List<string> upozorenja = TaskRepo.SacuvajLokomotive(t, nove, r == null ? null : new[] { r });
            upozorenja.InsertRange(0, pre);
            iz.Lokomotiva++;
            iz.Red("   Task " + t.ID + " (" + k.Naziv(t.OdID) + " – " + k.Naziv(t.DoID) + ", ETD " + t.Od.Value.ToString("dd.MM. HH:mm") + "): vučna " + c.Lokomotiva.Broj
                + " (" + (c.Lokomotiva.Vuca == "E" ? "EL" : c.Lokomotiva.Vuca == "D" ? "DZ" : "?") + ", " + c.Lokacija + " [" + c.IzvorLokacije + "], "
                + (c.Km.HasValue ? c.Km.Value.ToString("N0") + " km" : "km ?") + (c.KasniMin > 0 ? ", kasni " + c.KasniMin + " min" : "") + ")"
                + (izLanca != null ? " · " + izLanca : " · pravilo D"));
            if (r != null && r.Task.ID > 0)
            {
                iz.Red("     Rezi vožnja: task " + r.Task.ID + ", " + k.Naziv(r.Task.OdID) + " → " + k.Naziv(r.Task.DoID) + " (" + r.Task.Km.ToString("N0") + " km), ETD "
                    + (r.Task.ETD.HasValue ? r.Task.ETD.Value.ToString("dd.MM. HH:mm") : "–") + ", ETA " + (r.Task.ETA.HasValue ? r.Task.ETA.Value.ToString("dd.MM. HH:mm") : "–"));
                TaskRepo.ZatraziAdHocReziVoznje(t, r, id => k.Naziv(id), upozorenja);
            }
            if (napomena != null) iz.Problem("Task " + t.ID + ": lokomotiva " + c.Lokomotiva.Broj + " – " + napomena + ".");
            foreach (string u in upozorenja) iz.Red("     " + u);
        }

        // ---------- 5. Radna mesta ----------

        private static void Mesta(TestIzvestaj iz, int taskId, PravilaOsoblja pravila)
        {
            TaskOP t = TaskRepo.Jedan(taskId);
            if (t == null || !t.AktivanPlan || (t.Status != StatusTaska.Otvoren && t.Status != StatusTaska.Lansiran)) return;
            string vrsta = RadnaMestaTaska.Vrsta(t, pravila);
            if (vrsta == null) { iz.Problem("Task " + t.ID + ": vrsta taska se ne može predložiti."); return; }
            var preskoceno = new List<string>();
            // Pravilo 8.20: manevrista drugog taska u istoj stanici (i ranije upisan u ovom testu) pokriva i ovaj task.
            List<RadnaMestaTaska.ManevristaUStanici> man = t.Od.HasValue ? TaskRepo.Manevristi(t.Od.Value.AddDays(-1), t.Od.Value.AddDays(2)) : null;
            List<TaskOsoba> nova = RadnaMestaTaska.Predlog(t, vrsta, pravila, preskoceno, man).Where(x => x.Ukljuceno).Select(x => x.Mesto).ToList();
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
        private static bool Stize(PlanKontekst k, List<IzabranRadnik> izbor, int deSifra, string uloga, int stanica, int kraj, DateTime od, DateTime doVreme)
        {
            decimal brzina = k.Parametar("BRZINA_PRAZNE_VOZNJE_KMH", od, null, null, null, 50);
            foreach (IzabranRadnik z in izbor.Where(x => x.DeSifra == deSifra))
            {
                if (z.Od < doVreme && z.Do > od)
                {
                    // Pravilo 8.18: pregledač i vozovođa u istoj ili susednoj stanici mogu imati poslove koji se preklapaju (istu smenu proverava Ponuda osoblja).
                    if (PonudaOsoblja.DeliSmenuUloga(uloga) && PonudaOsoblja.DeliSmenuUloga(z.Uloga) && PonudaOsoblja.IstaIliSusedna(k, z.StanicaID, stanica)) continue;
                    return false;
                }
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

        private static void Radnici(TestIzvestaj iz, int taskId, List<IzabranRadnik> izbor, ICollection<int> obradjena = null)
        {
            TaskOP t = TaskRepo.Jedan(taskId);
            if (t == null || !t.AktivanPlan || t.Osoblje.Count == 0) return;
            // Mesta koja je rasporedio raspored po smenama (ili za koja je smena bez čoveka) se ovde ne biraju ponovo.
            if (obradjena != null && t.Osoblje.All(m => obradjena.Contains(m.ID))) return;
            int? posao = t.Najave.Select(n => n.PosaoID).FirstOrDefault(x => x.HasValue);
            if (!posao.HasValue) throw new InvalidOperationException("task nije vezan za posao.");
            DateTime baza = (t.Od ?? DateTime.Today).Date;
            PlanKontekst k = PlanRepo.Ucitaj(baza.AddDays(-1), baza.AddDays(7));
            OsobljeKontekst o = ZadatakRepo.Kontekst(k, baza.AddDays(-1), baza.AddDays(7));
            // Test: plan raspoloživosti (smene, turnusi) nije unet, pa je svaki radnik raspoloživ ceo period (smena samo u memoriji).
            // Isključuju ga samo uneta odsustva (bolovanje, godišnji odmor i ostala iz OP_vOdsustvo), zadaci i kvalifikacije, kao u Ponudi osoblja.
            foreach (OsobaPlan x in o.Osobe)
                o.Smene.Add(new SmenaOsobe { DeSifra = x.DeSifra, Datum = baza.AddDays(-1), Vrsta = "TEST", Od = baza.AddDays(-2), Do = baza.AddDays(9), Izvor = "TEST" });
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
                if (obradjena != null && obradjena.Contains(m.ID)) continue;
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
                    if (!Stize(k, izbor, x.Osoba.DeSifra, m.Uloga, m.StanicaID, kraj, xOd, doVreme)) continue;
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
