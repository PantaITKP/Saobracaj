-- Ispravka 3.8.5, B (PROMPT_v3.8.5, odeljak S). Menja samo semu planiranje; generisano iz stanja od 29.12.2026.
-- 10212 -> 5103: isti voz R261200458, povratak praznih. Original (UID 5698: CUV "23 Empty wagons", CIT 23, K200, KOL-65) ima 23 kola, tara 634,800 t; kola 33802744286-6 iz CUV-a od 22. i 28.12. (24 kola, 662,300 t) nisu otisla.
-- Rucni platilac 2500 ostaje.
-- Rezervne kopije: planiranje.bkp_385_B_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.5', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_385_B_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_385_B_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (5103, 10212);
IF OBJECT_ID('planiranje.bkp_385_B_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_385_B_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (5103, 10212);
IF OBJECT_ID('planiranje.bkp_385_B_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_385_B_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (5103, 10212));
IF OBJECT_ID('planiranje.bkp_385_B_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_385_B_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (5103, 10212);
IF OBJECT_ID('planiranje.bkp_385_B_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_385_B_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (5103, 10212);
IF OBJECT_ID('planiranje.bkp_385_B_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_385_B_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (5103, 10212) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (5103, 10212)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (5103, 10212);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (5103, 10212) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 5103 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 10:39:05') INSERT @Greske VALUES (N'5103: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10212 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-28 17:17:30') INSERT @Greske VALUES (N'10212: stanje je promenjeno posle pripreme ili ima najavu');

DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 5103 AND TeretnicaID IS NULL AND Kolona = N'TL:ref:R261200458|332|1373';
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'TL 5103: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpJobsPolje SET JobID = 5103 WHERE JobID = 10212 AND TeretnicaID IS NULL AND Kolona = N'TL:r62:72-162032-3212-186800';
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'TL 10212 -> 5103: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
-- ---- 10212 PRIPOJEN 5103
UPDATE planiranje.tmpDokument SET JobID = 5103 WHERE JobID = 10212;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 5103 WHERE JobID = 10212;
UPDATE planiranje.tmpTeretnica SET JobID = 5103, Izmenjeno = SYSDATETIME() WHERE JobID = 10212;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 5103,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 5103: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 5103 (' + @V + N'): isti voz R261200458, 23 od 24 istih kola' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10212 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10212 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10212, NULL, N'PripojenPoslu', NULL, N'5103', NULL, 'ISPRAVKA', @V + N': isti voz R261200458, 23 od 24 istih kola', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 10341, Izmenjeno = SYSDATETIME() WHERE ID = 9260;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9260 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 10341 WHERE TeretnicaID = 9260;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5103, 9260, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': konacan CUV i CIT 23 (UID 5698): 23 kola', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET BrojKola2 = 23, Tara2 = 634.800, Bruto2 = 634.800, Duzina2 = 359.10, KPTovarniList = 1, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 5103;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 5103: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5103, NULL, N'BrojKola2', N'24', N'23', 61197, 'ISPRAVKA', @V + N': 23 kola, 634,800 t (UID 5698); 33802744286-6 nije otislo', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'23', DokumentID = 61197, Izmenjeno = SYSDATETIME() WHERE JobID = 5103 AND Kolona = N'BrojKola2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5103, NULL, N'Tara2', N'662.300', N'634.800', 61197, 'ISPRAVKA', @V + N': 23 kola, 634,800 t (UID 5698); 33802744286-6 nije otislo', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'634.800', DokumentID = 61197, Izmenjeno = SYSDATETIME() WHERE JobID = 5103 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5103, NULL, N'Bruto2', N'662.300', N'634.800', 61197, 'ISPRAVKA', @V + N': 23 kola, 634,800 t (UID 5698); 33802744286-6 nije otislo', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'634.800', DokumentID = 61197, Izmenjeno = SYSDATETIME() WHERE JobID = 5103 AND Kolona = N'Bruto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5103, NULL, N'Duzina2', N'373.10', N'359.10', 61197, 'ISPRAVKA', @V + N': 23 kola, 634,800 t (UID 5698); 33802744286-6 nije otislo', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'359.10', DokumentID = 61197, Izmenjeno = SYSDATETIME() WHERE JobID = 5103 AND Kolona = N'Duzina2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5103, NULL, N'KPTovarniList', N'0', N'1', 61197, 'ISPRAVKA', @V + N': 23 kola, 634,800 t (UID 5698); 33802744286-6 nije otislo', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1', DokumentID = 61197, Izmenjeno = SYSDATETIME() WHERE JobID = 5103 AND Kolona = N'KPTovarniList' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10212 AND PripojenPoslu = 5103 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10212 nije pripojen 5103');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5103 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5103: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5093 AND RB BETWEEN 1 AND 24), -1) <> 24 INSERT @Greske VALUES (N'provera – 5093: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5093), -1) <> 24 INSERT @Greske VALUES (N'provera – 5093: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5093), -1) <> 24 INSERT @Greske VALUES (N'provera – 5093: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5093), -1) <> 973.87 INSERT @Greske VALUES (N'provera – 5093: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5093), -1) <> 661.91 INSERT @Greske VALUES (N'provera – 5093: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5103 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5103: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10341 AND RB BETWEEN 1 AND 23), -1) <> 23 INSERT @Greske VALUES (N'provera – 10341: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10341), -1) <> 23 INSERT @Greske VALUES (N'provera – 10341: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10341), -1) <> 23 INSERT @Greske VALUES (N'provera – 10341: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10341), -1) <> 0 INSERT @Greske VALUES (N'provera – 10341: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10341), -1) <> 634.8 INSERT @Greske VALUES (N'provera – 10341: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10341), -1) <> 359.1 INSERT @Greske VALUES (N'provera – 10341: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5103 AND BrojKola2 = 23), -1) <> 1 INSERT @Greske VALUES (N'provera – 5103: BrojKola2 nije 23');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5103 AND Bruto2 = 634.8), -1) <> 1 INSERT @Greske VALUES (N'provera – 5103: Bruto2 nije 634.8');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5103 AND PlatilacID = 2500), -1) <> 1 INSERT @Greske VALUES (N'provera – 5103: PlatilacID nije 2500');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5103 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5103: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5103 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5103: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (5103, 10212);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (5103, 10212) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
