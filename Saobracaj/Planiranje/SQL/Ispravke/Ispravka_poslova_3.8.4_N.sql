-- Ispravka 3.8.4, N (PROMPT_v3.8.4, odeljak S). Menja samo semu planiranje; generisano iz stanja od 28.12.2026.
-- Odluka 28.12. (K1): "neto je tezina kontejnera + masa robe" - tara posla su samo kola, bruto se ne menja; vrednosti su zbir stavki aktivne teretnice.
-- POSLOVI IMAJU NAJAVU: agent i skripte ih ne menjaju bez odluke korisnika - samo proba.
-- Rezervne kopije: planiranje.bkp_384_N_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.4', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_384_N_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_384_N_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (3481, 3710, 4550, 5105, 7554, 10202);
IF OBJECT_ID('planiranje.bkp_384_N_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_384_N_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (3481, 3710, 4550, 5105, 7554, 10202);
IF OBJECT_ID('planiranje.bkp_384_N_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_384_N_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3481, 3710, 4550, 5105, 7554, 10202));
IF OBJECT_ID('planiranje.bkp_384_N_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_384_N_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (3481, 3710, 4550, 5105, 7554, 10202);
IF OBJECT_ID('planiranje.bkp_384_N_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_384_N_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (3481, 3710, 4550, 5105, 7554, 10202);
IF OBJECT_ID('planiranje.bkp_384_N_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_384_N_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (3481, 3710, 4550, 5105, 7554, 10202) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3481, 3710, 4550, 5105, 7554, 10202)));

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

UPDATE planiranje.tmpJobs SET Neto1 = 858.614, Tara1 = 633.500, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3710;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3710: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3710, NULL, N'Neto1', N'639.771', N'858.614', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 3628)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'858.614', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3710 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3710, NULL, N'Tara1', N'852.343', N'633.500', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 3628)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'633.500', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3710 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto2 = 972.356, Tara2 = 669.000, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3710;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3710: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3710, NULL, N'Neto2', N'724.912', N'972.356', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 5753)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'972.356', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3710 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3710, NULL, N'Tara2', N'916.444', N'669.000', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 5753)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'669.000', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3710 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto1 = 902.100, Tara1 = 634.300, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 4550;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 4550: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4550, NULL, N'Neto1', N'668.359', N'902.100', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 4522)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'902.100', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 4550 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4550, NULL, N'Tara1', N'868.041', N'634.300', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 4522)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'634.300', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 4550 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto2 = 830.603, Tara2 = 633.300, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 4550;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 4550: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4550, NULL, N'Neto2', N'651.181', N'830.603', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 6627)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'830.603', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 4550 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4550, NULL, N'Tara2', N'812.722', N'633.300', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 6627)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'633.300', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 4550 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto1 = 1070.700, Tara1 = 669.500, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 5105;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 5105: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5105, NULL, N'Neto1', N'814.887', N'1070.700', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 5094)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1070.700', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 5105 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5105, NULL, N'Tara1', N'925.313', N'669.500', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 5094)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'669.500', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 5105 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto2 = 572.360, Tara2 = 530.000, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 5105;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 5105: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5105, NULL, N'Neto2', N'412.170', N'572.360', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 8683)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'572.360', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 5105 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5105, NULL, N'Tara2', N'690.190', N'530.000', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 8683)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'530.000', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 5105 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto1 = 920.400, Tara1 = 670.100, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 7554;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 7554: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (7554, NULL, N'Neto1', N'674.422', N'920.400', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 7508)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'920.400', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 7554 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (7554, NULL, N'Tara1', N'916.078', N'670.100', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 7508)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'670.100', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 7554 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto2 = 912.389, Tara2 = 669.900, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 7554;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 7554: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (7554, NULL, N'Neto2', N'681.425', N'912.389', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 9481)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'912.389', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 7554 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (7554, NULL, N'Tara2', N'900.864', N'669.900', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 9481)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'669.900', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 7554 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto1 = 893.900, Tara1 = 668.100, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10202;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 10202: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10202, NULL, N'Neto1', N'630.071', N'893.900', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 10332)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'893.900', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 10202 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10202, NULL, N'Tara1', N'931.929', N'668.100', NULL, 'ISPRAVKA', @V + N': K1: neto = roba + kontejner, tara = samo kola (zbir teretnice 10332)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'668.100', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 10202 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3710 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3628 AND RB BETWEEN 1 AND 18), -1) <> 18 INSERT @Greske VALUES (N'provera – 3628: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3628), -1) <> 18 INSERT @Greske VALUES (N'provera – 3628: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3628), -1) <> 18 INSERT @Greske VALUES (N'provera – 3628: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Neto1 = 858.614), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Neto1 nije 858.614');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Tara1 = 633.5), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Tara1 nije 633.5');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto1 = 1492.114), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Bruto1 nije 1492.114');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3710: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3710: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3710 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5753 AND RB BETWEEN 1 AND 19), -1) <> 19 INSERT @Greske VALUES (N'provera – 5753: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5753), -1) <> 19 INSERT @Greske VALUES (N'provera – 5753: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5753), -1) <> 19 INSERT @Greske VALUES (N'provera – 5753: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Neto2 = 972.356), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Neto2 nije 972.356');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Tara2 = 669.0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Tara2 nije 669.0');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto2 = 1641.356), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Bruto2 nije 1641.356');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3710: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3710: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 4550 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4522 AND RB BETWEEN 1 AND 18), -1) <> 18 INSERT @Greske VALUES (N'provera – 4522: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4522), -1) <> 18 INSERT @Greske VALUES (N'provera – 4522: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4522), -1) <> 18 INSERT @Greske VALUES (N'provera – 4522: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Neto1 = 902.1), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Neto1 nije 902.1');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Tara1 = 634.3), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Tara1 nije 634.3');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto1 = 1536.4), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Bruto1 nije 1536.4');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 4550: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 4550: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 4550 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6627 AND RB BETWEEN 1 AND 18), -1) <> 18 INSERT @Greske VALUES (N'provera – 6627: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6627), -1) <> 18 INSERT @Greske VALUES (N'provera – 6627: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6627), -1) <> 18 INSERT @Greske VALUES (N'provera – 6627: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Neto2 = 830.603), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Neto2 nije 830.603');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Tara2 = 633.3), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Tara2 nije 633.3');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto2 = 1463.903), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Bruto2 nije 1463.903');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 4550: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 4550: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5105 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5094 AND RB BETWEEN 1 AND 19), -1) <> 19 INSERT @Greske VALUES (N'provera – 5094: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5094), -1) <> 19 INSERT @Greske VALUES (N'provera – 5094: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5094), -1) <> 19 INSERT @Greske VALUES (N'provera – 5094: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Neto1 = 1070.7), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Neto1 nije 1070.7');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Tara1 = 669.5), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Tara1 nije 669.5');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto1 = 1740.2), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Bruto1 nije 1740.2');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5105: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5105: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5105 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8683 AND RB BETWEEN 1 AND 15), -1) <> 15 INSERT @Greske VALUES (N'provera – 8683: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8683), -1) <> 15 INSERT @Greske VALUES (N'provera – 8683: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8683), -1) <> 15 INSERT @Greske VALUES (N'provera – 8683: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Neto2 = 572.36), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Neto2 nije 572.36');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Tara2 = 530.0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Tara2 nije 530.0');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto2 = 1102.36), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Bruto2 nije 1102.36');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5105: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5105: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 7554 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7508 AND RB BETWEEN 1 AND 19), -1) <> 19 INSERT @Greske VALUES (N'provera – 7508: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7508), -1) <> 19 INSERT @Greske VALUES (N'provera – 7508: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7508), -1) <> 19 INSERT @Greske VALUES (N'provera – 7508: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Neto1 = 920.4), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Neto1 nije 920.4');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Tara1 = 670.1), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Tara1 nije 670.1');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto1 = 1590.5), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Bruto1 nije 1590.5');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 7554: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 7554: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 7554 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9481 AND RB BETWEEN 1 AND 19), -1) <> 19 INSERT @Greske VALUES (N'provera – 9481: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9481), -1) <> 19 INSERT @Greske VALUES (N'provera – 9481: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9481), -1) <> 19 INSERT @Greske VALUES (N'provera – 9481: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Neto2 = 912.389), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Neto2 nije 912.389');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Tara2 = 669.9), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Tara2 nije 669.9');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto2 = 1582.289), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Bruto2 nije 1582.289');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 7554: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 7554: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 10202 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 10202: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10332 AND RB BETWEEN 1 AND 19), -1) <> 19 INSERT @Greske VALUES (N'provera – 10332: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10332), -1) <> 19 INSERT @Greske VALUES (N'provera – 10332: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10332), -1) <> 19 INSERT @Greske VALUES (N'provera – 10332: poslednji RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND Neto1 = 893.9), -1) <> 1 INSERT @Greske VALUES (N'provera – 10202: Neto1 nije 893.9');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND Tara1 = 668.1), -1) <> 1 INSERT @Greske VALUES (N'provera – 10202: Tara1 nije 668.1');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND Bruto1 = 1562.0), -1) <> 1 INSERT @Greske VALUES (N'provera – 10202: Bruto1 nije 1562.0');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10202: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10202 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10202: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3481, 3710, 4550, 5105, 7554, 10202);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3481, 3710, 4550, 5105, 7554, 10202) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
