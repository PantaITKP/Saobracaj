using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Saobracaj.Agenti_jobs;
using Saobracaj.Common;
using Saobracaj.Planiranje.Pravila;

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
            { "NHM 1", "NHM1" }, { "NHM 2", "NHM2" },
            // v3.3.1 (F3): pošiljalac i primalac po grupi (OP_928)
            { "Pošiljalac 1", "PosiljalacID1" }, { "Primalac 1", "PrimalacID1" }, { "Pošiljalac 2", "PosiljalacID2" }, { "Primalac 2", "PrimalacID2" }
        };

        // v3.3.1 (F6): kolone OP_928 (PosiljalacID1/2, PrimalacID1/2) – bez njih forma radi kao do sada (isti obrazac kao kolona Izvor)
        internal static bool ImaPartnereGrupa()
        {
            using (var c = Db.Open())
                return Db.Table(c, null, Saobracaj.Common.TmpJobsUpiti.SqlImaPartnereGrupa).Rows[0]["d"] != DBNull.Value;
        }

        // v3.3.6 (M, O – OP_929): IzmenjenoPosleNajave1/2 i NapomenaKorisnika1/2 – bez njih forma radi kao do sada
        private static bool? imaOp929;
        // v3.3.7 (A3, K2): OP_931 – PripojenPoslu, ETA1, ETA2
        private static bool? imaOp931;
        internal static bool ImaOp931()
        {
            if (imaOp931.HasValue) return imaOp931.Value;
            using (var c = Db.Open())
                imaOp931 = Db.Table(c, null, Saobracaj.Common.TmpJobsUpiti.SqlImaOp931).Rows[0]["d"] != DBNull.Value;
            return imaOp931.Value;
        }

        // v3.3.14.1 (B3): OP_932 – UtovarnoMesto1ID/2ID/1Tekst/2Tekst
        private static bool? imaOp932;
        internal static bool ImaOp932()
        {
            if (imaOp932.HasValue) return imaOp932.Value;
            using (var c = Db.Open())
                imaOp932 = Db.Table(c, null, Saobracaj.Common.TmpJobsUpiti.SqlImaOp932).Rows[0]["d"] != DBNull.Value;
            return imaOp932.Value;
        }

        // v3.8.4 (B8, OP_945): bezbednosni listovi (SDS) RID vozova
        private static bool? imaOp945;
        internal static bool ImaOp945()
        {
            if (imaOp945.HasValue) return imaOp945.Value;
            using (var c = Db.Open())
                imaOp945 = Db.Table(c, null, Saobracaj.Common.TmpJobsUpiti.SqlImaOp945).Rows[0]["d"] != DBNull.Value;
            return imaOp945.Value;
        }

        internal static DataTable SdsSpisak(int jobId)
        {
            if (!ImaOp945()) return null;
            using (var c = Db.Open()) return Db.Table(c, null, Saobracaj.Common.TmpJobsUpiti.SdsSpisak, "@id", jobId);
        }

        internal static bool ImaOp929()
        {
            if (imaOp929.HasValue) return imaOp929.Value;
            using (var c = Db.Open())
                imaOp929 = Db.Table(c, null, Saobracaj.Common.TmpJobsUpiti.SqlImaOp929).Rows[0]["d"] != DBNull.Value;
            return imaOp929.Value;
        }

        // v3.3.6 (M): oznaka „ažurirano posle najave“ po grupi (NULL = nije) i broj najave grupe
        internal static DataRow PosleNajave(int jobId)
        {
            if (!ImaOp929()) return null;
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, Saobracaj.Common.TmpJobsUpiti.PosleNajave, "@id", jobId);
                return t.Rows.Count == 0 ? null : t.Rows[0];
            }
        }

        // v3.3.6 (M): „Najava usklađena“ – korisnik potvrđuje da je najavu uskladio; oznaka se briše, u istoriju ko i kada (razlog RUCNO)
        internal static void NajavaUskladjena(int jobId, string bilo)
        {
            string korisnik = PlaniranjeDb.Korisnik;
            using (var c = Db.Open())
            using (var tx = c.BeginTransaction())
            {
                using (var cmd = Db.Command(c, tx, Saobracaj.Common.TmpJobsUpiti.NajavaUskladjena, "@id", jobId)) cmd.ExecuteNonQuery();
                using (var cmd = Db.Command(c, tx, Saobracaj.Common.TmpJobsUpiti.RucnoIstorija,
                    "@id", jobId, "@k", "IzmenjenoPosleNajave", "@s", (object)bilo, "@n", DBNull.Value, "@nap", "Najava usklađena (forma tmpJobs) – " + korisnik))
                    cmd.ExecuteNonQuery();
                tx.Commit();
            }
        }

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
        internal static DataTable ListaJobs(DateTime od, DateTime doDana, string tekst, bool samoPrazni, string izvor) => ListaJobs(od, doDana, tekst, samoPrazni, izvor, false);

        // v3.3.11 (K3): kolona „Stanje“ (NAJAVLJENO = „iz najave – mail“) i filter „čeka dokumentaciju“ (samo kada kolone stanja grupa postoje – OP_922)
        internal static DataTable ListaJobs(DateTime od, DateTime doDana, string tekst, bool samoPrazni, string izvor, bool cekaDokumentaciju)
            => ListaJobs(od, doDana, tekst, samoPrazni, izvor, cekaDokumentaciju, FilterCimPoslova.Svi);

        // Zahtev 006: filter kartice Pripreme (isti uslov broji karticu, KarticeRepo.Priprema).
        internal static DataTable ListaJobs(DateTime od, DateTime doDana, string tekst, bool samoPrazni, string izvor, bool cekaDokumentaciju, FilterCimPoslova filter)
        {
            bool imaIzvor, imaGrupe;
            using (var c0 = Db.Open())
            {
                imaIzvor = Db.Table(c0, null, "SELECT COL_LENGTH('planiranje.tmpJobs', 'Izvor') AS d").Rows[0]["d"] != DBNull.Value;
                imaGrupe = Db.Table(c0, null, "SELECT COL_LENGTH('planiranje.tmpJobs', 'StanjeGrupe1') AS d").Rows[0]["d"] != DBNull.Value;
            }
            // v3.3.1 (F3): kolone Pošiljalac 1, Primalac 1, Pošiljalac 2, Primalac 2 (kada postoje); upit u Saobracaj.Common.TmpJobsUpiti (testira se bez baze)
            bool op931; try { op931 = ImaOp931(); } catch (Exception) { op931 = false; }
            bool op932; try { op932 = ImaOp932(); } catch (Exception) { op932 = false; }
            string t = string.IsNullOrWhiteSpace(tekst) ? null : "%" + tekst.Trim() + "%";
            using (var c = Db.Open())
            {
                string sql = Saobracaj.Common.TmpJobsUpiti.ListaJobs(imaIzvor, ImaPartnereGrupa(), ImaOp929(), op931, imaGrupe, op932, UslovPosla(c, filter));
                return Db.Table(c, null, sql, "@od", od.Date, "@do", doDana.Date.AddDays(1), "@t", t, "@t0", (object)(tekst ?? "").Trim(), "@prazni", samoPrazni ? 1 : 0, "@ceka", cekaDokumentaciju ? 1 : 0,
                    "@iz", string.IsNullOrEmpty(izvor) ? (object)null : izvor);
            }
        }

        // Uslov kartice Pripreme nad tmpJobs j, sa kolonama koje postoje (OP_927 NajavaID1/2, OP_931 PripojenPoslu, OP_090 OpJobsID).
        internal static string UslovPosla(System.Data.SqlClient.SqlConnection c, FilterCimPoslova filter)
        {
            if (filter == FilterCimPoslova.Svi) return null;
            DataRow k = Db.Table(c, null, "SELECT COL_LENGTH('planiranje.tmpJobs', 'NajavaID1') AS n, COL_LENGTH('planiranje.tmpJobs', 'PripojenPoslu') AS p, " +
                "COL_LENGTH('planiranje.tmpJobs', 'OpJobsID') AS o").Rows[0];
            return KarticePripreme.UslovPosla(filter, !k.IsNull("n"), !k.IsNull("p"), !k.IsNull("o"));
        }

        internal static DataRow Jedan(int id)
        {
            using (var c = Db.Open())
            {
                DataTable t = Db.Table(c, null, "SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", id);
                if (t.Rows.Count == 0) return null;
                // v3.8.4 (B8): „SDS: 1 od 2“ po pravcu – izračunate kolone, samo za prikaz
                if (ImaOp945())
                {
                    t.Columns.Add("Sds1", typeof(string)); t.Columns.Add("Sds2", typeof(string));
                    foreach (DataRow r in Db.Table(c, null, Saobracaj.Common.TmpJobsUpiti.SdsZbir, "@id", id).Rows)
                        t.Rows[0]["Sds" + Convert.ToInt32(r["Grupa"])] = Saobracaj.Common.TmpJobsUpiti.SdsStanje(Convert.ToInt32(r["Stiglo"]), Convert.ToInt32(r["Ukupno"]));
                }
                return t.Rows[0];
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
            // v3.3.1 (F4): redovi „Pošiljalac 1 / 2“ i „Primalac 1 / 2“ (kada kolone OP_928 postoje)
            using (var c = Db.Open())
                return Db.Table(c, null, Saobracaj.Common.TmpJobsUpiti.PodaciAgenta(imaIzvor, imaGrupe, ImaPartnereGrupa()), "@id", jobId);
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
        // Sa filterom kartice Pripreme (zahtev 006): bez posla i bez granice od 30 dana, samo teretnice koje prolaze uslov (isti uslov broji karticu).
        internal static DataTable Teretnice(int? jobId, FilterCimTeretnica filter = FilterCimTeretnica.Sve)
        {
            using (var c = Db.Open())
            {
                string uslov = KarticePripreme.UslovTeretnice(filter, NajavaIzTmpTeretnicaUpis.ImaVezu(c, null));
                string gde = uslov != null && !jobId.HasValue ? uslov : "(@job IS NULL AND t.Kreirano >= DATEADD(day, -30, GETDATE())) OR t.JobID = @job";
                // dbo teretnica (OP_930) u nazivu: „→ teretnica N“
                string ter = NajavaIzTmpTeretnicaUpis.ImaVezu(c, null) ? "+ ISNULL(N' · → teretnica ' + CAST(t.TeretnicaID AS nvarchar(10)), N'') " : "";
                return Db.Table(c, null,
                    "SELECT t.ID, N'Teretnica ' + CAST(t.ID AS nvarchar(10)) + ISNULL(N' · ' + t.BrojTeretnice, N'') + N' · v' + CAST(t.Verzija AS nvarchar(10)) " +
                    "+ N' · ' + CONVERT(nvarchar(16), t.Kreirano, 104) + N' ' + CONVERT(nvarchar(5), t.Kreirano, 108) " +
                    "+ CASE WHEN t.JobID IS NULL THEN N' · bez posla' ELSE N' · posao ' + CAST(t.JobID AS nvarchar(10)) END " +
                    "+ ISNULL(N' · grupa ' + CAST(t.Grupa AS nvarchar(3)), N'') " + ter + "AS Naziv " +
                    "FROM planiranje.tmpTeretnica t " +
                    "WHERE " + gde + " " +
                    "ORDER BY t.Kreirano DESC, t.ID DESC", "@job", (object)jobId);
            }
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
        // v3.3.1 (F2): i pošiljalac/primalac po grupi (OP_928) – samo kada kolone postoje
        private static string[] rucneKolone;
        internal static string[] RucneKolone
        {
            get
            {
                if (rucneKolone != null) return rucneKolone;
                bool ima, nap, eta, um;
                try { ima = ImaPartnereGrupa(); } catch (Exception) { ima = false; }
                try { nap = ImaOp929(); } catch (Exception) { nap = false; }
                try { eta = ImaOp931(); } catch (Exception) { eta = false; }
                try { um = ImaOp932(); } catch (Exception) { um = false; }
                return rucneKolone = Saobracaj.Common.TmpJobsUpiti.RucneKolone(ima, nap, eta, um);
            }
        }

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
                PlaniranjeDb.IzvrsiSaRowVer(c, tx, Saobracaj.Common.TmpJobsUpiti.RucnoPosao(kolone), arg.ToArray());
                for (int i = 0; i < kolone.Count; i++)
                {
                    string k = kolone[i];
                    object nova = izmene[k] ?? DBNull.Value;
                    string tekst = Saobracaj.Common.TmpJobsForma.Normalizuj(nova);
                    string staraT = Saobracaj.Common.TmpJobsForma.Normalizuj(stare.ContainsKey(k) ? stare[k] : null);
                    using (var cmd = Db.Command(c, tx, Saobracaj.Common.TmpJobsUpiti.RucnoPoreklo,
                        "@id", jobId, "@k", k, "@v", (object)tekst, "@t", "ručni unos: " + korisnik + (staraT != null ? " (bilo: " + staraT + ")" : ""), "@izm", korisnik))
                        cmd.ExecuteNonQuery();
                    using (var cmd = Db.Command(c, tx, Saobracaj.Common.TmpJobsUpiti.RucnoIstorija,
                        "@id", jobId, "@k", k, "@s", (object)staraT, "@n", (object)tekst, "@nap", "ručni unos na formi tmpJobs – " + korisnik))
                        cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }

        // v3.8.2 (APP2): stanice za izmenu stavke teretnice (i duplikati – stara šifra mora da se vidi)
        internal static DataTable StaniceStavke()
        {
            using (var c = Db.Open())
                return Db.Table(c, null, "SELECT ID, RTRIM(Naziv) + ISNULL(N' (' + NULLIF(RTRIM(Drzava), N'SRB') + N')', N'') + N' · ' + CAST(ID AS nvarchar(10)) AS Naziv FROM planiranje.OP_Stanice ORDER BY Naziv");
        }

        // v3.8.2 (APP1): „Novi posao“ – slični aktivni poslovi i upis (Saobracaj.Common.TmpJobsNovi)
        internal static Saobracaj.Common.TmpJobsNovi.Odluka OdlukaNovog(IDictionary<string, object> v)
        {
            Func<string, int?> id = k => v.ContainsKey(k) && v[k] != null ? (int?)Convert.ToInt32(v[k]) : null;
            using (var c = Db.Open())
            {
                var drzave = Saobracaj.Common.TmpJobsNovi.Drzave(c, id("OtpravnaID"), id("UputnaID"));
                return Saobracaj.Common.TmpJobsNovi.Odluci(v, x => { string d; return drzave.TryGetValue(x, out d) ? d : ""; });
            }
        }

        internal static DataTable SlicniPoslovi(IDictionary<string, object> v)
        {
            using (var c = Db.Open()) return Saobracaj.Common.TmpJobsNovi.Slicni(c, v, DateTime.Now);
        }

        internal static int SacuvajNovi(IDictionary<string, object> v, Saobracaj.Common.TmpJobsNovi.Odluka o)
        {
            using (var c = Db.Open()) return Saobracaj.Common.TmpJobsNovi.Sacuvaj(c, v, o, PlaniranjeDb.Korisnik, DateTime.Now);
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
