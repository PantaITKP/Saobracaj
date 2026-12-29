-- Ispravka 3.8.5, E (PROMPT_v3.8.5, odeljak S). Menja samo semu planiranje; generisano iz stanja od 29.12.2026.
-- RIDBroj1/2 = svi razliciti RID brojevi pravca, razdvojeni sa ";" (odluka 29.12.). Dokaz: 3698 UID 2614 (po kolima vec upisano); 5813 stavke obe grupe; 7284 UID 4025; 2298 zahtev UID 1591 i GG055/GG057.xls (UID 1631); 1865 stavke obe grupe.
-- Rezervne kopije: planiranje.bkp_385_E_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.5', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_385_E_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_385_E_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (3698, 5813, 7284, 2298, 1865);
IF OBJECT_ID('planiranje.bkp_385_E_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_385_E_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (3698, 5813, 7284, 2298, 1865);
IF OBJECT_ID('planiranje.bkp_385_E_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_385_E_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3698, 5813, 7284, 2298, 1865));
IF OBJECT_ID('planiranje.bkp_385_E_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_385_E_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (3698, 5813, 7284, 2298, 1865);
IF OBJECT_ID('planiranje.bkp_385_E_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_385_E_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (3698, 5813, 7284, 2298, 1865);
IF OBJECT_ID('planiranje.bkp_385_E_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_385_E_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (3698, 5813, 7284, 2298, 1865) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3698, 5813, 7284, 2298, 1865)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3698, 5813, 7284, 2298, 1865);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3698, 5813, 7284, 2298, 1865) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 3698 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 00:30:26') INSERT @Greske VALUES (N'3698: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 5813 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 00:30:24') INSERT @Greske VALUES (N'5813: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 7284 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 00:30:26') INSERT @Greske VALUES (N'7284: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 2298 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-09 00:10:03') INSERT @Greske VALUES (N'2298: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 1865 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 00:30:26') INSERT @Greske VALUES (N'1865: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpJobs SET RIDBroj1 = N'85/2031;80/1824;80/1789', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3698;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3698: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3698, NULL, N'RIDBroj1', N'85/2031', N'85/2031;80/1824;80/1789', NULL, 'ISPRAVKA', @V + N': svi razliciti RID brojevi pravca (odluka 29.12.)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'85/2031;80/1824;80/1789', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3698 AND Kolona = N'RIDBroj1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET RIDBroj1 = N'23/1077;23/1965', RIDBroj2 = N'23/1077;23/1965', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 5813;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 5813: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'RIDBroj1', N'23/1077, 23/1965', N'23/1077;23/1965', NULL, 'ISPRAVKA', @V + N': svi razliciti RID brojevi pravca (odluka 29.12.)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'23/1077;23/1965', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'RIDBroj1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'RIDBroj2', N'23/1077, 23/1965', N'23/1077;23/1965', NULL, 'ISPRAVKA', @V + N': svi razliciti RID brojevi pravca (odluka 29.12.)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'23/1077;23/1965', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'RIDBroj2' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET RIDBroj1 = N'80/1824;80/1789;85/2031;80/1791', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 7284;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 7284: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (7284, NULL, N'RIDBroj1', N'80/1824, 80/1789, 85/2031, 80/1791', N'80/1824;80/1789;85/2031;80/1791', NULL, 'ISPRAVKA', @V + N': svi razliciti RID brojevi pravca (odluka 29.12.)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'80/1824;80/1789;85/2031;80/1791', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 7284 AND Kolona = N'RIDBroj1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET RIDBroj1 = N'80/1824;80/1789;85/2031', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 2298;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 2298: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (2298, NULL, N'RIDBroj1', N'1824 (+1)', N'80/1824;80/1789;85/2031', NULL, 'ISPRAVKA', @V + N': svi razliciti RID brojevi pravca (odluka 29.12.)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'80/1824;80/1789;85/2031', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 2298 AND Kolona = N'RIDBroj1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET RIDBroj1 = N'80/1789;85/2031;80/1824;80/1791', RIDBroj2 = N'80/1789;85/2031;80/1824;80/1791', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 1865;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 1865: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (1865, NULL, N'RIDBroj1', NULL, N'80/1789;85/2031;80/1824;80/1791', NULL, 'ISPRAVKA', @V + N': svi razliciti RID brojevi pravca (odluka 29.12.)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'80/1789;85/2031;80/1824;80/1791', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 1865 AND Kolona = N'RIDBroj1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (1865, NULL, N'RIDBroj2', NULL, N'80/1789;85/2031;80/1824;80/1791', NULL, 'ISPRAVKA', @V + N': svi razliciti RID brojevi pravca (odluka 29.12.)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'80/1789;85/2031;80/1824;80/1791', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 1865 AND Kolona = N'RIDBroj2' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3698 AND RIDBroj1 = N'85/2031;80/1824;80/1789'), -1) <> 1 INSERT @Greske VALUES (N'provera – 3698: RIDBroj1 nije 85/2031;80/1824;80/1789');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3698 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3698: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3698 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3698: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND RIDBroj1 = N'23/1077;23/1965'), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: RIDBroj1 nije 23/1077;23/1965');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND RIDBroj2 = N'23/1077;23/1965'), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: RIDBroj2 nije 23/1077;23/1965');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5813: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5813: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7284 AND RIDBroj1 = N'80/1824;80/1789;85/2031;80/1791'), -1) <> 1 INSERT @Greske VALUES (N'provera – 7284: RIDBroj1 nije 80/1824;80/1789;85/2031;80/1791');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7284 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 7284: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7284 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 7284: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 2298 AND RIDBroj1 = N'80/1824;80/1789;85/2031'), -1) <> 1 INSERT @Greske VALUES (N'provera – 2298: RIDBroj1 nije 80/1824;80/1789;85/2031');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 2298 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 2298: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 2298 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 2298: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 1865 AND RIDBroj1 = N'80/1789;85/2031;80/1824;80/1791'), -1) <> 1 INSERT @Greske VALUES (N'provera – 1865: RIDBroj1 nije 80/1789;85/2031;80/1824;80/1791');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 1865 AND RIDBroj2 = N'80/1789;85/2031;80/1824;80/1791'), -1) <> 1 INSERT @Greske VALUES (N'provera – 1865: RIDBroj2 nije 80/1789;85/2031;80/1824;80/1791');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 1865 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 1865: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 1865 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 1865: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3698, 5813, 7284, 2298, 1865);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3698, 5813, 7284, 2298, 1865) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
