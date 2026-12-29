-- Ispravka 3.8.4, A (PROMPT_v3.8.4, odeljak S). Menja samo semu planiranje; generisano iz stanja od 28.12.2026.
-- 5813. Grupa 1 (dolazak Kutina gr. - Subotica): teretnica 5748, 24 kola, UID 3603 (Doc raf Euro Gas 1/2) - bila je oznacena kao zamenjena jer je obrazac za OM (UID 5318, 4794.xlsx) uzet kao novi spisak.
-- Grupa 2 (odlazak Subotica - Zahony): teretnica 9797, 24 kola redom K200 (UID 5187): neto 588,550, tara 773,400, bruto 1.361,950 t.
-- 10324 (OM obrazac, bez tare) je odlazak i ostaje samo kao zamenjena teretnica grupe 2. NHM1 = propilen 290122.
-- Rezervne kopije: planiranje.bkp_384_A_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.4', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_384_A_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_384_A_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (5813);
IF OBJECT_ID('planiranje.bkp_384_A_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_384_A_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (5813);
IF OBJECT_ID('planiranje.bkp_384_A_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_384_A_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (5813));
IF OBJECT_ID('planiranje.bkp_384_A_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_384_A_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (5813);
IF OBJECT_ID('planiranje.bkp_384_A_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_384_A_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (5813);
IF OBJECT_ID('planiranje.bkp_384_A_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_384_A_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (5813) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (5813)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (5813);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (5813) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 5813 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-26 11:10:12') INSERT @Greske VALUES (N'5813: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpTeretnica SET Zamenjena = 0, ZamenjenaTeretnicaID = NULL, Izmenjeno = SYSDATETIME() WHERE ID = 5748;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 5748: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, 5748, N'Zamenjena', N'1', N'0', 36893, 'ISPRAVKA', @V + N': teretnica dolaska vracena (24 kola, UID 3603)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 0, ZamenjenaTeretnicaID = NULL, Grupa = 2, Izmenjeno = SYSDATETIME() WHERE ID = 9797;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9797: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, 9797, N'Zamenjena', N'1', N'0', 58275, 'ISPRAVKA', @V + N': teretnica odlaska vracena (24 kola redom K200, UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Grupa = 2, Izmenjeno = SYSDATETIME() WHERE ID = 10324;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 10324: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 9797, Izmenjeno = SYSDATETIME() WHERE ID = 10324;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 10324 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 9797 WHERE TeretnicaID = 10324;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, 10324, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': OM obrazac odlaska (UID 5318) nije nov spisak', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpDokument SET TeretnicaID = 5748 WHERE JobID = 5813 AND ID IN (36893, 36894, 42957, 42964, 42969, 49256, 49257);
UPDATE planiranje.tmpJobs SET NHM1 = 16202, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 5813;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 5813: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'NHM1', N'15806', N'16202', 36893, 'ISPRAVKA', @V + N': dolazak UID 3603, odlazak K200 UID 5187', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'16202', DokumentID = 36893, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'NHM1' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5813 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748 AND RB BETWEEN 1 AND 24), -1) <> 24 INSERT @Greske VALUES (N'provera – 5748: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748), -1) <> 24 INSERT @Greske VALUES (N'provera – 5748: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748), -1) <> 24 INSERT @Greske VALUES (N'provera – 5748: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748), -1) <> 999.05 INSERT @Greske VALUES (N'provera – 5748: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748), -1) <> 773.4 INSERT @Greske VALUES (N'provera – 5748: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5813 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797 AND RB BETWEEN 1 AND 24), -1) <> 24 INSERT @Greske VALUES (N'provera – 9797: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797), -1) <> 24 INSERT @Greske VALUES (N'provera – 9797: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797), -1) <> 24 INSERT @Greske VALUES (N'provera – 9797: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797), -1) <> 588.55 INSERT @Greske VALUES (N'provera – 9797: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797), -1) <> 773.4 INSERT @Greske VALUES (N'provera – 9797: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797), -1) <> 408.5 INSERT @Greske VALUES (N'provera – 9797: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND NHM1 = 16202), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: NHM1 nije 16202');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND BrojKola1 = 24), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: BrojKola1 nije 24');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND Bruto1 = 1772.45), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: Bruto1 nije 1772.45');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND BrojKola2 = 24), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: BrojKola2 nije 24');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND Bruto2 = 1361.95), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: Bruto2 nije 1361.95');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5813: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5813: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (5813);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (5813) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
