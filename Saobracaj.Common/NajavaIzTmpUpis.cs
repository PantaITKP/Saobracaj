using System;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;

namespace Saobracaj.Common
{
    /// <summary>
    /// „Prebaci u najavu“ – upis jedne grupe tmp posla u dbo.Najava postojećom procedurom dbo.InsertNajava (bez izmena procedure), zatim NajavaLog
    /// (sp_InsertNajavaLOG, „Unos novog zapisa“ – kao frmNajava.LogInsert), veza nazad (planiranje.tmpJobs.NajavaID1/2) i istorija tmp posla
    /// (PREBACENO_U_NAJAVU) – SVE u transakciji koju otvara pozivalac (aplikacija: COMMIT; test: ROLLBACK).
    ///
    /// Parametri procedura su isti kao u Saobracaj.Dokumenta.InsertNajava.InsNaj i InsertNajavaLog.insNajavaLog (isti nazivi, tipovi i dužine –
    /// npr. BrojNajave char(50), relacija nchar(50)), pa je zapis isti kao kod ručnog unosa. InsNaj se ne poziva direktno jer otvara svoju vezu i
    /// sam radi COMMIT: ID nove najave ne bi mogao da se pročita u istoj vezi i proba sa ROLLBACK ne bi bila moguća.
    ///
    /// Istovremeni unos: procedura dodeljuje ID = MAX(ID) + 1 bez zaključavanja, a dbo.Najava nema ni primarni ključ ni jedinstveni indeks
    /// na ID – dva istovremena upisa bi mogla da dobiju isti ID. Zato se pre poziva procedure u istoj transakciji zaključava cela tabela
    /// (TABLOCKX, HOLDLOCK – i NajavaLog, koji takođe radi MAX + 1): drugi upis (i ručni u frmNajava) čeka nekoliko milisekundi do COMMIT-a i
    /// tek tada čita MAX(ID). ID nove najave je jedini novi red posle zaključanog MAX(ID) sa istim brojem najave i korisnikom – inače se sve
    /// poništava. LOCK_TIMEOUT 15 s: kada tabelu drži dugačak upit, upis se odustaje sa porukom umesto da forma visi.
    /// </summary>
    public static class NajavaIzTmpUpis
    {
        public const string RazlogIstorije = "PREBACENO_U_NAJAVU";
        public const int LockTimeoutMs = 15000;

        private static SqlParameter P(SqlCommand cmd, string ime, SqlDbType tip, object v, int velicina = 0)
        {
            var p = new SqlParameter(ime, tip) { Direction = ParameterDirection.Input, Value = v ?? DBNull.Value };
            if (velicina > 0) p.Size = velicina;
            cmd.Parameters.Add(p);
            return p;
        }

        private static string Skrati(string s, int max) { s = (s ?? "").Trim(); return s.Length <= max ? s : s.Substring(0, max); }

        private static void Izvrsi(SqlConnection c, SqlTransaction tx, string sql)
        {
            using (var cmd = new SqlCommand(sql, c, tx)) cmd.ExecuteNonQuery();
        }

