-- Ispravka 3.8.4, E (PROMPT_v3.8.4, odeljak S). Menja samo semu planiranje; generisano iz stanja od 28.12.2026.
-- Odluka 28.12. (K1): "neto je tezina kontejnera + masa robe" - tara posla su samo kola, bruto se ne menja; vrednosti su zbir stavki aktivne teretnice.
-- Rezervne kopije: planiranje.bkp_384_E_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.4', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_384_E_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_384_E_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (8647, 8910, 10191);
IF OBJECT_ID('planiranje.bkp_384_E_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_384_E_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (8647, 8910, 10191);
IF OBJECT_ID('planiranje.bkp_384_E_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_384_E_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (8647, 8910, 10191));
IF OBJECT_ID('planiranje.bkp_384_E_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_384_E_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (8647, 8910, 10191);
IF OBJECT_ID('planiranje.bkp_384_E_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_384_E_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (8647, 8910, 10191);
IF OBJECT_ID('planiranje.bkp_384_E_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_384_E_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (8647, 8910, 10191) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (8647, 8910, 10191)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (8647, 8910, 10191);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (8647, 8910, 10191) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 8647 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-25 07:37:12') INSERT @Greske VALUES (N'8647: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 8910 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-26 12:53:13') INSERT @Greske VALUES (N'8910: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10191 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-26 13:21:23') INSERT @Greske VALUES (N'10191: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpJobs SET Neto1 = 1043.500, Tara1 = 667.600, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8647;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 8647: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8647, NULL, N'Neto1', N'797.461', N'1043.500', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 8679)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1043.500', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 8647 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8647, NULL, N'Tara1', N'913.639', N'667.600', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 8679)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'667.600', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 8647 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto1 = 838.790, Tara1 = 669.200, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8910;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 8910: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8910, NULL, N'Neto1', N'624.779', N'838.790', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 8927)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'838.790', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 8910 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8910, NULL, N'Tara1', N'883.211', N'669.200', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 8927)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'669.200', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 8910 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto2 = 688.258, Tara2 = 562.900, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10191;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 10191: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10191, NULL, N'Neto2', N'479.014', N'688.258', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 10325)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'688.258', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 10191 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10191, NULL, N'Tara2', N'772.144', N'562.900', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 10325)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'562.900', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 10191 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8647 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 8647: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8679 AND RB BETWEEN 1 AND 19), -1) <> 19 INSERT @Greske VALUES (N'provera – 8679: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8679), -1) <> 19 INSERT @Greske VALUES (N'provera – 8679: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8679), -1) <> 19 INSERT @Greske VALUES (N'provera – 8679: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8647 AND Neto1 = 1043.5), -1) <> 1 INSERT @Greske VALUES (N'provera – 8647: Neto1 nije 1043.5');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8647 AND Tara1 = 667.6), -1) <> 1 INSERT @Greske VALUES (N'provera – 8647: Tara1 nije 667.6');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8647 AND Bruto1 = 1711.1), -1) <> 1 INSERT @Greske VALUES (N'provera – 8647: Bruto1 nije 1711.1');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8647 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8647: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8647 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8647: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8910 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 8910: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8927 AND RB BETWEEN 1 AND 19), -1) <> 19 INSERT @Greske VALUES (N'provera – 8927: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8927), -1) <> 19 INSERT @Greske VALUES (N'provera – 8927: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8927), -1) <> 19 INSERT @Greske VALUES (N'provera – 8927: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8910 AND Neto1 = 838.79), -1) <> 1 INSERT @Greske VALUES (N'provera – 8910: Neto1 nije 838.79');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8910 AND Tara1 = 669.2), -1) <> 1 INSERT @Greske VALUES (N'provera – 8910: Tara1 nije 669.2');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8910 AND Bruto1 = 1507.99), -1) <> 1 INSERT @Greske VALUES (N'provera – 8910: Bruto1 nije 1507.99');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8910 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8910: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8910 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8910: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 10191 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 10191: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10325 AND RB BETWEEN 1 AND 16), -1) <> 16 INSERT @Greske VALUES (N'provera – 10325: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10325), -1) <> 16 INSERT @Greske VALUES (N'provera – 10325: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10325), -1) <> 16 INSERT @Greske VALUES (N'provera – 10325: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10191 AND Neto2 = 688.258), -1) <> 1 INSERT @Greske VALUES (N'provera – 10191: Neto2 nije 688.258');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10191 AND Tara2 = 562.9), -1) <> 1 INSERT @Greske VALUES (N'provera – 10191: Tara2 nije 562.9');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10191 AND Bruto2 = 1251.158), -1) <> 1 INSERT @Greske VALUES (N'provera – 10191: Bruto2 nije 1251.158');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10191 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10191: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10191 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10191: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (8647, 8910, 10191);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (8647, 8910, 10191) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
