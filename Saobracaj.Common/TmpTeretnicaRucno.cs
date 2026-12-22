using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Common
{
    /// <summary>
    /// v3.3.13 (APP1–APP3, zahtev korisnika 14.12. 12:46): ručne izmene teretnice koju je upisao agent CimProvera – brisanje stavke (vagon viška),
    /// dodavanje stavke (preskočen vagon, uvek kao poslednji RB) i dodela teretnice postojećem poslu. Sve u jednoj transakciji: stavke, RB 1…N bez praznog mesta,
    /// zbir grupe posla (broj kola, tara, neto, bruto, dužina) i istorija „RUCNO“ sa korisnikom. Zbirna polja posla dobijaju RucnoIzmenjeno = 1 – agent ih
    /// kasnijim dokumentom ne vraća (samo INTERNO). Brisanje kola se pamti u istoriji („ručno obrisana kola X“) – agent ta kola ne vraća u teretnicu.
    /// Upis samo u planiranje.tmp*; dbo se ne dira.
    /// </summary>
    public static class TmpTeretnicaRucno
    {
        /// <summary>Oznaka u istoriji po kojoj agent prepoznaje kola koja je korisnik obrisao.</summary>
        public const string OznakaObrisana = "ručno obrisana kola ";

        /// <summary>Broj kola sa ispravnom UIC kontrolnom cifrom (12 cifara, Luhn) – „37807819979-1“ → „378078199791“; null ako nije ispravan.</summary>
        public static string IspravanBrojKola(string unos)
        {
            var c = Regex.Replace(unos ?? "", @"\D", "");
            if (c.Length != 12) return null;
            int zbir = 0;
            for (int i = 0; i < 11; i++)
            {
                int d = c[i] - '0';
                int p = i % 2 == 0 ? d * 2 : d;
                zbir += p / 10 + p % 10;
            }
            int kontrolna = (10 - zbir % 10) % 10;
            return kontrolna == c[11] - '0' ? c : null;
        }

        /// <summary>Zapis broja kola kao u stavkama agenta: 11 cifara, crtica, kontrolna cifra.</summary>
        public static string ZapisKola(string cifre) => cifre.Substring(0, 11) + "-" + cifre.Substring(11);

        /// <summary>Podaci nove stavke (APP2).</summary>
        public sealed class NovaStavka
        {
            public string BrojKola = "";
            public string Serija;
            public decimal? Tara, Neto;
            public string Nhm;
            public int? Uputna;
            public string Rid;
        }

        private static DataTable Tabela(SqlConnection c, SqlTransaction tx, string sql, params object[] arg)
        {
            using (var cmd = new SqlCommand(sql, c, tx))
            {
                for (int i = 0; i + 1 < arg.Length; i += 2) cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1] ?? DBNull.Value);
                var t = new DataTable();
                using (var da = new SqlDataAdapter(cmd)) da.Fill(t);
                return t;
            }
        }

        private static int Izvrsi(SqlConnection c, SqlTransaction tx, string sql, params object[] arg)
        {
            using (var cmd = new SqlCommand(sql, c, tx))
            {
                for (int i = 0; i + 1 < arg.Length; i += 2) cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1] ?? DBNull.Value);
                return cmd.ExecuteNonQuery();
            }
        }

        private static object Skalar(SqlConnection c, SqlTransaction tx, string sql, params object[] arg)
        {
            using (var cmd = new SqlCommand(sql, c, tx))
            {
                for (int i = 0; i + 1 < arg.Length; i += 2) cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1] ?? DBNull.Value);
                var v = cmd.ExecuteScalar();
                return v == DBNull.Value ? null : v;
            }
        }

        /// <summary>SQL: RB 1…N po postojećem redosledu (bez praznog mesta).</summary>
        public const string SqlPrenumerisi =
            ";WITH r AS (SELECT ID, ROW_NUMBER() OVER (ORDER BY RB, ID) n FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t) " +
            "UPDATE s SET RB = r.n FROM planiranje.tmpTeretnicaStavke s JOIN r ON r.ID = s.ID";

        private static void Istorija(SqlConnection c, SqlTransaction tx, int? jobId, int? teretnicaId, string kolona, string stara, string nova, string napomena, string korisnik)
        {
            Izvrsi(c, tx, "INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena) VALUES (@j, @t, @k, @s, @n, 'RUCNO', @nap)",
                "@j", (object)jobId, "@t", (object)teretnicaId, "@k", kolona, "@s", stara, "@n", nova, "@nap", Skrati(napomena + " – " + korisnik, 400));
        }

        private static string Skrati(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, n - 1) + "…";

        private static string Broj(object v) => v == null || v == DBNull.Value ? null : Convert.ToDecimal(v, CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>
        /// Zbir grupe posla iz aktivnih teretnica (Zamenjena = 0, stavke koje nisu otkačene): broj kola, tara, neto, bruto (t), dužina (m) – u tmpJobs,
        /// istorija za svaku promenu, polja ručno (agent ih ne menja). Mase se upisuju samo kada su poznate za sva kola (inače ostaju).
        /// </summary>
        /// <remarks>code-review 3.3.13: grupa bez kola → broj kola i mase NULL; mase koje nisu poznate za sva kola se ne menjaju i ne postaju ručne
        /// (agent ih sme ispraviti sledećim dokumentom) – vraća se upozorenje za korisnika. Teretnica bez grupe (NULL) je grupa 1, kao kod agenta.</remarks>
        public static string PreracunajGrupu(SqlConnection c, SqlTransaction tx, int jobId, int grupa, string korisnik, string razlog)
        {
            if (grupa != 1 && grupa != 2) return "";
            var z = Tabela(c, tx, "SELECT COUNT(*) Kola, SUM(CASE WHEN s.Tara > 0 THEN 1 ELSE 0 END) SaTarom, SUM(s.Tara) Tara, " +
                                  "SUM(CASE WHEN s.Neto IS NOT NULL THEN 1 ELSE 0 END) SaNetom, SUM(s.Neto) Neto, SUM(CASE WHEN s.Duzina > 0 THEN 1 ELSE 0 END) SaDuzinom, SUM(s.Duzina) Duzina " +
                                  "FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice " +
                                  "WHERE t.JobID = @j AND ISNULL(t.Grupa, 1) = @g AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(s.Otkacena, 0) <> 1", "@j", jobId, "@g", grupa).Rows[0];
            int kola = Convert.ToInt32(z["Kola"]);
            var novo = new Dictionary<string, object> { ["BrojKola" + grupa] = kola > 0 ? (object)kola : null };
            var upozorenje = "";
            if (kola == 0)
            {
                // grupa više nema kola (teretnica premeštena ili sve stavke obrisane) – mase grupe nisu poznate
                novo["Tara" + grupa] = null; novo["Neto" + grupa] = null; novo["Bruto" + grupa] = null; novo["Duzina" + grupa] = null;
            }
            else if (Convert.ToInt32(z["SaTarom"]) == kola && Convert.ToInt32(z["SaNetom"]) == kola)
            {
                decimal tara = Convert.ToDecimal(z["Tara"]), neto = Convert.ToDecimal(z["Neto"]);
                novo["Tara" + grupa] = tara; novo["Neto" + grupa] = neto; novo["Bruto" + grupa] = tara + neto;
            }
            else upozorenje = " Mase grupe " + grupa + " posla " + jobId + " nisu preračunate (nisu poznate tara i neto za sva kola) – proveriti ručno.";
            if (kola > 0 && Convert.ToInt32(z["SaDuzinom"]) == kola) novo["Duzina" + grupa] = Convert.ToDecimal(z["Duzina"]);
            var staro = Tabela(c, tx, "SELECT " + string.Join(", ", novo.Keys) + " FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId);
            if (staro.Rows.Count == 0) return upozorenje;
            foreach (var kv in novo)
            {
                var s = Broj(staro.Rows[0][kv.Key]); var n = Broj(kv.Value);
                if (s == n) continue;
                Izvrsi(c, tx, "UPDATE planiranje.tmpJobs SET " + kv.Key + " = @v, Izmenio = @izm, Izmenjeno = SYSDATETIME() WHERE ID = @j", "@v", kv.Value, "@izm", korisnik, "@j", jobId);
                Izvrsi(c, tx, TmpJobsUpiti.RucnoPoreklo, "@id", jobId, "@k", kv.Key, "@v", n, "@t", "zbir teretnice posle ručne izmene (" + razlog + ")", "@izm", korisnik);
                Istorija(c, tx, jobId, null, kv.Key, s, n, "zbir grupe " + grupa + " posle ručne izmene teretnice (" + razlog + ")", korisnik);
            }
            return upozorenje;
        }

        /// <summary>APP1: briše stavku, RB 1…N, zbir grupe posla, istorija „ručno obrisana kola X“. Vraća poruku za korisnika.</summary>
        public static string ObrisiStavku(SqlConnection c, int stavkaId, string korisnik)
        {
            using (var tx = c.BeginTransaction())
            {
                var r = Tabela(c, tx, "SELECT s.BrojTeretnice, s.BrojKola, s.RB, t.JobID, t.Grupa FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE s.ID = @id", "@id", stavkaId);
                if (r.Rows.Count == 0) { tx.Rollback(); return "Stavka više ne postoji."; }
                var red = r.Rows[0];
                int ter = Convert.ToInt32(red["BrojTeretnice"]);
                int? job = red["JobID"] == DBNull.Value ? (int?)null : Convert.ToInt32(red["JobID"]);
                int grupa = red["Grupa"] == DBNull.Value ? 1 : Convert.ToInt32(red["Grupa"]);
                string kola = Convert.ToString(red["BrojKola"]);
                Izvrsi(c, tx, "DELETE FROM planiranje.tmpTeretnicaStavke WHERE ID = @id", "@id", stavkaId);
                Izvrsi(c, tx, SqlPrenumerisi, "@t", ter);
                Istorija(c, tx, job, ter, "BrojKola", kola, null, OznakaObrisana + kola + " (RB " + Convert.ToString(red["RB"]) + ")", korisnik);
                var upoz = job.HasValue ? PreracunajGrupu(c, tx, job.Value, grupa, korisnik, "obrisana kola " + kola) : "";
                tx.Commit();
                return "Obrisana kola " + kola + "; redni brojevi su pomereni" + (job.HasValue ? ", zbir grupe " + grupa + " posla " + job + " je preračunat." : ".") + upoz;
            }
        }

        /// <summary>APP2: dodaje stavku kao poslednji RB (N + 1). Broj kola mora proći UIC kontrolnu cifru. Vraća poruku (i upozorenje: ista kola aktivna u drugom poslu).</summary>
        public static string DodajStavku(SqlConnection c, int teretnicaId, NovaStavka n, string korisnik)
        {
            var cifre = IspravanBrojKola(n?.BrojKola);
            if (cifre == null) throw new ArgumentException("Broj kola „" + n?.BrojKola + "“ nije ispravan UIC broj (12 cifara, kontrolna cifra).");
            var zapis = ZapisKola(cifre);
            using (var tx = c.BeginTransaction())
            {
                var t = Tabela(c, tx, "SELECT JobID, Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", teretnicaId);
                if (t.Rows.Count == 0) { tx.Rollback(); return "Teretnica više ne postoji."; }
                int? job = t.Rows[0]["JobID"] == DBNull.Value ? (int?)null : Convert.ToInt32(t.Rows[0]["JobID"]);
                int grupa = t.Rows[0]["Grupa"] == DBNull.Value ? 1 : Convert.ToInt32(t.Rows[0]["Grupa"]);
                if (Skalar(c, tx, "SELECT TOP 1 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t AND REPLACE(BrojKola, '-', '') = @k", "@t", teretnicaId, "@k", cifre) != null)
                { tx.Rollback(); return "Kola " + zapis + " su već na ovoj teretnici."; }
                var drugi = Tabela(c, tx, "SELECT DISTINCT t.JobID FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice " +
                                          "WHERE REPLACE(s.BrojKola, '-', '') = @k AND ISNULL(t.Zamenjena, 0) = 0 AND t.JobID IS NOT NULL AND (@j IS NULL OR t.JobID <> @j)", "@k", cifre, "@j", (object)job)
                    .Rows.Cast<DataRow>().Select(x => Convert.ToString(x[0])).ToList();
                var izvor = Skalar(c, tx, "SELECT TOP 1 Izvor FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", teretnicaId)
                            ?? Skalar(c, tx, "SELECT Izvor FROM planiranje.tmpJobs WHERE ID = @j", "@j", (object)job) ?? "Agent";
                Izvrsi(c, tx, "INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Serija, Tara, Neto, VRNP, Uputna, RID, NamernaGreska, Popisana, Izvor) " +
                              "SELECT ISNULL(MAX(RB), 0) + 1, @t, @k, @se, @ta, @ne, @nhm, @up, @rid, 0, 0, @iz FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t",
                    "@t", teretnicaId, "@k", zapis, "@se", n.Serija, "@ta", (object)n.Tara, "@ne", (object)n.Neto, "@nhm", n.Nhm, "@up", (object)n.Uputna, "@rid", n.Rid, "@iz", izvor);
                Izvrsi(c, tx, SqlPrenumerisi, "@t", teretnicaId);
                Istorija(c, tx, job, teretnicaId, "BrojKola", null, zapis, "ručno dodata kola " + zapis + " (poslednji RB)", korisnik);
                var upoz = job.HasValue ? PreracunajGrupu(c, tx, job.Value, grupa, korisnik, "dodata kola " + zapis) : "";
                tx.Commit();
                return "Dodata kola " + zapis + " kao poslednja stavka." + (drugi.Count > 0 ? " UPOZORENJE: ista kola su aktivna i u poslu " + string.Join(", ", drugi) + "." : "") + upoz;
            }
        }

        /// <summary>v3.7.0 (APP): oznaka u istoriji po kojoj agent prepoznaje polje stavke koje je korisnik ručno izmenio: „ručno izmenjena stavka 37807819979-1: Tara – korisnik“.</summary>
        public const string OznakaIzmenjena = "ručno izmenjena stavka ";

        /// <summary>v3.7.0 (APP): polja stavke koja „Izmeni stavku“ menja (kolone planiranje.tmpTeretnicaStavke); RB se ne menja.</summary>
        public static readonly string[] PoljaIzmene = { "BrojKola", "Serija", "BrojOsovina", "Duzina", "Tara", "Neto", "G", "P", "R", "RR", "VRNP",
            "Otpravna", "Uputna", "Izvozna", "Uvozna", "Reon", "Primedba", "RucKoc", "RID", "Dokument" };

        /// <summary>v3.7.0 (APP): najveća dužina teksta po koloni. v3.8.0 (A10, odgovor na pitanje 13): Primedba najviše 50 – dbo.TeretnicaStavke.Primedba je 50.</summary>
        public static readonly IDictionary<string, int> DuzinaTeksta = new Dictionary<string, int>
            { ["Serija"] = 40, ["VRNP"] = 40, ["Reon"] = 40, ["Primedba"] = 50, ["RID"] = 60, ["Dokument"] = 40 };

        /// <summary>
        /// v3.7.0 (APP): SQL uslov (aliasi s = stavka, t = teretnica, parametar @ozRucno = <see cref="OznakaIzmenjena"/>) – polje <paramref name="kolona"/> stavke je
        /// korisnik ručno izmenio (u ovoj teretnici ili teretnici istog posla) – agent ga ne prepisuje.
        /// </summary>
        public static string SqlRucnoPolje(string kolona) =>
            "EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija ri WHERE (ri.TeretnicaID = t.ID OR ri.JobID = t.JobID) AND ri.Razlog = 'RUCNO' AND ri.Kolona = '" + kolona
            + "' AND ri.Napomena LIKE @ozRucno + s.BrojKola + ':%')";

        /// <summary>v3.7.0 (APP): broj kola i kolona iz napomene „ručno izmenjena stavka 37807819979-1: Tara – korisnik“ (cifre bez crtice); null ako nije takva napomena.</summary>
        public static bool RucnoIzmenjenoPolje(string napomena, out string kola, out string kolona)
        {
            kola = kolona = null;
            var m = Regex.Match(napomena ?? "", "^" + Regex.Escape(OznakaIzmenjena) + @"([\d\s\-]{12,20}):\s*(\w+)");
            if (!m.Success) return false;
            var c = Regex.Replace(m.Groups[1].Value, @"\D", "");
            if (c.Length != 12) return false;
            kola = c; kolona = m.Groups[2].Value;
            return true;
        }

        /// <summary>
        /// v3.7.0 (APP): provera mase stavke – bruto = neto + tara uz ±0,5 %. Vraća null kada je u redu ili kada nisu poznate sve tri vrednosti, inače tekst upozorenja.
        /// </summary>
        public static string ProveraMasa(decimal? tara, decimal? neto, decimal? bruto)
        {
            if (!tara.HasValue || !neto.HasValue || !bruto.HasValue) return null;
            var zbir = tara.Value + neto.Value;
            var granica = 0.005m * Math.Max(Math.Abs(bruto.Value), Math.Abs(zbir));
            if (Math.Abs(zbir - bruto.Value) <= granica) return null;
            return "Bruto " + bruto.Value.ToString("0.###", CultureInfo.InvariantCulture) + " t ≠ neto + tara = " + zbir.ToString("0.###", CultureInfo.InvariantCulture)
                   + " t (razlika veća od 0,5 %).";
        }

        /// <summary>v3.7.0 (APP): trenutne vrednosti stavke (sve kolone iz <see cref="PoljaIzmene"/>, ID, RB, BrojTeretnice, JobID, Grupa); null ako stavke nema.</summary>
        public static DataRow UcitajStavku(SqlConnection c, int stavkaId)
        {
            var t = Tabela(c, null, "SELECT s.ID, s.RB, s.BrojTeretnice, " + string.Join(", ", PoljaIzmene.Select(k => "s." + k)) + ", t.JobID, t.Grupa " +
                                    "FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE s.ID = @id", "@id", stavkaId);
            return t.Rows.Count == 0 ? null : t.Rows[0];
        }

        private static string Vrednost(object v)
        {
            if (v == null || v == DBNull.Value) return null;
            if (v is decimal d) return d.ToString("0.###", CultureInfo.InvariantCulture);
            if (v is int i) return i.ToString(CultureInfo.InvariantCulture);
            var s = Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
            return s.Length == 0 ? null : s;
        }

        /// <summary>
        /// v3.7.0 (APP, korisnik 21.12. 10:12 – „izmeni stavku, odnosno da se dopuni vec postojeca stavka“): menja polja postojeće stavke (RB ostaje).
        /// Broj kola mora proći UIC kontrolnu cifru i ne sme već biti na teretnici; tekst se ne skraćuje (prekoračenje = greška). Svako promenjeno polje dobija red
        /// istorije RUCNO „ručno izmenjena stavka X: Kolona“ (staro → novo) – agent ta polja tih kola posle ne prepisuje. Promenjen broj kola: stari broj se beleži kao
        /// „ručno obrisana kola“ (agent ga ne vraća). Zbir grupe posla se preračunava. Vraća poruku za korisnika.
        /// </summary>
        public static string IzmeniStavku(SqlConnection c, int stavkaId, IDictionary<string, object> nove, string korisnik)
        {
            if (nove == null || nove.Count == 0) return "Nema izmena.";
            foreach (var k in nove.Keys) if (!PoljaIzmene.Contains(k)) throw new ArgumentException("Polje „" + k + "“ se ne menja ovom izmenom.");
            var vrednosti = new Dictionary<string, object>(nove);
            if (vrednosti.TryGetValue("BrojKola", out var bk))
            {
                var cifre = IspravanBrojKola(Convert.ToString(bk));
                if (cifre == null) throw new ArgumentException("Broj kola „" + bk + "“ nije ispravan UIC broj (12 cifara, kontrolna cifra).");
                vrednosti["BrojKola"] = ZapisKola(cifre);
            }
            foreach (var kv in DuzinaTeksta)
                if (vrednosti.TryGetValue(kv.Key, out var tv) && tv is string ts && ts.Trim().Length > kv.Value)
                    throw new ArgumentException("Polje „" + kv.Key + "“ ima " + ts.Trim().Length + " znakova – najviše " + kv.Value + ".");
            using (var tx = c.BeginTransaction())
            {
                var r = Tabela(c, tx, "SELECT s.ID, s.RB, s.BrojTeretnice, " + string.Join(", ", PoljaIzmene.Select(k => "s." + k)) + ", t.JobID, t.Grupa " +
                                      "FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE s.ID = @id", "@id", stavkaId);
                if (r.Rows.Count == 0) { tx.Rollback(); return "Stavka više ne postoji."; }
                var red = r.Rows[0];
                int ter = Convert.ToInt32(red["BrojTeretnice"]);
                int? job = red["JobID"] == DBNull.Value ? (int?)null : Convert.ToInt32(red["JobID"]);
                int grupa = red["Grupa"] == DBNull.Value ? 1 : Convert.ToInt32(red["Grupa"]);
                string staraKola = Convert.ToString(red["BrojKola"]);
                var promene = vrednosti.Where(kv => Vrednost(red[kv.Key]) != Vrednost(kv.Value is string s0 ? s0.Trim() : kv.Value)).Select(kv => kv.Key).ToList();
                if (promene.Count == 0) { tx.Rollback(); return "Nema izmena – vrednosti su iste."; }
                string novaKola = promene.Contains("BrojKola") ? (string)vrednosti["BrojKola"] : staraKola;
                if (promene.Contains("BrojKola") && Skalar(c, tx, "SELECT TOP 1 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t AND ID <> @id AND REPLACE(BrojKola, '-', '') = @k",
                        "@t", ter, "@id", stavkaId, "@k", novaKola.Replace("-", "")) != null)
                { tx.Rollback(); return "Kola " + novaKola + " su već na ovoj teretnici – izmena nije sačuvana."; }
                var arg = new List<object>();
                foreach (var k in promene)
                {
                    var v = vrednosti[k] is string s1 ? (s1.Trim().Length == 0 ? null : s1.Trim()) : vrednosti[k];
                    arg.Add("@" + k); arg.Add(v);
                }
                arg.AddRange(new object[] { "@id", stavkaId });
                Izvrsi(c, tx, "UPDATE planiranje.tmpTeretnicaStavke SET " + string.Join(", ", promene.Select(k => k + " = @" + k)) + " WHERE ID = @id", arg.ToArray());
                foreach (var k in promene)
                    Istorija(c, tx, job, ter, k, Vrednost(red[k]), Vrednost(vrednosti[k] is string s2 ? s2.Trim() : vrednosti[k]), OznakaIzmenjena + novaKola + ": " + k + " (RB " + Convert.ToString(red["RB"]) + ")", korisnik);
                if (promene.Contains("BrojKola"))
                    Istorija(c, tx, job, ter, "BrojKola", staraKola, null, OznakaObrisana + staraKola + " (zamenjena ručno sa " + novaKola + ")", korisnik);
                var upoz = job.HasValue ? PreracunajGrupu(c, tx, job.Value, grupa, korisnik, "izmenjena stavka " + novaKola) : "";
                tx.Commit();
                return "Izmenjena stavka RB " + Convert.ToString(red["RB"]) + " (" + novaKola + "): " + string.Join(", ", promene) + "."
                       + (job.HasValue ? " Zbir grupe " + grupa + " posla " + job + " je preračunat." : "") + upoz;
            }
        }

        /// <summary>APP3: predlog grupe za teretnicu – prazna kola (sva sa neto 0) → 2, inače 1; teretnica koja već ima grupu je zadržava.</summary>
        public static int PredlogGrupe(int? grupaTeretnice, int stavki, int praznih) => grupaTeretnice == 1 || grupaTeretnice == 2 ? grupaTeretnice.Value : stavki > 0 && praznih == stavki ? 2 : 1;

        /// <summary>APP3: lista aktivnih poslova za combo (ID, referenca, relacija, stanje, kola po grupi), najnoviji prvi; kandidat agenta (C12) prvi.</summary>
        public const string SqlPosloviZaDodelu =
            "SELECT TOP 500 j.ID, ISNULL(j.Referenca, N'') AS Referenca, " +
            "ISNULL(so.Naziv, CAST(j.OtpravnaID AS nvarchar(10))) + N' → ' + ISNULL(su.Naziv, CAST(j.UputnaID AS nvarchar(10))) AS Relacija, " +
            "ISNULL(j.StanjeGrupe1, N'') + N' / ' + ISNULL(j.StanjeGrupe2, N'') AS Stanje, j.BrojKola1, j.BrojKola2, " +
            "CAST(j.ID AS nvarchar(10)) + N' · ' + ISNULL(j.Referenca, N'') + N' · ' + ISNULL(so.Naziv, N'?') + N' → ' + ISNULL(su.Naziv, N'?') + N' · ' + ISNULL(j.StanjeGrupe1, N'') + N'/' + ISNULL(j.StanjeGrupe2, N'') " +
            "+ N' · kola ' + ISNULL(CAST(j.BrojKola1 AS nvarchar(10)), N'-') + N'/' + ISNULL(CAST(j.BrojKola2 AS nvarchar(10)), N'-') AS Naziv " +
            "FROM planiranje.tmpJobs j LEFT JOIN planiranje.OP_Stanice so ON so.ID = j.OtpravnaID LEFT JOIN planiranje.OP_Stanice su ON su.ID = j.UputnaID " +
            "WHERE ISNULL(j.StanjeGrupe1, N'') <> N'PRIPOJEN' AND ISNULL(j.StanjeGrupe2, N'') <> N'PRIPOJEN' AND ISNULL(j.Izvor, N'Agent') = N'Agent' " +
            "AND (@q = N'' OR CAST(j.ID AS nvarchar(10)) = @q OR j.Referenca LIKE N'%' + @q + N'%') " +
            "ORDER BY CASE WHEN j.ID = @kand THEN 0 ELSE 1 END, j.ID DESC";

        /// <summary>APP3 / C12: posao koji agent predlaže za teretnicu (napomena teretnice „verovatno posao X“), null ako nema predloga.</summary>
        public static int? KandidatAgenta(string napomenaTeretnice)
        {
            var m = Regex.Match(napomenaTeretnice ?? "", @"verovatno posao (\d+)", RegexOptions.IgnoreCase);   // agent piše „Verovatno posao X“ (code-review 3.3.13)
            return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : (int?)null;
        }

        /// <summary>
        /// APP3: dodeljuje teretnicu poslu i grupi; <paramref name="zameni"/> = true – dosadašnje aktivne teretnice te grupe dobijaju Zamenjena = 1, false – dodaje se uz njih.
        /// tmpTeretnica.JobID/Grupa, tmpDokument.JobID dokumenta teretnice, zbir grupe, istorija. Vraća poruku.
        /// </summary>
        public static string DodeliPoslu(SqlConnection c, int teretnicaId, int jobId, int grupa, bool zameni, string korisnik)
        {
            if (grupa != 1 && grupa != 2) throw new ArgumentException("Grupa mora biti 1 ili 2.");
            using (var tx = c.BeginTransaction())
            {
                var t = Tabela(c, tx, "SELECT JobID, Grupa, DokumentID FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", teretnicaId);
                if (t.Rows.Count == 0) { tx.Rollback(); return "Teretnica više ne postoji."; }
                if (Skalar(c, tx, "SELECT TOP 1 1 FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId) == null) { tx.Rollback(); return "Posao " + jobId + " ne postoji."; }
                var bio = t.Rows[0]["JobID"] == DBNull.Value ? (int?)null : Convert.ToInt32(t.Rows[0]["JobID"]);
                var bilaGrupa = t.Rows[0]["Grupa"] == DBNull.Value ? 1 : Convert.ToInt32(t.Rows[0]["Grupa"]);
                int zamenjenih = 0;
                if (zameni)
                    zamenjenih = Izvrsi(c, tx, "UPDATE planiranje.tmpTeretnica SET Zamenjena = 1 WHERE JobID = @j AND ISNULL(Grupa, 1) = @g AND ID <> @t AND ISNULL(Zamenjena, 0) = 0", "@j", jobId, "@g", grupa, "@t", teretnicaId);
                Izvrsi(c, tx, "UPDATE planiranje.tmpTeretnica SET JobID = @j, Grupa = @g, Zamenjena = 0 WHERE ID = @t", "@j", jobId, "@g", grupa, "@t", teretnicaId);
                Izvrsi(c, tx, "UPDATE planiranje.tmpDokument SET JobID = @j WHERE (ID = @d OR TeretnicaID = @t) AND (JobID IS NULL OR JobID = @bio)", "@j", jobId, "@d", t.Rows[0]["DokumentID"], "@t", teretnicaId, "@bio", (object)bio ?? -1);
                Istorija(c, tx, jobId, teretnicaId, "JobID", bio?.ToString(CultureInfo.InvariantCulture), jobId.ToString(CultureInfo.InvariantCulture),
                    "ručno dodeljena teretnica " + teretnicaId + " poslu " + jobId + ", grupa " + grupa + (zameni ? " (zamenjuje " + zamenjenih + " ranijih teretnica grupe)" : " (dodata uz postojeće)"), korisnik);
                var upoz = PreracunajGrupu(c, tx, jobId, grupa, korisnik, "dodeljena teretnica " + teretnicaId);
                // code-review 3.3.13: i premeštanje u drugu grupu istog posla preračunava staru grupu
                if (bio.HasValue && (bio.Value != jobId || bilaGrupa != grupa)) upoz += PreracunajGrupu(c, tx, bio.Value, bilaGrupa, korisnik, "teretnica " + teretnicaId + " premeštena u posao " + jobId + ", grupa " + grupa);
                tx.Commit();
                return "Teretnica " + teretnicaId + " je dodeljena poslu " + jobId + " (grupa " + grupa + ")" + (zameni && zamenjenih > 0 ? "; zamenjeno ranijih teretnica: " + zamenjenih : "") + "." + upoz;
            }
        }
    }
}
