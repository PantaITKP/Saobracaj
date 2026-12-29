-- Ispravka 3.8.5, D (PROMPT_v3.8.5, odeljak S). Menja samo semu planiranje; generisano iz stanja od 29.12.2026.
-- 10964 -> 8752: isti list 72 16516-7 3212 181900, istih 26 kola i mase (potvrda prijema, UID 5853).
-- 10965 -> 8862: isti voz 313 Zrenjanin - Poggio Rusco, istih 26 kola (UID 5610, 5870, 5882); uputna ostaje Poggio Rusco (480), mase po kolima iz CIT 23.
-- Rezervne kopije: planiranje.bkp_385_D_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.5', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_385_D_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_385_D_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (8752, 10964, 8862, 10965);
IF OBJECT_ID('planiranje.bkp_385_D_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_385_D_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (8752, 10964, 8862, 10965);
IF OBJECT_ID('planiranje.bkp_385_D_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_385_D_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (8752, 10964, 8862, 10965));
IF OBJECT_ID('planiranje.bkp_385_D_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_385_D_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (8752, 10964, 8862, 10965);
IF OBJECT_ID('planiranje.bkp_385_D_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_385_D_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (8752, 10964, 8862, 10965);
IF OBJECT_ID('planiranje.bkp_385_D_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_385_D_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (8752, 10964, 8862, 10965) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (8752, 10964, 8862, 10965)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (8752, 10964, 8862, 10965);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (8752, 10964, 8862, 10965) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 8752 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 10:51:56') INSERT @Greske VALUES (N'8752: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10964 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 14:27:59') INSERT @Greske VALUES (N'10964: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 8862 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-22 13:29:11') INSERT @Greske VALUES (N'8862: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10965 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 16:27:17') INSERT @Greske VALUES (N'10965: stanje je promenjeno posle pripreme ili ima najavu');

DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 10964 AND TeretnicaID IS NULL AND Kolona = N'TL:ref:45780|381|564';
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'TL 10964: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
-- ---- 10964 PRIPOJEN 8752
UPDATE planiranje.tmpDokument SET JobID = 8752 WHERE JobID = 10964;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 8752 WHERE JobID = 10964;
UPDATE planiranje.tmpTeretnica SET JobID = 8752, Izmenjeno = SYSDATETIME() WHERE JobID = 10964;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 8752,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 8752: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 8752 (' + @V + N'): isti list r62 72 16516-7 3212 181900' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10964 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10964 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10964, NULL, N'PripojenPoslu', NULL, N'8752', NULL, 'ISPRAVKA', @V + N': isti list r62 72 16516-7 3212 181900', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 8790, Izmenjeno = SYSDATETIME() WHERE ID = 11153;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 11153 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 8790 WHERE TeretnicaID = 11153;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10964, 11153, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': ista kola i mase', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET Izmenio = @V, Izmenjeno = SYSDATETIME() WHERE ID = 8752;
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 10965 AND TeretnicaID IS NULL AND Kolona = N'TL:list:dijamant doo|po nalogu dijement a doo garen vrsi qustom s in dobova in care of|72 22501 1 zrenj#44ac7d6fa9c8';
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'TL 10965: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpJobsPolje SET JobID = 8862 WHERE JobID = 10965 AND TeretnicaID IS NULL AND Kolona IN (N'Neto2', N'Tara2', N'Bruto2')
  AND Kolona NOT IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = 8862 AND TeretnicaID IS NULL);
-- ---- 10965 PRIPOJEN 8862
UPDATE planiranje.tmpDokument SET JobID = 8862 WHERE JobID = 10965;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 8862 WHERE JobID = 10965;
UPDATE planiranje.tmpTeretnica SET JobID = 8862, Izmenjeno = SYSDATETIME() WHERE JobID = 10965;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 8862,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 8862: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 8862 (' + @V + N'): isti voz 313, istih 26 kola' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10965 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10965 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10965, NULL, N'PripojenPoslu', NULL, N'8862', NULL, 'ISPRAVKA', @V + N': isti voz 313, istih 26 kola', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 11156, Izmenjeno = SYSDATETIME() WHERE ID = 8908;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 8908 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 11156 WHERE TeretnicaID = 8908;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8862, 8908, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': ista kola, sa masama (UID 5610)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET Neto2 = 1064.650, Tara2 = 652.850, Bruto2 = 1717.500, Duzina2 = 526.14, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8862;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 8862: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8862, NULL, N'Neto2', NULL, N'1064.650', 61169, 'ISPRAVKA', @V + N': mase po kolima (UID 5610, 5870)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1064.650', DokumentID = 61169, Izmenjeno = SYSDATETIME() WHERE JobID = 8862 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8862, NULL, N'Tara2', NULL, N'652.850', 61169, 'ISPRAVKA', @V + N': mase po kolima (UID 5610, 5870)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'652.850', DokumentID = 61169, Izmenjeno = SYSDATETIME() WHERE JobID = 8862 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8862, NULL, N'Bruto2', NULL, N'1717.500', 61169, 'ISPRAVKA', @V + N': mase po kolima (UID 5610, 5870)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1717.500', DokumentID = 61169, Izmenjeno = SYSDATETIME() WHERE JobID = 8862 AND Kolona = N'Bruto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8862, NULL, N'Duzina2', N'526.19', N'526.14', 61169, 'ISPRAVKA', @V + N': mase po kolima (UID 5610, 5870)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'526.14', DokumentID = 61169, Izmenjeno = SYSDATETIME() WHERE JobID = 8862 AND Kolona = N'Duzina2' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10964 AND PripojenPoslu = 8752 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10964 nije pripojen 8752');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10965 AND PripojenPoslu = 8862 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10965 nije pripojen 8862');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8752 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 8752: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8790 AND RB BETWEEN 1 AND 26), -1) <> 26 INSERT @Greske VALUES (N'provera – 8790: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8790), -1) <> 26 INSERT @Greske VALUES (N'provera – 8790: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8790), -1) <> 26 INSERT @Greske VALUES (N'provera – 8790: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8790), -1) <> 1700.902 INSERT @Greske VALUES (N'provera – 8790: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8790), -1) <> 533.6 INSERT @Greske VALUES (N'provera – 8790: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8790), -1) <> 384.8 INSERT @Greske VALUES (N'provera – 8790: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8862 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 8862: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 11156 AND RB BETWEEN 1 AND 26), -1) <> 26 INSERT @Greske VALUES (N'provera – 11156: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 11156), -1) <> 26 INSERT @Greske VALUES (N'provera – 11156: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 11156), -1) <> 26 INSERT @Greske VALUES (N'provera – 11156: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 11156), -1) <> 1064.65 INSERT @Greske VALUES (N'provera – 11156: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 11156), -1) <> 652.85 INSERT @Greske VALUES (N'provera – 11156: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 11156), -1) <> 526.14 INSERT @Greske VALUES (N'provera – 11156: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8752 AND Bruto2 = 2234.502), -1) <> 1 INSERT @Greske VALUES (N'provera – 8752: Bruto2 nije 2234.502');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8752 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8752: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8752 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8752: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8862 AND UputnaID = 480), -1) <> 1 INSERT @Greske VALUES (N'provera – 8862: UputnaID nije 480');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8862 AND Bruto2 = 1717.5), -1) <> 1 INSERT @Greske VALUES (N'provera – 8862: Bruto2 nije 1717.5');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8862 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8862: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8862 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8862: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (8752, 10964, 8862, 10965);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (8752, 10964, 8862, 10965) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
