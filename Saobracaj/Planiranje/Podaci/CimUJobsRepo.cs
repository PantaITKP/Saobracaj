using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Common;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Podaci
{
    // „Prebaci u JOBS“ i „Prebaci u teretnicu“ (zahtev 005, 31.12.2026): CIM posao agenta (planiranje.tmpJobs) postaje jedan JOBS (planiranje.OP_Jobs),
    // a njegove teretnice dbo.Teretnica sa brojem JOBS-a u TeretnicaStavke.IDNajave. Sve u JEDNOJ transakciji: greška u teretnici = nema ni JOBS-a.
    //  - Pravila polja: Saobracaj.Common.JobsIzTmp; stanice i teretnice: NajavaIzTmpStanice / NajavaIzTmpTeretnicaUpis (postojeće dbo procedure).
    //  - Veza (OP_090, odluka O13 = B): tmpJobs.OpJobsID = JOBS, a isti broj i u NajavaID1 / NajavaID2 prebačene grupe – agent se ne menja.
    //  - Posao koji je već u najavi (NajavaID bez OpJobsID, ili najava sa komentarom posla) se ne prebacuje.
    //  - Dokumenta posla (tmpDokument.PutanjaFajla) se upisuju u OP_JobsDokument kao putanja (fajl se ne kopira), a u OP_JobsLog iz kog CIM posla je JOBS nastao.
    internal sealed class PodaciZaJobs
    {
        internal TmpPosaoZaNajavu Posao;
        internal SifarnikNajave Sifarnik;
        internal bool ImaVezu, ImaOpJobs, ImaVezuTeretnice;
        internal int? OpJobsID;
        // Najava posla (pravilo 4): posao je u najavi, ne prebacuje se.
        internal int? Najava;
        internal List<GrupaZaNajavu> Grupe = new List<GrupaZaNajavu>();
        // Grupe koje su već u JOBS-u (NajavaIDg = OpJobsID).
        internal HashSet<int> UJobsu = new HashSet<int>();
        internal Dictionary<int, StaniceGrupe> Stanice = new Dictionary<int, StaniceGrupe>();
        internal Dictionary<int, TeretniceGrupe> Teretnice = new Dictionary<int, TeretniceGrupe>();
        internal List<TmpTeretnicaZaNajavu> SveTeretnice = new List<TmpTeretnicaZaNajavu>();
        internal List<int> ZaPrebacivanje => Grupe.Where(g => g.Prebacuje).Select(g => g.Grupa).OrderBy(g => g).ToList();
    }

    internal sealed class RezultatJobs
    {
        internal int JobID;
        internal bool NovJobs;
        internal List<int> Grupe = new List<int>();
        internal List<int> Teretnice = new List<int>();
        internal int Dokumenata;
        internal List<string> Napomene = new List<string>();
    }

    internal static class CimUJobsRepo
    {
        internal const string AkcijaLoga = "CIM";

        internal static bool ImaOpJobs(SqlConnection c, SqlTransaction tx) => !Db.Table(c, tx, TmpJobsUpiti.SqlImaOpJobs).Rows[0].IsNull("d");

        // JOBS u koji je CIM posao prebačen (forma CIM poslovi: „Otvori JOBS“); null bez veze ili bez OP_090.
        internal static int? OpJobs(int tmpJobId)
        {
            using (var c = Db.Open())
            {
                if (!ImaOpJobs(c, null)) return null;
                DataTable t = Db.Table(c, null, "SELECT OpJobsID FROM planiranje.tmpJobs WHERE ID = @id", "@id", tmpJobId);
                return t.Rows.Count == 0 || t.Rows[0].IsNull("OpJobsID") ? (int?)null : Convert.ToInt32(t.Rows[0]["OpJobsID"]);
            }
        }

        internal sealed class StanjeTeretnice
        {
            internal int? JobID, TeretnicaID, ZamenjenaTeretnicaID;
            internal bool Zamenjena;
        }

        // Tmp teretnica za „Prebaci u teretnicu“: posao, dbo teretnica (OP_930) i zamena; null kada je nema.
        internal static StanjeTeretnice Teretnica(int tmpTeretnica)
        {
            using (var c = Db.Open())
            {
                bool veza = NajavaIzTmpTeretnicaUpis.ImaVezu(c, null);
                DataTable t = Db.Table(c, null, "SELECT JobID, " + (veza ? "TeretnicaID" : "CAST(NULL AS int) AS TeretnicaID") +
                    ", CAST(ISNULL(Zamenjena, 0) AS int) AS Zamenjena, ZamenjenaTeretnicaID FROM planiranje.tmpTeretnica WHERE ID = @id", "@id", tmpTeretnica);
                if (t.Rows.Count == 0) return null;
                DataRow r = t.Rows[0];
                Func<string, int?> ceo = k => r.IsNull(k) ? (int?)null : Convert.ToInt32(r[k]);
                return new StanjeTeretnice { JobID = ceo("JobID"), TeretnicaID = ceo("TeretnicaID"), ZamenjenaTeretnicaID = ceo("ZamenjenaTeretnicaID"), Zamenjena = Convert.ToInt32(r["Zamenjena"]) != 0 };
            }
        }

        internal static PodaciZaJobs Ucitaj(int tmpJobId)
        {
            using (var c = Db.Open()) return Ucitaj(c, null, tmpJobId);
        }

        internal static PodaciZaJobs Ucitaj(SqlConnection c, SqlTransaction tx, int tmpJobId)
        {
            var d = new PodaciZaJobs();
            d.ImaVezu = NajavaIzTmpBaza.ImaVezu(c, tx);
            d.ImaOpJobs = ImaOpJobs(c, tx);
            d.Posao = NajavaIzTmpBaza.Posao(c, tx, tmpJobId);
            if (d.Posao == null || !d.ImaVezu || !d.ImaOpJobs) return d;
            DataRow veza = Db.Table(c, tx, "SELECT OpJobsID FROM planiranje.tmpJobs WHERE ID = @id", "@id", tmpJobId).Rows[0];
            d.OpJobsID = veza.IsNull("OpJobsID") ? (int?)null : Convert.ToInt32(veza["OpJobsID"]);
            d.Sifarnik = NajavaIzTmpBaza.Sifarnik(c, tx);
            d.ImaVezuTeretnice = NajavaIzTmpTeretnicaUpis.ImaVezu(c, tx);
            d.SveTeretnice = d.ImaVezuTeretnice ? NajavaIzTmpTeretnicaUpis.Teretnice(c, tx, tmpJobId) : new List<TmpTeretnicaZaNajavu>();

            // pravilo 4: broj najave koji nije broj JOBS-a = posao je u najavi
            for (int g = 1; g <= 2; g++)
            {
                int? n = d.Posao.NajavaID(g);
                if (!n.HasValue) continue;
                if (d.OpJobsID.HasValue && n.Value == d.OpJobsID.Value) d.UJobsu.Add(g);
                else d.Najava = d.Najava ?? n;
            }
            d.Grupe = NajavaIzTmp.Grupe(d.Posao);
            foreach (GrupaZaNajavu g in d.Grupe)
            {
                if (d.UJobsu.Contains(g.Grupa)) g.Razlog = "već u JOBS-u " + d.OpJobsID.Value;
                if (!g.Prebacuje) continue;
                int? ranije = NajavaIzTmpBaza.NajavaPoKomentaru(c, tx, tmpJobId, g.Grupa);
                if (ranije.HasValue) { d.Najava = d.Najava ?? ranije; g.Prebacuje = false; g.Razlog = "već prebačeno: najava " + ranije.Value; }
            }
            if (d.Najava.HasValue) return d;

            var zaPrebacivanje = d.ZaPrebacivanje;
            var sviPravci = zaPrebacivanje.Concat(d.UJobsu).Distinct().OrderBy(x => x).ToList();
            foreach (int g in zaPrebacivanje)
            {
                var st = NajavaIzTmpStanice.Predlozi(d.Posao, g, d.Sifarnik, d.SveTeretnice, true);
                JobsIzTmp.PripremiStanice(d.Posao, g, d.Sifarnik, st, g == sviPravci.First(), g == sviPravci.Last());
                d.Stanice[g] = st;
            }
            DateTime sada = DateTime.Now;
            foreach (int g in zaPrebacivanje)
                d.Teretnice[g] = NajavaIzTmpTeretnicaUpis.Pripremi(c, tx, d.Posao, g, d.Sifarnik, PlaniranjeDb.Korisnik, sada, d.SveTeretnice, d.Stanice[g]);
            // grupe koje su već u JOBS-u, a njihova aktivna teretnica još nije prebačena: prenosi se samo teretnica
            if (d.ImaVezuTeretnice)
                foreach (int g in d.UJobsu)
                {
                    var stg = NajavaIzTmpStanice.Predlozi(d.Posao, g, d.Sifarnik, d.SveTeretnice, false);
                    var tg = NajavaIzTmpTeretnicaUpis.Pripremi(c, tx, d.Posao, g, d.Sifarnik, PlaniranjeDb.Korisnik, sada, d.SveTeretnice, stg);
                    if (tg.Predlozi.Count == 0) continue;
                    d.Stanice[g] = stg;
                    d.Teretnice[g] = tg;
                }
            return d;
        }

        // Teretnice se pripremaju ponovo sa stanicama koje je korisnik izabrao u potvrdi.
        internal static void Preracunaj(PodaciZaJobs d)
        {
            using (var c = Db.Open()) Preracunaj(c, null, d);
        }

        internal static void Preracunaj(SqlConnection c, SqlTransaction tx, PodaciZaJobs d)
        {
            DateTime sada = DateTime.Now;
            foreach (int g in d.Teretnice.Keys.ToList())
                d.Teretnice[g] = NajavaIzTmpTeretnicaUpis.Pripremi(c, tx, d.Posao, g, d.Sifarnik, PlaniranjeDb.Korisnik, sada, d.SveTeretnice,
                    d.Stanice.TryGetValue(g, out var st) ? st : null);
        }

        private static JobsIzTmpPolja Polja(JobOP j)
        {
            Func<RobaPravca, RobaIzTmp> roba = r => new RobaIzTmp
            {
                NHM = r.NHM, Bruto = r.Bruto, BrojKola = r.BrojKola, SerijaKola = r.SerijaKola, Duzina = r.Duzina, Neto = r.Neto, RIDBroj = r.RIDBroj, OMBroj = r.OMBroj
            };
            return new JobsIzTmpPolja
            {
                PlatilacID = j.PlatilacID, TipPrevozaID = j.TipPrevozaID, OtpravnaID = j.OtpravnaID, UputnaID = j.UputnaID, PreuzimaOdID = j.PreuzimaOdID,
                PredajeOperateruID = j.PredajeOperateruID, Stanica1ID = j.Stanica1ID, Stanica2ID = j.Stanica2ID, Stanica3ID = j.Stanica3ID, ETD = j.ETD, Napomena = j.Napomena,
                Roba1 = roba(j.Roba1), Roba2 = j.Stanica2ID.HasValue ? roba(j.Roba2) : null,
            };
        }

        private static void Primeni(JobsIzTmpPolja z, JobOP j)
        {
            Func<RobaIzTmp, RobaPravca> roba = r => r == null ? new RobaPravca() : new RobaPravca
            {
                NHM = r.NHM, Bruto = r.Bruto, BrojKola = r.BrojKola, SerijaKola = r.SerijaKola, Duzina = r.Duzina, Neto = r.Neto, RIDBroj = r.RIDBroj, OMBroj = r.OMBroj
            };
            j.PlatilacID = z.PlatilacID; j.TipPrevozaID = z.TipPrevozaID; j.OtpravnaID = z.OtpravnaID; j.UputnaID = z.UputnaID;
            j.PreuzimaOdID = z.PreuzimaOdID; j.PredajeOperateruID = z.PredajeOperateruID;
            j.Stanica1ID = z.Stanica1ID.Value; j.Stanica2ID = z.Stanica2ID; j.Stanica3ID = z.Stanica3ID.Value;
            j.ETD = z.ETD; j.Napomena = z.Napomena;
            j.Roba1 = roba(z.Roba1); j.Roba2 = roba(z.Roba2);
        }

        /// <summary>
        /// Predlog JOBS-a za izabrane grupe (bez upisa): novi JOBS ili dopuna postojećeg. Postojeći JOBS se čita u transakciji pozivaoca (zaključan za upis).
        /// </summary>
        internal static JobsIzTmpPredlog Predlog(SqlConnection c, SqlTransaction tx, PodaciZaJobs d, ICollection<int> grupe, out JobOP postojeci)
        {
            postojeci = null;
            var pravci = grupe.OrderBy(g => g).Select(g => JobsIzTmp.Pravac(d.Posao, g, d.Stanice[g],
                NajavaIzTmp.Predlog(d.Posao, g, d.Sifarnik, PlaniranjeDb.Korisnik, d.Stanice[g]))).ToList();
            if (!d.OpJobsID.HasValue) return JobsIzTmp.Novi(d.Posao, d.Sifarnik, pravci, grupe.OrderBy(g => g).Select(g => d.Stanice[g]).ToList());
            postojeci = JobsRepo.Jedan(c, tx, d.OpJobsID.Value);
            if (postojeci == null) throw new InvalidOperationException("JOBS " + d.OpJobsID.Value + " (veza CIM posla " + d.Posao.ID + ") više ne postoji.");
            if (pravci.Count != 1 || d.UJobsu.Count != 1)
                throw new InvalidOperationException("JOBS " + postojeci.ID + " se dopunjuje samo jednim pravcem (u JOBS-u: grupa " + string.Join(", ", d.UJobsu) + ", izabrano: " + string.Join(", ", grupe) + ").");
            return JobsIzTmp.Dopuna(d.Posao, d.Sifarnik, Polja(postojeci), d.UJobsu.First(), pravci[0], d.Stanice[pravci[0].Grupa]);
        }

        /// <summary>Upis sa sopstvenom vezom i COMMIT-om; posle upisa početni taskovi pravaca bez taska (kao čuvanje na ekranu JOBS).</summary>
        internal static RezultatJobs Upisi(PodaciZaJobs d, ICollection<int> grupe, ICollection<int> samoTeretnice, int? samoTmpTeretnica)
        {
            RezultatJobs r;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    r = Upisi(c, tx, d, grupe, samoTeretnice, samoTmpTeretnica);
                    tx.Commit();
                }
                catch { try { tx.Rollback(); } catch (InvalidOperationException) { } throw; }
            }
            if (r.Grupe.Count > 0)
                try
                {
                    var j = JobsRepo.Jedan(r.JobID);
                    if (j != null && !j.IsNull("ETD")) r.Napomene.AddRange(JobsRepo.NapraviPocetneTaskove(r.JobID));
                }
                catch (Exception ex) { r.Napomene.Add("Početni taskovi nisu napravljeni: " + ex.Message); }
            return r;
        }

        /// <summary>
        /// Jedna transakcija pozivaoca: JOBS (nov ili dopuna), veza u tmpJobs (OpJobsID, NajavaIDg) i istorija, teretnice izabranih grupa (i neprebačene
        /// teretnice grupa koje su već u JOBS-u, kada su navedene u <paramref name="samoTeretnice"/>), dokumenta i LOG. Svaka greška = izuzetak, pozivalac radi ROLLBACK.
        /// </summary>
        /// <param name="grupe">Grupe koje postaju pravci JOBS-a (prazno = samo teretnice postojećeg JOBS-a).</param>
        /// <param name="samoTeretnice">Grupe već u JOBS-u čije se teretnice prenose.</param>
        /// <param name="samoTmpTeretnica">Samo ova tmp teretnica (forma CIM teretnica); null = sve teretnice izabranih grupa.</param>
        internal static RezultatJobs Upisi(SqlConnection c, SqlTransaction tx, PodaciZaJobs d, ICollection<int> grupe, ICollection<int> samoTeretnice, int? samoTmpTeretnica)
        {
            grupe = grupe ?? new int[0];
            samoTeretnice = samoTeretnice ?? new int[0];
            if (d.Posao == null) throw new InvalidOperationException("CIM posao ne postoji.");
            if (!d.ImaVezu || !d.ImaOpJobs) throw new InvalidOperationException("Prebacivanje u JOBS traži skripte OP_927 i OP_090 na bazi – javite administratoru baze.");
            if (d.Najava.HasValue) throw new InvalidOperationException("Posao " + d.Posao.ID + " je već u najavi " + d.Najava.Value + " – ne prebacuje se u JOBS.");
            if (grupe.Count == 0 && samoTeretnice.Count == 0) throw new InvalidOperationException("Nije izabrano ništa za prebacivanje.");
            string korisnik = PlaniranjeDb.Korisnik;
            int tmpId = d.Posao.ID;
            var r = new RezultatJobs();

            // 1. red CIM posla zaključan; veza se nije promenila od učitavanja
            DataTable sada = Db.Table(c, tx, "SELECT NajavaID1, NajavaID2, OpJobsID FROM planiranje.tmpJobs WITH (UPDLOCK, ROWLOCK) WHERE ID = @id", "@id", tmpId);
            if (sada.Rows.Count == 0) throw new InvalidOperationException("CIM posao " + tmpId + " više ne postoji.");
            DataRow v = sada.Rows[0];
            int? op = v.IsNull("OpJobsID") ? (int?)null : Convert.ToInt32(v["OpJobsID"]);
            if (op != d.OpJobsID) throw new InvalidOperationException("CIM posao " + tmpId + " je u međuvremenu prebačen" + (op.HasValue ? " u JOBS " + op.Value : "") + " – osvežite i ponovite.");
            foreach (int g in grupe)
                if (!v.IsNull("NajavaID" + g)) throw new InvalidOperationException("Grupa " + g + " CIM posla " + tmpId + " je u međuvremenu prebačena (" + v["NajavaID" + g] + ") – osvežite i ponovite.");

            // 2. JOBS: nov ili dopuna istog JOBS-a (isto čuvanje kao ekran JOBS: LOG, poslovi po pravcu)
            int jobId;
            var pravacGrupe = new Dictionary<int, int>();
            if (grupe.Count > 0)
            {
                JobOP j;
                JobsIzTmpPredlog p = Predlog(c, tx, d, grupe, out j);
                if (p.Greske.Count > 0) throw new InvalidOperationException("JOBS nije napravljen: " + string.Join("; ", p.Greske) + ".");
                if (p.PomeraPravac1 && JobsRepo.PravacURadu(c, tx, j.ID, 1))
                    throw new InvalidOperationException("Pravac 1 JOBS-a " + j.ID + " (odlazak) već ima taskove sa rutom ili lokomotive, pa dolazak ne može da se doda ispred njega. Stornirajte taskove ili dodajte dolazak ručno.");
                r.NovJobs = j == null;
                j = j ?? new JobOP();
                Primeni(p.Polja, j);
                r.Napomene.AddRange(p.Napomene);
                foreach (var kv in p.GrupaPravca) pravacGrupe[kv.Value] = kv.Key;
                jobId = JobsRepo.Sacuvaj(c, tx, j, r.Napomene);
                r.Grupe.AddRange(grupe.OrderBy(g => g));
            }
            else
            {
                if (!d.OpJobsID.HasValue) throw new InvalidOperationException("CIM posao " + tmpId + " nije u JOBS-u – prvo prebacite posao.");
                if (JobsRepo.Jedan(c, tx, d.OpJobsID.Value) == null) throw new InvalidOperationException("JOBS " + d.OpJobsID.Value + " više ne postoji.");
                jobId = d.OpJobsID.Value;
            }
            r.JobID = jobId;

            // 3. veza nazad: OpJobsID i broj JOBS-a u NajavaIDg prebačene grupe (O13 = B), istorija CIM posla
            foreach (int g in grupe.OrderBy(x => x))
            {
                // provera ponovnim čitanjem, ne brojem redova (SET NOCOUNT ON u vezi vraća -1)
                using (var cmd = Db.Command(c, tx, "UPDATE planiranje.tmpJobs SET OpJobsID = @j, NajavaID" + g + " = @j WHERE ID = @id AND NajavaID" + g + " IS NULL AND (OpJobsID IS NULL OR OpJobsID = @j); " +
                    "SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = @id AND OpJobsID = @j AND NajavaID" + g + " = @j",
                    "@j", jobId, "@id", tmpId))
                    if (Convert.ToInt32(cmd.ExecuteScalar()) != 1) throw new InvalidOperationException("Veza CIM posla " + tmpId + " sa JOBS-om nije upisana – ništa nije upisano.");
                string nap = NajavaIzTmp.OpisGrupe(d.Posao, g) + " → JOBS " + jobId + " (pravac " + (pravacGrupe.TryGetValue(g, out int pr) ? pr : g) + ") – " + korisnik;
                using (var cmd = Db.Command(c, tx, "INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Izvor) " +
                    "SELECT @id, @k, NULL, @n, @r, @nap, j.Izvor FROM planiranje.tmpJobs j WHERE j.ID = @id",
                    "@id", tmpId, "@k", "NajavaID" + g, "@n", jobId.ToString(), "@r", NajavaIzTmpUpis.RazlogIstorije, "@nap", nap.Length > 400 ? nap.Substring(0, 400) : nap))
                    cmd.ExecuteNonQuery();
            }

            // 4. teretnice (postojeće dbo procedure, IDNajave = broj JOBS-a)
            foreach (int g in grupe.Concat(samoTeretnice).Distinct().OrderBy(x => x))
            {
                TeretniceGrupe tg;
                if (!d.Teretnice.TryGetValue(g, out tg) || tg == null) continue;
                var predlozi = tg.Predlozi.Where(t => !samoTmpTeretnica.HasValue || t.TmpTeretnicaID == samoTmpTeretnica.Value).ToList();
                if (predlozi.Count == 0) continue;
                if (!d.ImaVezuTeretnice) throw new InvalidOperationException("Prenos teretnice traži skriptu OP_930_tmp_TeretnicaVeza.sql – ništa nije upisano.");
                var greske = predlozi.SelectMany(t => t.Greske.Concat(t.NedostajuStanice)).ToList();
                if (greske.Count > 0) throw new InvalidOperationException("Teretnica ima greške – ništa nije upisano: " + string.Join("; ", greske));
                foreach (PredlogTeretnice t in predlozi) r.Teretnice.Add(NajavaIzTmpTeretnicaUpis.Upisi(c, tx, jobId, t, korisnik));
            }
            if (samoTmpTeretnica.HasValue && r.Teretnice.Count == 0)
                throw new InvalidOperationException("Tmp teretnica " + samoTmpTeretnica.Value + " nije za prenos (već prebačena, zamenjena ili bez kola).");

            // 5. dokumenta posla i njegovih teretnica (putanja u folderu agenta; ista putanja se ne upisuje dvaput)
            if (!Db.Table(c, tx, "SELECT OBJECT_ID(N'planiranje.OP_JobsDokument', N'U') AS t").Rows[0].IsNull("t")
                && !Db.Table(c, tx, "SELECT COL_LENGTH('planiranje.tmpDokument', 'PutanjaFajla') AS k").Rows[0].IsNull("k"))
                using (var cmd = Db.Command(c, tx,
                    "INSERT planiranje.OP_JobsDokument (JobID, Vrsta, NazivFajla, Putanja, Napomena, Dodao) " +
                    "SELECT @j, CASE x.TipDokumenta WHEN 'CIM' THEN N'CIM' ELSE N'Ostalo' END, " +
                    "LEFT(ISNULL(NULLIF(x.ImeFajla, N''), RIGHT(x.PutanjaFajla, CHARINDEX(N'\\', REVERSE(x.PutanjaFajla) + N'\\') - 1)), 260), LEFT(x.PutanjaFajla, 500), " +
                    "LEFT(N'CIM posao ' + CAST(@t AS nvarchar(12)) + ISNULL(N' · ' + x.TipDokumenta, N''), 200), @k " +
                    "FROM (SELECT MIN(d.ID) AS ID FROM planiranje.tmpDokument d WHERE d.PutanjaFajla IS NOT NULL " +
                    "      AND (d.JobID = @t OR d.TeretnicaID IN (SELECT t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = @t)) GROUP BY d.PutanjaFajla) m " +
                    "JOIN planiranje.tmpDokument x ON x.ID = m.ID " +
                    "WHERE NOT EXISTS (SELECT 1 FROM planiranje.OP_JobsDokument o WHERE o.JobID = @j AND o.Putanja = x.PutanjaFajla); SELECT @@ROWCOUNT",
                    "@j", jobId, "@t", tmpId, "@k", korisnik))
                    r.Dokumenata = Convert.ToInt32(cmd.ExecuteScalar());

            // 6. LOG JOBS-a: iz kog CIM posla je nastao ili dopunjen
            string referenca = (d.Posao.Referenca ?? "").Trim();
            var opis = new List<string>();
            if (r.Grupe.Count > 0)
                opis.Add((r.NovJobs ? "Nastao iz CIM posla " : "Dopunjen iz CIM posla ") + tmpId + (referenca.Length > 0 ? " (ref. " + referenca + ")" : "") + ": " +
                    string.Join(", ", r.Grupe.Select(g => NajavaIzTmp.OpisGrupe(d.Posao, g))) + ".");
            else opis.Add("Teretnica iz CIM posla " + tmpId + (referenca.Length > 0 ? " (ref. " + referenca + ")" : "") + ".");
            if (r.Teretnice.Count > 0) opis.Add("Teretnice: " + string.Join(", ", r.Teretnice) + ".");
            if (r.Dokumenata > 0) opis.Add("Dokumenata: " + r.Dokumenata + ".");
            JobsRepo.Zapisi(c, tx, jobId, AkcijaLoga, string.Join(" ", opis));
            return r;
        }
    }
}
