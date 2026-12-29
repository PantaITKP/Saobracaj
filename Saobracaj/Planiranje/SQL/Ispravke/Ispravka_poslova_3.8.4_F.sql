-- Ispravka 3.8.4, F (PROMPT_v3.8.4, odeljak S). Menja samo semu planiranje; generisano iz stanja od 28.12.2026.
-- r21 "Netto" uz procenat koncentracije je masa ciste supstance; masa robe (rastvora) je u spisku (K14).
-- 1865: 11.23_SINDOS.xls i 11.23_Triassio.xls (UID 1169), 30 kola: neto 1.613,460, tara 649,440 t. 3698: 12.06_*.xls (UID 2614) i GG060/GG061 (UID 2674): 30 kola, neto 1.613,441, tara 647,059 t.
-- Rezervne kopije: planiranje.bkp_384_F_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.4', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_384_F_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_384_F_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (1865, 3698);
IF OBJECT_ID('planiranje.bkp_384_F_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_384_F_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (1865, 3698);
IF OBJECT_ID('planiranje.bkp_384_F_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_384_F_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (1865, 3698));
IF OBJECT_ID('planiranje.bkp_384_F_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_384_F_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (1865, 3698);
IF OBJECT_ID('planiranje.bkp_384_F_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_384_F_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (1865, 3698);
IF OBJECT_ID('planiranje.bkp_384_F_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_384_F_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (1865, 3698) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (1865, 3698)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (1865, 3698);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (1865, 3698) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 1865 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-24 17:01:07') INSERT @Greske VALUES (N'1865: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 3698 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-28 12:45:07') INSERT @Greske VALUES (N'3698: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpJobs SET Neto1 = 1613.460, Tara1 = 649.440, Bruto1 = 2262.900, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 1865;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 1865: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (1865, NULL, N'Neto1', N'1011.497', N'1613.460', 11754, 'ISPRAVKA', @V + N': masa rastvora iz spiska (K14)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1613.460', DokumentID = 11754, Izmenjeno = SYSDATETIME() WHERE JobID = 1865 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (1865, NULL, N'Tara1', NULL, N'649.440', 11754, 'ISPRAVKA', @V + N': masa rastvora iz spiska (K14)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'649.440', DokumentID = 11754, Izmenjeno = SYSDATETIME() WHERE JobID = 1865 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (1865, NULL, N'Bruto1', NULL, N'2262.900', 11754, 'ISPRAVKA', @V + N': masa rastvora iz spiska (K14)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'2262.900', DokumentID = 11754, Izmenjeno = SYSDATETIME() WHERE JobID = 1865 AND Kolona = N'Bruto1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET Neto1 = 1613.441, Tara1 = 647.059, Bruto1 = 2260.500, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3698;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3698: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3698, NULL, N'Neto1', N'1052.919', N'1613.441', 24803, 'ISPRAVKA', @V + N': masa rastvora iz spiska (K14)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1613.441', DokumentID = 24803, Izmenjeno = SYSDATETIME() WHERE JobID = 3698 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3698, NULL, N'Tara1', NULL, N'647.059', 24803, 'ISPRAVKA', @V + N': masa rastvora iz spiska (K14)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'647.059', DokumentID = 24803, Izmenjeno = SYSDATETIME() WHERE JobID = 3698 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3698, NULL, N'Bruto1', NULL, N'2260.500', 24803, 'ISPRAVKA', @V + N': masa rastvora iz spiska (K14)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'2260.500', DokumentID = 24803, Izmenjeno = SYSDATETIME() WHERE JobID = 3698 AND Kolona = N'Bruto1' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 1865 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 1865: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711 AND RB BETWEEN 1 AND 30), -1) <> 30 INSERT @Greske VALUES (N'provera – 1711: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711), -1) <> 30 INSERT @Greske VALUES (N'provera – 1711: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711), -1) <> 30 INSERT @Greske VALUES (N'provera – 1711: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711), -1) <> 1613.46 INSERT @Greske VALUES (N'provera – 1711: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711), -1) <> 649.44 INSERT @Greske VALUES (N'provera – 1711: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 1865 AND Bruto1 = 2262.9), -1) <> 1 INSERT @Greske VALUES (N'provera – 1865: Bruto1 nije 2262.9');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 1865 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 1865: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 1865 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 1865: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3698 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3698: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616 AND RB BETWEEN 1 AND 30), -1) <> 30 INSERT @Greske VALUES (N'provera – 3616: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616), -1) <> 30 INSERT @Greske VALUES (N'provera – 3616: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616), -1) <> 30 INSERT @Greske VALUES (N'provera – 3616: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616), -1) <> 1613.441 INSERT @Greske VALUES (N'provera – 3616: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616), -1) <> 647.059 INSERT @Greske VALUES (N'provera – 3616: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3698 AND Bruto1 = 2260.5), -1) <> 1 INSERT @Greske VALUES (N'provera – 3698: Bruto1 nije 2260.5');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3698 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3698: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3698 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3698: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (1865, 3698);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (1865, 3698) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