        /// <summary>
        /// Upisuje najavu za grupu i vraća njen ID. Prazna polja ne blokiraju upis (0 / '' / 1900-01-01). Baca izuzetak (pozivalac radi ROLLBACK)
        /// samo kada je grupa već prebačena (NajavaID u tmpJobs ili najava sa istim komentarom), ID nove najave nije jednoznačan ili veza u tmpJobs
        /// nije upisana.
        /// </summary>
        /// <param name="saVezom">false samo bez OP_927 (test): najava i log bez veze nazad i istorije.</param>
        public static int Upisi(SqlConnection c, SqlTransaction tx, PredlogNajave n, string izmenio, bool saVezom = true)
        {
            if (n == null) throw new ArgumentNullException("n");
            if (n.Grupa != 1 && n.Grupa != 2) throw new ArgumentException("Grupa mora biti 1 ili 2.");
            string kolonaVeze = "NajavaID" + n.Grupa;

            // ARITHABORT ON: baza je compat 80, a planiranje.tmpJobs ima indeks koji ga traži za UPDATE (aplikacija ga postavlja u Db.Open, ovde i za druge pozivaoce)
            Izvrsi(c, tx, "SET ARITHABORT ON; SET LOCK_TIMEOUT " + LockTimeoutMs.ToString(CultureInfo.InvariantCulture));
            try
            {
                // 1. zaključavanje: Najava i NajavaLog (MAX + 1 u procedurama), red tmp posla
                int pre;
                using (var cmd = new SqlCommand("SELECT ISNULL(MAX(ID), 0) FROM dbo.Najava WITH (TABLOCKX, HOLDLOCK)", c, tx))
                    pre = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                // TOP 1 (ne TOP 0 / WHERE 1 = 0 – takav upit optimizator ne izvršava, pa ne bi ni zaključao tabelu)
                Izvrsi(c, tx, "SELECT TOP 1 LogID FROM dbo.NajavaLog WITH (TABLOCKX, HOLDLOCK)");

                if (saVezom)
                {
                    using (var cmd = new SqlCommand("SELECT " + kolonaVeze + " FROM planiranje.tmpJobs WITH (UPDLOCK, ROWLOCK) WHERE ID = @id", c, tx))
                    {
                        cmd.Parameters.AddWithValue("@id", n.JobID);
                        object v = cmd.ExecuteScalar();
                        if (v == null) throw new InvalidOperationException("Tmp posao " + n.JobID + " više ne postoji.");
                        if (v != DBNull.Value) throw new InvalidOperationException("Grupa " + n.Grupa + " posla " + n.JobID + " je već prebačena: najava " + Convert.ToInt32(v, CultureInfo.InvariantCulture) + ".");
                    }
                }
                int? ranije = NajavaIzTmpBaza.NajavaPoKomentaru(c, tx, n.JobID, n.Grupa);
                if (ranije.HasValue) throw new InvalidOperationException("Za grupu " + n.Grupa + " posla " + n.JobID + " već postoji najava " + ranije.Value + " (isti komentar).");

                // 2. dbo.InsertNajava – parametri kao InsertNajava.InsNaj
                using (var cmd = new SqlCommand("InsertNajava", c, tx) { CommandType = CommandType.StoredProcedure })
                {
                    P(cmd, "@BrojNajave", SqlDbType.Char, Skrati(n.BrojNajave, NajavaIzTmp.MaxBrojNajave), 50);
                    P(cmd, "@Voz", SqlDbType.Int, n.Voz);
                    P(cmd, "@Posiljalac", SqlDbType.Int, n.Posiljalac);
                    P(cmd, "@Prevoznik", SqlDbType.Int, n.Prevoznik);
                    P(cmd, "@Otpravna", SqlDbType.Int, n.Otpravna);
                    P(cmd, "@Uputna", SqlDbType.Int, n.Uputna);
                    P(cmd, "@Primalac", SqlDbType.Int, n.Primalac);
                    P(cmd, "@RobaNHM", SqlDbType.Int, n.RobaNHM);
                    P(cmd, "@PrevozniPut", SqlDbType.NChar, n.PrevozniPut ?? "", 50);
                    P(cmd, "@Tezina", SqlDbType.Decimal, n.Tezina);
                    P(cmd, "@Duzina", SqlDbType.Decimal, n.Duzina);
                    P(cmd, "@BrojKola", SqlDbType.Int, n.BrojKola);
                    P(cmd, "@RID", SqlDbType.TinyInt, n.Rid);
                    P(cmd, "@PredvidjenoPrimanje", SqlDbType.DateTime, n.PredvidjenoPrimanje);
                    P(cmd, "@StvarnoPrimanje", SqlDbType.DateTime, n.StvarnoPrimanje);
                    P(cmd, "@PredvidjenaPredaja", SqlDbType.DateTime, n.PredvidjenaPredaja);
                    P(cmd, "@StvarnaPredaja", SqlDbType.DateTime, n.StvarnaPredaja);
                    P(cmd, "@Status", SqlDbType.Int, n.Status);
                    P(cmd, "@OnBroj", SqlDbType.NChar, n.OnBroj ?? "", 50);
                    P(cmd, "@RIDBroj", SqlDbType.NChar, n.RidBroj ?? "", 50);
                    P(cmd, "@Komentar", SqlDbType.NVarChar, n.Komentar ?? "", 500);
                    P(cmd, "@VozP", SqlDbType.Int, n.VozP);
                    P(cmd, "@Granicna", SqlDbType.Int, n.Granicna);
                    P(cmd, "@Platilac", SqlDbType.Int, n.Platilac);
                    P(cmd, "@AdHoc", SqlDbType.TinyInt, n.AdHoc);
                    P(cmd, "@PrevoznikZa", SqlDbType.Int, n.PrevoznikZa);
                    P(cmd, "@Faktura", SqlDbType.NVarChar, n.Faktura ?? "", 30);
                    P(cmd, "@Zadatak", SqlDbType.NVarChar, n.Zadatak ?? "", 500);
                    P(cmd, "@CIM", SqlDbType.TinyInt, n.CIM);
                    P(cmd, "@Korisnik", SqlDbType.NVarChar, n.Korisnik ?? "", 50);
                    P(cmd, "@DispecerRID", SqlDbType.NVarChar, n.DispecerRID ?? "", 50);
                    P(cmd, "@TipPrevoza", SqlDbType.Int, n.TipPrevoza);
                    P(cmd, "@NetoTezinaM", SqlDbType.Decimal, n.NetoTezinaM);
                    P(cmd, "@PorudzbinaID", SqlDbType.Int, n.PorudzbinaID);
                    P(cmd, "@ImaPovrat", SqlDbType.Int, n.ImaPovrat);
                    P(cmd, "@TehnologijaID", SqlDbType.Int, n.TehnologijaID);
                    P(cmd, "@RobaNHM2", SqlDbType.Int, n.RobaNhm2);
                    P(cmd, "@DodatnoPorudzbina", SqlDbType.NVarChar, n.DodatnoPorudzbina ?? "", 500);
                    P(cmd, "@SerijaVagona", SqlDbType.NVarChar, Skrati(n.SerijaVagona, NajavaIzTmp.MaxSerija), 50);
                    P(cmd, "@OtpravnaGr", SqlDbType.Int, n.OtpravnaGr);
                    P(cmd, "@UputnaGr", SqlDbType.Int, n.UputnaGr);
                    P(cmd, "@Tovareno", SqlDbType.Int, n.Tovareno);
                    P(cmd, "@NapomenaPriprema", SqlDbType.NVarChar, n.NapomenaPriprema ?? "", 300);
                    DuzineDbo.Prilagodi(cmd, "Najava");   // v3.6.0 (T1): tekst na dužinu kolone dbo
                    cmd.ExecuteNonQuery();
                }

                // 3. ID nove najave – u istoj vezi i transakciji: jedini red posle zaključanog MAX(ID), isti broj najave i korisnik
                int id;
                using (var cmd = new SqlCommand("SELECT COUNT(*) AS n, MAX(ID) AS id FROM dbo.Najava WHERE ID > @pre AND RTRIM(BrojNajave) = RTRIM(@b) AND Korisnik = @k", c, tx))
                {
                    cmd.Parameters.AddWithValue("@pre", pre);
                    cmd.Parameters.AddWithValue("@b", Skrati(n.BrojNajave, NajavaIzTmp.MaxBrojNajave));
                    cmd.Parameters.AddWithValue("@k", n.Korisnik ?? "");
                    using (var r = cmd.ExecuteReader())
                    {
                        r.Read();
                        int broj = r.GetInt32(0);
                        if (broj != 1 || r.IsDBNull(1)) throw new InvalidOperationException("ID nove najave nije jednoznačan (" + broj + " novih redova) – upis je poništen.");
                        id = r.GetInt32(1);
                    }
                }
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.Najava WHERE ID = @id", c, tx))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    if (Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) != 1) throw new InvalidOperationException("Najava " + id + " postoji više puta – upis je poništen.");
                }

                // 4. NajavaLog – vrednosti iz upisanog reda, kao frmNajava.LogInsert (akcija „Unos novog zapisa“, datumi 1900-01-01)
                UpisiLog(c, tx, id, izmenio);

                // 5. veza nazad i istorija tmp posla (samo planiranje.tmp*)
                if (saVezom)
                {
                    using (var cmd = new SqlCommand("UPDATE planiranje.tmpJobs SET " + kolonaVeze + " = @n WHERE ID = @id AND " + kolonaVeze + " IS NULL", c, tx))
                    {
                        cmd.Parameters.AddWithValue("@n", id);
                        cmd.Parameters.AddWithValue("@id", n.JobID);
                        if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Veza sa najavom nije upisana u tmp posao " + n.JobID + " – upis je poništen.");
                    }
                    using (var cmd = new SqlCommand("INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Izvor) " +
                        "SELECT @id, @k, NULL, @n, @r, @nap, j.Izvor FROM planiranje.tmpJobs j WHERE j.ID = @id", c, tx))
                    {
                        cmd.Parameters.AddWithValue("@id", n.JobID);
                        cmd.Parameters.AddWithValue("@k", kolonaVeze);
                        cmd.Parameters.AddWithValue("@n", id.ToString(CultureInfo.InvariantCulture));
                        cmd.Parameters.AddWithValue("@r", RazlogIstorije);
                        string bn = (n.BrojNajave ?? "").Trim();
                        string sta = n.OpisStanica();
                        string nap = n.OpisGrupe + " → najava " + id + (bn.Length > 0 ? " (" + bn + ")" : "") + (sta.Length > 0 ? " – stanice: " + sta : "") + " – " + (izmenio ?? "").Trim();
                        cmd.Parameters.AddWithValue("@nap", nap.Length > 400 ? nap.Substring(0, 400) : nap);
                        cmd.ExecuteNonQuery();
                    }
                }
                return id;
            }
            finally
            {
                try { Izvrsi(c, tx, "SET LOCK_TIMEOUT -1"); } catch (SqlException) { }
            }
        }

