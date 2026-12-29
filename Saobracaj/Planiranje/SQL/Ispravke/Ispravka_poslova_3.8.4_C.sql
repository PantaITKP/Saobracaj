-- Ispravka 3.8.4, C (PROMPT_v3.8.4, odeljak S). Menja samo semu planiranje; generisano iz stanja od 28.12.2026.
-- 10195, 10196, 10197, 10200 -> 10193: DB Cargo Romania "56579 027 empty train Slatina - Stamora Moravita, ETA Vrsac: 29.12.2029 morning" (UID 5370, 5386, 5387, 5406, 5469) - isti voz i relacija. Godina je 2026; "morning" je bez sata, ETA ostaje prazna.
-- 10206 -> 6714: CIM i CIT 23 voza 309F (UID 5584, 5599, 5663, 5669, 5680), istih 31 kola kao u grupi 2 posla 6714 (UID 5521). 6714 je u najavi 261838: red posla se ne menja, dobija samo dokumente i dogadjaje.
-- Rezervne kopije: planiranje.bkp_384_C_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.4', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_384_C_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_384_C_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714);
IF OBJECT_ID('planiranje.bkp_384_C_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_384_C_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714);
IF OBJECT_ID('planiranje.bkp_384_C_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_384_C_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714));
IF OBJECT_ID('planiranje.bkp_384_C_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_384_C_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714);
IF OBJECT_ID('planiranje.bkp_384_C_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_384_C_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714);
IF OBJECT_ID('planiranje.bkp_384_C_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_384_C_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10193 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'10193: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10195 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'10195: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10196 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'10196: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10197 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'10197: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10200 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'10200: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10206 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-28 15:33:14') INSERT @Greske VALUES (N'10206: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 6714 AND ISNULL(NajavaID1, 0) = 261838 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-28 08:25:15') INSERT @Greske VALUES (N'6714: stanje je promenjeno posle pripreme ili ima najavu');

-- ---- 10195 PRIPOJEN 10193
UPDATE planiranje.tmpDokument SET JobID = 10193 WHERE JobID = 10195;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 10193 WHERE JobID = 10195;
UPDATE planiranje.tmpTeretnica SET JobID = 10193, Izmenjeno = SYSDATETIME() WHERE JobID = 10195;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 10193,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 10193: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 10193 (' + @V + N'): isti voz 56579 027 Slatina - Stamora Moravita' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10195 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10195 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10195, NULL, N'PripojenPoslu', NULL, N'10193', NULL, 'ISPRAVKA', @V + N': isti voz 56579 027 Slatina - Stamora Moravita', SYSDATETIME(), 'Agent');
-- ---- 10196 PRIPOJEN 10193
UPDATE planiranje.tmpDokument SET JobID = 10193 WHERE JobID = 10196;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 10193 WHERE JobID = 10196;
UPDATE planiranje.tmpTeretnica SET JobID = 10193, Izmenjeno = SYSDATETIME() WHERE JobID = 10196;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 10193,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 10193: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 10193 (' + @V + N'): isti voz 56579 027 Slatina - Stamora Moravita' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10196 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10196 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10196, NULL, N'PripojenPoslu', NULL, N'10193', NULL, 'ISPRAVKA', @V + N': isti voz 56579 027 Slatina - Stamora Moravita', SYSDATETIME(), 'Agent');
-- ---- 10197 PRIPOJEN 10193
UPDATE planiranje.tmpDokument SET JobID = 10193 WHERE JobID = 10197;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 10193 WHERE JobID = 10197;
UPDATE planiranje.tmpTeretnica SET JobID = 10193, Izmenjeno = SYSDATETIME() WHERE JobID = 10197;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 10193,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 10193: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 10193 (' + @V + N'): isti voz 56579 027 Slatina - Stamora Moravita' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10197 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10197 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10197, NULL, N'PripojenPoslu', NULL, N'10193', NULL, 'ISPRAVKA', @V + N': isti voz 56579 027 Slatina - Stamora Moravita', SYSDATETIME(), 'Agent');
-- ---- 10200 PRIPOJEN 10193
UPDATE planiranje.tmpDokument SET JobID = 10193 WHERE JobID = 10200;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 10193 WHERE JobID = 10200;
UPDATE planiranje.tmpTeretnica SET JobID = 10193, Izmenjeno = SYSDATETIME() WHERE JobID = 10200;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 10193,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 10193: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 10193 (' + @V + N'): isti voz 56579 027 Slatina - Stamora Moravita' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10200 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10200 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10200, NULL, N'PripojenPoslu', NULL, N'10193', NULL, 'ISPRAVKA', @V + N': isti voz 56579 027 Slatina - Stamora Moravita', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsDogadjaj SET VremeTekst = REPLACE(VremeTekst, N'29.12.2029', N'29.12.2026'), Vrednost = REPLACE(Vrednost, N'29.12.2029', N'29.12.2026') WHERE JobID = 10193 AND Tip = 'ETA' AND VremeTekst LIKE N'%29.12.2029%';
UPDATE planiranje.tmpJobs SET OtpravnaID = 1350, Stanica1ID = 94, Referenca = N'56579027', KljucPosiljke = N'najava:94|1350||20261229|56579 027', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10193;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 10193: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10193, NULL, N'OtpravnaID', NULL, N'1350', NULL, 'ISPRAVKA', @V + N': 56579 027 Slatina - Stamora Moravita, godina 2026 (UID 5370)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1350', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 10193 AND Kolona = N'OtpravnaID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10193, NULL, N'Stanica1ID', NULL, N'94', NULL, 'ISPRAVKA', @V + N': 56579 027 Slatina - Stamora Moravita, godina 2026 (UID 5370)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'94', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 10193 AND Kolona = N'Stanica1ID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10193, NULL, N'Referenca', NULL, N'56579027', NULL, 'ISPRAVKA', @V + N': 56579 027 Slatina - Stamora Moravita, godina 2026 (UID 5370)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'56579027', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 10193 AND Kolona = N'Referenca' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10193, NULL, N'KljucPosiljke', N'najava:93||93|20291229', N'najava:94|1350||20261229|56579 027', NULL, 'ISPRAVKA', @V + N': 56579 027 Slatina - Stamora Moravita, godina 2026 (UID 5370)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'najava:94|1350||20261229|56579 027', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 10193 AND Kolona = N'KljucPosiljke' AND RucnoIzmenjeno = 0;
-- ---- 10206 PRIPOJEN 6714
UPDATE planiranje.tmpDokument SET JobID = 6714 WHERE JobID = 10206;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 6714 WHERE JobID = 10206;
UPDATE planiranje.tmpTeretnica SET JobID = 6714, Izmenjeno = SYSDATETIME() WHERE JobID = 10206;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 6714,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 6714: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 6714 (' + @V + N'): isti voz 309F, istih 31 kola (UID 5584, 5599)' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10206 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10206 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10206, NULL, N'PripojenPoslu', NULL, N'6714', NULL, 'ISPRAVKA', @V + N': isti voz 309F, istih 31 kola (UID 5584, 5599)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 10333, Izmenjeno = SYSDATETIME() WHERE ID = 10338;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 10338 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 10333 WHERE TeretnicaID = 10338;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10206, 10338, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': isti odlazak 309F (posao 10206)', SYSDATETIME(), 'Agent');

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10195 AND PripojenPoslu = 10193 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10195 nije pripojen 10193');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10196 AND PripojenPoslu = 10193 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10196 nije pripojen 10193');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10197 AND PripojenPoslu = 10193 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10197 nije pripojen 10193');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10200 AND PripojenPoslu = 10193 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10200 nije pripojen 10193');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10206 AND PripojenPoslu = 6714 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10206 nije pripojen 6714');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 6714 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 6714: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10333 AND RB BETWEEN 1 AND 31), -1) <> 31 INSERT @Greske VALUES (N'provera – 10333: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10333), -1) <> 31 INSERT @Greske VALUES (N'provera – 10333: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10333), -1) <> 31 INSERT @Greske VALUES (N'provera – 10333: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10333), -1) <> 1849.56 INSERT @Greske VALUES (N'provera – 10333: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10333), -1) <> 625.15 INSERT @Greske VALUES (N'provera – 10333: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 6714 AND NajavaID1 = 261838), -1) <> 1 INSERT @Greske VALUES (N'provera – 6714: NajavaID1 nije 261838');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 6714 AND Bruto2 = 2474.71), -1) <> 1 INSERT @Greske VALUES (N'provera – 6714: Bruto2 nije 2474.71');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 6714 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 6714: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 6714 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 6714: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10193 AND ETA1 IS NULL), -1) <> 1 INSERT @Greske VALUES (N'provera – 10193: ETA1 nije None');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10193 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10193: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10193 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10193: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (10193, 10195, 10196, 10197, 10200, 10206, 6714) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
