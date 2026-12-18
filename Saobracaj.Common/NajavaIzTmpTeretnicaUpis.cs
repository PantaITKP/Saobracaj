using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Common
{
    /// <summary>
    /// „Prebaci u najavu“ sa teretnicom (PROMPT_PrebaciUNajavu_teretnica): čitanje tmp teretnica i upis u dbo.Teretnica / dbo.TeretnicaStavke
    /// POSTOJEĆIM procedurama forme frmTeretnica (dbo.InsertTeretnica – kao InsertTeretnica.InsTeretnica; dbo.InsertTeretnicaStavka – kao
    /// InsertTeretnicaStavke.InsTeretnicaStavke: isti nazivi, tipovi i dužine parametara), bez izmene procedura i dbo tabela. Procedura stavke sama
    /// dodeljuje RB = MAX(RB) + 1 i popunjava Kontrola* kolone – kao ručni unos. Sve u transakciji koju otvara pozivalac, zajedno sa najavom
    /// (aplikacija: COMMIT; test: ROLLBACK). Klase forme se ne pozivaju direktno: svaka otvara svoju vezu i sama radi COMMIT.
    ///
    /// Istovremeni unos: obe procedure dodeljuju ID = MAX(ID) + 1 bez zaključavanja, a tabele nemaju ni primarni ključ ni jedinstveni indeks –
    /// zato se dbo.Teretnica i dbo.TeretnicaStavke zaključavaju (TABLOCKX, HOLDLOCK) do kraja transakcije (kao Najava u NajavaIzTmpUpis); ručni unos
    /// u frmTeretnica za to vreme čeka. ID nove teretnice je jedini novi red posle zaključanog MAX(ID) – inače se sve poništava.
    /// </summary>
    public static class NajavaIzTmpTeretnicaUpis
    {
        public const string RazlogIstorije = "PREBACENO_U_NAJAVU";
        public const int LockTimeoutMs = 15000;

        // ---------------------------------------------------------------------------------------------------- čitanje (SELECT)

        private static DataTable Tabela(SqlConnection c, SqlTransaction tx, string sql, params object[] arg)
        {
            using (var cmd = new SqlCommand(sql, c, tx) { CommandTimeout = 60 })
            {
                for (int i = 0; i + 1 < arg.Length; i += 2) cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1] ?? DBNull.Value);
                var t = new DataTable();
                using (var da = new SqlDataAdapter(cmd)) da.Fill(t);
                return t;
            }
        }

        private static int? Int(DataRow r, string k) => r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToInt32(r[k], CultureInfo.InvariantCulture) : (int?)null;
        private static decimal? Dec(DataRow r, string k) => r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToDecimal(r[k], CultureInfo.InvariantCulture) : (decimal?)null;
        private static string Str(DataRow r, string k) => r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToString(r[k], CultureInfo.InvariantCulture).Trim() : null;

        /// <summary>Postoje li kolone planiranje.tmpTeretnica.TeretnicaID i TeretnicaOtisak (skripta OP_930_tmp_TeretnicaVeza.sql).</summary>
        public static bool ImaVezu(SqlConnection c, SqlTransaction tx)
        {
            var t = Tabela(c, tx, "SELECT CASE WHEN COL_LENGTH('planiranje.tmpTeretnica', 'TeretnicaID') IS NOT NULL AND COL_LENGTH('planiranje.tmpTeretnica', 'TeretnicaOtisak') IS NOT NULL THEN 1 ELSE 0 END AS d");
            return Convert.ToInt32(t.Rows[0]["d"], CultureInfo.InvariantCulture) == 1;
        }

        /// <summary>Sve tmp teretnice posla (i zamenjene – za oznaku promene) sa stavkama.</summary>
        public static List<TmpTeretnicaZaNajavu> Teretnice(SqlConnection c, SqlTransaction tx, int jobId, int? samoTeretnica = null)
        {
            bool veza = ImaVezu(c, tx);
            var l = new List<TmpTeretnicaZaNajavu>();
            string uslov = samoTeretnica.HasValue ? "t.ID = @t" : "t.JobID = @j";
            object[] arg = samoTeretnica.HasValue ? new object[] { "@t", samoTeretnica.Value } : new object[] { "@j", jobId };
            foreach (DataRow r in Tabela(c, tx, "SELECT t.ID, t.Grupa, CAST(ISNULL(t.Zamenjena, 0) AS int) AS Zamenjena, t.ZamenjenaTeretnicaID, t.StanicaOd, t.StanicaDo, t.BrojTeretnice" +
                (veza ? ", t.TeretnicaID, t.TeretnicaOtisak" : "") + " FROM planiranje.tmpTeretnica t WHERE " + uslov + " ORDER BY t.ID", arg).Rows)
                l.Add(new TmpTeretnicaZaNajavu
                {
                    ID = Convert.ToInt32(r["ID"]), Grupa = Int(r, "Grupa"), Zamenjena = Convert.ToInt32(r["Zamenjena"]) != 0, ZamenjenaTeretnicaID = Int(r, "ZamenjenaTeretnicaID"),
                    StanicaOd = Int(r, "StanicaOd"), StanicaDo = Int(r, "StanicaDo"), BrojTeretnice = Str(r, "BrojTeretnice"),
                    TeretnicaID = Int(r, "TeretnicaID"), TeretnicaOtisak = Str(r, "TeretnicaOtisak"),
                });
            if (l.Count == 0) return l;
            var po = l.ToDictionary(x => x.ID);
            // Dopuna 1: imena fajlova dokumenata teretnice (uputna po teretnici iz imena spiska)
            foreach (DataRow r in Tabela(c, tx, "SELECT d.TeretnicaID, d.ImeFajla FROM planiranje.tmpDokument d JOIN planiranje.tmpTeretnica t ON t.ID = d.TeretnicaID WHERE " + uslov +
                " AND d.ImeFajla IS NOT NULL ORDER BY d.ID", arg).Rows)
            {
                TmpTeretnicaZaNajavu t;
                if (po.TryGetValue(Convert.ToInt32(r["TeretnicaID"]), out t)) t.Fajlovi.Add(Convert.ToString(r["ImeFajla"]));
            }
            foreach (DataRow r in Tabela(c, tx, "SELECT s.ID, s.BrojTeretnice, s.RB, s.BrojKola, s.Serija, s.BrojOsovina, s.Duzina, s.Tara, s.Neto, s.G, s.P, s.R, s.RR, s.RucKoc, " +
                "s.VRNP, s.Reon, s.Primedba, s.RID, s.Dokument, s.Otkacena, s.Uvozna FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE " + uslov +
                " ORDER BY s.BrojTeretnice, s.RB, s.ID", arg).Rows)
            {
                TmpTeretnicaZaNajavu t;
                if (!po.TryGetValue(Convert.ToInt32(r["BrojTeretnice"]), out t)) continue;
                t.Stavke.Add(new TmpStavkaZaTeretnicu
                {
                    ID = Convert.ToInt32(r["ID"]), RB = Int(r, "RB"), BrojKola = Str(r, "BrojKola") ?? "", Serija = Str(r, "Serija"), BrojOsovina = Dec(r, "BrojOsovina"),
                    Duzina = Dec(r, "Duzina"), Tara = Dec(r, "Tara"), Neto = Dec(r, "Neto"), G = Dec(r, "G"), P = Dec(r, "P"), R = Dec(r, "R"), RR = Dec(r, "RR"),
                    RucKoc = Dec(r, "RucKoc"), VRNP = Str(r, "VRNP"), Reon = Str(r, "Reon"), Primedba = Str(r, "Primedba"), RID = Str(r, "RID"), Dokument = Str(r, "Dokument"),
                    Otkacena = Int(r, "Otkacena"), Uvozna = Int(r, "Uvozna"),
                });
            }
            return l;
        }

        /// <summary>Poslednja dbo stavka istih kola – isti upit kao frmTeretnica.VratiPodatkeKola (TOP 1 … ORDER BY ID DESC; compat 80 nema ROW_NUMBER).</summary>
        public static Dictionary<string, RanijaKola> RanijaKola(SqlConnection c, SqlTransaction tx, IEnumerable<string> brojevi)
        {
            var d = new Dictionary<string, RanijaKola>(StringComparer.Ordinal);
            foreach (string b in brojevi.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct())
            {
                var t = Tabela(c, tx, "SELECT TOP 1 BrojTeretnice, Serija, BrojOsovina, Duzina, Tara, P, RucKoc FROM dbo.TeretnicaStavke WHERE BrojKola = @b ORDER BY ID DESC", "@b", b);
                if (t.Rows.Count == 0) continue;
                DataRow r = t.Rows[0];
                d[b] = new RanijaKola
                {
                    TeretnicaID = Int(r, "BrojTeretnice") ?? 0, Serija = Str(r, "Serija") ?? "", BrojOsovina = Dec(r, "BrojOsovina") ?? 0m, Duzina = Dec(r, "Duzina") ?? 0m,
                    Tara = Dec(r, "Tara") ?? 0m, P = Dec(r, "P") ?? 0m, RucKoc = Dec(r, "RucKoc") ?? 0m,
                };
            }
            return d;
        }

        /// <summary>Stanica bez naziva (dbo.stanice 1072) – prva u padajućim listama frmTeretnica (ORDER BY Opis); forma je upisuje kada se Uvrštena / Otkačena ne izaberu.</summary>
        public static int? PraznaStanica(SqlConnection c, SqlTransaction tx)
        {
            var t = Tabela(c, tx, "SELECT TOP 1 ID FROM dbo.stanice WHERE RTRIM(ISNULL(Opis, '')) = '' ORDER BY ID");
            return t.Rows.Count == 0 ? (int?)null : Convert.ToInt32(t.Rows[0]["ID"]);
        }

        /// <summary>Teretnice grupe za prenos: čitanje tmp teretnica, ranijih kola i šifarnika + NajavaIzTmpTeretnica.Pripremi (bez upisa).</summary>
        public static TeretniceGrupe Pripremi(SqlConnection c, SqlTransaction tx, TmpPosaoZaNajavu p, int g, SifarnikNajave s, string korisnik, DateTime sada, List<TmpTeretnicaZaNajavu> sve = null,
            StaniceGrupe stanice = null)
        {
            sve = sve ?? Teretnice(c, tx, p.ID);
            var kola = NajavaIzTmpTeretnica.AktivneGrupe(p, g, sve).Where(t => !t.TeretnicaID.HasValue).SelectMany(t => t.Stavke).Select(x => NajavaIzTmpTeretnica.ZaTeretnicu(x.BrojKola));
            return NajavaIzTmpTeretnica.Pripremi(p, g, sve, s, RanijaKola(c, tx, kola), PraznaStanica(c, tx), korisnik, sada, stanice);
        }

        // ---------------------------------------------------------------------------------------------------- upis

        private static void Izvrsi(SqlConnection c, SqlTransaction tx, string sql)
        {
            using (var cmd = new SqlCommand(sql, c, tx)) cmd.ExecuteNonQuery();
        }

        private static SqlParameter P(SqlCommand cmd, string ime, SqlDbType tip, object v, int velicina = 0)
        {
            var p = new SqlParameter(ime, tip) { Direction = ParameterDirection.Input, Value = v ?? DBNull.Value };
            if (velicina > 0) p.Size = velicina;
            cmd.Parameters.Add(p);
            return p;
        }

        /// <summary>
        /// Upisuje jednu teretnicu sa svim stavkama (IDNajave = najavaId) i vraća dbo.Teretnica.ID. Baca izuzetak (pozivalac radi ROLLBACK celog upisa –
        /// i najave) kada predlog ima grešku, tmp teretnica je već prebačena ili izmenjena posle pripreme, ID nije jednoznačan ili RB/kola nisu redom.
        /// </summary>
        public static int Upisi(SqlConnection c, SqlTransaction tx, int najavaId, PredlogTeretnice t, string izmenio)
        {
            if (t == null) throw new ArgumentNullException("t");
            if (t.Greske.Count > 0) throw new InvalidOperationException("Teretnica nije prebačena (tmp teretnica " + t.TmpTeretnicaID + "): " + string.Join("; ", t.Greske));
            if (t.Stavke.Count == 0) throw new InvalidOperationException("Tmp teretnica " + t.TmpTeretnicaID + " nema kola za prenos.");
            // ponovna provera neposredno pre upisa (broj kola, duplikati) – i kada pozivalac preskoči NajavaIzTmpTeretnica.Pripremi
            var losa = t.Stavke.Where(x => !NajavaIzTmpTeretnica.UicIspravan(x.BrojKola)).Select(x => x.BrojKola).ToList();
            if (losa.Count > 0) throw new InvalidOperationException("Broj kola bez ispravne UIC kontrolne cifre: " + string.Join(", ", losa) + " – ništa nije upisano.");
            var dupla = t.Stavke.GroupBy(x => NajavaIzTmpTeretnica.Cifre(x.BrojKola)).Where(x => x.Count() > 1).Select(x => x.First().BrojKola).ToList();
            if (dupla.Count > 0) throw new InvalidOperationException("Ista kola dva puta: " + string.Join(", ", dupla) + " – ništa nije upisano.");
            if (t.StanicaOd <= 0 || t.StanicaDo <= 0 || t.Stavke.Any(x => x.Uvozna <= 0 || x.Izvozna <= 0 || x.Uvrstena <= 0 || x.Otkacena <= 0))
                throw new InvalidOperationException("Stanica teretnice nije prevedena u šifarnik stanica – ništa nije upisano.");

            Izvrsi(c, tx, "SET ARITHABORT ON; SET LOCK_TIMEOUT " + LockTimeoutMs.ToString(CultureInfo.InvariantCulture));
            try
            {
                // 1. tmp teretnica: nije prebačena i nije menjana posle pripreme (agent je mogao da je izmeni dok je korisnik čitao poruku)
                using (var cmd = new SqlCommand("SELECT TeretnicaID, CAST(ISNULL(Zamenjena, 0) AS int) FROM planiranje.tmpTeretnica WITH (UPDLOCK, ROWLOCK) WHERE ID = @t", c, tx))
                {
                    cmd.Parameters.AddWithValue("@t", t.TmpTeretnicaID);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read()) throw new InvalidOperationException("Tmp teretnica " + t.TmpTeretnicaID + " više ne postoji.");
                        if (!r.IsDBNull(0)) throw new InvalidOperationException("Tmp teretnica " + t.TmpTeretnicaID + " je već prebačena: teretnica " + r.GetInt32(0) + ".");
                        if (r.GetInt32(1) != 0) throw new InvalidOperationException("Tmp teretnica " + t.TmpTeretnicaID + " je u međuvremenu zamenjena novijom – osvežite posao i ponovite.");
                    }
                }
                var sada = Teretnice(c, tx, t.JobID, t.TmpTeretnicaID).FirstOrDefault();
                if (sada == null || NajavaIzTmpTeretnica.Otisak(sada) != t.Otisak)
                    throw new InvalidOperationException("Tmp teretnica " + t.TmpTeretnicaID + " je izmenjena posle pripreme – osvežite posao i ponovite.");

                // 2. zaključavanje: Teretnica i TeretnicaStavke (MAX + 1 u procedurama)
                int pre;
                using (var cmd = new SqlCommand("SELECT ISNULL(MAX(ID), 0) FROM dbo.Teretnica WITH (TABLOCKX, HOLDLOCK)", c, tx))
                    pre = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                Izvrsi(c, tx, "SELECT TOP 1 ID FROM dbo.TeretnicaStavke WITH (TABLOCKX, HOLDLOCK)");

                // 3. dbo.InsertTeretnica – parametri kao InsertTeretnica.InsTeretnica
                string brojLista = NajavaIzTmpTeretnica.BrojListaIzNajave(najavaId);
                using (var cmd = new SqlCommand("InsertTeretnica", c, tx) { CommandType = CommandType.StoredProcedure })
                {
                    P(cmd, "@BrojTeretnice", SqlDbType.NVarChar, t.BrojTeretnice ?? NajavaIzTmpTeretnica.BrojTeretniceForme, 50);
                    P(cmd, "@StanicaOd", SqlDbType.Int, t.StanicaOd);
                    P(cmd, "@StanicaDo", SqlDbType.Int, t.StanicaDo);
                    P(cmd, "@StanicaPopisa", SqlDbType.Int, t.StanicaPopisa);
                    P(cmd, "@VremeOd", SqlDbType.DateTime, t.VremeOd);
                    P(cmd, "@VremeDo", SqlDbType.DateTime, t.VremeDo);
                    P(cmd, "@BrojLista", SqlDbType.NVarChar, brojLista, 20);
                    P(cmd, "@Prijemna", SqlDbType.TinyInt, t.Prijemna);
                    P(cmd, "@Predajna", SqlDbType.TinyInt, t.Predajna);
                    P(cmd, "@Korisnik", SqlDbType.NVarChar, t.Korisnik ?? "", 50);
                    P(cmd, "@Prevozna", SqlDbType.TinyInt, t.Prevozna);
                    P(cmd, "@RN", SqlDbType.Int, t.RN);
                    P(cmd, "@Carinska", SqlDbType.Int, t.Carinska);
                    DuzineDbo.Prilagodi(cmd, "Teretnica");   // v3.6.0 (T1): tekst na dužinu kolone dbo
                    cmd.ExecuteNonQuery();
                }
                int id;
                using (var cmd = new SqlCommand("SELECT COUNT(*) AS n, MAX(ID) AS id FROM dbo.Teretnica WHERE ID > @pre AND RTRIM(BrojLista) = @bl AND ISNULL(Korisnik, '') = @k", c, tx))
                {
                    cmd.Parameters.AddWithValue("@pre", pre);
                    cmd.Parameters.AddWithValue("@bl", brojLista);
                    cmd.Parameters.AddWithValue("@k", t.Korisnik ?? "");
                    using (var r = cmd.ExecuteReader())
                    {
                        r.Read();
                        int n = r.GetInt32(0);
                        if (n != 1 || r.IsDBNull(1)) throw new InvalidOperationException("ID nove teretnice nije jednoznačan (" + n + " novih redova) – upis je poništen.");
                        id = r.GetInt32(1);
                    }
                }
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.Teretnica WHERE ID = @id", c, tx))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    if (Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) != 1) throw new InvalidOperationException("Teretnica " + id + " postoji više puta – upis je poništen.");
                }
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.TeretnicaStavke WHERE BrojTeretnice = @id", c, tx))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    if (Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) != 0) throw new InvalidOperationException("Za teretnicu " + id + " već postoje stavke – upis je poništen.");
                }

                // 4. stavke redom kola u vozu – dbo.InsertTeretnicaStavka, parametri kao InsertTeretnicaStavke.InsTeretnicaStavke (RB = MAX(RB) + 1 → 1…N)
                foreach (var s in t.Stavke)
                    using (var cmd = new SqlCommand("InsertTeretnicaStavka", c, tx) { CommandType = CommandType.StoredProcedure })
                    {
                        P(cmd, "@BrojTeretnice", SqlDbType.Int, id);
                        P(cmd, "@IDNajave", SqlDbType.Int, najavaId);
                        P(cmd, "@Uvrstena", SqlDbType.Int, s.Uvrstena);
                        P(cmd, "@Otkacena", SqlDbType.Int, s.Otkacena);
                        P(cmd, "@BrojKola", SqlDbType.NVarChar, s.BrojKola ?? "", 20);
                        P(cmd, "@Serija", SqlDbType.NVarChar, s.Serija ?? "", 20);
                        P(cmd, "@BrojOsovina", SqlDbType.Decimal, s.BrojOsovina);
                        P(cmd, "@Duzina", SqlDbType.Decimal, s.Duzina);
                        P(cmd, "@Tara", SqlDbType.Decimal, s.Tara);
                        P(cmd, "@Neto", SqlDbType.Decimal, s.Neto);
                        P(cmd, "@G", SqlDbType.Decimal, s.G);
                        P(cmd, "@P", SqlDbType.Decimal, s.P);
                        P(cmd, "@R", SqlDbType.Decimal, s.R);
                        P(cmd, "@RR", SqlDbType.Decimal, s.RR);
                        P(cmd, "@VRNP", SqlDbType.NVarChar, s.VRNP ?? "", 20);
                        P(cmd, "@Otpravna", SqlDbType.Int, s.Otpravna);
                        P(cmd, "@Uputna", SqlDbType.Int, s.Uputna);
                        P(cmd, "@Reon", SqlDbType.NVarChar, s.Reon ?? "", 20);
                        P(cmd, "@Primedba", SqlDbType.NVarChar, s.Primedba ?? "", 50);
                        P(cmd, "@RucKoc", SqlDbType.Decimal, s.RucKoc);
                        P(cmd, "@Uvozna", SqlDbType.Int, s.Uvozna);
                        P(cmd, "@Izvozna", SqlDbType.Int, s.Izvozna);
                        P(cmd, "@RID", SqlDbType.NVarChar, s.RID ?? "", 30);
                        P(cmd, "@Dokument", SqlDbType.NVarChar, s.Dokument ?? "", 20);
                        DuzineDbo.Prilagodi(cmd, "TeretnicaStavke");   // v3.6.0 (T1)
                        cmd.ExecuteNonQuery();
                    }

                // 5. provera: RB 1…N tačno redom kola tmp teretnice, IDNajave i broj stavki
                var upisano = new List<string>();
                using (var cmd = new SqlCommand("SELECT RB, RTRIM(BrojKola), IDNajave FROM dbo.TeretnicaStavke WHERE BrojTeretnice = @id ORDER BY RB, ID", c, tx))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                        {
                            int rb = r.IsDBNull(0) ? -1 : r.GetInt32(0);
                            if (rb != upisano.Count + 1) throw new InvalidOperationException("RB stavki teretnice " + id + " nije 1…N – upis je poništen.");
                            if (r.IsDBNull(2) || r.GetInt32(2) != najavaId) throw new InvalidOperationException("IDNajave stavke teretnice " + id + " nije " + najavaId + " – upis je poništen.");
                            upisano.Add(r.IsDBNull(1) ? "" : r.GetString(1));
                        }
                }
                if (!upisano.SequenceEqual(t.Stavke.Select(x => (x.BrojKola ?? "").Trim())))
                    throw new InvalidOperationException("Kola teretnice " + id + " nisu upisana redom tmp teretnice (" + upisano.Count + " / " + t.Stavke.Count + ") – upis je poništen.");

                // 6. veza nazad i istorija (samo planiranje.tmp*)
                using (var cmd = new SqlCommand("UPDATE planiranje.tmpTeretnica SET TeretnicaID = @id, TeretnicaOtisak = @o WHERE ID = @t AND TeretnicaID IS NULL", c, tx))
                {
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.Parameters.AddWithValue("@o", t.Otisak ?? "");
                    cmd.Parameters.AddWithValue("@t", t.TmpTeretnicaID);
                    if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Veza sa teretnicom nije upisana u tmp teretnicu " + t.TmpTeretnicaID + " – upis je poništen.");
                }
                using (var cmd = new SqlCommand("INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Izvor) " +
                    "SELECT @j, t.ID, N'TeretnicaID', NULL, @n, @r, @nap, t.Izvor FROM planiranje.tmpTeretnica t WHERE t.ID = @t", c, tx))
                {
                    cmd.Parameters.AddWithValue("@j", t.JobID);
                    cmd.Parameters.AddWithValue("@t", t.TmpTeretnicaID);
                    cmd.Parameters.AddWithValue("@n", id.ToString(CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@r", RazlogIstorije);
                    string nap = "teretnica " + id + ", " + t.Stavke.Count + " stavki – grupa " + t.Grupa + ", najava " + najavaId + ", tmp teretnica " + t.TmpTeretnicaID +
                        (t.OtkacenaKola.Count > 0 ? ", otkačena kola nisu prenesena: " + t.OtkacenaKola.Count : "") +
                        ((t.OpisStanica ?? "").Length > 0 ? " – stanice: " + t.OpisStanica : "") + " – " + (izmenio ?? "").Trim();
                    cmd.Parameters.AddWithValue("@nap", nap.Length > 400 ? nap.Substring(0, 400) : nap);
                    if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Istorija prenosa teretnice nije upisana – upis je poništen.");
                }
                return id;
            }
            finally
            {
                try { Izvrsi(c, tx, "SET LOCK_TIMEOUT -1"); } catch (SqlException) { }
            }
        }

        /// <summary>Rezultat upisa jedne grupe: najava i teretnice (dbo ID).</summary>
        public sealed class RezultatGrupe
        {
            public int NajavaID;
            public bool NovaNajava;
            public List<int> Teretnice = new List<int>();
            public List<int> StavkiPoTeretnici = new List<int>();
        }

        /// <summary>
        /// Jedna grupa u JEDNOJ transakciji pozivaoca: najava (kada je predlog dat – NajavaIzTmpUpis: Najava, NajavaLog, NajavaID, istorija) pa sve teretnice
        /// grupe (IDNajave = ta najava). Kada je najava već upisana ranije (postojecaNajava), prenose se samo teretnice. Greška u teretnici = izuzetak →
        /// pozivalac radi ROLLBACK, pa nema ni najave.
        /// </summary>
        public static RezultatGrupe UpisiGrupu(SqlConnection c, SqlTransaction tx, PredlogNajave najava, int? postojecaNajava, TeretniceGrupe teretnice, string izmenio)
        {
            if (najava == null && !postojecaNajava.HasValue) throw new ArgumentException("Nema ni predloga najave ni postojeće najave.");
            // Dopuna 1: obavezna stanica najave mora biti izabrana iz dbo.Stanice (korisnik je bira u potvrdi) – ne upisuje se 0 ni „Nema“
            if (najava != null && najava.StanicaNijePronadjena.Count > 0)
                throw new InvalidOperationException("Ništa nije upisano – stanica nije izabrana: " +
                    string.Join(", ", najava.StanicaNijePronadjena.OrderBy(x => x).Select(x => NajavaIzTmp.Natpisi.ContainsKey(x) ? NajavaIzTmp.Natpisi[x] : x)) + " (izaberite je u potvrdi).");
            if (teretnice != null && !teretnice.MozeUpis)
                throw new InvalidOperationException("Ništa nije upisano – teretnica ima greške: " + string.Join("; ", teretnice.Greske.Concat(teretnice.NedostajuStanice)));
            if (teretnice != null && teretnice.Predlozi.Count > 0 && !ImaVezu(c, tx))
                throw new InvalidOperationException("Prenos teretnice traži skriptu OP_930_tmp_TeretnicaVeza.sql (kolone TeretnicaID i TeretnicaOtisak) – ništa nije upisano.");
            var rez = new RezultatGrupe();
            if (najava != null) { rez.NajavaID = NajavaIzTmpUpis.Upisi(c, tx, najava, izmenio, true); rez.NovaNajava = true; }
            else
            {
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.Najava WHERE ID = @n", c, tx))
                {
                    cmd.Parameters.AddWithValue("@n", postojecaNajava.Value);
                    if (Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) != 1) throw new InvalidOperationException("Najava " + postojecaNajava.Value + " ne postoji – teretnica nije prebačena.");
                }
                rez.NajavaID = postojecaNajava.Value;
            }
            if (teretnice != null)
                foreach (var t in teretnice.Predlozi)
                {
                    rez.Teretnice.Add(Upisi(c, tx, rez.NajavaID, t, izmenio));
                    rez.StavkiPoTeretnici.Add(t.Stavke.Count);
                }
            return rez;
        }
    }
}
