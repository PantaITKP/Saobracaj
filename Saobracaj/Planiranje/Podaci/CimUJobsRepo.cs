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
        // grupa CIM posla → pravac JOBS-a; polja koja je dopuna promenila (sada → novo)
        internal Dictionary<int, int> Pravac = new Dictionary<int, int>();
        internal List<RazlikaPolja> Razlike = new List<RazlikaPolja>();
    }

    // Zahtev 007: dopuna postojećeg JOBS-a – izabrani JOBS, pravac za svaku grupu CIM posla (grupa → pravac) i grupe čije se teretnice ne prenose.
    internal sealed class DopunaJobs
    {
        internal int JobID;
        internal Dictionary<int, int> Pravac = new Dictionary<int, int>();
        internal HashSet<int> BezTeretnice = new HashSet<int>();
    }

    // Pregled pre upisa dopune: polja sada → novo, taskovi i postojeće teretnice po pravcu JOBS-a.
    internal sealed class PregledDopune
    {
        internal JobsIzTmpPredlog Predlog;
        internal int BrojPravaca;
        internal Dictionary<int, int> Taskovi = new Dictionary<int, int>();
        internal Dictionary<int, List<int>> Teretnice = new Dictionary<int, List<int>>();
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
        /// Predlog JOBS-a za izabrane grupe (bez upisa): novi JOBS, ili dopuna postojećeg (zahtev 007) na pravce koje je korisnik izabrao.
        /// Postojeći JOBS se čita u transakciji pozivaoca (zaključan za upis).
        /// </summary>
        internal static JobsIzTmpPredlog Predlog(SqlConnection c, SqlTransaction tx, PodaciZaJobs d, ICollection<int> grupe, DopunaJobs dopuna, out JobOP postojeci)
        {
            postojeci = null;
            var nema = grupe.Where(g => !d.Stanice.ContainsKey(g)).ToList();
            if (nema.Count > 0) throw new InvalidOperationException("Grupa " + string.Join(", ", nema) + " CIM posla " + d.Posao.ID + " nije za prebacivanje.");
            if (dopuna != null && grupe.Where(dopuna.Pravac.ContainsKey).Select(g => dopuna.Pravac[g]).GroupBy(x => x).Any(x => x.Count() > 1))
                throw new InvalidOperationException("Obe grupe CIM posla ne mogu na isti pravac JOBS-a.");
            var pravci = grupe.OrderBy(g => g).Select(g => JobsIzTmp.Pravac(d.Posao, g, d.Stanice[g],
                NajavaIzTmp.Predlog(d.Posao, g, d.Sifarnik, PlaniranjeDb.Korisnik, d.Stanice[g]))).ToList();
            var stanice = grupe.OrderBy(g => g).Select(g => d.Stanice[g]).ToList();
            if (dopuna == null)
            {
                if (d.OpJobsID.HasValue) throw new InvalidOperationException("CIM posao " + d.Posao.ID + " je u JOBS-u " + d.OpJobsID.Value + " – izaberite pravac JOBS-a za dopunu.");
                return JobsIzTmp.Novi(d.Posao, d.Sifarnik, pravci, stanice);
            }
            if (d.OpJobsID.HasValue && d.OpJobsID.Value != dopuna.JobID)
                throw new InvalidOperationException("CIM posao " + d.Posao.ID + " je već vezan za JOBS " + d.OpJobsID.Value + ", ne za " + dopuna.JobID + ".");
            postojeci = JobsRepo.Jedan(c, tx, dopuna.JobID);
            if (postojeci == null) throw new InvalidOperationException("JOBS " + dopuna.JobID + " više ne postoji.");
            if (postojeci.Status == JobsRepo.StatusPredato || postojeci.Status == JobsRepo.StatusOtkazano)
                throw new InvalidOperationException("JOBS " + dopuna.JobID + " je predat ili otkazan – ne dopunjuje se.");
            var naPravac = new Dictionary<int, PravacIzTmp>();
            foreach (PravacIzTmp p in pravci)
            {
                int pr;
                if (!dopuna.Pravac.TryGetValue(p.Grupa, out pr)) throw new InvalidOperationException("Za grupu " + p.Grupa + " nije izabran pravac JOBS-a.");
                if (naPravac.ContainsKey(pr)) throw new InvalidOperationException("Obe grupe CIM posla ne mogu na isti pravac " + pr + ".");
                naPravac[pr] = p;
            }
            return JobsIzTmp.NaPravce(d.Posao, d.Sifarnik, Polja(postojeci), naPravac, stanice);
        }

        // Pravac postojeće teretnice JOBS-a: teretnica koja kreće iz stanice 2 je pravac 2, ostale pravac 1 (isto pravilo kao NHM u OP_SelectTeretnicaJobs).
        private const string PravacTeretnice = "CASE WHEN j.Stanica2ID IS NOT NULL AND t.StanicaOd = j.Stanica2ID THEN 2 ELSE 1 END";

        /// <summary>
        /// Pregled dopune pre upisa (samo čitanje): polja sada → novo, napomene i greške, broj taskova i postojeće teretnice po pravcu. Stanice su one koje je
        /// korisnik potvrdio.
        /// </summary>
        internal static PregledDopune PripremiDopunu(PodaciZaJobs d, ICollection<int> grupe, DopunaJobs dopuna)
        {
            using (var c = Db.Open())
            {
                Preracunaj(c, null, d);
                JobOP j;
                var r = new PregledDopune { Predlog = Predlog(c, null, d, grupe, dopuna, out j) };
                r.BrojPravaca = j.BrojPravaca;
                foreach (DataRow x in Db.Table(c, null,
                    "SELECT p.RBDeonice AS Pravac, (SELECT COUNT(*) FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID WHERE tn.PosaoID = p.ID AND t.Status <> N'STORNIRAN') AS n " +
                    "FROM planiranje.OP_Posao p WHERE p.NajavaID = @j AND p.Status <> N'OTKAZAN'", "@j", dopuna.JobID).Rows)
                    r.Taskovi[Convert.ToInt32(x["Pravac"])] = Convert.ToInt32(x["n"]);
                foreach (DataRow x in Db.Table(c, null,
                    "SELECT DISTINCT t.ID, " + PravacTeretnice + " AS Pravac FROM dbo.Teretnica t JOIN dbo.TeretnicaStavke s ON s.BrojTeretnice = t.ID " +
                    "JOIN planiranje.OP_Jobs j ON j.ID = s.IDNajave WHERE j.ID = @j ORDER BY t.ID", "@j", dopuna.JobID).Rows)
                {
                    int pr = Convert.ToInt32(x["Pravac"]);
                    if (!r.Teretnice.ContainsKey(pr)) r.Teretnice[pr] = new List<int>();
                    r.Teretnice[pr].Add(Convert.ToInt32(x["ID"]));
                }
                return r;
            }
        }

        // ---------------------------------------------------------------- kandidati za dopunu (zahtev 007)

        private static List<KandidatJobs> UcitajJobs(SqlConnection c, int? samo)
        {
            var po = new Dictionary<int, KandidatJobs>();
            string uslov = samo.HasValue ? "j.ID = @id" : "j.Status NOT IN (@predato, @otkazano)";
            foreach (DataRow r in Db.Table(c, null,
                "SELECT j.ID, j.PlatilacID, RTRIM(pl.PaNaziv) AS Platilac, j.Stanica1ID, j.Stanica2ID, j.Stanica3ID, j.ETD, j.BrojKola1, j.BrojKola2, j.Bruto1, j.Bruto2, j.Status, " +
                "RTRIM(s1.Opis) + ISNULL(N' → ' + RTRIM(s2.Opis), N'') + N' → ' + RTRIM(s3.Opis) AS Relacija, RTRIM(n.BrojNajave) AS BrojNajave " +
                "FROM planiranje.OP_Jobs j LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = j.PlatilacID " +
                "LEFT JOIN dbo.stanice s1 ON s1.ID = j.Stanica1ID LEFT JOIN dbo.stanice s2 ON s2.ID = j.Stanica2ID LEFT JOIN dbo.stanice s3 ON s3.ID = j.Stanica3ID " +
                "LEFT JOIN dbo.Najava n ON n.ID = j.IzvornaNajavaID WHERE " + uslov,
                "@id", (object)samo ?? DBNull.Value, "@predato", JobsRepo.StatusPredato, "@otkazano", JobsRepo.StatusOtkazano).Rows)
            {
                Func<string, int?> ceo = k => r.IsNull(k) ? (int?)null : Convert.ToInt32(r[k]);
                Func<string, decimal?> dec = k => r.IsNull(k) ? (decimal?)null : Convert.ToDecimal(r[k]);
                var k0 = new KandidatJobs
                {
                    ID = Convert.ToInt32(r["ID"]), PlatilacID = ceo("PlatilacID"), Platilac = r.IsNull("Platilac") ? "" : Convert.ToString(r["Platilac"]),
                    Stanica1ID = ceo("Stanica1ID"), Stanica2ID = ceo("Stanica2ID"), Stanica3ID = ceo("Stanica3ID"), Kola1 = ceo("BrojKola1"), Kola2 = ceo("BrojKola2"),
                    Bruto1 = dec("Bruto1"), Bruto2 = dec("Bruto2"), ETD = r.IsNull("ETD") ? (DateTime?)null : Convert.ToDateTime(r["ETD"]),
                    Relacija = r.IsNull("Relacija") ? "" : Convert.ToString(r["Relacija"]), Status = Convert.ToInt32(r["Status"]),
                };
                if (!r.IsNull("BrojNajave") && Convert.ToString(r["BrojNajave"]).Trim().Length > 0) k0.Reference.Add(Convert.ToString(r["BrojNajave"]).Trim());
                po[k0.ID] = k0;
            }
            if (po.Count == 0) return new List<KandidatJobs>();
            string spisak = samo.HasValue ? "j.ID = @id" : "j.Status NOT IN (@predato, @otkazano)";
            foreach (DataRow r in Db.Table(c, null, "SELECT DISTINCT s.IDNajave, RTRIM(s.BrojKola) AS BrojKola FROM dbo.TeretnicaStavke s JOIN planiranje.OP_Jobs j ON j.ID = s.IDNajave WHERE " + spisak,
                "@id", (object)samo ?? DBNull.Value, "@predato", JobsRepo.StatusPredato, "@otkazano", JobsRepo.StatusOtkazano).Rows)
            {
                KandidatJobs k; string b = NajavaIzTmpTeretnica.Cifre(r.IsNull("BrojKola") ? "" : Convert.ToString(r["BrojKola"]));
                if (b.Length > 0 && po.TryGetValue(Convert.ToInt32(r["IDNajave"]), out k)) k.BrojeviKola.Add(b);
            }
            bool kljuc = !Db.Table(c, null, "SELECT COL_LENGTH('planiranje.tmpJobs', 'KljucPosiljke') AS k").Rows[0].IsNull("k");
            foreach (DataRow r in Db.Table(c, null, "SELECT OpJobsID, Referenca" + (kljuc ? ", KljucPosiljke" : ", CAST(NULL AS nvarchar(10)) AS KljucPosiljke") +
                " FROM planiranje.tmpJobs WHERE OpJobsID IS NOT NULL").Rows)
            {
                KandidatJobs k;
                if (!po.TryGetValue(Convert.ToInt32(r["OpJobsID"]), out k)) continue;
                foreach (string kol in new[] { "Referenca", "KljucPosiljke" })
                    if (!r.IsNull(kol) && Convert.ToString(r[kol]).Trim().Length > 0) k.Reference.Add(Convert.ToString(r[kol]).Trim());
            }
            return po.Values.ToList();
        }

        /// <summary>Aktivni JOBS-ovi koji liče na CIM posao (grupe koje se prebacuju), najjači prvi; najviše 30.</summary>
        internal static List<KandidatJobs> Kandidati(PodaciZaJobs d, ICollection<int> grupe)
        {
            var cim = new CimZaKandidate { PlatilacID = d.Posao.PlatilacID };
            foreach (var t in d.SveTeretnice.Where(x => !x.Zamenjena))
                foreach (var s in t.Stavke) { string b = NajavaIzTmpTeretnica.Cifre(s.BrojKola); if (b.Length > 0) cim.BrojeviKola.Add(b); }
            if ((d.Posao.Referenca ?? "").Trim().Length > 0) cim.Reference.Add(d.Posao.Referenca.Trim());
            foreach (int g in grupe.OrderBy(x => x))
            {
                if (!d.Stanice.ContainsKey(g)) continue;
                var p = JobsIzTmp.Pravac(d.Posao, g, d.Stanice[g], null);
                if (p.Od.HasValue && p.Do.HasValue) cim.Relacije.Add(Tuple.Create(p.Od.Value, p.Do.Value));
            }
            using (var c = Db.Open())
            {
                bool kljuc = !Db.Table(c, null, "SELECT COL_LENGTH('planiranje.tmpJobs', 'KljucPosiljke') AS k").Rows[0].IsNull("k");
                if (kljuc)
                {
                    DataTable t = Db.Table(c, null, "SELECT KljucPosiljke FROM planiranje.tmpJobs WHERE ID = @id", "@id", d.Posao.ID);
                    if (t.Rows.Count > 0 && !t.Rows[0].IsNull(0) && Convert.ToString(t.Rows[0][0]).Trim().Length > 0) cim.Reference.Add(Convert.ToString(t.Rows[0][0]).Trim());
                }
                // ETD CIM posla: predviđeno primanje prve grupe, inače ETD odlaska
                foreach (int g in grupe.OrderBy(x => x))
                {
                    if (!d.Stanice.ContainsKey(g)) continue;
                    var p = JobsIzTmp.Pravac(d.Posao, g, d.Stanice[g], NajavaIzTmp.Predlog(d.Posao, g, d.Sifarnik, PlaniranjeDb.Korisnik, d.Stanice[g]));
                    if (p.Vreme.HasValue) { cim.ETD = p.Vreme; break; }
                }
                return KandidatiJobs.Oceni(UcitajJobs(c, null), cim).Take(30).ToList();
            }
        }

        /// <summary>JOBS koji je korisnik upisao ručno; null kada ne postoji. Predat ili otkazan se vraća, a forma javlja da se ne dopunjuje.</summary>
        internal static KandidatJobs JobsZaDopunu(int id)
        {
            using (var c = Db.Open()) return UcitajJobs(c, id).FirstOrDefault();
        }

        /// <summary>Upis sa sopstvenom vezom i COMMIT-om; posle upisa početni taskovi pravaca bez taska (kao čuvanje na ekranu JOBS).</summary>
        internal static RezultatJobs Upisi(PodaciZaJobs d, ICollection<int> grupe, ICollection<int> samoTeretnice, int? samoTmpTeretnica, DopunaJobs dopuna = null)
        {
            RezultatJobs r;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    r = Upisi(c, tx, d, grupe, samoTeretnice, samoTmpTeretnica, dopuna);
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
        /// <param name="dopuna">Zahtev 007: postojeći JOBS i pravac za svaku grupu; null = nov JOBS (CIM posao bez OpJobsID).</param>
        internal static RezultatJobs Upisi(SqlConnection c, SqlTransaction tx, PodaciZaJobs d, ICollection<int> grupe, ICollection<int> samoTeretnice, int? samoTmpTeretnica, DopunaJobs dopuna = null)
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

            // 2. JOBS: nov ili dopuna postojećeg (isto čuvanje kao ekran JOBS: LOG, poslovi po pravcu)
            int jobId;
            if (grupe.Count > 0)
            {
                JobOP j;
                JobsIzTmpPredlog p = Predlog(c, tx, d, grupe, dopuna, out j);
                if (p.Greske.Count > 0) throw new InvalidOperationException((j == null ? "JOBS nije napravljen: " : "JOBS " + j.ID + " nije dopunjen: ") + string.Join("; ", p.Greske) + ".");
                r.NovJobs = j == null;
                r.Razlike.AddRange(p.Razlike);
                j = j ?? new JobOP();
                Primeni(p.Polja, j);
                r.Napomene.AddRange(p.Napomene);
                jobId = JobsRepo.Sacuvaj(c, tx, j, r.Napomene);
                r.Grupe.AddRange(grupe.OrderBy(g => g));
                foreach (var kv in p.GrupaPravca) r.Pravac[kv.Value] = kv.Key;
                // taskovi na pravcu koji se dopunjuje: korisnik ih proverava (čuvanje JOBS-a ih ne menja kada su u radu)
                if (!r.NovJobs)
                    foreach (int pr in p.GrupaPravca.Keys.OrderBy(x => x))
                        if (JobsRepo.PravacURadu(c, tx, jobId, pr)) r.Napomene.Add("Pravac " + pr + " JOBS-a " + jobId + " ima taskove sa rutom ili lokomotive – proverite ih posle dopune.");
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
                string nap = NajavaIzTmp.OpisGrupe(d.Posao, g) + " → JOBS " + jobId + " (pravac " + (r.Pravac.TryGetValue(g, out int pr) ? pr : g) + ") – " + korisnik;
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
                if (dopuna != null && dopuna.BezTeretnice.Contains(g)) continue;   // 007: korisnik je izabrao da se teretnica ne prenosi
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
                    string.Join(", ", r.Grupe.Select(g => NajavaIzTmp.OpisGrupe(d.Posao, g) + (r.Pravac.ContainsKey(g) ? " → pravac " + r.Pravac[g] : ""))) + ".");
            // 007: stare vrednosti polja koja je dopuna promenila
            if (r.Razlike.Count > 0) opis.Add("Promenjeno (sada → novo): " + string.Join("; ", r.Razlike) + ".");
            else opis.Add("Teretnica iz CIM posla " + tmpId + (referenca.Length > 0 ? " (ref. " + referenca + ")" : "") + ".");
            if (r.Teretnice.Count > 0) opis.Add("Teretnice: " + string.Join(", ", r.Teretnice) + ".");
            if (r.Dokumenata > 0) opis.Add("Dokumenata: " + r.Dokumenata + ".");
            JobsRepo.Zapisi(c, tx, jobId, AkcijaLoga, string.Join(" ", opis));
            return r;
        }
    }
}
