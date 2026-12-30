-- Zavrsne ispravke 30.12.2026, A (PROMPT_zavrsne_ispravke_30.12.md, tacka 1). Menja samo semu planiranje; generisano iz stanja od 30.12.2026. u 00:10.
-- Odlazak (grupa 2) po K1: neto = roba + kontejner, tara = samo kola; bruto se ne menja. Izvor: Specification Novi Sad-Herne 89, 92, 93, 94 i 95 (aktivne teretnice).
-- Bruto je zaokruzen drugacije nego stavke: razlika do 0,007 t.
-- 3481 odlazak: za kola 33564993174-8 tare vagona nema ni u specifikaciji (UID 2607), pa je tara zbir 18 od 19 kola - kao u dokumentu.
-- 3481 dolazak, teretnica 3381: brisu se otkacena kola 35804956985-0 (stavka 83657; CIT 7, UID 2384), RB 1-18; neto po kolima iz Trainlist.xlsx (UID 2384), zbir 1.035,293 t.
-- Najava se ne dira: odlazak nije prebacen u najavu, a posao vec ima oznaku "azuriran posle prebacivanja u najavu" (provereno na kraju).
-- Rezervne kopije: planiranje.bkp_386_A_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 30.12.2026', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_386_A_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_386_A_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (3710, 4550, 5105, 7554, 3481);
IF OBJECT_ID('planiranje.bkp_386_A_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_386_A_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (3710, 4550, 5105, 7554, 3481);
IF OBJECT_ID('planiranje.bkp_386_A_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_386_A_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3710, 4550, 5105, 7554, 3481));
IF OBJECT_ID('planiranje.bkp_386_A_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_386_A_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (3710, 4550, 5105, 7554, 3481);
IF OBJECT_ID('planiranje.bkp_386_A_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_386_A_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (3710, 4550, 5105, 7554, 3481);
IF OBJECT_ID('planiranje.bkp_386_A_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_386_A_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (3710, 4550, 5105, 7554, 3481) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3710, 4550, 5105, 7554, 3481)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, UputnaID, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3710, 4550, 5105, 7554, 3481);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3710, 4550, 5105, 7554, 3481) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; oznaka najave mora biti ista
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 3710 AND ISNULL(NajavaID1, 0) = 261799 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 23:29:52') INSERT @Greske VALUES (N'3710: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 4550 AND ISNULL(NajavaID1, 0) = 261812 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 23:29:52') INSERT @Greske VALUES (N'4550: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 5105 AND ISNULL(NajavaID1, 0) = 261823 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 23:29:52') INSERT @Greske VALUES (N'5105: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 7554 AND ISNULL(NajavaID1, 0) = 261846 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 23:29:52') INSERT @Greske VALUES (N'7554: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 3481 AND ISNULL(NajavaID1, 0) = 261779 AND ISNULL(NajavaID2, 0) = 0 AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 23:29:52') INSERT @Greske VALUES (N'3481: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpJobs SET Neto2 = 972.354, Tara2 = 669.000, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3710;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3710: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3710, NULL, N'Neto2', N'724.912', N'972.354', 36931, 'ISPRAVKA', @V + N': odlazak po K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261799', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'972.354', DokumentID = 36931, Izmenjeno = SYSDATETIME() WHERE JobID = 3710 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3710, NULL, N'Tara2', N'916.444', N'669.000', 36931, 'ISPRAVKA', @V + N': odlazak po K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261799', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'669.000', DokumentID = 36931, Izmenjeno = SYSDATETIME() WHERE JobID = 3710 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto2 = 830.604, Tara2 = 633.300, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 4550;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 4550: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4550, NULL, N'Neto2', N'651.181', N'830.604', 42975, 'ISPRAVKA', @V + N': odlazak po K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261812', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'830.604', DokumentID = 42975, Izmenjeno = SYSDATETIME() WHERE JobID = 4550 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4550, NULL, N'Tara2', N'812.722', N'633.300', 42975, 'ISPRAVKA', @V + N': odlazak po K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261812', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'633.300', DokumentID = 42975, Izmenjeno = SYSDATETIME() WHERE JobID = 4550 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto2 = 572.359, Tara2 = 530.000, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 5105;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 5105: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5105, NULL, N'Neto2', N'412.170', N'572.359', 52874, 'ISPRAVKA', @V + N': odlazak po K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261823', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'572.359', DokumentID = 52874, Izmenjeno = SYSDATETIME() WHERE JobID = 5105 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5105, NULL, N'Tara2', N'690.190', N'530.000', 52874, 'ISPRAVKA', @V + N': odlazak po K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261823', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'530.000', DokumentID = 52874, Izmenjeno = SYSDATETIME() WHERE JobID = 5105 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto2 = 912.387, Tara2 = 669.900, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 7554;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 7554: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (7554, NULL, N'Neto2', N'681.425', N'912.387', 56848, 'ISPRAVKA', @V + N': odlazak po K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261846', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'912.387', DokumentID = 56848, Izmenjeno = SYSDATETIME() WHERE JobID = 7554 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (7554, NULL, N'Tara2', N'900.864', N'669.900', 56848, 'ISPRAVKA', @V + N': odlazak po K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261846', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'669.900', DokumentID = 56848, Izmenjeno = SYSDATETIME() WHERE JobID = 7554 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto2 = 840.421, Tara2 = 631.900, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3481;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3481: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3481, NULL, N'Neto2', N'593.820', N'840.421', 24787, 'ISPRAVKA', @V + N': odlazak po K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261779', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'840.421', DokumentID = 24787, Izmenjeno = SYSDATETIME() WHERE JobID = 3481 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3481, NULL, N'Tara2', N'878.494', N'631.900', 24787, 'ISPRAVKA', @V + N': odlazak po K1: neto = roba + kontejner, tara = samo kola; azuriran posle prebacivanja u najavu 261779', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'631.900', DokumentID = 24787, Izmenjeno = SYSDATETIME() WHERE JobID = 3481 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
-- ---- 3481 dolazak: otkacena kola i neto po kolima
DELETE FROM planiranje.tmpTeretnicaStavke WHERE ID = 83657 AND BrojTeretnice = 3381 AND BrojKola = N'35804956985-0' AND Otkacena = 1;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'otkacena kola 3381: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE s SET RB = x.RB, Neto = x.Neto
FROM planiranje.tmpTeretnicaStavke s JOIN (VALUES
  (N'33854956071-6', 1, 58.000),
  (N'33854992334-4', 2, 59.360),
  (N'35804956289-7', 3, 56.478),
  (N'35804956414-1', 4, 62.675),
  (N'35804956366-3', 5, 47.568),
  (N'35804956994-2', 6, 62.207),
  (N'33564993209-2', 7, 59.305),
  (N'35804956459-6', 8, 56.841),
  (N'33564993221-7', 9, 59.160),
  (N'33524956318-0', 10, 60.816),
  (N'33854992153-8', 11, 62.210),
  (N'35804956842-3', 12, 53.475),
  (N'33854992229-6', 13, 57.137),
  (N'35804956964-5', 14, 42.021),
  (N'35804956963-7', 15, 57.805),
  (N'35804956526-2', 16, 58.080),
  (N'35804956919-9', 17, 61.375),
  (N'33854992716-2', 18, 60.780)) x(BrojKola, RB, Neto) ON x.BrojKola = s.BrojKola
WHERE s.BrojTeretnice = 3381;
SET @n = @@ROWCOUNT; IF @n <> 18 INSERT @Greske VALUES (N'stavke 3381: ' + CONVERT(nvarchar(10), @n) + N' umesto 18');
UPDATE planiranje.tmpTeretnica SET Izmenjeno = SYSDATETIME() WHERE ID = 3381;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3481, 3381, N'Stavke', N'19', N'18', 23182, 'ISPRAVKA', @V + N': otkacena kola 35804956985-0 skinuta (CIT 7, UID 2384); neto po kolima iz Trainlist.xlsx', SYSDATETIME(), 'Agent');

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID = 5753 AND JobID = 3710 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: teretnica 5753 nije aktivna');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3710 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5753 AND RB BETWEEN 1 AND 19), -1) <> 19 INSERT @Greske VALUES (N'provera – 5753: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5753), -1) <> 19 INSERT @Greske VALUES (N'provera – 5753: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5753), -1) <> 19 INSERT @Greske VALUES (N'provera – 5753: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5753), -1) <> 972.354 INSERT @Greske VALUES (N'provera – 5753: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5753), -1) <> 669.0 INSERT @Greske VALUES (N'provera – 5753: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Neto2 = 972.354), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Neto2 nije 972.354');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Tara2 = 669.0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Tara2 nije 669.0');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto2 = 1641.356), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: Bruto2 nije 1641.356');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND NajavaID1 = 261799), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: NajavaID1 nije 261799');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3710: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3710: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3710 AND IzmenjenoPosleNajave1 IS NOT NULL), -1) <> 1 INSERT @Greske VALUES (N'provera – 3710: nema oznaku posle najave');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID = 6627 AND JobID = 4550 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: teretnica 6627 nije aktivna');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 4550 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6627 AND RB BETWEEN 1 AND 18), -1) <> 18 INSERT @Greske VALUES (N'provera – 6627: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6627), -1) <> 18 INSERT @Greske VALUES (N'provera – 6627: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6627), -1) <> 18 INSERT @Greske VALUES (N'provera – 6627: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6627), -1) <> 830.604 INSERT @Greske VALUES (N'provera – 6627: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6627), -1) <> 633.3 INSERT @Greske VALUES (N'provera – 6627: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Neto2 = 830.604), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Neto2 nije 830.604');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Tara2 = 633.3), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Tara2 nije 633.3');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto2 = 1463.903), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: Bruto2 nije 1463.903');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND NajavaID1 = 261812), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: NajavaID1 nije 261812');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 4550: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 4550: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4550 AND IzmenjenoPosleNajave1 IS NOT NULL), -1) <> 1 INSERT @Greske VALUES (N'provera – 4550: nema oznaku posle najave');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID = 8683 AND JobID = 5105 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: teretnica 8683 nije aktivna');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5105 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8683 AND RB BETWEEN 1 AND 15), -1) <> 15 INSERT @Greske VALUES (N'provera – 8683: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8683), -1) <> 15 INSERT @Greske VALUES (N'provera – 8683: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8683), -1) <> 15 INSERT @Greske VALUES (N'provera – 8683: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8683), -1) <> 572.359 INSERT @Greske VALUES (N'provera – 8683: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8683), -1) <> 530.0 INSERT @Greske VALUES (N'provera – 8683: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Neto2 = 572.359), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Neto2 nije 572.359');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Tara2 = 530.0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Tara2 nije 530.0');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto2 = 1102.36), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: Bruto2 nije 1102.36');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND NajavaID1 = 261823), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: NajavaID1 nije 261823');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 5105: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 5105: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5105 AND IzmenjenoPosleNajave1 IS NOT NULL), -1) <> 1 INSERT @Greske VALUES (N'provera – 5105: nema oznaku posle najave');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID = 9481 AND JobID = 7554 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: teretnica 9481 nije aktivna');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 7554 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9481 AND RB BETWEEN 1 AND 19), -1) <> 19 INSERT @Greske VALUES (N'provera – 9481: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9481), -1) <> 19 INSERT @Greske VALUES (N'provera – 9481: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9481), -1) <> 19 INSERT @Greske VALUES (N'provera – 9481: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9481), -1) <> 912.387 INSERT @Greske VALUES (N'provera – 9481: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9481), -1) <> 669.9 INSERT @Greske VALUES (N'provera – 9481: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Neto2 = 912.387), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Neto2 nije 912.387');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Tara2 = 669.9), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Tara2 nije 669.9');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto2 = 1582.289), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: Bruto2 nije 1582.289');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND NajavaID1 = 261846), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: NajavaID1 nije 261846');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 7554: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 7554: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7554 AND IzmenjenoPosleNajave1 IS NOT NULL), -1) <> 1 INSERT @Greske VALUES (N'provera – 7554: nema oznaku posle najave');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID = 3615 AND JobID = 3481 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: teretnica 3615 nije aktivna');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3481 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3615 AND RB BETWEEN 1 AND 19), -1) <> 19 INSERT @Greske VALUES (N'provera – 3615: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3615), -1) <> 19 INSERT @Greske VALUES (N'provera – 3615: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3615), -1) <> 19 INSERT @Greske VALUES (N'provera – 3615: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3615), -1) <> 840.421 INSERT @Greske VALUES (N'provera – 3615: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3615), -1) <> 631.9 INSERT @Greske VALUES (N'provera – 3615: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Neto2 = 840.421), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: Neto2 nije 840.421');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Tara2 = 631.9), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: Tara2 nije 631.9');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Bruto2 = 1472.314), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: Bruto2 nije 1472.314');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND NajavaID1 = 261779), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: NajavaID1 nije 261779');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3481: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3481: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND IzmenjenoPosleNajave1 IS NOT NULL), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: nema oznaku posle najave');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID = 3381 AND JobID = 3481 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: teretnica 3381 nije aktivna');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3481 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3381 AND RB BETWEEN 1 AND 18), -1) <> 18 INSERT @Greske VALUES (N'provera – 3381: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3381), -1) <> 18 INSERT @Greske VALUES (N'provera – 3381: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3381), -1) <> 18 INSERT @Greske VALUES (N'provera – 3381: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3381), -1) <> 1035.293 INSERT @Greske VALUES (N'provera – 3381: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3381), -1) <> 633.1 INSERT @Greske VALUES (N'provera – 3381: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3381), -1) <> 615.6 INSERT @Greske VALUES (N'provera – 3381: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND BrojKola1 = 18), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: BrojKola1 nije 18');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Neto1 = 1035.293), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: Neto1 nije 1035.293');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Tara1 = 633.1), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: Tara1 nije 633.1');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Bruto1 = 1668.393), -1) <> 1 INSERT @Greske VALUES (N'provera – 3481: Bruto1 nije 1668.393');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3481: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3481 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3481: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, UputnaID, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3710, 4550, 5105, 7554, 3481);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3710, 4550, 5105, 7554, 3481) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
