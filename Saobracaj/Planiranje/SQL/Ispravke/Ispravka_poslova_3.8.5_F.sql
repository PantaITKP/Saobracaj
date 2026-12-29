-- Ispravka 3.8.5, F (PROMPT_v3.8.5, odeljak S). Menja samo semu planiranje; generisano iz stanja od 29.12.2026.
-- Odluka 28.12. (K1): neto = roba + kontejner, tara = samo kola; bruto isti. Poslovi su u najavi: menja se samo tmpJobs uz oznaku "azuriran posle prebacivanja u najavu"; dbo.Najava se ne dira.
-- 3481: 18 kola - 35804956985-0 su otkacena po CIT 7 (UID 2384, box 25 = 1.035,293 t).
-- Rezervne kopije: planiranje.bkp_385_F_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.5', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_385_F_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_385_F_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (3481, 3710, 4550, 5105, 7554, 10202);
IF OBJECT_ID('planiranje.bkp_385_F_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_385_F_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (3481, 3710, 4550, 5105, 7554, 10202);
IF OBJECT_ID('planiranje.bkp_385_F_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_385_F_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3481, 3710, 4550, 5105, 7554, 10202));
IF OBJECT_ID('planiranje.bkp_385_F_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_385_F_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (3481, 3710, 4550, 5105, 7554, 10202);
IF OBJECT_ID('planiranje.bkp_385_F_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_385_F_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (3481, 3710, 4550, 5105, 7554, 10202);
IF OBJECT_ID('planiranje.bkp_385_F_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_385_F_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (3481, 3710, 4550, 5105, 7554, 10202) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3481, 3710, 4550, 5105, 7554, 10202)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3481, 3710, 4550, 5105, 7554, 10202);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3481, 3710, 4550, 5105, 7554, 10202) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 3481 AND ISNULL(NajavaID1, 0) = 261779 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-16 20:51:20') INSERT @Greske VALUES (N'3481: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 3710 AND ISNULL(NajavaID1, 0) = 261799 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-15 21:37:05') INSERT @Greske VALUES (N'3710: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 4550 AND ISNULL(NajavaID1, 0) = 261812 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-17 13:39:07') INSERT @Greske VALUES (N'4550: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 5105 AND ISNULL(NajavaID1, 0) = 261823 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-19 12:47:24') INSERT @Greske VALUES (N'5105: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 7554 AND ISNULL(NajavaID1, 0) = 261846 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-24 15:53:26') INSERT @Greske VALUES (N'7554: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10202 AND ISNULL(NajavaID1, 0) = 261889 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-28 21:48:05') INSERT @Greske VALUES (N'10202: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpJobs SET Neto1 = 1035.293, Tara1 = 633.100, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3481;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3481: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3481, NULL, N'Neto1', N'801.784', N'1035.293', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261779', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1035.293', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3481 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3481, NULL, N'Tara1', N'866.609', N'633.100', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261779', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'633.100', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3481 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET IzmenjenoPosleNajave1 = SYSDATETIME() WHERE ID = 3481;
UPDATE planiranje.tmpJobs SET Neto1 = 858.614, Tara1 = 633.500, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3710;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3710: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3710, NULL, N'Neto1', N'639.771', N'858.614', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261799', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'858.614', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3710 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3710, NULL, N'Tara1', N'852.343', N'633.500', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261799', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'633.500', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3710 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET IzmenjenoPosleNajave1 = SYSDATETIME() WHERE ID = 3710;
UPDATE planiranje.tmpJobs SET Neto1 = 902.100, Tara1 = 634.300, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 4550;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 4550: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4550, NULL, N'Neto1', N'668.359', N'902.100', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261812', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'902.100', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 4550 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4550, NULL, N'Tara1', N'868.041', N'634.300', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261812', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'634.300', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 4550 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET IzmenjenoPosleNajave1 = SYSDATETIME() WHERE ID = 4550;
UPDATE planiranje.tmpJobs SET Neto1 = 1070.700, Tara1 = 669.500, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 5105;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 5105: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5105, NULL, N'Neto1', N'814.887', N'1070.700', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261823', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1070.700', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 5105 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5105, NULL, N'Tara1', N'925.313', N'669.500', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261823', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'669.500', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 5105 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET IzmenjenoPosleNajave1 = SYSDATETIME() WHERE ID = 5105;
UPDATE planiranje.tmpJobs SET Neto1 = 920.400, Tara1 = 670.100, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 7554;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 7554: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (7554, NULL, N'Neto1', N'674.422', N'920.400', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261846', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'920.400', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 7554 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (7554, NULL, N'Tara1', N'916.078', N'670.100', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261846', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'670.100', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 7554 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET IzmenjenoPosleNajave1 = SYSDATETIME() WHERE ID = 7554;
UPDATE planiranje.tmpJobs SET Neto1 = 893.900, Tara1 = 668.100, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10202;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 10202: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10202, NULL, N'Neto1', N'630.071', N'893.900', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261889', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'893.900', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 10202 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10202, NULL, N'Tara1', N'931.929', N'668.100', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261889', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'668.100', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 10202 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET IzmenjenoPosleNajave1 = SYSDATETIME() WHERE ID = 10202;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Neto1 = 1035.293), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: Neto1 nije 1035.293');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Tara1 = 633.1), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: Tara1 nije 633.1');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Bruto1 = 1668.393), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: Bruto1 nije 1668.393');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND NajavaID1 = 261779), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: NajavaID1 nije 261779');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3481: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3481: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Neto1 = 858.614), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Neto1 nije 858.614');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Tara1 = 633.5), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Tara1 nije 633.5');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto1 = 1492.114), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Bruto1 nije 1492.114');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND NajavaID1 = 261799), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: NajavaID1 nije 261799');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3710: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3710: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Neto1 = 902.1), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Neto1 nije 902.1');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Tara1 = 634.3), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Tara1 nije 634.3');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto1 = 1536.4), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Bruto1 nije 1536.4');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND NajavaID1 = 261812), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: NajavaID1 nije 261812');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 4550: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 4550: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Neto1 = 1070.7), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Neto1 nije 1070.7');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Tara1 = 669.5), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Tara1 nije 669.5');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto1 = 1740.2), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Bruto1 nije 1740.2');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND NajavaID1 = 261823), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: NajavaID1 nije 261823');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5105: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5105: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Neto1 = 920.4), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Neto1 nije 920.4');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Tara1 = 670.1), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Tara1 nije 670.1');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto1 = 1590.5), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Bruto1 nije 1590.5');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND NajavaID1 = 261846), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: NajavaID1 nije 261846');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 7554: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 7554: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND Neto1 = 893.9), -1) <> 1 INSERT @Greske VALUES (N'provera – 10202: Neto1 nije 893.9');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND Tara1 = 668.1), -1) <> 1 INSERT @Greske VALUES (N'provera – 10202: Tara1 nije 668.1');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND Bruto1 = 1562.0), -1) <> 1 INSERT @Greske VALUES (N'provera – 10202: Bruto1 nije 1562.0');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND NajavaID1 = 261889), -1) <> 1 INSERT @Greske VALUES (N'provera – 10202: NajavaID1 nije 261889');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10202: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10202: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3481, 3710, 4550, 5105, 7554, 10202);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3481, 3710, 4550, 5105, 7554, 10202) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
