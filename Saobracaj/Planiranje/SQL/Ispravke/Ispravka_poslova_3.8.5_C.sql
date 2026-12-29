-- Ispravka 3.8.5, C (PROMPT_v3.8.5, odeljak S). Menja samo semu planiranje; generisano iz stanja od 29.12.2026.
-- 10513, 10963 -> 10193: isti voz 56579 027 Slatina - Vrsac (UID 5716, 5727, 5795, 5894). Stigao u Vrsac 29.12.2026. u 15:25 (UID 5894). U mailovima 5406, 5795 pise 2029 - godina je 2026.
-- Rezervne kopije: planiranje.bkp_385_C_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.5', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_385_C_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_385_C_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (10193, 10513, 10963);
IF OBJECT_ID('planiranje.bkp_385_C_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_385_C_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (10193, 10513, 10963);
IF OBJECT_ID('planiranje.bkp_385_C_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_385_C_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (10193, 10513, 10963));
IF OBJECT_ID('planiranje.bkp_385_C_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_385_C_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (10193, 10513, 10963);
IF OBJECT_ID('planiranje.bkp_385_C_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_385_C_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (10193, 10513, 10963);
IF OBJECT_ID('planiranje.bkp_385_C_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_385_C_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (10193, 10513, 10963) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (10193, 10513, 10963)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (10193, 10513, 10963);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (10193, 10513, 10963) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10193 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 00:30:25') INSERT @Greske VALUES (N'10193: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10513 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'10513: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10963 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'10963: stanje je promenjeno posle pripreme ili ima najavu');

-- ---- 10513 PRIPOJEN 10193
UPDATE planiranje.tmpDokument SET JobID = 10193 WHERE JobID = 10513;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 10193 WHERE JobID = 10513;
UPDATE planiranje.tmpTeretnica SET JobID = 10193, Izmenjeno = SYSDATETIME() WHERE JobID = 10513;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 10193,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 10193: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 10193 (' + @V + N'): isti voz 56579 027 Slatina - Vrsac' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10513 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10513 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10513, NULL, N'PripojenPoslu', NULL, N'10193', NULL, 'ISPRAVKA', @V + N': isti voz 56579 027 Slatina - Vrsac', SYSDATETIME(), 'Agent');
-- ---- 10963 PRIPOJEN 10193
UPDATE planiranje.tmpDokument SET JobID = 10193 WHERE JobID = 10963;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 10193 WHERE JobID = 10963;
UPDATE planiranje.tmpTeretnica SET JobID = 10193, Izmenjeno = SYSDATETIME() WHERE JobID = 10963;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 10193,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 10193: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 10193 (' + @V + N'): isti voz 56579 027 Slatina - Vrsac' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10963 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10963 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10963, NULL, N'PripojenPoslu', NULL, N'10193', NULL, 'ISPRAVKA', @V + N': isti voz 56579 027 Slatina - Vrsac', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsDogadjaj SET VremeTekst = REPLACE(VremeTekst, N'29.12.2029', N'29.12.2026'), Vrednost = REPLACE(Vrednost, N'29.12.2029', N'29.12.2026') WHERE JobID = 10193 AND Tip = 'ETA' AND VremeTekst LIKE N'%29.12.2029%';
SET @n = @@ROWCOUNT; IF @n <> 2 INSERT @Greske VALUES (N'godina u ETA: ' + CONVERT(nvarchar(10), @n) + N' umesto 2');
UPDATE planiranje.tmpJobs SET Izmenio = @V, Izmenjeno = SYSDATETIME() WHERE ID = 10193;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10193: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10193, NULL, NULL, NULL, NULL, NULL, 'ISPRAVKA', @V + N': pripojeni 10513 i 10963; dolazak 29.12.2026 15:25 (UID 5894)', SYSDATETIME(), 'Agent');

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10513 AND PripojenPoslu = 10193 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10513 nije pripojen 10193');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10963 AND PripojenPoslu = 10193 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10963 nije pripojen 10193');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobsDogadjaj WHERE JobID = 10193 AND Tip = 'DOLAZAK' AND Vreme = '2026-12-29T15:25:00'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10193: dolazak');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10193 AND StanjeGrupe1 = N'NAJAVLJENO'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10193: StanjeGrupe1 nije NAJAVLJENO');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10193 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10193: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10193 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10193: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (10193, 10513, 10963);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (10193, 10513, 10963) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