        private static void UpisiLog(SqlConnection c, SqlTransaction tx, int id, string izmenio)
        {
            DataRow r;
            using (var cmd = new SqlCommand("SELECT * FROM dbo.Najava WHERE ID = @id", c, tx))
            {
                cmd.Parameters.AddWithValue("@id", id);
                var t = new DataTable();
                using (var da = new SqlDataAdapter(cmd)) da.Fill(t);
                r = t.Rows[0];
            }
            Func<string, int> I = k => r.IsNull(k) ? 0 : Convert.ToInt32(r[k], CultureInfo.InvariantCulture);
            Func<string, decimal> D = k => r.IsNull(k) ? 0m : Convert.ToDecimal(r[k], CultureInfo.InvariantCulture);
            Func<string, DateTime> T = k => r.IsNull(k) ? NajavaIzTmp.PrazanDatum : Convert.ToDateTime(r[k], CultureInfo.InvariantCulture);
            Func<string, string> S = k => r.IsNull(k) ? "" : Convert.ToString(r[k], CultureInfo.InvariantCulture);
            DateTime prazan = NajavaIzTmp.PrazanDatum;
            using (var cmd = new SqlCommand("sp_InsertNajavaLOG", c, tx) { CommandType = CommandType.StoredProcedure })
            {
                // isti parametri kao InsertNajavaLog.insNajavaLog; vrednosti kao frmNajava.LogInsert (TrimEnd gde ga i on radi)
                P(cmd, "@Izmenio", SqlDbType.NVarChar, (izmenio ?? "").TrimEnd(), 50);
                P(cmd, "@Akcija", SqlDbType.NVarChar, "Unos novog zapisa", 50);
                P(cmd, "@Datum", SqlDbType.DateTime, DateTime.Now);
                P(cmd, "@ID", SqlDbType.Int, id);
                P(cmd, "@BrojNajave", SqlDbType.NVarChar, S("BrojNajave").TrimEnd(), 50);
                P(cmd, "@Voz", SqlDbType.Int, I("Voz"));
                P(cmd, "@Posiljalac", SqlDbType.Int, I("Posiljalac"));
                P(cmd, "@Prevoznik", SqlDbType.Int, I("Prevoznik"));
                P(cmd, "@Otpravna", SqlDbType.Int, I("Otpravna"));
                P(cmd, "@Uputna", SqlDbType.Int, I("Uputna"));
                P(cmd, "@Primalac", SqlDbType.Int, I("Primalac"));
                P(cmd, "@RobaNHM", SqlDbType.Int, I("RobaNHM"));
                P(cmd, "@PrevozniPut", SqlDbType.NVarChar, S("PrevozniPut").TrimEnd(), 50);
                P(cmd, "@Tezina", SqlDbType.Decimal, D("Tezina"));
                P(cmd, "@Duzina", SqlDbType.Decimal, D("Duzina"));
                P(cmd, "@BrojKola", SqlDbType.Int, I("BrojKola"));
                P(cmd, "@RID", SqlDbType.Int, I("RID"));
                P(cmd, "@PredvidjenoPrimanje", SqlDbType.DateTime, T("PredvidjenoPrimanje"));
                P(cmd, "@StvarnoPrimanje", SqlDbType.DateTime, T("StvarnoPrimanje"));
                P(cmd, "@PredvidjenaPredaja", SqlDbType.Date, T("PredvidjenaPredaja"));
                P(cmd, "@StvarnaPredaja", SqlDbType.DateTime, T("StvarnaPredaja"));
                P(cmd, "@Status", SqlDbType.Int, I("Status"));
                P(cmd, "@OnBroj", SqlDbType.NVarChar, S("OnBroj").TrimEnd(), 50);
                P(cmd, "@Verzija", SqlDbType.Int, I("Verzija"));
                P(cmd, "@Razlog", SqlDbType.Int, I("Razlog"));
                P(cmd, "@DatumUnosa", SqlDbType.DateTime, prazan);
                P(cmd, "@RIDBroj", SqlDbType.NVarChar, S("RIDBroj").TrimEnd(), 50);
                P(cmd, "@Komentar", SqlDbType.NVarChar, S("Komentar").TrimEnd(), 500);
                P(cmd, "@VozP", SqlDbType.Int, I("VozP"));
                P(cmd, "@Granicna", SqlDbType.Int, I("Granicna"));
                P(cmd, "@Platilac", SqlDbType.Int, I("Platilac"));
                P(cmd, "@AdHoc", SqlDbType.Int, I("AdHoc"));
                P(cmd, "@PrevoznikZa", SqlDbType.Int, I("PrevoznikZa"));
                P(cmd, "@Faktura", SqlDbType.NVarChar, S("Faktura").TrimEnd(), 30);
                string zad = S("Zadatak").TrimEnd();
                P(cmd, "@Zadatak", SqlDbType.NVarChar, zad.Length > 90 ? zad.Substring(0, 90) : zad, 90);
                P(cmd, "@CIM", SqlDbType.Int, I("CIM"));
                P(cmd, "@Korisnik", SqlDbType.NVarChar, S("Korisnik"), 50);
                P(cmd, "@DispecerRID", SqlDbType.NVarChar, S("DispecerRID"), 50);
                P(cmd, "@TipPrevoza", SqlDbType.Int, I("TipPrevoza"));
                P(cmd, "@NetoTezinaM", SqlDbType.Decimal, D("NetoTezinaM"));
                P(cmd, "@PorudzbinaID", SqlDbType.Int, I("PorudzbinaID"));
                P(cmd, "@ImaPovrat", SqlDbType.Int, I("ImaPovrat"));
                P(cmd, "@TehnologijaID", SqlDbType.Int, I("TehnologijaID"));
                P(cmd, "@RobaNhm2", SqlDbType.Int, I("RobaNhm2"));
                P(cmd, "@DodatnoPorudzbina", SqlDbType.NVarChar, S("DodatnoPorudznina"), 500);
                P(cmd, "@PomocniDatum", SqlDbType.DateTime, prazan);
                P(cmd, "@PoslatMail", SqlDbType.Bit, false);
                DuzineDbo.Prilagodi(cmd, "NajavaLog");   // v3.6.0 (T1)
                cmd.ExecuteNonQuery();
            }
        }
    }
}
