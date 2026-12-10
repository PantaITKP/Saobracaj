using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Podaci
{
    // Taskovi (OP_022): čitanje i sve promene u jednoj transakciji, sa događajem na poslu najave (pravilo 3.9).
    internal static class TaskRepo
    {
        internal static TaskOP Jedan(int taskId)
        {
            using (var c = Db.Open())
                return Ucitaj(c, null, "SELECT @id", true, "@id", taskId).FirstOrDefault();
        }

        // Taskovi za izbor u Ponudi osoblja: otvoreni i lansirani, od pre 7 dana pa nadalje, aktivni za planiranje.
        internal static DataTable ZaIzborOsoblja()
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT t.ID, N'Task ' + CAST(t.ID AS nvarchar(10)) + N' · ' + ISNULL(STUFF((SELECT N', ' + ISNULL(tn.BrojNajave, CAST(tn.NajavaID AS nvarchar(20))) " +
                    "FROM planiranje.OP_TaskNajava tn WHERE tn.TaskID = t.ID FOR XML PATH(''), TYPE).value('.', 'nvarchar(400)'), 1, 2, N''), N'') + " +
                    "N' · ' + a.Naziv + N' – ' + b.Naziv + ISNULL(N' · ' + CONVERT(nvarchar(5), t.ETD, 104) + N' ' + CONVERT(nvarchar(5), t.ETD, 108), N'') + " +
                    "N' · osoblje: ' + CAST((SELECT COUNT(*) FROM planiranje.OP_TaskOsoblje o WHERE o.TaskID = t.ID) AS nvarchar(10)) AS Naziv " +
                    "FROM planiranje.OP_Task t JOIN planiranje.OP_Stanice a ON a.ID = t.StanicaOdID JOIN planiranje.OP_Stanice b ON b.ID = t.StanicaDoID " +
                    "WHERE t.Status IN (N'OTVOREN', N'LANSIRAN') AND (t.ETD IS NULL OR t.ETD >= DATEADD(day, -7, CAST(GETDATE() AS date)))" +
                    (ImaAktivanPlan(c) ? " AND t.AktivanPlan = 1" : "") + " ORDER BY t.ETD, t.ID");
        }

        // Radno mesto taska (ko, gde, kada). Menja se dok mu zadatak nije poslat.
        internal static void SacuvajOsobu(TaskOP t, TaskOsoba o)
        {
            if (o.Do <= o.Od) throw new InvalidOperationException("Kraj radnog mesta mora biti posle početka.");
            if (t.Status == StatusTaska.Storniran || t.Status == StatusTaska.Zavrsen)
                throw new InvalidOperationException("Task " + t.ID + " je " + StatusTaska.Naziv(t.Status).ToLowerInvariant() + ".");
            if (o.ID == 0 && !t.AktivanPlan) throw new InvalidOperationException("Task " + t.ID + ": " + UslovAktivan);
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Task_" + t.ID);
                    bool auto = TaskVrsteRepo.Ima(c, tx);
                    if (o.Uloga == PonudaOsoblja.UlogaPomocnik && !auto)
                        throw new InvalidOperationException("Radno mesto „Pomoćnik mašinovođe“ traži skriptu OP_054_TaskOsobljeAuto.sql na bazi.");
                    if (o.ID == 0)
                    {
                        o.Izvor = TaskOsoba.IzvorRucno;
                        UpisiMesto(c, tx, t.ID, o, auto);
                    }
                    else
                    {
                        ProveriBezZadatka(c, tx, o);
                        // Ručno izmenjeno automatsko mesto postaje ručno.
                        PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                            "UPDATE planiranje.OP_TaskOsoblje SET StanicaID=@s, Od=@od, Do=@do, Napomena=@n" + (auto ? ", Izvor=N'RUCNO'" : "") + " WHERE ID=@id AND RowVer=@rv",
                            "@s", o.StanicaID, "@od", o.Od, "@do", o.Do, "@n", (object)o.Napomena, "@id", o.ID, "@rv", o.RowVer);
                    }
                    Dogadjaj(c, tx, new[] { t }, "TASK_OSOBLJE", "Task " + t.ID + ": " + TaskOsoba.NazivUloge(o.Uloga) + " " + o.Od.ToString("dd.MM. HH:mm") + " – " + o.Do.ToString("dd.MM. HH:mm") + (o.ID == 0 ? " dodat." : " izmenjen."));
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        internal static void ObrisiOsobu(TaskOP t, TaskOsoba o)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Task_" + t.ID);
                    ProveriBezZadatka(c, tx, o);
                    // Zadaci bez odgovora ili odbijeni ostaju u evidenciji, bez veze sa radnim mestom.
                    using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_Zadatak SET TaskOsobljeID = NULL WHERE TaskOsobljeID = @id", "@id", o.ID))
                        cmd.ExecuteNonQuery();
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx, "DELETE planiranje.OP_TaskOsoblje WHERE ID=@id AND RowVer=@rv", "@id", o.ID, "@rv", o.RowVer);
                    Dogadjaj(c, tx, new[] { t }, "TASK_OSOBLJE", "Task " + t.ID + ": " + TaskOsoba.NazivUloge(o.Uloga) + " uklonjen.");
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        private static void ProveriBezZadatka(SqlConnection c, SqlTransaction tx, TaskOsoba o)
        {
            using (var cmd = Db.Command(c, tx, "SELECT COUNT(*) FROM planiranje.OP_Zadatak WHERE TaskOsobljeID = @id AND Status IN (N'POSLAT', N'PRIHVACEN')", "@id", o.ID))
                if (Convert.ToInt32(cmd.ExecuteScalar()) > 0)
                    throw new InvalidOperationException(TaskOsoba.NazivUloge(o.Uloga) + ": zadatak je već poslat (" + o.Osoba + "). Prvo ga treba odbiti u Ponudi osoblja.");
        }

        private static bool ImaPoslatZadatak(SqlConnection c, SqlTransaction tx, int mestoId)
        {
            using (var cmd = Db.Command(c, tx, "SELECT COUNT(*) FROM planiranje.OP_Zadatak WHERE TaskOsobljeID = @id AND Status IN (N'POSLAT', N'PRIHVACEN')", "@id", mestoId))
                return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        // Izvor i lokomotiva se upisuju tek posle OP_054.
        private static void UpisiMesto(SqlConnection c, SqlTransaction tx, int taskId, TaskOsoba o, bool auto)
        {
            using (var cmd = Db.Command(c, tx,
                "INSERT planiranje.OP_TaskOsoblje (TaskID, Uloga, StanicaID, Od, Do, Napomena, Kreirao" + (auto ? ", Izvor, LokomotivaID" : "") + ") " +
                "VALUES (@t, @u, @s, @od, @do, @n, @k" + (auto ? ", @iz, @lok" : "") + ")",
                "@t", taskId, "@u", o.Uloga, "@s", o.StanicaID, "@od", o.Od, "@do", o.Do, "@n", (object)o.Napomena, "@k", PlaniranjeDb.Korisnik,
                "@iz", o.Izvor ?? TaskOsoba.IzvorRucno, "@lok", (object)o.LokomotivaID))
                cmd.ExecuteNonQuery();
        }

        private static void ObrisiMesto(SqlConnection c, SqlTransaction tx, int mestoId)
        {
            using (var cmd = Db.Command(c, tx,
                "UPDATE planiranje.OP_Zadatak SET TaskOsobljeID = NULL WHERE TaskOsobljeID = @id; DELETE planiranje.OP_TaskOsoblje WHERE ID = @id", "@id", mestoId))
                cmd.ExecuteNonQuery();
        }

        // Vrsta i oznaka da je task popunjen po pravilima (prvo popunjavanje ostaje upisano).
        private static void OznaciPopunjen(SqlConnection c, SqlTransaction tx, int taskId, string vrsta)
        {
            using (var cmd = Db.Command(c, tx,
                "UPDATE planiranje.OP_Task SET VrstaTaska = @v, OsobljePopunjeno = ISNULL(OsobljePopunjeno, SYSDATETIME()), OsobljePopunio = ISNULL(OsobljePopunio, @k) WHERE ID = @id",
                "@v", (object)vrsta, "@k", PlaniranjeDb.Korisnik, "@id", taskId))
                cmd.ExecuteNonQuery();
        }

        // Pravilo 8.15: pri nastanku taska (izbor rute, split, spajanje) radna mesta se dodaju sama, jednom po tasku,
        // samo aktivnom tasku sa polaskom. Postojeća mesta ostaju, a dodaju se ona koja nedostaju.
        private static void PopuniAutomatski(SqlConnection c, SqlTransaction tx, IEnumerable<int> taskovi)
        {
            if (!TaskVrsteRepo.Ima(c, tx)) return;
            PravilaOsoblja pravila = null;
            foreach (int id in taskovi)
            {
                TaskOP t = Ucitaj(c, tx, "SELECT @id", false, "@id", id).FirstOrDefault();
                if (t == null || !t.AktivanPlan || t.OsobljePopunjeno.HasValue || !t.Od.HasValue || !t.Otvoren) continue;
                if (pravila == null) pravila = TaskVrsteRepo.Ucitaj(c, tx);
                string vrsta = RadnaMestaTaska.Vrsta(t, pravila);
                if (vrsta == null) continue;
                List<TaskOsoba> nova = RadnaMestaTaska.Predlog(t, vrsta, pravila, new List<string>()).Where(x => x.Ukljuceno).Select(x => x.Mesto).ToList();
                foreach (TaskOsoba m in nova) UpisiMesto(c, tx, t.ID, m, true);
                OznaciPopunjen(c, tx, t.ID, vrsta);
                if (nova.Count > 0)
                    Dogadjaj(c, tx, new[] { t }, "TASK_OSOBLJE", "Task " + t.ID + " (" + pravila.NazivVrste(vrsta) + "): automatski dodato radnih mesta: " + nova.Count + ".");
            }
        }

        // Dugme „Popuni radna mesta“: vrsta koju je korisnik potvrdio i izabrana mesta; postojeća se ne menjaju.
        internal static void PopuniOsoblje(TaskOP t, string vrsta, List<TaskOsoba> mesta)
        {
            if (t.Status == StatusTaska.Storniran || t.Status == StatusTaska.Zavrsen)
                throw new InvalidOperationException("Task " + t.ID + " je " + StatusTaska.Naziv(t.Status).ToLowerInvariant() + ".");
            if (!t.AktivanPlan) throw new InvalidOperationException("Task " + t.ID + ": " + UslovAktivan);
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    if (!TaskVrsteRepo.Ima(c, tx)) throw new InvalidOperationException("Popunjavanje radnih mesta traži skriptu OP_054_TaskOsobljeAuto.sql na bazi.");
                    Db.Lock(c, tx, "OP_Task_" + t.ID);
                    foreach (TaskOsoba m in mesta)
                    {
                        if (m.Do <= m.Od) throw new InvalidOperationException(TaskOsoba.NazivUloge(m.Uloga) + ": kraj radnog mesta mora biti posle početka.");
                        m.Izvor = TaskOsoba.IzvorAuto;
                        UpisiMesto(c, tx, t.ID, m, true);
                    }
                    OznaciPopunjen(c, tx, t.ID, vrsta);
                    Dogadjaj(c, tx, new[] { t }, "TASK_OSOBLJE", "Task " + t.ID + ": popunjena radna mesta (" + vrsta + "), dodato: " + mesta.Count + ".");
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Na svaku lokomotivu taska ide jedan mašinovođa: za vučnu je u pravilima vrste, a za svaku dodatnu se dodaje ovde.
        // Mesto lokomotive koja je skinuta ili postala vučna prelazi na dodatnu lokomotivu bez mašinovođe, a višak se briše
        // ako mu zadatak nije poslat. Mašinovođa koga je korisnik uklonio za lokomotivu koja ostaje ne vraća se (samo upozorenje).
        private static void UskladiMasinovodje(SqlConnection c, SqlTransaction tx, TaskOP t, List<TaskLokomotiva> stare, List<TaskLokomotiva> nove, List<string> upozorenja)
        {
            TaskOP sada = Ucitaj(c, tx, "SELECT @id", true, "@id", t.ID).FirstOrDefault();
            if (sada == null) return;
            List<TaskLokomotiva> dodatne = nove.Where(l => l.Uloga != TaskLokomotiva.Vucna).ToList();
            List<TaskOsoba> vezana = sada.Osoblje.Where(o => o.LokomotivaID.HasValue).ToList();
            List<TaskOsoba> slobodna = vezana.Where(o => !dodatne.Any(l => l.LokomotivaID == o.LokomotivaID)).ToList();
            foreach (TaskLokomotiva l in dodatne.Where(l => !vezana.Any(o => o.LokomotivaID == l.LokomotivaID)))
            {
                TaskOsoba m = RadnaMestaTaska.MasinovodjaLokomotive(t, l);
                TaskOsoba prenos = slobodna.FirstOrDefault(o => !ImaPoslatZadatak(c, tx, o.ID));
                if (prenos != null)
                {
                    slobodna.Remove(prenos);
                    using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_TaskOsoblje SET LokomotivaID = @l, Napomena = @n WHERE ID = @id",
                        "@l", l.LokomotivaID, "@n", m.Napomena, "@id", prenos.ID))
                        cmd.ExecuteNonQuery();
                }
                else if (!stare.Any(x => x.LokomotivaID == l.LokomotivaID))
                {
                    if (m.Do > m.Od) UpisiMesto(c, tx, t.ID, m, true);
                }
                else upozorenja.Add("Lokomotiva " + l.Broj + " nema mašinovođu.");
            }
            foreach (TaskOsoba o in slobodna)
            {
                if (ImaPoslatZadatak(c, tx, o.ID))
                    upozorenja.Add(TaskOsoba.NazivUloge(o.Uloga) + (o.Napomena != null ? " (" + o.Napomena + ")" : "") + ": zadatak je već poslat (" + o.Osoba
                        + "), pa mesto ostaje. Zadatak treba odbiti u Ponudi osoblja.");
                else ObrisiMesto(c, tx, o.ID);
            }
            // Pomoćnik prati vučnu lokomotivu, ali se ne dodaje sam: samo upozorenje.
            if (nove.Any(l => l.Uloga == TaskLokomotiva.Vucna) && !sada.Osoblje.Any(o => o.Uloga == PonudaOsoblja.UlogaPomocnik))
            {
                PravilaOsoblja pravila = TaskVrsteRepo.Ucitaj(c, tx);
                var provera = new TaskOP { ID = t.ID, Lokomotive = nove, Stanice = sada.Stanice, VrstaTaska = sada.VrstaTaska };
                string vrsta = RadnaMestaTaska.Vrsta(provera, pravila);
                if (pravila.PogonVucne(provera) == "D" && pravila.Pravila.Any(p => p.VrstaTaska == vrsta && p.Uloga == PonudaOsoblja.UlogaPomocnik))
                    upozorenja.Add("Vučna lokomotiva je dizel, a task nema pomoćnika mašinovođe. Dodajte ga dugmetom „Popuni radna mesta“.");
            }
        }

        internal static List<TaskOP> ZaNajavu(int najavaId, bool saStorniranim)
        {
            using (var c = Db.Open())
                return Ucitaj(c, null, "SELECT TaskID FROM planiranje.OP_TaskNajava WHERE NajavaID = @n", saStorniranim, "@n", najavaId);
        }

        // Taskovi najava iz perioda i taskovi koji polaze u periodu.
        internal static List<TaskOP> ZaPeriod(DateTime od, DateTime doDatuma, bool saStorniranim)
        {
            using (var c = Db.Open())
                return Ucitaj(c, null,
                    "SELECT tn.TaskID FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_vPosao p ON p.ID = tn.PosaoID WHERE " + PlanRepo.UPeriodu +
                    // I task koji je krenuo pre perioda, a još traje u njemu (kraj je ETA, a bez nje ETD).
                    "UNION SELECT t.ID FROM planiranje.OP_Task t WHERE t.ETD < @do AND COALESCE(t.ETA, t.ETD) >= @od " +
                    // Otvoren task bez ETD-a se vidi u svakom periodu, da ne nestane dok mu se ne upiše vreme.
                    "UNION SELECT t.ID FROM planiranje.OP_Task t WHERE t.ETD IS NULL AND t.Status = N'OTVOREN'",
                    saStorniranim, "@od", od, "@do", doDatuma);
        }

        // Od najranijeg polaska do najkasnijeg kraja otvorenih taskova (ili samo onih koji kasne), po datumu.
        internal static Tuple<DateTime?, DateTime?> PeriodOtvorenih(bool samoKasne)
        {
            using (var c = Db.Open())
            {
                DataRow r = Db.Table(c, null,
                    "SELECT MIN(CAST(t.ETD AS date)) AS Od, MAX(CAST(COALESCE(t.ETA, t.ETD) AS date)) AS Do FROM planiranje.OP_Task t " +
                    "WHERE " + KarticeRepo.OtvorenTask + " AND t.ETD IS NOT NULL" +
                    (samoKasne ? " AND CAST(COALESCE(t.ETA, t.ETD) AS date) < CAST(SYSDATETIME() AS date)" : "")).Rows[0];
                return Tuple.Create(PlanRepo.Dat(r, "Od"), PlanRepo.Dat(r, "Do"));
            }
        }

        // idUpit vraća kolonu ID-jeva taskova; isti argumenti važe za sva četiri upita.
        private static List<TaskOP> Ucitaj(SqlConnection c, SqlTransaction tx, string idUpit, bool saStorniranim, params object[] args)
        {
            var poId = new Dictionary<int, TaskOP>();
            bool aktivan = ImaAktivanPlan(c, tx), auto = TaskVrsteRepo.Ima(c, tx), kasnjenje = ImaKasnjenje(c, tx);
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT t.ID, t.Km, t.BrutoT, t.BrojKola, t.DuzinaM, t.TipKola, t.ETD, t.ATD, t.ETA, t.ATA, t.Status, t.Nastanak, t.OpisRute, t.Napomena, t.TrajanjeMin, t.RowVer" +
                (aktivan ? ", t.AktivanPlan" : "") + (kasnjenje ? ", t.KasnjenjeMin, t.CekanjeMin" : "") + (auto ? ", t.VrstaTaska, t.OsobljePopunjeno " : " ") +
                "FROM planiranje.OP_Task t WHERE t.ID IN (" + idUpit + ")" + (saStorniranim ? "" : " AND t.Status <> N'STORNIRAN'"), args).Rows)
                poId[Convert.ToInt32(r["ID"])] = new TaskOP
                {
                    ID = Convert.ToInt32(r["ID"]),
                    Km = PlanRepo.Dec(r, "Km") ?? 0,
                    BrutoT = PlanRepo.Dec(r, "BrutoT") ?? 0,
                    BrojKola = Convert.ToInt32(r["BrojKola"]),
                    DuzinaM = PlanRepo.Dec(r, "DuzinaM"),
                    TipKola = r.IsNull("TipKola") ? null : Convert.ToString(r["TipKola"]),
                    ETD = PlanRepo.Dat(r, "ETD"),
                    ATD = PlanRepo.Dat(r, "ATD"),
                    ETA = PlanRepo.Dat(r, "ETA"),
                    ATA = PlanRepo.Dat(r, "ATA"),
                    Status = Convert.ToString(r["Status"]),
                    Nastanak = Convert.ToString(r["Nastanak"]),
                    OpisRute = r.IsNull("OpisRute") ? null : Convert.ToString(r["OpisRute"]),
                    Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"]),
                    RowVer = (byte[])r["RowVer"],
                    TrajanjeMin = PlanRepo.Ceo(r, "TrajanjeMin"),
                    KasnjenjeMin = kasnjenje ? PlanRepo.Ceo(r, "KasnjenjeMin") ?? 0 : 0,
                    CekanjeMin = kasnjenje ? PlanRepo.Ceo(r, "CekanjeMin") ?? 0 : 0,
                    AktivanPlan = !aktivan || r.IsNull("AktivanPlan") || Convert.ToBoolean(r["AktivanPlan"]),
                    VrstaTaska = !auto || r.IsNull("VrstaTaska") ? null : Convert.ToString(r["VrstaTaska"]),
                    OsobljePopunjeno = auto ? PlanRepo.Dat(r, "OsobljePopunjeno") : null
                };
            if (poId.Count == 0) return new List<TaskOP>();

            TaskOP t;
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT s.TaskID, s.StanicaID, s.Km, s.PrugaID, s.TrasaID FROM planiranje.OP_TaskStanica s WHERE s.TaskID IN (" + idUpit + ") ORDER BY s.TaskID, s.RB", args).Rows)
                if (poId.TryGetValue(Convert.ToInt32(r["TaskID"]), out t))
                    t.Stanice.Add(new TaskStanica { StanicaID = Convert.ToInt32(r["StanicaID"]), Km = PlanRepo.Dec(r, "Km") ?? 0, PrugaID = PlanRepo.Ceo(r, "PrugaID"), TrasaID = PlanRepo.Ceo(r, "TrasaID") });
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT v.TaskID, v.NajavaID, v.PosaoID, v.BrojNajave, v.KmOd, v.KmDo, v.RBDela, v.NajavaBrutoT, v.NajavaBrojKola, v.DeoRute, v.DelovaBruto " +
                "FROM planiranje.OP_vTaskNajava v WHERE v.TaskID IN (" + idUpit + ") ORDER BY v.TaskID, v.NajavaID", args).Rows)
                if (poId.TryGetValue(Convert.ToInt32(r["TaskID"]), out t))
                    t.Najave.Add(new TaskNajavaDeo
                    {
                        NajavaID = Convert.ToInt32(r["NajavaID"]),
                        PosaoID = PlanRepo.Ceo(r, "PosaoID"),
                        BrojNajave = r.IsNull("BrojNajave") ? Convert.ToString(r["NajavaID"]) : Convert.ToString(r["BrojNajave"]).Trim(),
                        KmOd = PlanRepo.Dec(r, "KmOd") ?? 0,
                        KmDo = PlanRepo.Dec(r, "KmDo") ?? 0,
                        RBDela = Convert.ToInt32(r["RBDela"]),
                        BrutoT = PlanRepo.Dec(r, "NajavaBrutoT") ?? 0,
                        BrojKola = Convert.ToInt32(r["NajavaBrojKola"]),
                        DeoRute = PlanRepo.Ceo(r, "DeoRute"),
                        DelovaBruto = PlanRepo.Ceo(r, "DelovaBruto")
                    });
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT l.TaskID, l.LokomotivaID, l.Uloga, o.Broj FROM planiranje.OP_TaskLokomotiva l JOIN planiranje.OP_Lokomotive o ON o.ID = l.LokomotivaID " +
                "WHERE l.TaskID IN (" + idUpit + ") ORDER BY l.TaskID, CASE l.Uloga WHEN N'VUCNA' THEN 0 ELSE 1 END, l.RB", args).Rows)
                if (poId.TryGetValue(Convert.ToInt32(r["TaskID"]), out t))
                    t.Lokomotive.Add(new TaskLokomotiva { LokomotivaID = Convert.ToInt32(r["LokomotivaID"]), Uloga = Convert.ToString(r["Uloga"]), Broj = Convert.ToString(r["Broj"]).Trim() });
            // Radna mesta, sa osobom iz aktivnog zadatka (inače poslednjeg).
            foreach (DataRow r in Db.Table(c, tx,
                "SELECT o.ID, o.TaskID, o.Uloga, o.StanicaID, o.Od, o.Do, o.Napomena, o.RowVer, z.Status AS StatusZadatka, os.Naziv AS Osoba" +
                (auto ? ", o.Izvor, o.LokomotivaID " : " ") +
                "FROM planiranje.OP_TaskOsoblje o " +
                "OUTER APPLY (SELECT TOP 1 x.Status, x.DeSifra FROM planiranje.OP_Zadatak x WHERE x.TaskOsobljeID = o.ID " +
                "ORDER BY CASE WHEN x.Status IN (N'POSLAT', N'PRIHVACEN') THEN 0 ELSE 1 END, x.ID DESC) z " +
                "LEFT JOIN planiranje.OP_vOsoblje os ON os.DeSifra = z.DeSifra " +
                "WHERE o.TaskID IN (" + idUpit + ") ORDER BY o.TaskID, o.Od, o.ID", args).Rows)
                if (poId.TryGetValue(Convert.ToInt32(r["TaskID"]), out t))
                    t.Osoblje.Add(new TaskOsoba
                    {
                        ID = Convert.ToInt32(r["ID"]),
                        TaskID = t.ID,
                        Uloga = Convert.ToString(r["Uloga"]),
                        StanicaID = Convert.ToInt32(r["StanicaID"]),
                        Od = Convert.ToDateTime(r["Od"]),
                        Do = Convert.ToDateTime(r["Do"]),
                        Napomena = r.IsNull("Napomena") ? null : Convert.ToString(r["Napomena"]),
                        RowVer = (byte[])r["RowVer"],
                        StatusZadatka = r.IsNull("StatusZadatka") ? null : Convert.ToString(r["StatusZadatka"]),
                        Osoba = r.IsNull("Osoba") ? null : Convert.ToString(r["Osoba"]).Trim(),
                        Izvor = auto ? Convert.ToString(r["Izvor"]) : TaskOsoba.IzvorRucno,
                        LokomotivaID = auto ? PlanRepo.Ceo(r, "LokomotivaID") : null
                    });

            // Redosled po najavi i ruti: deo rute (KmOd), pa redni broj bruto dela; broj taska ne određuje redosled.
            return poId.Values.Where(x => x.Stanice.Count >= 2)
                .OrderBy(x => x.Najave.Select(n => n.NajavaID).DefaultIfEmpty().Min())
                .ThenBy(x => x.Najave.Select(n => n.KmOd).DefaultIfEmpty().Min())
                .ThenBy(x => x.Najave.Select(n => n.RBDela).DefaultIfEmpty().Min())
                .ThenBy(x => x.Status == StatusTaska.Storniran ? 1 : 0)
                .ThenBy(x => x.ID).ToList();
        }

        // Aktivni taskovi najave, da korisnik pre pravljenja novog zna šta se stornira.
        internal static List<TaskOP> AktivniZaNajavu(int najavaId)
        {
            return ZaNajavu(najavaId, false);
        }

        // Task iz izabrane rute. Postojeći otvoreni taskovi najave se storniraju samo uz potvrdu korisnika.
        internal static int Kreiraj(TaskOP novi, bool stornirajPostojece)
        {
            int najava = novi.Najave[0].NajavaID;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_TaskNajava_" + najava);
                    // Postojeći taskovi istog pravca (posla); drugi pravac iste JOBS ima svoje taskove.
                    int posao = novi.Najave[0].PosaoID ?? 0;
                    List<TaskOP> postojeci = Ucitaj(c, tx, "SELECT TaskID FROM planiranje.OP_TaskNajava WHERE NajavaID = @n AND ISNULL(PosaoID, 0) = @p", false, "@n", najava, "@p", posao);
                    if (postojeci.Count > 0 && !stornirajPostojece)
                        throw new InvalidOperationException("Pravac već ima taskove. Osvežite prikaz.");
                    foreach (TaskOP p in postojeci)
                    {
                        TaskPravila.ProveriOtvoren(p);
                        Db.Lock(c, tx, "OP_Task_" + p.ID);
                        Storniraj(c, tx, p, "RUCNO");
                    }
                    int id = Upisi(c, tx, novi);
                    Prenumerisi(c, tx, najava);
                    Dogadjaj(c, tx, new[] { novi }, "TASK_NOV", "Task " + id + ": " + novi.OpisRute
                        + (postojeci.Count > 0 ? " Stornirani taskovi: " + string.Join(", ", postojeci.Select(p => p.ID)) + "." : ""));
                    PopuniAutomatski(c, tx, new[] { id });
                    tx.Commit();
                    return id;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Izbor rute na tasku: isti task (broj, lokomotive, osoblje) dobija stanice, pruge i trase izabrane rute.
        // Delovi rute iste najave posle ovog taska pomeraju km za razliku dužine (bruto delovi istog mesta ostaju).
        internal static void PromeniRutu(TaskOP stari, TaskOP novi)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Task_" + stari.ID);
                    ProveriVerziju(c, tx, stari);
                    TaskPravila.ProveriOtvoren(stari);
                    novi.TrajanjeMin = Trajanje(novi);
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                        "UPDATE planiranje.OP_Task SET Km=@km, ETA=@eta, TrajanjeMin=@traj, OpisRute=@opis, Izmenio=@k, Izmenjeno=SYSDATETIME() WHERE ID=@id AND RowVer=@rv",
                        "@km", novi.Km, "@eta", (object)novi.ETA, "@traj", novi.TrajanjeMin.Value, "@opis", (object)novi.OpisRute, "@k", PlaniranjeDb.Korisnik, "@id", stari.ID, "@rv", stari.RowVer);
                    using (var cmd = Db.Command(c, tx, "DELETE planiranje.OP_TaskStanica WHERE TaskID = @t", "@t", stari.ID))
                        cmd.ExecuteNonQuery();
                    for (int i = 0; i < novi.Stanice.Count; i++)
                    {
                        TaskStanica s = novi.Stanice[i];
                        using (var cmd = Db.Command(c, tx, "INSERT planiranje.OP_TaskStanica (TaskID, RB, StanicaID, Km, PrugaID, TrasaID) VALUES (@t, @rb, @s, @km, @p, @tr)",
                            "@t", stari.ID, "@rb", i + 1, "@s", s.StanicaID, "@km", s.Km, "@p", (object)s.PrugaID, "@tr", (object)s.TrasaID))
                            cmd.ExecuteNonQuery();
                    }
                    decimal razlika = novi.Km - stari.Km;
                    foreach (TaskNajavaDeo n in stari.Najave)
                    {
                        if (razlika != 0)
                            using (var cmd = Db.Command(c, tx,
                                "UPDATE tn SET KmOd = tn.KmOd + @r, KmDo = tn.KmDo + @r FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID " +
                                "WHERE tn.NajavaID = @n AND ISNULL(tn.PosaoID, 0) = @p AND tn.TaskID <> @id AND t.Status <> N'STORNIRAN' AND tn.KmOd >= @do AND tn.KmOd <> @od",
                                "@r", razlika, "@n", n.NajavaID, "@p", n.PosaoID ?? 0, "@id", stari.ID, "@do", n.KmDo, "@od", n.KmOd))
                                cmd.ExecuteNonQuery();
                        using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_TaskNajava SET KmDo = KmOd + @km WHERE TaskID = @id AND NajavaID = @n",
                            "@km", novi.Km, "@id", stari.ID, "@n", n.NajavaID))
                            cmd.ExecuteNonQuery();
                    }
                    ProveriLokomotive(c, tx, novi);
                    Dogadjaj(c, tx, new[] { stari }, "TASK_RUTA", "Task " + stari.ID + ": " + novi.OpisRute);
                    // Nova ruta menja trajanje: ETA ovog taska i polasci sledećih.
                    PreracunajNiz(c, tx, stari);
                    // Početni task posle izbora rute; već popunjen task se ne dira.
                    PopuniAutomatski(c, tx, new[] { stari.ID });
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Split rute, split bruta i spajanje: izvorni taskovi se storniraju, a novi dobijaju status Otvoren.
        internal static List<int> Zameni(IList<TaskOP> izvorni, IList<TaskOP> novi, string vrsta)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    foreach (TaskOP t in izvorni.OrderBy(x => x.ID))
                    {
                        Db.Lock(c, tx, "OP_Task_" + t.ID);
                        ProveriVerziju(c, tx, t);
                        TaskPravila.ProveriOtvoren(t);
                    }
                    foreach (TaskOP t in izvorni) Storniraj(c, tx, t, vrsta);
                    var ids = new List<int>();
                    foreach (TaskOP n in novi)
                    {
                        n.Nastanak = vrsta;
                        int id = Upisi(c, tx, n);
                        ids.Add(id);
                        foreach (TaskOP t in izvorni)
                            using (var cmd = Db.Command(c, tx, "INSERT planiranje.OP_TaskVeza (TaskID, IzvorniTaskID, Vrsta) VALUES (@t, @i, @v)", "@t", id, "@i", t.ID, "@v", vrsta))
                                cmd.ExecuteNonQuery();
                    }
                    foreach (TaskOP n in novi) ProveriLokomotive(c, tx, n);
                    foreach (int najava in izvorni.Concat(novi).SelectMany(x => x.Najave).Select(x => x.NajavaID).Distinct())
                        Prenumerisi(c, tx, najava);
                    // Vremena novih delova i taskova posle njih idu nizom od prvog novog dela.
                    foreach (TaskNajavaDeo n in novi.SelectMany(x => x.Najave).GroupBy(x => new { x.NajavaID, P = x.PosaoID ?? 0 }).Select(g => g.First()))
                        PreracunajNiz(c, tx, n.NajavaID, n.PosaoID, ids);
                    // Posle preračuna vremena, da radna mesta dobiju vremena novih delova.
                    PopuniAutomatski(c, tx, ids);
                    Dogadjaj(c, tx, izvorni.Concat(novi), "TASK_" + vrsta, NastanakTaska.Naziv(vrsta) + ": task " + string.Join(", ", izvorni.Select(x => x.ID))
                        + " → " + string.Join(", ", ids) + ".");
                    tx.Commit();
                    return ids;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Za probni rad: briše sve taskove najave (i stornirane) i sve taskove spojene sa njima, pa najava kreće od početka.
        // Vraća broj obrisanih taskova; na posao se upisuje događaj TASK_BRISANJE.
        internal static int ObrisiZaNajavu(int najavaId)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_TaskNajava_" + najavaId);
                    const string taskovi = "SELECT TaskID FROM planiranje.OP_TaskNajava WHERE NajavaID = @n";
                    DataTable posloviNajava = Db.Table(c, tx,
                        "SELECT DISTINCT PosaoID FROM planiranje.OP_TaskNajava WHERE PosaoID IS NOT NULL AND TaskID IN (" + taskovi + ")", "@n", najavaId);
                    int broj;
                    using (var cmd = Db.Command(c, tx, "SELECT COUNT(*) FROM planiranje.OP_Task WHERE ID IN (" + taskovi + ")", "@n", najavaId))
                        broj = Convert.ToInt32(cmd.ExecuteScalar());
                    // OP_TaskVeza nema kaskadno brisanje (dve veze na OP_Task); ostale tabele taskova se brišu kaskadno.
                    using (var cmd = Db.Command(c, tx,
                        "DELETE planiranje.OP_Zadatak WHERE TaskID IN (" + taskovi + "); " +
                        "DELETE planiranje.OP_TaskVeza WHERE TaskID IN (" + taskovi + ") OR IzvorniTaskID IN (" + taskovi + "); " +
                        "DELETE planiranje.OP_Task WHERE ID IN (" + taskovi + ");", "@n", najavaId))
                        cmd.ExecuteNonQuery();
                    foreach (DataRow r in posloviNajava.Rows)
                        DogadjajRepo.Upisi(c, tx, Convert.ToInt32(r["PosaoID"]), "TASK_BRISANJE", "Obrisani svi taskovi najave " + najavaId + " (" + broj + ").");
                    tx.Commit();
                    return broj;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // OP_045: kolona AktivanPlan na OP_Task; dok skripta nije puštena, svaki task je aktivan.
        internal static bool ImaAktivanPlan(SqlConnection c, SqlTransaction tx = null)
        {
            return !Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.OP_Task', 'AktivanPlan') AS a").Rows[0].IsNull("a");
        }

        // OP_060: kolona KasnjenjeMin na OP_Task i tabela OP_TaskKasnjenje; dok skripta nije puštena, kašnjenje je 0 i ne upisuje se.
        internal static bool ImaKasnjenje(SqlConnection c, SqlTransaction tx = null)
        {
            return !Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.OP_Task', 'KasnjenjeMin') AS a").Rows[0].IsNull("a");
        }

        internal const string KasnjenjePolazak = "POLAZAK", KasnjenjeVoznja = "VOZNJA";

        // Pravilo 8.16: kašnjenje polaska pomera ETD otvorenog taska bez ATD-a; kašnjenje u vožnji se sabira u KasnjenjeMin i pomera ETA.
        // Negativni minuti ispravljaju raniji unos. Posle upisa se niz taskova pravca preračunava kao posle izmene vremena.
        internal static void UpisiKasnjenje(TaskOP t, string vrsta, int minuta, int? stanicaId, string razlog)
        {
            if (minuta == 0) throw new InvalidOperationException("Upišite broj minuta kašnjenja (negativan broj ispravlja raniji unos).");
            if (t.Status == StatusTaska.Storniran || t.Status == StatusTaska.Zavrsen)
                throw new InvalidOperationException("Task " + t.ID + " je " + StatusTaska.Naziv(t.Status).ToLowerInvariant() + ": kašnjenje se ne upisuje.");
            DateTime? etd = t.ETD;
            int kasnjenje = t.KasnjenjeMin;
            if (vrsta == KasnjenjePolazak)
            {
                if (!t.Otvoren || t.ATD.HasValue)
                    throw new InvalidOperationException("Task " + t.ID + " je krenuo: kašnjenje polaska se upisuje samo otvorenom tasku bez ATD-a. Upišite kašnjenje u vožnji.");
                if (!t.ETD.HasValue) throw new InvalidOperationException("Task " + t.ID + " nema ETD. Upišite ga dugmetom „Vremena“.");
                etd = t.ETD.Value.AddMinutes(minuta);
            }
            else if (vrsta == KasnjenjeVoznja)
            {
                if (!t.Od.HasValue) throw new InvalidOperationException("Task " + t.ID + " nema ETD ni ATD, pa nema ni ETA koja bi kasnila.");
                kasnjenje += minuta;
                if (kasnjenje < 0) throw new InvalidOperationException("Ukupno kašnjenje u vožnji ne može biti manje od 0 (task " + t.ID + " ima " + t.KasnjenjeMin + " min).");
            }
            else throw new ArgumentException("Nepoznata vrsta kašnjenja: " + vrsta);
            DateTime? eta = TaskPravila.RacunajEta(etd, t.ATD, (t.TrajanjeMin ?? Trajanje(t)) + kasnjenje, t.ETA);
            string opis = "Task " + t.ID + ": " + (vrsta == KasnjenjePolazak ? "kasni polazak " : "kašnjenje u vožnji ") + (minuta > 0 ? "+" : "") + minuta + " min"
                + (string.IsNullOrWhiteSpace(razlog) ? "" : " (" + razlog.Trim() + ")") + " → ETD " + Vreme(etd) + ", ETA " + Vreme(eta) + ".";
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    if (!ImaKasnjenje(c, tx)) throw new InvalidOperationException("Kašnjenje traži skriptu OP_060_TaskKasnjenje.sql na bazi.");
                    Db.Lock(c, tx, "OP_Task_" + t.ID);
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                        "UPDATE planiranje.OP_Task SET ETD=@etd, ETA=@eta, KasnjenjeMin=@kas, Izmenio=@k, Izmenjeno=SYSDATETIME() WHERE ID=@id AND RowVer=@rv AND Status <> N'STORNIRAN'",
                        "@etd", (object)etd, "@eta", (object)eta, "@kas", kasnjenje, "@k", PlaniranjeDb.Korisnik, "@id", t.ID, "@rv", t.RowVer);
                    using (var cmd = Db.Command(c, tx,
                        "INSERT planiranje.OP_TaskKasnjenje (TaskID, Vrsta, Minuta, StanicaID, Razlog, ETD, ETA, Uneo) VALUES (@t, @v, @m, @s, @r, @etd, @eta, @k)",
                        "@t", t.ID, "@v", vrsta, "@m", minuta, "@s", (object)stanicaId, "@r", string.IsNullOrWhiteSpace(razlog) ? (object)null : razlog.Trim(),
                        "@etd", (object)etd, "@eta", (object)eta, "@k", PlaniranjeDb.Korisnik))
                        cmd.ExecuteNonQuery();
                    ProveriLokomotive(c, tx, new TaskOP { ID = t.ID, ETD = etd, ATD = t.ATD, ETA = eta, ATA = t.ATA, TrajanjeMin = t.TrajanjeMin, Lokomotive = t.Lokomotive });
                    Dogadjaj(c, tx, new[] { t }, "TASK_KASNJENJE", opis);
                    if (vrsta == KasnjenjePolazak) ZapamtiCekanje(c, tx, t, etd);
                    PreracunajNiz(c, tx, t);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Pravilo 8.16: ručno postavljen ETD otvorenog taska pamti se kao čekanje posle dolaska prethodnog taska pravca,
        // da ga preračun niza od ranijeg taska ne vrati na dolazak prethodnog. Bez OP_060 ništa ne radi.
        private static void ZapamtiCekanje(SqlConnection c, SqlTransaction tx, TaskOP t, DateTime? etd)
        {
            if (!ImaKasnjenje(c, tx)) return;
            DateTime? dolazak = null;
            foreach (TaskNajavaDeo n in t.Najave.GroupBy(x => new { x.NajavaID, P = x.PosaoID ?? 0 }).Select(g => g.First()))
            {
                List<TaskOP> niz = Ucitaj(c, tx, "SELECT TaskID FROM planiranje.OP_TaskNajava WHERE NajavaID = @n AND ISNULL(PosaoID, 0) = @p", false,
                    "@n", n.NajavaID, "@p", n.PosaoID ?? 0);
                int i = niz.FindIndex(x => x.ID == t.ID);
                DateTime? d = i > 0 ? niz[i - 1].ATA ?? niz[i - 1].ETA : null;
                if (d.HasValue && (!dolazak.HasValue || d.Value > dolazak.Value)) dolazak = d;
            }
            int cekanje = TaskPravila.Cekanje(etd, dolazak);
            if (cekanje == t.CekanjeMin) return;
            using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_Task SET CekanjeMin=@c WHERE ID=@id", "@c", cekanje, "@id", t.ID))
                cmd.ExecuteNonQuery();
            t.CekanjeMin = cekanje;
        }

        // Svi taskovi JOBS-ova datog taska (pre i posle izmene vremena, za obaveštenje o radnim mestima); NajavaID u OP_TaskNajava je ID JOBS-a.
        internal static List<TaskOP> TaskoviJobsa(TaskOP t)
        {
            var lista = new List<TaskOP>();
            foreach (int jobs in t.Najave.Select(x => x.NajavaID).Distinct())
                lista.AddRange(ZaNajavu(jobs, false).Where(x => lista.All(y => y.ID != x.ID)));
            return lista;
        }

        // Radno mesto pomereno za novim vremenima taska (korisnik bira u DijalogRadnaMesta). Mesto sa poslatim ili prihvaćenim
        // zadatkom pomera i vreme zadatka; događaj kaže da radniku treba javiti.
        internal sealed class PomeranjeMesta
        {
            internal TaskOP Task;
            internal TaskOsoba Mesto;
            internal DateTime NovoOd;
            internal DateTime NovoDo;
        }

        internal static void PomeriMesta(IList<PomeranjeMesta> lista)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    foreach (var g in lista.GroupBy(p => p.Task.ID))
                    {
                        TaskOP t = g.First().Task;
                        Db.Lock(c, tx, "OP_Task_" + t.ID);
                        var opis = new List<string>();
                        foreach (PomeranjeMesta p in g)
                        {
                            if (p.NovoDo <= p.NovoOd) throw new InvalidOperationException("Task " + t.ID + ", " + TaskOsoba.NazivUloge(p.Mesto.Uloga) + ": kraj mora biti posle početka.");
                            PlaniranjeDb.IzvrsiSaRowVer(c, tx, "UPDATE planiranje.OP_TaskOsoblje SET Od=@od, Do=@do WHERE ID=@id AND RowVer=@rv",
                                "@od", p.NovoOd, "@do", p.NovoDo, "@id", p.Mesto.ID, "@rv", p.Mesto.RowVer);
                            bool zadatak = ImaPoslatZadatak(c, tx, p.Mesto.ID);
                            if (zadatak)
                                using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_Zadatak SET Od=@od, Do=@do WHERE TaskOsobljeID=@id AND Status IN (N'POSLAT', N'PRIHVACEN')",
                                    "@od", p.NovoOd, "@do", p.NovoDo, "@id", p.Mesto.ID))
                                    cmd.ExecuteNonQuery();
                            opis.Add(TaskOsoba.NazivUloge(p.Mesto.Uloga) + (string.IsNullOrEmpty(p.Mesto.Osoba) ? "" : " (" + p.Mesto.Osoba + ")") + " "
                                + Vreme(p.Mesto.Od) + "–" + Vreme(p.Mesto.Do) + " → " + Vreme(p.NovoOd) + "–" + Vreme(p.NovoDo) + (zadatak ? ", zadatak poslat: javiti radniku" : ""));
                        }
                        Dogadjaj(c, tx, new[] { t }, "TASK_OSOBLJE", "Task " + t.ID + ", radna mesta prate vremena taska: " + string.Join("; ", opis) + ".");
                    }
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Uneta kašnjenja taskova JOBS-a, najnovija prva; null dok OP_060 nije puštena.
        internal static DataTable KasnjenjaZaJobs(int jobsId)
        {
            using (var c = Db.Open())
            {
                if (!ImaKasnjenje(c)) return null;
                return Db.Table(c, null,
                    "SELECT k.TaskID AS Task, CASE k.Vrsta WHEN N'POLAZAK' THEN N'Polazak (ETD)' ELSE N'Vožnja (ETA)' END AS Vrsta, k.Minuta, " +
                    "s.Naziv AS Stanica, k.Razlog, k.ETD AS [ETD posle], k.ETA AS [ETA posle], k.Uneo, k.Uneto " +
                    "FROM planiranje.OP_TaskKasnjenje k LEFT JOIN planiranje.OP_Stanice s ON s.ID = k.StanicaID " +
                    "WHERE k.TaskID IN (SELECT tn.TaskID FROM planiranje.OP_TaskNajava tn WHERE tn.NajavaID = @j) ORDER BY k.Uneto DESC, k.ID DESC",
                    "@j", jobsId);
            }
        }

        internal const string UslovAktivan = "Task nije aktivan za planiranje. Čekirajte „Aktivan za planiranje“ (ekran Taskovi ili JOBS).";

        // Aktivan za planiranje: isključuje se samo otvoren task, a uključuje svaki koji nije storniran ni završen.
        internal static void PostaviAktivan(TaskOP t, bool aktivan)
        {
            if (!aktivan && !t.Otvoren) throw new InvalidOperationException("Task " + t.ID + " je " + StatusTaska.Naziv(t.Status).ToLowerInvariant() + ": isključuje se samo otvoren task.");
            if (t.Status == StatusTaska.Storniran || t.Status == StatusTaska.Zavrsen) throw new InvalidOperationException("Task " + t.ID + " je " + StatusTaska.Naziv(t.Status).ToLowerInvariant() + ".");
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    if (!ImaAktivanPlan(c, tx)) throw new InvalidOperationException("Polje „Aktivan za planiranje“ traži skriptu OP_045_TaskAktivanPlan.sql na bazi.");
                    Db.Lock(c, tx, "OP_Task_" + t.ID);
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx, "UPDATE planiranje.OP_Task SET AktivanPlan=@a, Izmenio=@k, Izmenjeno=SYSDATETIME() WHERE ID=@id AND RowVer=@rv",
                        "@a", aktivan, "@k", PlaniranjeDb.Korisnik, "@id", t.ID, "@rv", t.RowVer);
                    Dogadjaj(c, tx, new[] { t }, "TASK_AKTIVAN", "Task " + t.ID + ": " + (aktivan ? "aktivan za planiranje." : "nije aktivan za planiranje."));
                    tx.Commit();
                    t.AktivanPlan = aktivan;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Jedna vučna, ostale potisak; preklapanje sa drugim taskom ili kalendarom lokomotive se ne može potvrditi.
        // Posle OP_054 svaka dodatna lokomotiva dobija mašinovođu (pravilo 8.15); vraća upozorenja za korisnika.
        internal static List<string> SacuvajLokomotive(TaskOP t, List<TaskLokomotiva> lokomotive)
        {
            var upozorenja = new List<string>();
            // Neaktivnom tasku se lokomotive samo uklanjaju.
            if (!t.AktivanPlan && lokomotive.Count > 0) throw new InvalidOperationException("Task " + t.ID + ": " + UslovAktivan);
            if (lokomotive.Count > 0 && lokomotive.Count(l => l.Uloga == TaskLokomotiva.Vucna) != 1)
                throw new InvalidOperationException("Task ima tačno jednu vučnu lokomotivu, a ostale su potisak.");
            if (lokomotive.Select(l => l.LokomotivaID).Distinct().Count() != lokomotive.Count)
                throw new InvalidOperationException("Ista lokomotiva je dodata dva puta.");
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Task_" + t.ID);
                    ProveriVerziju(c, tx, t);
                    TaskPravila.ProveriOtvoren(t);
                    using (var cmd = Db.Command(c, tx, "DELETE planiranje.OP_TaskLokomotiva WHERE TaskID = @t", "@t", t.ID))
                        cmd.ExecuteNonQuery();
                    UpisiLokomotive(c, tx, t.ID, lokomotive);
                    var provera = new TaskOP { ID = t.ID, ETD = t.ETD, ATD = t.ATD, ETA = t.ETA, ATA = t.ATA, TrajanjeMin = t.TrajanjeMin, Lokomotive = lokomotive };
                    ProveriLokomotive(c, tx, provera);
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx, "UPDATE planiranje.OP_Task SET Izmenio=@k, Izmenjeno=SYSDATETIME() WHERE ID=@id AND RowVer=@rv",
                        "@k", PlaniranjeDb.Korisnik, "@id", t.ID, "@rv", t.RowVer);
                    Dogadjaj(c, tx, new[] { t }, "TASK_LOKOMOTIVE", "Task " + t.ID + ": " + (lokomotive.Count == 0 ? "bez lokomotiva" : OpisLokomotiva(lokomotive)) + ".");
                    if (TaskVrsteRepo.Ima(c, tx)) UskladiMasinovodje(c, tx, t, t.Lokomotive, lokomotive, upozorenja);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
            return upozorenja;
        }

        internal static string OpisLokomotiva(IEnumerable<TaskLokomotiva> lokomotive)
        {
            return string.Join(" + ", lokomotive.OrderBy(l => l.Uloga == TaskLokomotiva.Vucna ? 0 : 1).Select(l => l.Broj + (l.Uloga == TaskLokomotiva.Potisak ? " (potisak)" : "")));
        }

        // ETA se ne unosi: (ATD, a bez njega ETD) + trajanje. Posle upisa se preračunava niz taskova pravca od ovog taska.
        internal static void SacuvajVremena(TaskOP t, DateTime? etd, DateTime? atd, DateTime? ata)
        {
            if (atd.HasValue && ata.HasValue && ata.Value <= atd.Value) throw new InvalidOperationException("ATA mora biti posle ATD.");
            if (t.Status == StatusTaska.Storniran) throw new InvalidOperationException("Storniran task se ne menja.");
            DateTime? eta = TaskPravila.RacunajEta(etd, atd, TrajanjeSaKasnjenjem(t), null);
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Task_" + t.ID);
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                        "UPDATE planiranje.OP_Task SET ETD=@etd, ATD=@atd, ETA=@eta, ATA=@ata, Izmenio=@k, Izmenjeno=SYSDATETIME() WHERE ID=@id AND RowVer=@rv AND Status <> N'STORNIRAN'",
                        "@etd", (object)etd, "@atd", (object)atd, "@eta", (object)eta, "@ata", (object)ata, "@k", PlaniranjeDb.Korisnik, "@id", t.ID, "@rv", t.RowVer);
                    if (t.Status != StatusTaska.Zavrsen)
                        ProveriLokomotive(c, tx, new TaskOP { ID = t.ID, ETD = etd, ATD = atd, ETA = eta, ATA = ata, TrajanjeMin = t.TrajanjeMin, Lokomotive = t.Lokomotive });
                    Dogadjaj(c, tx, new[] { t }, "TASK_VREMENA", "Task " + t.ID + ": ETD " + Vreme(etd) + ", ATD " + Vreme(atd) + ", ETA " + Vreme(eta) + ", ATA " + Vreme(ata) + ".");
                    if (t.Otvoren && !atd.HasValue) ZapamtiCekanje(c, tx, t, etd);
                    PreracunajNiz(c, tx, t);
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Niz taskova pravca (svaka najava taska): od datog taska ETA = polazak + trajanje, a sledeći task polazi kad prethodni stigne.
        // Izmenjeni taskovi se upisuju u istoj transakciji, a preklapanje njihovih lokomotiva odbija ceo upis.
        private static void PreracunajNiz(SqlConnection c, SqlTransaction tx, TaskOP od)
        {
            foreach (TaskNajavaDeo n in od.Najave.GroupBy(x => new { x.NajavaID, P = x.PosaoID ?? 0 }).Select(g => g.First()))
                PreracunajNiz(c, tx, n.NajavaID, n.PosaoID, new[] { od.ID });
        }

        private static void PreracunajNiz(SqlConnection c, SqlTransaction tx, int najavaId, int? posaoId, ICollection<int> odTaskova)
        {
            List<TaskOP> niz = Ucitaj(c, tx, "SELECT TaskID FROM planiranje.OP_TaskNajava WHERE NajavaID = @n AND ISNULL(PosaoID, 0) = @p", false,
                "@n", najavaId, "@p", posaoId ?? 0);
            // Od prvog od datih taskova u redosledu pravca (posle splita: prvi novi deo).
            int pocetak = niz.FindIndex(x => odTaskova.Contains(x.ID));
            if (pocetak < 0) return;
            List<TaskOP> izmenjeni = TaskPravila.PreracunajNiz(niz, pocetak, TrajanjeSaKasnjenjem);
            foreach (TaskOP t in izmenjeni)
            {
                Db.Lock(c, tx, "OP_Task_" + t.ID);
                using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_Task SET ETD=@etd, ETA=@eta, Izmenio=@k, Izmenjeno=SYSDATETIME() WHERE ID=@id AND Status <> N'STORNIRAN'",
                    "@etd", (object)t.ETD, "@eta", (object)t.ETA, "@k", PlaniranjeDb.Korisnik, "@id", t.ID))
                    cmd.ExecuteNonQuery();
                if (t.Lokomotive.Count > 0) ProveriLokomotive(c, tx, t);
            }
            List<TaskOP> ostali = izmenjeni.Where(x => x != niz[pocetak]).ToList();
            if (ostali.Count > 0)
                Dogadjaj(c, tx, ostali, "TASK_VREMENA", "Niz posle taska " + niz[pocetak].ID + ": " + string.Join("; ", ostali.Select(x => "task " + x.ID + " ETD " + Vreme(x.ETD) + ", ETA " + Vreme(x.ETA))) + ".");
        }

        // Otvoren → Lansiran → Završen; Lansiran se može vratiti u Otvoren, a Otvoren i Lansiran stornirati.
        internal static void PromeniStatus(TaskOP t, string novi, DateTime? atd = null, DateTime? ata = null)
        {
            string greska = null;
            if (novi == StatusTaska.Lansiran)
            {
                if (t.Status != StatusTaska.Otvoren) greska = "Lansira se samo otvoren task.";
                else if (!t.AktivanPlan) greska = UslovAktivan;
                else if (!t.Lokomotive.Any(l => l.Uloga == TaskLokomotiva.Vucna)) greska = "Task nema vučnu lokomotivu.";
                else if (!t.ETD.HasValue || !t.ETA.HasValue) greska = "Task nema ETD i ETA.";
            }
            else if (novi == StatusTaska.Otvoren && t.Status != StatusTaska.Lansiran) greska = "U otvoren se vraća samo lansiran task.";
            else if (novi == StatusTaska.Zavrsen)
            {
                if (t.Status != StatusTaska.Lansiran) greska = "Završava se samo lansiran task.";
                else if (!(ata ?? t.ATA).HasValue) greska = "Za završen task upišite ATA.";
                else if ((atd ?? t.ATD).HasValue && (ata ?? t.ATA).Value <= (atd ?? t.ATD).Value) greska = "ATA mora biti posle ATD.";
            }
            else if (novi == StatusTaska.Storniran && t.Status != StatusTaska.Otvoren && t.Status != StatusTaska.Lansiran) greska = "Stornira se otvoren ili lansiran task.";
            if (greska != null) throw new InvalidOperationException("Task " + t.ID + ": " + greska);

            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Task_" + t.ID);
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                        "UPDATE planiranje.OP_Task SET Status=@s, ATD=COALESCE(@atd, ATD), ATA=COALESCE(@ata, ATA), RazlogStorna=@r, Izmenio=@k, Izmenjeno=SYSDATETIME() WHERE ID=@id AND RowVer=@rv",
                        "@s", novi, "@atd", (object)atd, "@ata", (object)ata, "@r", novi == StatusTaska.Storniran ? "RUCNO" : null, "@k", PlaniranjeDb.Korisnik, "@id", t.ID, "@rv", t.RowVer);
                    if (novi == StatusTaska.Storniran)
                        foreach (int najava in t.Najave.Select(n => n.NajavaID).Distinct()) Prenumerisi(c, tx, najava);
                    // ATD menja ETA, a ATA polazak sledećeg taska; niz se preračunava od ovog taska.
                    else PreracunajNiz(c, tx, t);
                    Dogadjaj(c, tx, new[] { t }, "TASK_STATUS", "Task " + t.ID + ": " + StatusTaska.Naziv(t.Status) + " → " + StatusTaska.Naziv(novi) + ".");
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        private static string Vreme(DateTime? v)
        {
            return v.HasValue ? v.Value.ToString("dd.MM. HH:mm") : "–";
        }

        private static void ProveriVerziju(SqlConnection c, SqlTransaction tx, TaskOP t)
        {
            using (var cmd = Db.Command(c, tx, "SELECT RowVer FROM planiranje.OP_Task WHERE ID = @id", "@id", t.ID))
            {
                var rv = cmd.ExecuteScalar() as byte[];
                if (rv == null || t.RowVer == null || !rv.SequenceEqual(t.RowVer))
                    throw new DBConcurrencyException(PlaniranjeDb.PorukaKonkurentnost);
            }
        }

        private static void Storniraj(SqlConnection c, SqlTransaction tx, TaskOP t, string razlog)
        {
            PlaniranjeDb.IzvrsiSaRowVer(c, tx,
                "UPDATE planiranje.OP_Task SET Status=N'STORNIRAN', RazlogStorna=@r, Izmenio=@k, Izmenjeno=SYSDATETIME() WHERE ID=@id AND RowVer=@rv",
                "@r", razlog, "@k", PlaniranjeDb.Korisnik, "@id", t.ID, "@rv", t.RowVer);
        }

        // Kraj zauzetosti taska u SQL-u (alias t), isto kao TaskOP.Do: ATA, inače kasnije od ETA i polaska + trajanje.
        private const string KrajTaska =
            "COALESCE(t.ATA, CASE WHEN t.TrajanjeMin IS NOT NULL AND COALESCE(t.ATD, t.ETD) IS NOT NULL " +
            "AND (t.ETA IS NULL OR DATEADD(minute, t.TrajanjeMin, COALESCE(t.ATD, t.ETD)) > t.ETA) " +
            "THEN DATEADD(minute, t.TrajanjeMin, COALESCE(t.ATD, t.ETD)) ELSE t.ETA END)";

        // Trajanje se računa pri svakom upisu, jer split i spajanje menjaju km taska.
        internal static int Trajanje(TaskOP t)
        {
            DateTime datum = (t.ETD ?? DateTime.Today).Date;
            decimal obrada = ParametriRepo.Vrednost("TASK_OBRADA_MIN", datum, t.OdID, t.DoID, null, TaskPravila.PodrazumevanaObradaMin);
            decimal brzina = ParametriRepo.Vrednost("BRZINA_VOZA_KMH", datum, t.OdID, t.DoID, null, TaskPravila.PodrazumevanaBrzinaKmh);
            return TaskPravila.TrajanjeMin(t.Km, obrada, brzina);
        }

        // Pravilo 8.16: od polaska do ETA prolazi trajanje taska i uneto kašnjenje u vožnji.
        internal static int TrajanjeSaKasnjenjem(TaskOP t)
        {
            return (t.TrajanjeMin ?? Trajanje(t)) + t.KasnjenjeMin;
        }

        private static int Upisi(SqlConnection c, SqlTransaction tx, TaskOP t)
        {
            t.TrajanjeMin = Trajanje(t);
            int id;
            using (var cmd = Db.Command(c, tx,
                "INSERT planiranje.OP_Task (StanicaOdID, StanicaDoID, Km, BrutoT, BrojKola, DuzinaM, TipKola, ETD, ATD, ETA, ATA, TrajanjeMin, Status, Nastanak, OpisRute, Napomena, Kreirao) " +
                "VALUES (@od, @do, @km, @b, @k, @d, @tip, @etd, @atd, @eta, @ata, @traj, N'OTVOREN', @n, @opis, @nap, @kor); SELECT CAST(SCOPE_IDENTITY() AS int);",
                "@od", t.OdID, "@do", t.DoID, "@km", t.Km, "@b", t.BrutoT, "@k", t.BrojKola, "@d", (object)t.DuzinaM, "@tip", (object)t.TipKola,
                "@etd", (object)t.ETD, "@atd", (object)t.ATD, "@eta", (object)t.ETA, "@ata", (object)t.ATA, "@n", t.Nastanak, "@opis", (object)t.OpisRute,
                "@nap", (object)t.Napomena, "@traj", t.TrajanjeMin.Value, "@kor", PlaniranjeDb.Korisnik))
                id = Convert.ToInt32(cmd.ExecuteScalar());
            for (int i = 0; i < t.Stanice.Count; i++)
            {
                TaskStanica s = t.Stanice[i];
                using (var cmd = Db.Command(c, tx, "INSERT planiranje.OP_TaskStanica (TaskID, RB, StanicaID, Km, PrugaID, TrasaID) VALUES (@t, @rb, @s, @km, @p, @tr)",
                    "@t", id, "@rb", i + 1, "@s", s.StanicaID, "@km", s.Km, "@p", (object)s.PrugaID, "@tr", (object)s.TrasaID))
                    cmd.ExecuteNonQuery();
            }
            foreach (TaskNajavaDeo n in t.Najave)
                using (var cmd = Db.Command(c, tx,
                    "INSERT planiranje.OP_TaskNajava (TaskID, NajavaID, PosaoID, BrojNajave, KmOd, KmDo, RBDela, BrutoT, BrojKola) VALUES (@t, @n, @p, @b, @od, @do, @rb, @br, @k)",
                    "@t", id, "@n", n.NajavaID, "@p", (object)n.PosaoID, "@b", (object)n.BrojNajave, "@od", n.KmOd, "@do", n.KmDo, "@rb", n.RBDela, "@br", n.BrutoT, "@k", n.BrojKola))
                    cmd.ExecuteNonQuery();
            UpisiLokomotive(c, tx, id, t.Lokomotive);
            t.ID = id;
            return id;
        }

        private static void UpisiLokomotive(SqlConnection c, SqlTransaction tx, int taskId, IEnumerable<TaskLokomotiva> lokomotive)
        {
            byte rb = 1;
            foreach (TaskLokomotiva l in lokomotive.OrderBy(x => x.Uloga == TaskLokomotiva.Vucna ? 0 : 1))
                using (var cmd = Db.Command(c, tx, "INSERT planiranje.OP_TaskLokomotiva (TaskID, LokomotivaID, Uloga, RB, Dodelio) VALUES (@t, @l, @u, @rb, @k)",
                    "@t", taskId, "@l", l.LokomotivaID, "@u", l.Uloga, "@rb", rb++, "@k", PlaniranjeDb.Korisnik))
                    cmd.ExecuteNonQuery();
        }

        // Unutar transakcije: lokomotiva ne sme da ima drugi task ni zapis u kalendaru (posao druge najave, servis, namenska) u vremenu taska.
        private static void ProveriLokomotive(SqlConnection c, SqlTransaction tx, TaskOP t)
        {
            if (t.Lokomotive.Count == 0) return;
            if (!t.Od.HasValue || !t.Do.HasValue)
                throw new InvalidOperationException("Task " + (t.ID > 0 ? t.ID.ToString() : "") + " nema ETD i ETA, a lokomotive se dodeljuju tasku sa vremenima.");
            if (t.Do.Value <= t.Od.Value) throw new InvalidOperationException("Dolazak taska mora biti posle polaska.");
            foreach (TaskLokomotiva l in t.Lokomotive.OrderBy(x => x.LokomotivaID))
            {
                Db.Lock(c, tx, "OP_Lok_" + l.LokomotivaID);
                DataTable drugi = Db.Table(c, tx,
                    "SELECT TOP 1 t.ID, COALESCE(t.ATD, t.ETD) AS Od, " + KrajTaska + " AS Do FROM planiranje.OP_TaskLokomotiva l JOIN planiranje.OP_Task t ON t.ID = l.TaskID " +
                    "WHERE l.LokomotivaID = @l AND t.ID <> @id AND t.Status <> N'STORNIRAN' AND COALESCE(t.ATD, t.ETD) < @do AND " + KrajTaska + " > @od ORDER BY 2",
                    "@l", l.LokomotivaID, "@id", t.ID, "@od", t.Od.Value, "@do", t.Do.Value);
                if (drugi.Rows.Count > 0)
                    throw new InvalidOperationException("Lokomotiva " + l.Broj + " je na tasku " + drugi.Rows[0]["ID"] + " od " + Vreme(PlanRepo.Dat(drugi.Rows[0], "Od")) + " do " + Vreme(PlanRepo.Dat(drugi.Rows[0], "Do")) + ". Preklapanje se ne može potvrditi.");
                DataTable kalendar = Db.Table(c, tx,
                    "SELECT TOP 1 k.Vrsta, k.PosaoID, k.Od, k.Do, k.Projekat, p.BrojNajave FROM planiranje.OP_vLokomotivaKalendar k LEFT JOIN planiranje.OP_vPosao p ON p.ID = k.PosaoID " +
                    "WHERE k.LokomotivaID = @l AND k.Od < @do AND k.Do > @od " +
                    "AND (k.PosaoID IS NULL OR k.PosaoID NOT IN (SELECT tn.PosaoID FROM planiranje.OP_TaskNajava tn WHERE tn.TaskID = @id AND tn.PosaoID IS NOT NULL)) ORDER BY k.Od",
                    "@l", l.LokomotivaID, "@id", t.ID, "@od", t.Od.Value, "@do", t.Do.Value);
                if (kalendar.Rows.Count > 0)
                {
                    DataRow k = kalendar.Rows[0];
                    string sta = k.IsNull("PosaoID") ? Convert.ToString(k["Vrsta"]).ToLowerInvariant() + (k.IsNull("Projekat") ? "" : " (" + k["Projekat"] + ")") : "posao najave " + Convert.ToString(k["BrojNajave"]).Trim();
                    throw new InvalidOperationException("Lokomotiva " + l.Broj + " ima " + sta + " od " + Vreme(PlanRepo.Dat(k, "Od")) + " do " + Vreme(PlanRepo.Dat(k, "Do")) + ". Preklapanje se ne može potvrditi.");
                }
            }
        }

        // Bruto delovi istog mesta na ruti najave dobijaju redne brojeve 1..n, po dosadašnjem redosledu.
        private static void Prenumerisi(SqlConnection c, SqlTransaction tx, int najavaId)
        {
            using (var cmd = Db.Command(c, tx,
                ";WITH x AS (SELECT tn.RBDela, ROW_NUMBER() OVER (PARTITION BY ISNULL(tn.PosaoID, 0), tn.KmOd ORDER BY tn.RBDela, tn.TaskID) AS N " +
                "FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID WHERE tn.NajavaID = @n AND t.Status <> N'STORNIRAN') " +
                "UPDATE x SET RBDela = N WHERE RBDela <> N",
                "@n", najavaId))
                cmd.ExecuteNonQuery();
        }

        // Događaj ide na posao svake najave taska (Tok posla ga prikazuje).
        private static void Dogadjaj(SqlConnection c, SqlTransaction tx, IEnumerable<TaskOP> taskovi, string tip, string opis)
        {
            foreach (int posao in taskovi.SelectMany(t => t.Najave).Where(n => n.PosaoID.HasValue).Select(n => n.PosaoID.Value).Distinct())
                DogadjajRepo.Upisi(c, tx, posao, tip.Length > 30 ? tip.Substring(0, 30) : tip, opis.Length > 500 ? opis.Substring(0, 499) + "…" : opis);
        }
    }
}
