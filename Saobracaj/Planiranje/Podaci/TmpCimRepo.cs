using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Privremene tabele agenta CimProvera (planiranje.tmp*, OP_910_tmp_Kreiranje.sql): čitanje; v3.2.3 (C2) i ručni unos posla – SAMO u planiranje.tmp*.
    // Nazivi dolaze iz šifarnika (dbo.Partnerji po PaSifra, od v3.1 planiranje.OP_Stanice po ID (ranije dbo.stanice), v2.9.1: NHM iz planiranje.tmpNHM); kada agent nije pronašao
    // šifru (ID je NULL), umesto naziva se vraća tekst iz dokumenta iz porekla polja (tmpJobsPolje).
    internal static class TmpCimRepo
    {
        // Kolona sa nazivom → kolona sa ID-em. Forma po ovome boji naziv kada je ID prazan.
        internal static readonly string[,] NaziviIDevi =
        {
            { "Platilac", "PlatilacID" }, { "Preuzima od", "PreuzimaOdID" }, { "Predaje operateru", "PredajeOperateruID" }, { "Predaje partneru", "PredajePartneruID" },
            { "Otpravna", "OtpravnaID" }, { "Uputna", "UputnaID" }, { "Stanica 1", "Stanica1ID" }, { "Stanica 3", "Stanica3ID" },
            { "NHM 1", "NHM1" }, { "NHM 2", "NHM2" }
        };

        private static string Poreklo(string alias, string kolona)
        {
            return "LEFT JOIN planiranje.tmpJobsPolje " + alias + " ON " + alias + ".JobID = j.ID AND " + alias + ".TeretnicaID IS NULL AND " + alias + ".Kolona = N'" + kolona + "' ";
        }

        private static string Naziv(string sifarnik, string poreklo)
        {
            return "ISNULL(RTRIM(" + sifarnik + "), " + poreklo + ".TekstIzDokumenta)";
        }

        // v2.9.1: NHM kao „šifra – naziv“ iz planiranje.tmpNHM („2520 10 00 – Gips; anhidrid gipsa“)
        private static string Nhm(string alias, string poreklo)
        {
            return "ISNULL(" + alias + ".Kod4 + N' ' + SUBSTRING(" + alias + ".Kod8, 5, 2) + N' ' + SUBSTRING(" + alias + ".Kod8, 7, 2) + N' – ' + ISNULL(" + alias + ".NazivLat, N''), " + poreklo + ".TekstIzDokumenta)";
        }

        internal static DataTable Poslovi(DateTime od, DateTime doDana, string tekst, bool samoPrazni)
        {
            string sql =
                "SELECT j.ID, " +
                Naziv("pl.PaNaziv", "fpl") + " AS [Platilac], j.PlatilacID AS [PlatilacID], " +
                Naziv("pr.PaNaziv", "fpr") + " AS [Preuzima od], j.PreuzimaOdID AS [PreuzimaOdID], " +
                Naziv("pd.PaNaziv", "fpd") + " AS [Predaje operateru], j.PredajeOperateruID AS [PredajeOperateruID], " +
                Naziv("pp.PaNaziv", "fpp") + " AS [Predaje partneru], j.PredajePartneruID AS [PredajePartneruID], " +
                Naziv("so.Naziv", "fso") + " AS [Otpravna], j.OtpravnaID AS [OtpravnaID], " +
                Naziv("su.Naziv", "fsu") + " AS [Uputna], j.UputnaID AS [UputnaID], " +
                Naziv("s1.Naziv", "fs1") + " AS [Stanica 1], j.Stanica1ID AS [Stanica1ID], " +
                "RTRIM(s2.Naziv) AS [Stanica 2 (u.m.)], j.Stanica2ID AS [Stanica2ID], " +
                Naziv("s3.Naziv", "fs3") + " AS [Stanica 3], j.Stanica3ID AS [Stanica3ID], " +
                Nhm("n1", "fn1") + " AS [NHM 1], j.NHM1 AS [NHM1], " +
                "j.Bruto1 AS [Bruto 1 (t)], j.Neto1 AS [Neto 1 (t)], j.Tara1 AS [Tara 1 (t)], j.BrojKola1 AS [Broj kola 1], j.Duzina1 AS [Dužina 1 (m)], j.SerijaKola1 AS [Serija 1], " +
                "j.RIDBroj1 AS [RID broj 1], j.OMBroj1 AS [OM broj 1], " +
                Nhm("n2", "fn2") + " AS [NHM 2], j.NHM2 AS [NHM2], " +
                "j.Bruto2 AS [Bruto 2 (t)], j.Neto2 AS [Neto 2 (t)], j.Tara2 AS [Tara 2 (t)], j.BrojKola2 AS [Broj kola 2], " +
                "j.Referenca AS [Referenca (r8)], j.BrojPonude AS [Broj ponude (r14)], j.Verzija, " +
                "j.KPTovarniList AS [KP tovarni list], j.ImaGreske AS [Ima greške], j.Kreirano, j.Izmenjeno, " +
                "j.KljucPosiljke AS [Ključ pošiljke] " +
                "FROM planiranje.tmpJobs j " +
                "LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = j.PlatilacID " +
                "LEFT JOIN dbo.Partnerji pr ON pr.PaSifra = j.PreuzimaOdID " +
                "LEFT JOIN dbo.Partnerji pd ON pd.PaSifra = j.PredajeOperateruID " +
                "LEFT JOIN dbo.Partnerji pp ON pp.PaSifra = j.PredajePartneruID " +
                "LEFT JOIN planiranje.OP_Stanice so ON so.ID = j.OtpravnaID " +
                "LEFT JOIN planiranje.OP_Stanice su ON su.ID = j.UputnaID " +
                "LEFT JOIN planiranje.OP_Stanice s1 ON s1.ID = j.Stanica1ID " +
                "LEFT JOIN planiranje.OP_Stanice s2 ON s2.ID = j.Stanica2ID " +
                "LEFT JOIN planiranje.OP_Stanice s3 ON s3.ID = j.Stanica3ID " +
                "LEFT JOIN planiranje.tmpNHM n1 ON n1.ID = j.NHM1 " +
                "LEFT JOIN planiranje.tmpNHM n2 ON n2.ID = j.NHM2 " +
                Poreklo("fpl", "PlatilacID") + Poreklo("fpr", "PreuzimaOdID") + Poreklo("fpd", "PredajeOperateruID") + Poreklo("fpp", "PredajePartneruID") +
                Poreklo("fso", "OtpravnaID") + Poreklo("fsu", "UputnaID") + Poreklo("fs1", "Stanica1ID") + Poreklo("fs3", "Stanica3ID") +
                Poreklo("fn1", "NHM1") + Poreklo("fn2", "NHM2") +
                "WHERE j.Kreirano >= @od AND j.Kreirano < @do " +
                "AND (@t IS NULL OR j.Referenca LIKE @t OR pl.PaNaziv LIKE @t OR fpl.TekstIzDokumenta LIKE @t " +
                "  OR so.Naziv LIKE @t OR su.Naziv LIKE @t OR s1.Naziv LIKE @t OR s3.Naziv LIKE @t) " +
                "AND (@prazni = 0 OR j.PlatilacID IS NULL OR j.PreuzimaOdID IS NULL OR j.PredajeOperateruID IS NULL " +
                "  OR j.OtpravnaID IS NULL OR j.UputnaID IS NULL OR j.Stanica1ID IS NULL OR j.Stanica3ID IS NULL) " +
                "ORDER BY j.Kreirano DESC, j.ID DESC";
            string t = string.IsNullOrWhiteSpace(tekst) ? null : "%" + tekst.Trim() + "%";
            using (var c = Db.Open())
                return Db.Table(c, null, sql, "@od", od.Date, "@do", doDana.Date.AddDays(1), "@t", t, "@prazni", samoPrazni ? 1 : 0);
        }

        // ---------------------------------------------------------------- v3.1 (DOPUNA_v3.1_2): forma tmpJobs kao forma JOBS (frmOPJobs)

        // Šifarnici kao na formi JOBS (JobsRepo.Sifarnici), osim: stanice iz planiranje.OP_Stanice (agent od 3.1 upisuje te ID-jeve),
        // NHM iz planiranje.tmpNHM (tarifa – agent upisuje tmpNHM.ID), partneri svi (agent ne proverava oznaku Primalac).
        internal static SifarniciJobs Sifarnici()
        {
            using (var c = Db.Open())
                return new SifarniciJobs
                {
                    Partneri = Db.Table(c, null, "SELECT PaSifra AS ID, RTRIM(PaNaziv) AS Naziv FROM dbo.Partnerji ORDER BY PaNaziv"),
                    Prevoznici = Db.Table(c, null, "SELECT PaSifra AS ID, RTRIM(PaNaziv) AS Naziv FROM dbo.Partnerji ORDER BY PaNaziv"),
                    Stanice = Db.Table(c, null, "SELECT ID, RTRIM(Naziv) + ISNULL(N' (' + NULLIF(RTRIM(Drzava), N'SRB') + N')', N'') AS Naziv FROM planiranje.OP_Stanice WHERE DuplikatOd IS NULL ORDER BY Naziv"),
                    TipoviPrevoza = Db.Table(c, null, "SELECT DISTINCT ID, RTRIM(Naziv) AS Naziv FROM dbo.TipSaobPrevoza ORDER BY 2"),
                    Statusi = Db.Table(c, null, "SELECT DISTINCT ID, RTRIM(Opis) AS Naziv FROM dbo.StatusVoza ORDER BY ID"),
                    NHM = Db.Table(c, null, "SELECT ID, Kod4 + N' ' + SUBSTRING(Kod8, 5, 2) + N' ' + SUBSTRING(Kod8, 7, 2) + N' – ' + ISNULL(NazivLat, N'') AS Naziv FROM planiranje.tmpNHM ORDER BY Kod8, Nivo"),
                    SerijeKola = Db.Table(c, null, "IF OBJECT_ID(N'dbo.VagoniSerije', N'U') IS NOT NULL SELECT DISTINCT RTRIM(Serija) AS ID, RTRIM(Serija) AS Naziv FROM dbo.VagoniSerije WHERE Serija IS NOT NULL ORDER BY 1 " +
                        "ELSE SELECT CAST(NULL AS nvarchar(20)) AS ID, CAST(NULL AS nvarchar(20)) AS Naziv WHERE 1 = 0"),
                };
        }

        // Lista sa istim kolonama kao lista JOBS (Šifra, Platilac, Stanica 1–3, ETD, Status) + podaci agenta (referenca, izvor, kreirano).
        // Naziv koji agent nije pronašao (ID NULL) je tekst iz dokumenta sa „? “ ispred (forma ga boji).
        internal static DataTable ListaJobs(DateTime od, DateTime doDana, string tekst, bool samoPrazni, string izvor)
        {
            bool imaIzvor;
            using (var c0 = Db.Open()) imaIzvor = Db.Table(c0, null, "SELECT COL_LENGTH('planiranje.tmpJobs', 'Izvor') AS d").Rows[0]["d"] != DBNull.Value;
            string sql =
                "SELECT j.ID AS Sifra, " +
                "ISNULL(RTRIM(pl.PaNaziv), N'? ' + fpl.TekstIzDokumenta) AS Platilac, ISNULL(RTRIM(s1.Naziv), N'? ' + fs1.TekstIzDokumenta) AS [Stanica 1], " +
                "RTRIM(s2.Naziv) AS [Stanica 2], ISNULL(RTRIM(s3.Naziv), N'? ' + fs3.TekstIzDokumenta) AS [Stanica 3], j.ETD, RTRIM(st.Opis) AS Status, " +
                "j.Referenca AS [Referenca], j.Verzija, " + (imaIzvor ? "j.Izvor" : "N'Agent'") + " AS Izvor, j.Kreirano " +
                "FROM planiranje.tmpJobs j " +
                "LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = j.PlatilacID " +
                "LEFT JOIN planiranje.OP_Stanice s1 ON s1.ID = j.Stanica1ID LEFT JOIN planiranje.OP_Stanice s2 ON s2.ID = j.Stanica2ID LEFT JOIN planiranje.OP_Stanice s3 ON s3.ID = j.Stanica3ID " +
                "LEFT JOIN planiranje.OP_Stanice so ON so.ID = j.OtpravnaID LEFT JOIN planiranje.OP_Stanice su ON su.ID = j.UputnaID " +
                "LEFT JOIN dbo.StatusVoza st ON st.ID = j.Status " +
                Poreklo("fpl", "PlatilacID") + Poreklo("fs1", "Stanica1ID") + Poreklo("fs3", "Stanica3ID") +
                "WHERE j.Kreirano >= @od AND j.Kreirano < @do " +
                (imaIzvor ? "AND (@iz IS NULL OR j.Izvor = @iz) " : "") +
                "AND (@t IS NULL OR j.Referenca LIKE @t OR pl.PaNaziv LIKE @t OR fpl.TekstIzDokumenta LIKE @t OR so.Naziv LIKE @t OR su.Naziv LIKE @t OR s1.Naziv LIKE @t OR s3.Naziv LIKE @t OR CAST(j.ID AS nvarchar(12)) = @t0) " +
                "AND (@prazni = 0 OR j.PlatilacID IS NULL OR j.PreuzimaOdID IS NULL OR j.PredajeOperateruID IS NULL OR j.OtpravnaID IS NULL OR j.UputnaID IS NULL OR j.Stanica1ID IS NULL OR j.Stanica3ID IS NULL) " +
                "ORDER BY j.ID DESC";
            string t = string.IsNullOrWhiteSpace(tekst) ? null : "%" + tekst.Trim() + "%";
            using (var c = Db.Open())
                return Db.Table(c, null, sql, "@od", od.Date, "@do", doDana.Date.AddDays(1), "@t", t, "@t0", (object)(tekst ?? "").Trim(), "@prazni", samoPrazni ? 1 : 0,
                    "@iz", string.IsNullOrEmpty(izvor) ? (object)null : izvor);
        }

        internal static DataRow Jedan(int id)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
                return t.Rows.Count == 0 ? null : t.Rows[0];
            }
        }

        // Tekst iz dokumenta za polja koja agent nije pronašao (ID NULL) – kolona → tekst (forma ga prikazuje u boji uz prazno polje).
        internal static DataTable TekstNepronadjenih(int jobId)
        {
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT p.Kolona, p.TekstIzDokumenta, p.Kandidati FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID " +
                    "WHERE p.JobID = @id AND p.TeretnicaID IS NULL AND p.Vrednost IS NULL AND ISNULL(p.TekstIzDokumenta, N'') <> N''", "@id", jobId);
        }

        // Podaci agenta (kartica „Agent“): referenca, broj ponude, verzija, greške, KP tovarni list, izvor, ključ pošiljke, vreme upisa.
        internal static DataTable PodaciAgenta(int jobId)
        {
            bool imaIzvor, imaGrupe;
            using (var c0 = Db.Open())
            {
                imaIzvor = Db.Table(c0, null, "SELECT COL_LENGTH('planiranje.tmpJobs', 'Izvor') AS d").Rows[0]["d"] != DBNull.Value;
                // v3.2 (OP_922): vrsta posla i stanje grupa (grupa 1 = dolazak, grupa 2 = odlazak)
                imaGrupe = Db.Table(c0, null, "SELECT COL_LENGTH('planiranje.tmpJobs', 'VrstaPosla') AS d").Rows[0]["d"] != DBNull.Value;
            }
            using (var c = Db.Open())
                return Db.Table(c, null,
                    (imaGrupe
                        ? "SELECT N'Vrsta posla' AS Podatak, ISNULL(j.VrstaPosla, N'') AS Vrednost FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                          "SELECT N'Grupa 1 (dolazak)', ISNULL(j.StanjeGrupe1, N'') FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                          "SELECT N'Grupa 2 (odlazak)', ISNULL(j.StanjeGrupe2, N'') FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL "
                        : "") +
                    "SELECT N'Referenca (r8)' AS Podatak, ISNULL(j.Referenca, N'') AS Vrednost FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                    "SELECT N'Broj ponude', ISNULL(j.BrojPonude, N'') FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                    "SELECT N'Verzija', CAST(j.Verzija AS nvarchar(10)) FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                    // v3.2.3 (C1): NULL (nije pročitano) je prazno, ne „ne“
                    "SELECT N'Ima greške (CIM)', CASE j.ImaGreske WHEN 1 THEN N'da' WHEN 0 THEN N'ne' ELSE N'' END FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                    "SELECT N'KP tovarni list', CASE j.KPTovarniList WHEN 1 THEN N'da' WHEN 0 THEN N'ne' ELSE N'' END FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                    "SELECT N'Tara 1 / Tara 2 (t)', ISNULL(CAST(j.Tara1 AS nvarchar(20)), N'–') + N' / ' + ISNULL(CAST(j.Tara2 AS nvarchar(20)), N'–') FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                    "SELECT N'Predaje partneru', ISNULL(RTRIM(p.PaNaziv), N'') FROM planiranje.tmpJobs j LEFT JOIN dbo.Partnerji p ON p.PaSifra = j.PredajePartneruID WHERE j.ID = @id UNION ALL " +
                    "SELECT N'Izvor', " + (imaIzvor ? "j.Izvor" : "N'Agent'") + " FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                    "SELECT N'Ključ pošiljke', ISNULL(j.KljucPosiljke, N'') FROM planiranje.tmpJobs j WHERE j.ID = @id UNION ALL " +
                    "SELECT N'Kreirano / izmenjeno', CONVERT(nvarchar(16), j.Kreirano, 120) + ISNULL(N' / ' + CONVERT(nvarchar(16), j.Izmenjeno, 120), N'') FROM planiranje.tmpJobs j WHERE j.ID = @id",
                    "@id", jobId);
        }

        internal static string Napomena(int jobId)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT Napomena FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
                return t.Rows.Count == 0 || t.Rows[0].IsNull(0) ? "" : Convert.ToString(t.Rows[0][0]);
            }
        }

        // v3.2.3 (B5/C3): kolona postoji tek posle OP_925 (forma radi i bez nje)
        private static bool ImaKolonu(string tabela, string kolona)
        {
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT COL_LENGTH(@t, @k) AS d", "@t", "planiranje." + tabela, "@k", kolona).Rows[0]["d"] != DBNull.Value;
        }

        internal static DataTable Dokumenti(int jobId)
        {
            string putanja = ImaKolonu("tmpDokument", "PutanjaFajla") ? "d.PutanjaFajla" : "CAST(NULL AS nvarchar(500))";
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT d.ID, d.ImeFajla AS [Fajl], d.TipDokumenta AS [Tip], d.Strane, d.Naslov AS [Naslov maila], d.Posiljalac AS [Pošiljalac], " +
                    "d.Primljeno, d.Sanduce AS [Sanduče], d.UID, d.BrojPrijema AS [Broj prijema], d.Obradjeno AS [Obrađeno], " + putanja + " AS PutanjaFajla " +
                    "FROM planiranje.tmpDokument d WHERE d.JobID = @id " +
                    "OR d.TeretnicaID IN (SELECT t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = @id) " +
                    "ORDER BY d.Primljeno DESC, d.ID DESC", "@id", jobId);
        }

        internal static DataTable PorekloPolja(int jobId)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT p.Kolona, p.Vrednost, p.Rubrika, p.TekstIzDokumenta AS [Tekst iz dokumenta], p.Pouzdanost, p.Kandidati, " +
                    "d.ImeFajla AS [Dokument], p.RucnoIzmenjeno AS [Ručno izmenjeno], p.Izmenjeno " +
                    "FROM planiranje.tmpJobsPolje p LEFT JOIN planiranje.tmpDokument d ON d.ID = p.DokumentID " +
                    "WHERE p.JobID = @id AND p.TeretnicaID IS NULL ORDER BY p.Kolona", "@id", jobId);
        }

        internal static DataTable Istorija(int jobId)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT i.Vreme, i.Kolona, i.StaraVrednost AS [Stara vrednost], i.NovaVrednost AS [Nova vrednost], i.Razlog, i.Napomena, " +
                    "i.TeretnicaID AS [Teretnica], d.ImeFajla AS [Dokument] " +
                    "FROM planiranje.tmpJobsIstorija i LEFT JOIN planiranje.tmpDokument d ON d.ID = i.DokumentID " +
                    "WHERE i.JobID = @id OR i.TeretnicaID IN (SELECT t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = @id) " +
                    "ORDER BY i.Vreme DESC, i.ID DESC", "@id", jobId);
        }

        internal static int BrojTeretnica(int jobId)
        {
            using (var c = Db.Open())
            using (var cmd = Db.Command(c, null, "SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = @id", "@id", jobId))
                return Convert.ToInt32(cmd.ExecuteScalar());
        }

        // Teretnice posla (jobId) ili, bez posla, sve teretnice poslednjih 30 dana – i one koje još nisu povezane sa poslom.
        internal static DataTable Teretnice(int? jobId)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT t.ID, N'Teretnica ' + CAST(t.ID AS nvarchar(10)) + ISNULL(N' · ' + t.BrojTeretnice, N'') + N' · v' + CAST(t.Verzija AS nvarchar(10)) " +
                    "+ N' · ' + CONVERT(nvarchar(16), t.Kreirano, 104) + N' ' + CONVERT(nvarchar(5), t.Kreirano, 108) " +
                    "+ CASE WHEN t.JobID IS NULL THEN N' · bez posla' ELSE N' · posao ' + CAST(t.JobID AS nvarchar(10)) END " +
                    "+ ISNULL(N' · grupa ' + CAST(t.Grupa AS nvarchar(3)), N'') AS Naziv " +
                    "FROM planiranje.tmpTeretnica t " +
                    "WHERE (@job IS NULL AND t.Kreirano >= DATEADD(day, -30, GETDATE())) OR t.JobID = @job " +
                    "ORDER BY t.Kreirano DESC, t.ID DESC", "@job", (object)jobId);
        }

        internal static DataTable ZaglavljeTeretnice(int id)
        {
            string putanja = ImaKolonu("tmpDokument", "PutanjaFajla") ? "d.PutanjaFajla" : "CAST(NULL AS nvarchar(500))";
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT t.ID, t.JobID, t.BrojTeretnice, " + putanja + " AS PutanjaDokumenta, " +
                    "ISNULL(CAST(t.StanicaOd AS nvarchar(10)) + N' – ' + RTRIM(so.Naziv), CAST(t.StanicaOd AS nvarchar(10))) AS StanicaOd, " +
                    "ISNULL(CAST(t.StanicaDo AS nvarchar(10)) + N' – ' + RTRIM(sd.Naziv), CAST(t.StanicaDo AS nvarchar(10))) AS StanicaDo, " +
                    "CASE t.Prijemna WHEN 1 THEN N'da' WHEN 0 THEN N'ne' ELSE N'' END AS Prijemna, t.Korisnik, t.Napomena, " +
                    "ISNULL(d.ImeFajla, N'') + ISNULL(N' (' + d.TipDokumenta + N')', N'') AS Dokument, t.Verzija, " +
                    "CASE WHEN t.JobID IS NULL THEN N'nije povezana sa poslom' ELSE CAST(t.JobID AS nvarchar(10)) + ISNULL(N' – ' + j.Referenca, N'') END AS Posao, " +
                    "t.Referenca, t.Grupa, t.Kreirano, t.Izmenjeno " +
                    "FROM planiranje.tmpTeretnica t " +
                    "LEFT JOIN planiranje.OP_Stanice so ON so.ID = t.StanicaOd " +
                    "LEFT JOIN planiranje.OP_Stanice sd ON sd.ID = t.StanicaDo " +
                    "LEFT JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID " +
                    "LEFT JOIN planiranje.tmpJobs j ON j.ID = t.JobID " +
                    "WHERE t.ID = @id", "@id", id);
        }

        // ------------------------------------------------------------------------------------------- v3.2.3 (C2): ručni unos

        // Kolone koje korisnik sme ručno da unese na formi tmpJobs (ista polja kao forma JOBS; ID i podaci agenta ne).
        internal static readonly string[] RucneKolone =
        {
            "PlatilacID", "OrganizatorID", "TipPrevozaID", "OtpravnaID", "UputnaID", "Status", "Napomena",
            "PreuzimaOdID", "PredajeOperateruID", "Stanica1ID", "Stanica2ID", "Stanica3ID", "ETD",
            "NHM1", "Bruto1", "BrojKola1", "SerijaKola1", "Duzina1", "Neto1", "RIDBroj1", "OMBroj1",
            "NHM2", "Bruto2", "BrojKola2", "SerijaKola2", "Duzina2", "Neto2", "RIDBroj2", "OMBroj2",
        };

        // Ručno uneta polja posla (oznaka na formi): kolona, ko i kada. Bez OP_925 – bez „ko“.
        internal static DataTable RucnaPolja(int jobId)
        {
            string ko = ImaKolonu("tmpJobsPolje", "Izmenio") ? "p.Izmenio" : "CAST(NULL AS nvarchar(128))";
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT p.Kolona, " + ko + " AS Izmenio, p.Izmenjeno FROM planiranje.tmpJobsPolje p WHERE p.JobID = @id AND p.TeretnicaID IS NULL AND p.RucnoIzmenjeno = 1", "@id", jobId);
        }

        // Ručni unos je moguć tek posle OP_925 (kolona Izmenio i razlog istorije RUCNO).
        internal static bool RucniUnosMoguc()
        {
            if (!ImaKolonu("tmpJobsPolje", "Izmenio")) return false;
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT COUNT(*) AS n FROM sys.check_constraints WHERE name = N'CK_tmpJobsIstorija_Razlog' AND definition LIKE N'%RUCNO%'").Rows[0]["n"] is int n && n > 0;
        }

        // Upis ručnih izmena SAMO u planiranje.tmp*: tmpJobs (kolona), tmpJobsPolje (poreklo „Ručno“, RucnoIzmenjeno = 1, ko i kada) i
        // tmpJobsIstorija (razlog RUCNO). Agent ručno unetu vrednost nikad ne prepisuje. Prava forma Jobs i OP_Jobs se ne menjaju.
        // RowVer: zapis koji je u međuvremenu promenio agent ili drugi korisnik se ne prepisuje (poruka, osvežiti prikaz).
        internal static void SacuvajRucno(int jobId, byte[] rowVer, IDictionary<string, object> izmene, IDictionary<string, object> stare)
        {
            if (izmene.Count == 0) return;
            foreach (string k in izmene.Keys)
                if (Array.IndexOf(RucneKolone, k) < 0) throw new ArgumentException("Kolona " + k + " se ne unosi ručno.");
            string korisnik = PlaniranjeDb.Korisnik;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                var kolone = izmene.Keys.ToList();
                var arg = new List<object> { "@id", jobId, "@rv", rowVer, "@izm", korisnik };
                for (int i = 0; i < kolone.Count; i++) { arg.Add("@v" + i); arg.Add(izmene[kolone[i]] ?? DBNull.Value); }
                PlaniranjeDb.IzvrsiSaRowVer(c, tx, "UPDATE planiranje.tmpJobs SET " + string.Join(", ", kolone.Select((k, i) => k + " = @v" + i))
                    + ", Izmenio = @izm, Izmenjeno = SYSDATETIME() WHERE ID = @id AND RowVer = @rv", arg.ToArray());
                for (int i = 0; i < kolone.Count; i++)
                {
                    string k = kolone[i];
                    object nova = izmene[k] ?? DBNull.Value;
                    string tekst = Saobracaj.Common.TmpJobsForma.Normalizuj(nova);
                    string staraT = Saobracaj.Common.TmpJobsForma.Normalizuj(stare.ContainsKey(k) ? stare[k] : null);
                    using (var cmd = Db.Command(c, tx,
                        "IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND Kolona = @k) " +
                        "UPDATE planiranje.tmpJobsPolje SET Vrednost = @v, Rubrika = N'Ručno', TekstIzDokumenta = @t, DokumentID = NULL, Pouzdanost = 100, Kandidati = NULL, RucnoIzmenjeno = 1, Izmenio = @izm, Izmenjeno = SYSDATETIME() " +
                        "WHERE JobID = @id AND TeretnicaID IS NULL AND Kolona = @k " +
                        "ELSE INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, Pouzdanost, RucnoIzmenjeno, Izmenio, Izvor) " +
                        "SELECT @id, NULL, @k, @v, @t, N'Ručno', 100, 1, @izm, j.Izvor FROM planiranje.tmpJobs j WHERE j.ID = @id",
                        "@id", jobId, "@k", k, "@v", (object)tekst, "@t", "ručni unos: " + korisnik + (staraT != null ? " (bilo: " + staraT + ")" : ""), "@izm", korisnik))
                        cmd.ExecuteNonQuery();
                    using (var cmd = Db.Command(c, tx,
                        "INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Izvor) SELECT @id, @k, @s, @n, 'RUCNO', @nap, j.Izvor FROM planiranje.tmpJobs j WHERE j.ID = @id",
                        "@id", jobId, "@k", k, "@s", (object)staraT, "@n", (object)tekst, "@nap", "ručni unos na formi tmpJobs – " + korisnik))
                        cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }

        internal static DataTable Stavke(int teretnicaId)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT s.RB, s.BrojKola AS [Broj kola], s.Serija, s.BrojOsovina AS [Broj osovina], s.Duzina AS [Dužina (m)], " +
                    "s.Tara AS [Tara (t)], s.Neto AS [Neto (t)], s.VRNP AS [NHM (VRNP)], " +
                    "RTRIM(so.Naziv) AS [Otpravna], s.Otpravna AS [OtpravnaID], RTRIM(su.Naziv) AS [Uputna], s.Uputna AS [UputnaID], " +
                    "RTRIM(si.Naziv) AS [Izvozna], s.Izvozna AS [IzvoznaID], RTRIM(sv.Naziv) AS [Uvozna], s.Uvozna AS [UvoznaID], " +
                    "s.RID, s.Dokument AS [Dokument (br. otpravljanja)], s.Primedba, CASE WHEN s.Otkacena = 1 THEN N'da' ELSE N'' END AS [Otkačena], s.ID " +
                    "FROM planiranje.tmpTeretnicaStavke s " +
                    "LEFT JOIN planiranje.OP_Stanice so ON so.ID = s.Otpravna " +
                    "LEFT JOIN planiranje.OP_Stanice su ON su.ID = s.Uputna " +
                    "LEFT JOIN planiranje.OP_Stanice si ON si.ID = s.Izvozna " +
                    "LEFT JOIN planiranje.OP_Stanice sv ON sv.ID = s.Uvozna " +
                    "WHERE s.BrojTeretnice = @id ORDER BY s.RB, s.ID", "@id", teretnicaId);
        }
    }
}
