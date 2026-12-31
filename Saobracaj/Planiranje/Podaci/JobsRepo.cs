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
    internal sealed class SifarniciJobs
    {
        internal DataTable Partneri;    // platilac, organizator, predaje operateru
        internal DataTable Prevoznici;  // preuzima od
        internal DataTable Stanice;
        internal DataTable TipoviPrevoza;
        internal DataTable Statusi;
        internal DataTable NHM;
        internal DataTable SerijeKola;  // dbo.VagoniSerije
        internal string Upozorenje;     // null = šema baze je u redu
    }

    // JOBS (OP_030). Šifarnici iz dbo se samo čitaju; upis je samo u planiranje.OP_Jobs, OP_JobsLog i OP_Posao.
    // Svaki pravac posla je jedan OP_Posao (RBDeonice = pravac), pa plan, Taskovi i Ponuda osoblja rade sa JOBS-om.
    internal static class JobsRepo
    {
        internal const int StatusPredato = 7;
        internal const int StatusOtkazano = 8;

        // Isti izvori kao na formi Najava.
        internal static SifarniciJobs Sifarnici()
        {
            using (var c = Db.Open())
                return new SifarniciJobs
                {
                    Partneri = Db.Table(c, null, "SELECT PaSifra AS ID, RTRIM(PaNaziv) AS Naziv FROM dbo.Partnerji WHERE Primalac = 1 ORDER BY PaNaziv"),
                    Prevoznici = Db.Table(c, null, "SELECT PaSifra AS ID, RTRIM(PaNaziv) AS Naziv FROM dbo.Partnerji WHERE Prevoznik = 1 ORDER BY PaNaziv"),
                    Stanice = Db.Table(c, null, "SELECT ID, RTRIM(Opis) AS Naziv FROM dbo.stanice ORDER BY Opis"),
                    TipoviPrevoza = Db.Table(c, null, "SELECT DISTINCT ID, RTRIM(Naziv) AS Naziv FROM dbo.TipSaobPrevoza ORDER BY 2"),
                    Statusi = Db.Table(c, null, "SELECT DISTINCT ID, RTRIM(Opis) AS Naziv FROM dbo.StatusVoza ORDER BY ID"),
                    NHM = Db.Table(c, null, "SELECT ID, RTRIM(Broj) AS Naziv FROM dbo.NHM ORDER BY Broj"),
                    // Kao combo serije vagona na formi Najava: oznaka serije je i šifra i naziv.
                    SerijeKola = Db.Table(c, null, "IF OBJECT_ID(N'dbo.VagoniSerije', N'U') IS NOT NULL SELECT DISTINCT RTRIM(Serija) AS ID, RTRIM(Serija) AS Naziv FROM dbo.VagoniSerije WHERE Serija IS NOT NULL ORDER BY 1 " +
                        "ELSE SELECT CAST(NULL AS nvarchar(20)) AS ID, CAST(NULL AS nvarchar(20)) AS Naziv WHERE 1 = 0"),
                    Upozorenje = ProveraSeme(c)
                };
        }

        // Serija kola dolazi iz OP_032; bez nje svaki upis posla pada na „Invalid column name“.
        private static string ProveraSeme(SqlConnection c, SqlTransaction tx = null)
        {
            DataRow r = Db.Table(c, tx,
                "SELECT COL_LENGTH('planiranje.OP_Jobs', 'SerijaKola1') AS s1, COL_LENGTH('planiranje.OP_Jobs', 'SerijaKola2') AS s2").Rows[0];
            return r.IsNull("s1") || r.IsNull("s2")
                ? "U bazi nedostaju kolone Serija kola (SerijaKola1, SerijaKola2), pa posao ne može da se sačuva. Administrator baze treba da pokrene skriptu OP_032_JobsSerijaKola.sql."
                : null;
        }

        // Lista: bez predatih poslova, osim kad je izabrano „Svi JOBS“; po želji samo jedan platilac i samo poslovi bez taskova ili sa njima.
        // Arhiva (kao Najave arhiva): samo predati i otkazani poslovi.
        internal static DataTable Lista(bool svi, int? platilac, FilterJobsTaskova taskovi = FilterJobsTaskova.Svi, bool arhiva = false)
        {
            string uslovStatusa = arhiva ? "j.Status IN (@predato, @otkazano)" : "(@svi = 1 OR j.Status <> @predato)";
            string uslovTaskova = taskovi == FilterJobsTaskova.BezTaskova ? " AND NOT " + KarticeRepo.ImaTask
                : taskovi == FilterJobsTaskova.SaTaskovima ? " AND " + KarticeRepo.ImaTask : "";
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT j.ID AS Sifra, RTRIM(pl.PaNaziv) AS Platilac, RTRIM(s1.Opis) AS [Stanica 1], RTRIM(s2.Opis) AS [Stanica 2], RTRIM(s3.Opis) AS [Stanica 3], " +
                    // Ima taskove i Broj taskova: svi nestornirani taskovi (isto kao filter „Sa taskovima“); Otvorenih: otvoreni i lansirani.
                    "j.ETD, CASE WHEN " + KarticeRepo.ImaTask + " THEN N'Da' ELSE N'Ne' END AS [Ima taskove], " +
                    "(SELECT COUNT(DISTINCT tn.TaskID) FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID " +
                    "WHERE tn.NajavaID = j.ID AND t.Status <> N'STORNIRAN') AS [Broj taskova], " +
                    "(SELECT COUNT(DISTINCT tn.TaskID) FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID " +
                    "WHERE tn.NajavaID = j.ID AND t.Status IN (N'OTVOREN', N'LANSIRAN')) AS [Otvorenih taskova], " +
                    "RTRIM(st.Opis) AS Status, j.IzvornaNajavaID AS [Iz najave] " +
                    "FROM planiranje.OP_Jobs j " +
                    "LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = j.PlatilacID " +
                    "LEFT JOIN dbo.stanice s1 ON s1.ID = j.Stanica1ID LEFT JOIN dbo.stanice s2 ON s2.ID = j.Stanica2ID LEFT JOIN dbo.stanice s3 ON s3.ID = j.Stanica3ID " +
                    "LEFT JOIN dbo.StatusVoza st ON st.ID = j.Status " +
                    "WHERE " + uslovStatusa + " AND (@pl IS NULL OR j.PlatilacID = @pl)" + uslovTaskova + " ORDER BY j.ID DESC",
                    "@svi", svi ? 1 : 0, "@predato", StatusPredato, "@otkazano", StatusOtkazano, "@pl", (object)platilac);
        }

        internal static DataRow Jedan(int id)
        {
            using (var c = Db.Open())
            {
                // Stavka ponude (OP_034); dok skripta nije puštena, kolona je prazna.
                DataTable t = Db.Table(c, null,
                    "IF OBJECT_ID(N'planiranje.OP_PonudaJob', N'U') IS NOT NULL " +
                    "SELECT j.*, pj.PonudaStavkaID FROM planiranje.OP_Jobs j LEFT JOIN planiranje.OP_PonudaJob pj ON pj.JobID = j.ID WHERE j.ID = @id " +
                    "ELSE SELECT j.*, CAST(NULL AS int) AS PonudaStavkaID FROM planiranje.OP_Jobs j WHERE j.ID = @id", "@id", id);
                return t.Rows.Count == 0 ? null : t.Rows[0];
            }
        }

        private static JobOP IzReda(DataRow r)
        {
            Func<string, int?> ceo = k => r.IsNull(k) ? (int?)null : Convert.ToInt32(r[k]);
            Func<string, decimal?> dec = k => r.IsNull(k) ? (decimal?)null : Convert.ToDecimal(r[k]);
            Func<string, string> txt = k => r.IsNull(k) ? null : Convert.ToString(r[k]);
            Func<int, RobaPravca> roba = i => new RobaPravca
            {
                NHM = ceo("NHM" + i), Bruto = dec("Bruto" + i), BrojKola = ceo("BrojKola" + i), SerijaKola = txt("SerijaKola" + i), Duzina = dec("Duzina" + i),
                Neto = dec("Neto" + i), RIDBroj = txt("RIDBroj" + i), OMBroj = txt("OMBroj" + i)
            };
            return new JobOP
            {
                ID = Convert.ToInt32(r["ID"]), PlatilacID = ceo("PlatilacID"), OrganizatorID = ceo("OrganizatorID"), TipPrevozaID = ceo("TipPrevozaID"),
                OtpravnaID = ceo("OtpravnaID"), UputnaID = ceo("UputnaID"), Status = Convert.ToInt32(r["Status"]), Napomena = txt("Napomena"),
                PreuzimaOdID = ceo("PreuzimaOdID"), PredajeOperateruID = ceo("PredajeOperateruID"),
                Stanica1ID = Convert.ToInt32(r["Stanica1ID"]), Stanica2ID = ceo("Stanica2ID"), Stanica3ID = Convert.ToInt32(r["Stanica3ID"]),
                ETD = r.IsNull("ETD") ? (DateTime?)null : Convert.ToDateTime(r["ETD"]),
                Roba1 = roba(1), Roba2 = roba(2), RowVer = (byte[])r["RowVer"],
                PonudaStavkaID = r.Table.Columns.Contains("PonudaStavkaID") ? ceo("PonudaStavkaID") : null,
                PonPPonZap = r.Table.Columns.Contains("PonPPonZap") ? ceo("PonPPonZap") : null
            };
        }

        // Stavka ponude iz ERP-a (OP_089): dok kolona ne postoji, lista je prazna, a čuvanje je preskače.
        private static bool ImaStavkuErp(SqlConnection c, SqlTransaction tx)
        {
            return !Db.Table(c, tx, "SELECT COL_LENGTH(N'planiranje.OP_Jobs', N'PonPPonZap') AS k").Rows[0].IsNull("k");
        }

        // Stavke svih ponuda platioca (dbo.Ponudba.PonPart), od istih (naziv, EM, količina, EM2, količina 2) samo najnovija;
        // već izabrana stavka posla (zap) ostaje u listi i kad postoji novija ista. Kolone ID (PonPPonZap) i Naziv za izbor.
        internal static DataTable StavkePonudeErp(int? platilac, int? zap)
        {
            var rez = new DataTable();
            rez.Columns.Add("ID", typeof(int));
            rez.Columns.Add("Naziv", typeof(string));
            if (!platilac.HasValue) return rez;
            using (var c = Db.Open())
            {
                if (!ImaStavkuErp(c, null)) return rez;
                DataTable t = Db.Table(c, null,
                    "SELECT s.PonPPonZap, s.PonPStPon, RTRIM(s.PonPNaziv) AS PonPNaziv, RTRIM(s.PonPEM) AS PonPEM, s.PonPKol, RTRIM(s.PonPEM2) AS PonPEM2, s.PonPKol2 " +
                    "FROM dbo.PonudbaPostav s " +
                    "JOIN (SELECT MAX(x.PonPPonZap) AS Zap FROM dbo.PonudbaPostav x JOIN dbo.Ponudba p ON p.PonStPon = x.PonPStPon " +
                    "      WHERE p.PonPart = @pl GROUP BY x.PonPNaziv, x.PonPEM, x.PonPKol, x.PonPEM2, x.PonPKol2) g ON g.Zap = s.PonPPonZap " +
                    "UNION " +
                    "SELECT s.PonPPonZap, s.PonPStPon, RTRIM(s.PonPNaziv), RTRIM(s.PonPEM), s.PonPKol, RTRIM(s.PonPEM2), s.PonPKol2 " +
                    "FROM dbo.PonudbaPostav s WHERE s.PonPPonZap = @zap " +
                    "ORDER BY PonPPonZap DESC",
                    "@pl", platilac.Value, "@zap", (object)zap ?? DBNull.Value);
                Func<object, string, string> kol = (v, em) =>
                {
                    string k = v == DBNull.Value ? "" : Convert.ToDecimal(v).ToString("0.####");
                    return (k + " " + (em ?? "").Trim()).Trim();
                };
                foreach (DataRow r in t.Rows)
                    rez.Rows.Add(Convert.ToInt32(r["PonPPonZap"]),
                        Convert.ToString(r["PonPNaziv"]) + " | " + kol(r["PonPKol"], Convert.ToString(r["PonPEM"])) + " | " + kol(r["PonPKol2"], Convert.ToString(r["PonPEM2"]))
                        + " | ponuda " + r["PonPStPon"]);
            }
            return rez;
        }

        private static object[] Parametri(JobOP j)
        {
            Func<object, object> v = x => x ?? DBNull.Value;
            RobaPravca r2 = j.Stanica2ID.HasValue ? j.Roba2 : new RobaPravca();
            return new object[]
            {
                "@pl", v(j.PlatilacID), "@or", v(j.OrganizatorID), "@tp", v(j.TipPrevozaID), "@ot", v(j.OtpravnaID), "@up", v(j.UputnaID),
                "@st", j.Status, "@na", v(j.Napomena), "@po", v(j.PreuzimaOdID), "@pr", v(j.PredajeOperateruID),
                "@s1", j.Stanica1ID, "@s2", v(j.Stanica2ID), "@s3", j.Stanica3ID, "@etd", v(j.ETD),
                "@n1", v(j.Roba1.NHM), "@b1", v(j.Roba1.Bruto), "@k1", v(j.Roba1.BrojKola), "@d1", v(j.Roba1.Duzina), "@e1", v(j.Roba1.Neto), "@r1", v(j.Roba1.RIDBroj), "@o1", v(j.Roba1.OMBroj), "@sk1", v(j.Roba1.SerijaKola),
                "@n2", v(r2.NHM), "@b2", v(r2.Bruto), "@k2", v(r2.BrojKola), "@d2", v(r2.Duzina), "@e2", v(r2.Neto), "@r2", v(r2.RIDBroj), "@o2", v(r2.OMBroj), "@sk2", v(r2.SerijaKola),
                "@kor", PlaniranjeDb.Korisnik
            };
        }

        private const string Kolone =
            "PlatilacID, OrganizatorID, TipPrevozaID, OtpravnaID, UputnaID, Status, Napomena, PreuzimaOdID, PredajeOperateruID, Stanica1ID, Stanica2ID, Stanica3ID, ETD, " +
            "NHM1, Bruto1, BrojKola1, Duzina1, Neto1, RIDBroj1, OMBroj1, NHM2, Bruto2, BrojKola2, Duzina2, Neto2, RIDBroj2, OMBroj2, SerijaKola1, SerijaKola2";
        private const string Vrednosti =
            "@pl, @or, @tp, @ot, @up, @st, @na, @po, @pr, @s1, @s2, @s3, @etd, @n1, @b1, @k1, @d1, @e1, @r1, @o1, @n2, @b2, @k2, @d2, @e2, @r2, @o2, @sk1, @sk2";

        // Nov ili izmenjen posao, LOG i poslovi po pravcu u istoj transakciji. Vraća šifru i napomene o pravcima koji se nisu mogli uskladiti.
        internal static int Sacuvaj(JobOP j, List<string> napomene)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    int id = Sacuvaj(c, tx, j, napomene);
                    tx.Commit();
                    return id;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        private static void ProveriStanice(JobOP j)
        {
            if (j.Stanica1ID <= 0 || j.Stanica3ID <= 0) throw new InvalidOperationException("Unesite stanicu preuzimanja (1) i stanicu predaje (3).");
            if (!j.Stanica2ID.HasValue && j.Stanica1ID == j.Stanica3ID) throw new InvalidOperationException("Bez stanice istovara (2) stanica preuzimanja i stanica predaje moraju biti različite.");
            if (j.Stanica2ID.HasValue && (j.Stanica2ID == j.Stanica1ID || j.Stanica2ID == j.Stanica3ID))
                throw new InvalidOperationException("Stanica istovara (2) mora biti različita od stanice preuzimanja i stanice predaje.");
        }

        // Isto čuvanje na vezi i transakciji pozivaoca (prebacivanje CIM posla: JOBS, teretnice i veza u jednoj transakciji); COMMIT radi pozivalac.
        internal static int Sacuvaj(SqlConnection c, SqlTransaction tx, JobOP j, List<string> napomene)
        {
            ProveriStanice(j);
            string sema = ProveraSeme(c, tx);
            if (sema != null) throw new InvalidOperationException(sema);
            int id;
            bool relacija = true;
            var robaPromenjena = new HashSet<int>();
            if (j.ID == 0)
            {
                using (var cmd = Db.Command(c, tx, "INSERT planiranje.OP_Jobs (" + Kolone + ", Kreirao) VALUES (" + Vrednosti + ", @kor); SELECT CAST(SCOPE_IDENTITY() AS int);", Parametri(j)))
                    id = Convert.ToInt32(cmd.ExecuteScalar());
                Log(c, tx, id, "NOV", "Posao je napravljen: " + j.BrojPravaca + (j.BrojPravaca == 1 ? " pravac." : " pravca."));
            }
            else
            {
                id = j.ID;
                DataTable staro = Db.Table(c, tx, "SELECT * FROM planiranje.OP_Jobs WHERE ID = @id", "@id", id);
                if (staro.Rows.Count == 0) throw new InvalidOperationException("Posao " + id + " više ne postoji.");
                Dictionary<string, string> pre = IzReda(staro.Rows[0]).ZaLog(), posle = j.ZaLog();
                string skup = "UPDATE planiranje.OP_Jobs SET " + string.Join(", ", Kolone.Split(',').Select((k, i) => k.Trim() + " = " + Vrednosti.Split(',')[i].Trim())) +
                    ", Izmenio = @kor, Izmenjeno = SYSDATETIME() WHERE ID = @id AND RowVer = @rv";
                PlaniranjeDb.IzvrsiSaRowVer(c, tx, skup, Parametri(j).Concat(new object[] { "@id", id, "@rv", j.RowVer }).ToArray());
                List<string> promene = pre.Where(p => posle[p.Key] != p.Value).Select(p => p.Key + ": " + p.Value + " → " + posle[p.Key]).ToList();
                relacija = new[] { "Stanica 1", "Stanica 2", "Stanica 3", "ETD" }.Any(k => pre[k] != posle[k]);
                for (int i = 1; i <= 2; i++)
                    if (!relacija && new[] { "Bruto ", "Broj kola ", "Serija kola ", "Dužina " }.Any(k => pre[k + i] != posle[k + i])) robaPromenjena.Add(i);
                if (promene.Count > 0) Log(c, tx, id, "IZMENA", string.Join("; ", promene));
            }
            j.ID = id;
            // Stavka ponude iz ERP-a (OP_089); promena je u LOG-u izmene („Stavka ponude“).
            if (ImaStavkuErp(c, tx))
                using (var cmd = Db.Command(c, tx,
                    "UPDATE planiranje.OP_Jobs SET PonPPonZap = @z WHERE ID = @id AND ISNULL(PonPPonZap, -1) <> ISNULL(@z, -1)",
                    "@z", (object)j.PonPPonZap ?? DBNull.Value, "@id", id))
                    cmd.ExecuteNonQuery();
            VeziPonudu(c, tx, j);
            UskladiPoslove(c, tx, j, napomene, relacija, robaPromenjena);
            return id;
        }

        // Veza posla sa stavkom ponude (OP_PonudaJob) u istoj transakciji, uz red u LOG-u i događaj ponude.
        // JOBS radi i dok OP_034 nije puštena: tada se veza ne upisuje.
        private static void VeziPonudu(SqlConnection c, SqlTransaction tx, JobOP j)
        {
            if (Db.Table(c, tx, "SELECT OBJECT_ID(N'planiranje.OP_PonudaJob', N'U') AS t").Rows[0].IsNull("t"))
            {
                if (j.PonudaStavkaID.HasValue) throw new InvalidOperationException("Veza sa ponudom traži skriptu OP_034_Ponude.sql na bazi.");
                return;
            }
            DataTable staro = Db.Table(c, tx,
                "SELECT pj.PonudaStavkaID, s.PonudaID, s.RB FROM planiranje.OP_PonudaJob pj JOIN planiranje.OP_PonudaStavka s ON s.ID = pj.PonudaStavkaID WHERE pj.JobID = @j", "@j", j.ID);
            int? bila = staro.Rows.Count == 0 ? (int?)null : Convert.ToInt32(staro.Rows[0]["PonudaStavkaID"]);
            if (bila == j.PonudaStavkaID) return;
            using (var cmd = Db.Command(c, tx, "DELETE planiranje.OP_PonudaJob WHERE JobID = @j", "@j", j.ID))
                cmd.ExecuteNonQuery();
            if (bila.HasValue)
            {
                DataRow r = staro.Rows[0];
                string stara = PonudaOP.BrojZa(Convert.ToInt32(r["PonudaID"])) + " / " + r["RB"];
                Log(c, tx, j.ID, "PONUDA", "Uklonjena veza sa stavkom ponude " + stara + ".");
                PonudeRepo.Dogadjaj(c, tx, Convert.ToInt32(r["PonudaID"]), bila, "STAVKA_IZMENJENA", "Job " + j.ID + " više nije vezan za stavku " + r["RB"] + ".");
            }
            if (!j.PonudaStavkaID.HasValue) return;
            DataTable st = Db.Table(c, tx,
                "SELECT s.PonudaID, s.RB, s.Tip, s.ArtikalStatus, p.Status FROM planiranje.OP_PonudaStavka s JOIN planiranje.OP_Ponuda p ON p.ID = s.PonudaID WHERE s.ID = @s",
                "@s", j.PonudaStavkaID.Value);
            if (st.Rows.Count == 0) throw new InvalidOperationException("Izabrana stavka ponude više ne postoji.");
            DataRow n = st.Rows[0];
            int ponudaId = Convert.ToInt32(n["PonudaID"]);
            if (Convert.ToString(n["Status"]) == PonudaOP.Otkazana) throw new InvalidOperationException("Ponuda " + PonudaOP.BrojZa(ponudaId) + " je otkazana.");
            // Nova veza samo sa spremnom ili upisanom ponudom (lista stavki nudi i ranije vezane stavke ponuda u drugom statusu).
            if (Convert.ToString(n["Status"]) != PonudaOP.Spremna && Convert.ToString(n["Status"]) != PonudaOP.Upisana)
                throw new InvalidOperationException("Ponuda " + PonudaOP.BrojZa(ponudaId) + " nije spremna ni upisana, pa se nov Job ne može vezati za njenu stavku.");
            if (Convert.ToString(n["ArtikalStatus"]) == PonudaStavkaOP.ArtikalNema) throw new InvalidOperationException("Stavka ponude čeka artikal, pa se Job ne može vezati za nju.");
            if (Convert.ToString(n["Tip"]) != PonudaStavkaOP.Prevoz) throw new InvalidOperationException("Job se vezuje samo za stavku prevoza.");
            using (var cmd = Db.Command(c, tx, "INSERT planiranje.OP_PonudaJob (JobID, PonudaStavkaID, Izmenio) VALUES (@j, @s, @k)",
                "@j", j.ID, "@s", j.PonudaStavkaID.Value, "@k", PlaniranjeDb.Korisnik))
                cmd.ExecuteNonQuery();
            string nova = PonudaOP.BrojZa(ponudaId) + " / " + n["RB"];
            Log(c, tx, j.ID, "PONUDA", "Vezan za stavku ponude " + nova + ".");
            PonudeRepo.Dogadjaj(c, tx, ponudaId, j.PonudaStavkaID, "JOB_VEZAN", "Job " + j.ID + " je vezan za stavku " + n["RB"] + ".");
        }

        // Zapis u LOG JOBS-a sa drugih ekrana: izbor rute (RUTA) i dokumentacija (DOKUMENT).
        internal static void Zapisi(int jobId, string akcija, string opis)
        {
            using (var c = Db.Open()) Log(c, null, jobId, akcija, opis);
        }

        // Isto, u transakciji pozivaoca (prebacivanje CIM posla: CIM).
        internal static void Zapisi(SqlConnection c, SqlTransaction tx, int jobId, string akcija, string opis)
        {
            Log(c, tx, jobId, akcija, opis);
        }

        // Posao sa RowVer-om, pročitan u transakciji pozivaoca (dopuna JOBS-a drugim pravcem CIM posla); null kada ga nema.
        internal static JobOP Jedan(SqlConnection c, SqlTransaction tx, int id)
        {
            DataTable t = Db.Table(c, tx, "SELECT * FROM planiranje.OP_Jobs WITH (UPDLOCK, ROWLOCK) WHERE ID = @id", "@id", id);
            return t.Rows.Count == 0 ? null : IzReda(t.Rows[0]);
        }

        // Pravac je u radu: njegov posao ima task sa rutom ili lokomotive (isto pravilo kao čuvanje JOBS-a).
        internal static bool PravacURadu(SqlConnection c, SqlTransaction tx, int jobId, int pravac)
        {
            return Convert.ToInt32(Db.Table(c, tx,
                "SELECT (SELECT COUNT(*) FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID WHERE tn.PosaoID = p.ID AND t.Status <> N'STORNIRAN' AND NOT (" + PocetniTask + ")) + " +
                "(SELECT COUNT(*) FROM planiranje.OP_PosaoLokomotiva l WHERE l.PosaoID = p.ID) AS n " +
                "FROM planiranje.OP_Posao p WHERE p.NajavaID = @j AND p.RBDeonice = @r AND p.Status <> N'OTKAZAN' " +
                "UNION ALL SELECT 0", "@j", jobId, "@r", pravac).Rows.Cast<DataRow>().Max(r => Convert.ToInt32(r["n"]))) > 0;
        }

        private static void Log(SqlConnection c, SqlTransaction tx, int id, string akcija, string opis)
        {
            using (var cmd = Db.Command(c, tx, "INSERT planiranje.OP_JobsLog (JobID, Korisnik, Akcija, Opis) VALUES (@j, @k, @a, @o)",
                "@j", id, "@k", PlaniranjeDb.Korisnik, "@a", akcija, "@o", (object)opis))
                cmd.ExecuteNonQuery();
        }

        // Početni task (alias t): otvoren, bez izabrane rute (nijedna stanica nema prugu), bez lokomotiva i osoblja, samo za svoj pravac.
        // Ne znači da je pravac u radu: menja se zajedno sa pravcem JOBS-a.
        private const string PocetniTask =
            "t.Status = N'OTVOREN' AND t.Nastanak = N'RUTA' " +
            "AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TaskStanica s WHERE s.TaskID = t.ID AND s.PrugaID IS NOT NULL) " +
            "AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TaskLokomotiva l WHERE l.TaskID = t.ID) " +
            "AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TaskOsoblje o WHERE o.TaskID = t.ID) " +
            "AND NOT EXISTS (SELECT 1 FROM planiranje.OP_TaskNajava x WHERE x.TaskID = t.ID AND ISNULL(x.PosaoID, 0) <> tn.PosaoID)";

        // Briše početne taskove posla, da ih čuvanje JOBS-a napravi ponovo sa novim stanicama, ETD-om i robom.
        private static int ObrisiPocetne(SqlConnection c, SqlTransaction tx, int posaoId)
        {
            const string ids = "SELECT tn.TaskID FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID WHERE tn.PosaoID = @p AND " + PocetniTask;
            DataTable lista = Db.Table(c, tx, ids, "@p", posaoId);
            if (lista.Rows.Count == 0) return 0;
            string spisak = string.Join(",", lista.Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r["TaskID"])));
            using (var cmd = Db.Command(c, tx,
                "DELETE planiranje.OP_Zadatak WHERE TaskID IN (" + spisak + "); " +
                "DELETE planiranje.OP_TaskVeza WHERE TaskID IN (" + spisak + ") OR IzvorniTaskID IN (" + spisak + "); " +
                "DELETE planiranje.OP_Task WHERE ID IN (" + spisak + ");"))
                cmd.ExecuteNonQuery();
            DogadjajRepo.Upisi(c, tx, posaoId, "TASK_BRISANJE", "Početni task " + spisak + " je obrisan (promena pravca na JOBS-u).");
            return lista.Rows.Count;
        }

        // Svaki pravac je jedan posao (RBDeonice = pravac). Posao bez aktivnog taska i lokomotiva dobija nove stanice i ETD;
        // posao koji je već u radu se ne menja, a o tome se vraća napomena. Početni task (bez rute) ne znači da je posao u radu.
        private static void UskladiPoslove(SqlConnection c, SqlTransaction tx, JobOP j, List<string> napomene, bool relacijaPromenjena, HashSet<int> robaPromenjena)
        {
            Db.Lock(c, tx, "OP_Job_" + j.ID);
            for (int pravac = 1; pravac <= 2; pravac++)
            {
                DataTable postoji = Db.Table(c, tx,
                    "SELECT p.ID, p.RowVer, " +
                    "(SELECT COUNT(*) FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID WHERE tn.PosaoID = p.ID AND t.Status <> N'STORNIRAN' AND NOT (" + PocetniTask + ")) AS Taskova, " +
                    "(SELECT COUNT(*) FROM planiranje.OP_PosaoLokomotiva l WHERE l.PosaoID = p.ID) AS Lokomotiva " +
                    "FROM planiranje.OP_Posao p WHERE p.NajavaID = @j AND p.RBDeonice = @r AND p.Status <> N'OTKAZAN'",
                    "@j", j.ID, "@r", pravac);
                bool trebaPravac = pravac <= j.BrojPravaca;
                bool uRadu = postoji.Rows.Count > 0 && (Convert.ToInt32(postoji.Rows[0]["Taskova"]) > 0 || Convert.ToInt32(postoji.Rows[0]["Lokomotiva"]) > 0);
                if (!trebaPravac)
                {
                    if (postoji.Rows.Count == 0) continue;
                    if (uRadu) { napomene.Add("Pravac 2 više ne postoji, ali njegov posao ima taskove ili lokomotive, pa nije otkazan."); continue; }
                    int stari = Convert.ToInt32(postoji.Rows[0]["ID"]);
                    ObrisiPocetne(c, tx, stari);
                    using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_Posao SET Status = N'OTKAZAN', Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID = @id", "@k", PlaniranjeDb.Korisnik, "@id", stari))
                        cmd.ExecuteNonQuery();
                    DogadjajRepo.Upisi(c, tx, stari, "JOB_PRAVAC", "Pravac 2 je uklonjen sa posla " + j.ID + ", posao je otkazan.");
                    continue;
                }
                const string stanica = "(SELECT TOP 1 COALESCE(DuplikatOd, ID) FROM planiranje.OP_Stanice WHERE IzvorniID = @s ORDER BY ID)";
                if (postoji.Rows.Count == 0)
                {
                    int novi;
                    using (var cmd = Db.Command(c, tx,
                        "INSERT planiranje.OP_Posao (NajavaID, RBDeonice, PrijemStanicaID, PredajaStanicaID, PlaniraniPrijem, Faza, Kreirao) " +
                        "SELECT @j, @r, " + stanica + ", " + stanica.Replace("@s", "@d") + ", @etd, 1, @k; SELECT CAST(SCOPE_IDENTITY() AS int);",
                        "@j", j.ID, "@r", pravac, "@s", j.OdPravca(pravac), "@d", j.DoPravca(pravac), "@etd", (object)j.ETD ?? DBNull.Value, "@k", PlaniranjeDb.Korisnik))
                        novi = Convert.ToInt32(cmd.ExecuteScalar());
                    DogadjajRepo.Upisi(c, tx, novi, "NAJAVA", "Posao " + j.ID + ", pravac " + pravac + " je ušao u plan.");
                    continue;
                }
                if (uRadu)
                {
                    if (relacijaPromenjena || robaPromenjena.Contains(pravac))
                        napomene.Add("Pravac " + pravac + " ima taskove sa rutom ili lokomotive, pa njegov posao i taskovi nisu menjani.");
                    continue;
                }
                if ((relacijaPromenjena || robaPromenjena.Contains(pravac)) && ObrisiPocetne(c, tx, Convert.ToInt32(postoji.Rows[0]["ID"])) > 0)
                    napomene.Add("Pravac " + pravac + ": početni task je napravljen ponovo, sa novim podacima.");
                using (var cmd = Db.Command(c, tx,
                    "UPDATE planiranje.OP_Posao SET PrijemStanicaID = " + stanica + ", PredajaStanicaID = " + stanica.Replace("@s", "@d") + ", PlaniraniPrijem = @etd, " +
                    "Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID = @id",
                    "@s", j.OdPravca(pravac), "@d", j.DoPravca(pravac), "@etd", (object)j.ETD ?? DBNull.Value, "@k", PlaniranjeDb.Korisnik, "@id", Convert.ToInt32(postoji.Rows[0]["ID"])))
                    cmd.ExecuteNonQuery();
            }
        }

        // Pravac 2 kreće kad pravac 1 završi: posao drugog pravca dobija prijem posle taska prvog pravca.
        internal static void PomeriPrijem(int posaoId, DateTime prijem)
        {
            using (var c = Db.Open())
            using (var cmd = Db.Command(c, null, "UPDATE planiranje.OP_Posao SET PlaniraniPrijem = @p, Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID = @id",
                "@p", prijem, "@k", PlaniranjeDb.Korisnik, "@id", posaoId))
                cmd.ExecuteNonQuery();
        }

        // Početni taskovi pravaca bez taska (čuvanje JOBS-a): po jedan task po pravcu, bez rute; pravac 2 kreće kad se završi task pravca 1.
        // Svaki pravac je posebna transakcija; vraća poruke za korisnika.
        internal static List<string> NapraviPocetneTaskove(int jobId)
        {
            var poruke = new List<string>();
            TaskOP prethodni = null;
            foreach (DataRow red in Pravci(jobId).Rows)
            {
                int pravac = Convert.ToInt32(red["RBDeonice"]), posaoId = Convert.ToInt32(red["ID"]);
                if (Convert.ToInt32(red["Taskova"]) > 0)
                {
                    prethodni = TaskRepo.ZaNajavu(jobId, false).Where(t => t.Najave.Any(n => n.PosaoID == posaoId)).OrderByDescending(t => t.Do ?? DateTime.MinValue).FirstOrDefault();
                    continue;
                }
                try
                {
                    if (pravac > 1 && prethodni != null && prethodni.Do.HasValue) PomeriPrijem(posaoId, prethodni.Do.Value);
                    PosaoPlan posao = PlanRepo.Posao(posaoId);
                    if (posao == null) throw new InvalidOperationException("pravac nema ETD.");
                    PlanKontekst k = PlanRepo.Ucitaj(posao.Prijem.Date, posao.Prijem.Date.AddDays(7));
                    TaskOP novi = TaskPravila.Pocetni(PlanRacun.Izracunaj(k, posao), pravac);
                    int id = TaskRepo.Kreiraj(novi, false);
                    Zapisi(jobId, "TASK", "Pravac " + pravac + ": početni task " + id + " (ruta se bira na tasku).");
                    poruke.Add("Pravac " + pravac + ": task " + id + " (" + posao.Relacija + "), ruta se bira na tasku.");
                    prethodni = TaskRepo.Jedan(id) ?? novi;
                }
                catch (Exception ex)
                {
                    poruke.Add("Pravac " + pravac + ": task nije napravljen (" + ex.Message + ")");
                    prethodni = null;
                }
            }
            return poruke;
        }

        // Poslovi (pravci) JOBS-a, da bi se za svaki napravio task.
        // Pravac (RBDeonice) za svaki posao sa liste (gantogram taskova više JOBS-ova).
        internal static Dictionary<int, int> PravciPoslova(IEnumerable<int> poslovi)
        {
            List<int> lista = poslovi.Distinct().ToList();
            var rez = new Dictionary<int, int>();
            if (lista.Count == 0) return rez;
            using (var c = Db.Open())
                foreach (DataRow r in Db.Table(c, null, "SELECT ID, RBDeonice FROM planiranje.OP_Posao WHERE ID IN (" + string.Join(",", lista) + ")").Rows)
                    rez[Convert.ToInt32(r["ID"])] = Convert.ToInt32(r["RBDeonice"]);
            return rez;
        }

        internal static DataTable Pravci(int jobId)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT p.ID, p.RBDeonice, p.PlaniraniPrijem, " +
                    "(SELECT COUNT(*) FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID WHERE tn.PosaoID = p.ID AND t.Status <> N'STORNIRAN') AS Taskova " +
                    "FROM planiranje.OP_Posao p WHERE p.NajavaID = @j AND p.Status <> N'OTKAZAN' ORDER BY p.RBDeonice",
                    "@j", jobId);
        }

        // Brisanje samo dok posao nema taskova i lokomotiva; poslovi pravaca se otkazuju.
        internal static void Obrisi(int id, byte[] rowVer)
        {
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_Job_" + id);
                    using (var cmd = Db.Command(c, tx,
                        "SELECT (SELECT COUNT(*) FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID WHERE tn.NajavaID = @j AND t.Status <> N'STORNIRAN' AND NOT (" + PocetniTask + ")) + " +
                        "(SELECT COUNT(*) FROM planiranje.OP_PosaoLokomotiva l JOIN planiranje.OP_Posao p ON p.ID = l.PosaoID WHERE p.NajavaID = @j AND p.Status <> N'OTKAZAN')", "@j", id))
                        if (Convert.ToInt32(cmd.ExecuteScalar()) > 0)
                            throw new InvalidOperationException("Posao " + id + " ima taskove sa rutom ili lokomotive. Prvo stornirajte taskove.");
                    DataTable poslovi = Db.Table(c, tx, "SELECT ID FROM planiranje.OP_Posao WHERE NajavaID = @j AND Status <> N'OTKAZAN'", "@j", id);
                    foreach (DataRow p in poslovi.Rows)
                    {
                        // Početni taskovi (bez rute) nestaju sa poslom.
                        ObrisiPocetne(c, tx, Convert.ToInt32(p["ID"]));
                        using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_Posao SET Status = N'OTKAZAN', Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID = @id", "@k", PlaniranjeDb.Korisnik, "@id", p["ID"]))
                            cmd.ExecuteNonQuery();
                        DogadjajRepo.Upisi(c, tx, Convert.ToInt32(p["ID"]), "JOB_BRISANJE", "Posao " + id + " je obrisan.");
                    }
                    PlaniranjeDb.IzvrsiSaRowVer(c, tx, "DELETE planiranje.OP_Jobs WHERE ID = @id AND RowVer = @rv", "@id", id, "@rv", rowVer);
                    Log(c, tx, id, "BRISANJE", "Posao je obrisan.");
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Nazivi stanica planiranja (stanice taskova) i redni broj pravca svakog posla JOBS-a.
        internal static Dictionary<int, string> NaziviStanica()
        {
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT ID, Naziv FROM planiranje.OP_Stanice").Rows.Cast<DataRow>()
                    .ToDictionary(r => Convert.ToInt32(r["ID"]), r => Convert.ToString(r["Naziv"]));
        }

        internal static DataTable LogZa(int id)
        {
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT Vreme, Korisnik, Akcija, Opis FROM planiranje.OP_JobsLog WHERE JobID = @j ORDER BY Vreme DESC, ID DESC", "@j", id);
        }

        // Merodavne stanice najave (S1 = otpravna ili granica ulaza, S3 = uputna ili granica izlaza); uslov WHERE dodaje pozivalac.
        private const string MerodavneNajave =
                "SELECT n.ID, " +
                "CASE WHEN m1.Drzava = N'SRB' OR s1.Drzava IN (N'SRB', N'RS') OR NULLIF(n.OtpravnaGr, 0) IS NULL OR RTRIM(g1.Opis) = N'Nema' THEN n.Otpravna ELSE n.OtpravnaGr END AS S1, " +
                "CASE WHEN m2.Drzava = N'SRB' OR s2.Drzava IN (N'SRB', N'RS') OR NULLIF(n.Uputnagr, 0) IS NULL OR RTRIM(g2.Opis) = N'Nema' THEN n.Uputna ELSE n.Uputnagr END AS S3 " +
                "FROM dbo.Najava n " +
                "LEFT JOIN dbo.stanice s1 ON s1.ID = n.Otpravna LEFT JOIN dbo.stanice s2 ON s2.ID = n.Uputna " +
                "LEFT JOIN dbo.stanice g1 ON g1.ID = n.OtpravnaGr LEFT JOIN dbo.stanice g2 ON g2.ID = n.Uputnagr " +
                "LEFT JOIN planiranje.OP_Stanice o1 ON o1.IzvorniID = n.Otpravna LEFT JOIN planiranje.OP_Stanice m1 ON m1.ID = COALESCE(o1.DuplikatOd, o1.ID) " +
                "LEFT JOIN planiranje.OP_Stanice o2 ON o2.IzvorniID = n.Uputna LEFT JOIN planiranje.OP_Stanice m2 ON m2.ID = COALESCE(o2.DuplikatOd, o2.ID) ";

        private const string NijePreneta = "NOT EXISTS (SELECT 1 FROM planiranje.OP_Jobs j WHERE j.IzvornaNajavaID = n.ID)";

        // Test okruženje: aktuelne najave koje nisu u JOBS-u (uneta ili predviđena u periodu), sa merodavnim stanicama i oznakama
        // šta nedostaje za prenos (Nedostaje prazno = najava je popunjena i može da se izabere).
        internal static DataTable AktuelneNajave(DateTime od, DateTime doDatuma)
        {
            DataTable t;
            using (var c = Db.Open())
                t = Db.Table(c, null,
                    "SELECT x.ID, n.BrojNajave, RTRIM(a.Opis) AS Otpravna, RTRIM(b.Opis) AS Uputna, " +
                    "CASE WHEN n.PredvidjenoPrimanje < '19500101' THEN NULL ELSE n.PredvidjenoPrimanje END AS Predvidjeno, " +
                    "n.Tezina AS Bruto, n.BrojKola, RTRIM(p.PaNaziv) AS Platilac, x.S1, x.S3, n.RobaNHM, n.Platilac AS PlatilacID, " +
                    "CASE WHEN EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.IzvorniID = x.S1) THEN 1 ELSE 0 END AS ImaS1, " +
                    "CASE WHEN EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.IzvorniID = x.S3) THEN 1 ELSE 0 END AS ImaS3 " +
                    "FROM (" + MerodavneNajave + "WHERE ((n.PredvidjenoPrimanje >= @od AND n.PredvidjenoPrimanje < @do) OR (n.DatumUnosa >= @od AND n.DatumUnosa < @do)) AND " + NijePreneta + ") x " +
                    "JOIN dbo.Najava n ON n.ID = x.ID " +
                    "LEFT JOIN dbo.Partnerji p ON p.PaSifra = n.Platilac " +
                    "LEFT JOIN dbo.stanice a ON a.ID = x.S1 LEFT JOIN dbo.stanice b ON b.ID = x.S3 " +
                    "ORDER BY x.ID DESC",
                    "@od", od.Date, "@do", doDatuma.Date.AddDays(1));
            t.Columns.Add("Nedostaje", typeof(string));
            foreach (DataRow r in t.Rows)
            {
                var fali = new List<string>();
                int s1 = r.IsNull("S1") ? 0 : Convert.ToInt32(r["S1"]), s3 = r.IsNull("S3") ? 0 : Convert.ToInt32(r["S3"]);
                if (s1 <= 0 || s3 <= 0) fali.Add("stanica");
                else if (s1 == s3) fali.Add("ista otpravna i uputna");
                else if (Convert.ToInt32(r["ImaS1"]) == 0 || Convert.ToInt32(r["ImaS3"]) == 0) fali.Add("stanica nije u planiranju");
                if (r.IsNull("Predvidjeno")) fali.Add("predviđeno primanje");
                if (r.IsNull("Bruto") || Convert.ToDecimal(r["Bruto"]) <= 0) fali.Add("bruto");
                if (r.IsNull("BrojKola") || Convert.ToInt32(r["BrojKola"]) <= 0) fali.Add("broj kola");
                if (r.IsNull("RobaNHM") || Convert.ToInt32(r["RobaNHM"]) == 0) fali.Add("NHM");
                if (r.IsNull("PlatilacID") || Convert.ToInt32(r["PlatilacID"]) == 0) fali.Add("platilac");
                r["Nedostaje"] = string.Join(", ", fali);
            }
            foreach (string k in new[] { "S1", "S3", "RobaNHM", "PlatilacID", "ImaS1", "ImaS3" }) t.Columns.Remove(k);
            return t;
        }

        // Test okruženje: poslednje (po broju) popunjene najave koje još nisu u JOBS-u – relacija sa dve različite stanice
        // koje postoje u planiranju, predviđeno primanje, bruto, broj kola, roba (NHM) i platilac.
        internal static List<int> PoslednjePopunjeneNajave(int broj)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT TOP " + Math.Max(1, broj) + " x.ID FROM (" + MerodavneNajave +
                    "WHERE n.Otpravna > 0 AND n.Uputna > 0 AND n.Tezina > 0 AND n.BrojKola > 0 AND NULLIF(n.RobaNHM, 0) IS NOT NULL " +
                    "AND NULLIF(n.Platilac, 0) IS NOT NULL AND n.PredvidjenoPrimanje >= '19500101' AND " + NijePreneta + ") x " +
                    "WHERE x.S1 > 0 AND x.S3 > 0 AND x.S1 <> x.S3 " +
                    "AND EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.IzvorniID = x.S1) AND EXISTS (SELECT 1 FROM planiranje.OP_Stanice s WHERE s.IzvorniID = x.S3) " +
                    "ORDER BY x.ID DESC").Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r["ID"])).ToList();
        }

        // Privremeno: najave unete ili predviđene od datuma prelaze u JOBS (jedan pravac: merodavna otpravna → uputna,
        // kao u ranijem pogledu najave). Posao dobija sledeći broj JOBS-a, a broj najave ostaje u IzvornaNajavaID (korisnik 31.12.2026).
        // Prenosi se samo najava koja još nije preneta i ima dve različite stanice. Vraća broj prenetih i preskočenih.
        // samo: prenose se samo te najave (test okruženje), bez uslova datuma. etd: ETD posla po najavi umesto predviđenog primanja.
        // brojevi: ako je zadat, puni se najava → šifra novog posla.
        internal static int[] PrenesiNajave(DateTime od, IList<int> samo = null, IDictionary<int, DateTime> etd = null, IDictionary<int, int> brojevi = null)
        {
            if (samo != null && samo.Count == 0) return new[] { 0, 0 };
            string merodavne = MerodavneNajave +
                (samo != null ? "WHERE n.ID IN (" + string.Join(",", samo.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture))) + ") "
                              : "WHERE (n.PredvidjenoPrimanje >= @od OR n.DatumUnosa >= @od) ") +
                "AND " + NijePreneta;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    Db.Lock(c, tx, "OP_JobsPrenos");
                    DataTable kandidati = Db.Table(c, tx, merodavne, "@od", od);
                    List<int> preneti = kandidati.Rows.Cast<DataRow>()
                        .Where(r => !r.IsNull("S1") && !r.IsNull("S3") && Convert.ToInt32(r["S1"]) > 0 && Convert.ToInt32(r["S3"]) > 0 && Convert.ToInt32(r["S1"]) != Convert.ToInt32(r["S3"]))
                        .Select(r => Convert.ToInt32(r["ID"])).ToList();
                    int preskoceno = kandidati.Rows.Count - preneti.Count;
                    foreach (int najava in preneti)
                    {
                        DataRow s = kandidati.Rows.Cast<DataRow>().First(r => Convert.ToInt32(r["ID"]) == najava);
                        int jobId = Convert.ToInt32(Db.Table(c, tx,
                            "INSERT planiranje.OP_Jobs (PlatilacID, OrganizatorID, TipPrevozaID, OtpravnaID, UputnaID, Status, Napomena, PreuzimaOdID, PredajeOperateruID, " +
                            "Stanica1ID, Stanica2ID, Stanica3ID, ETD, NHM1, Bruto1, BrojKola1, SerijaKola1, Duzina1, Neto1, RIDBroj1, OMBroj1, IzvornaNajavaID, Kreirao) " +
                            "SELECT NULLIF(n.Platilac, 0), NULL, NULLIF(n.TipPrevoza, 0), NULLIF(n.Otpravna, 0), NULLIF(n.Uputna, 0), ISNULL(n.Status, 1), " +
                            "NULLIF(RTRIM(CAST(n.NapomenaPriprema AS nvarchar(1000))), N''), NULLIF(n.Prevoznik, 0), NULLIF(n.PrevoznikZa, 0), " +
                            "@s1, NULL, @s3, CASE WHEN n.PredvidjenoPrimanje < '19500101' THEN NULL ELSE n.PredvidjenoPrimanje END, " +
                            "NULLIF(n.RobaNHM, 0), n.Tezina, n.BrojKola, NULLIF(RTRIM(n.SerijaVagona), N''), n.Duzina, n.NetoTezinaM, NULLIF(RTRIM(n.OnBroj), N''), NULLIF(RTRIM(n.RidBroj), N''), n.ID, @k " +
                            "FROM dbo.Najava n WHERE n.ID = @n; " +
                            "SELECT CAST(SCOPE_IDENTITY() AS int) AS ID;",
                            "@n", najava, "@s1", s["S1"], "@s3", s["S3"], "@k", PlaniranjeDb.Korisnik).Rows[0]["ID"]);
                        if (brojevi != null) brojevi[najava] = jobId;
                        DateTime noviEtd;
                        if (etd != null && etd.TryGetValue(najava, out noviEtd))
                        {
                            using (var cmd = Db.Command(c, tx, "UPDATE planiranje.OP_Jobs SET ETD = @e WHERE ID = @id", "@e", noviEtd, "@id", jobId))
                                cmd.ExecuteNonQuery();
                            Log(c, tx, jobId, "PRENOS", "Preneto iz najave " + najava + " (test okruženje, ETD " + noviEtd.ToString("dd.MM.yyyy HH:mm") + ").");
                        }
                        else
                            Log(c, tx, jobId, "PRENOS", "Preneto iz najave " + najava + ".");
                        // Posao (pravac 1) se pravi samo ako ga nema.
                        var j = new JobOP { ID = jobId, Stanica1ID = Convert.ToInt32(s["S1"]), Stanica3ID = Convert.ToInt32(s["S3"]) };
                        DataTable etdRed = Db.Table(c, tx, "SELECT ETD FROM planiranje.OP_Jobs WHERE ID = @id", "@id", jobId);
                        j.ETD = etdRed.Rows[0].IsNull("ETD") ? (DateTime?)null : Convert.ToDateTime(etdRed.Rows[0]["ETD"]);
                        if (Db.Table(c, tx, "SELECT 1 FROM planiranje.OP_Posao WHERE NajavaID = @j AND Status <> N'OTKAZAN'", "@j", jobId).Rows.Count == 0)
                            UskladiPoslove(c, tx, j, new List<string>(), true, new HashSet<int>());
                    }
                    tx.Commit();
                    return new[] { preneti.Count, preskoceno };
                }
                catch { tx.Rollback(); throw; }
            }
        }
    }
}
