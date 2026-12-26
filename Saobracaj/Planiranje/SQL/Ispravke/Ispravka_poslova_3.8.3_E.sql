-- Ispravka 3.8.3, E (PROMPT_v3.8.3, odeljak S). Menja samo semu planiranje; generisano iz stanja od 26.12.2026.
-- 9744 -> 9439: najava voza 40E (UID 5058, Kopija Nova najava KP.xlsx; UID 5063) i list istog voza (UID 5163, Update_Poggio Rusco - Pancevo from the train ..., 2.CUV_40_update.pdf): ista relacija Poggio Rusco - Pancevo glavna, 30 kola, prijem 30.12. u 16:00.
-- Rezervne kopije: planiranje.bkp_383_E_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.3', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_383_E_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_383_E_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (9439, 9744);
IF OBJECT_ID('planiranje.bkp_383_E_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_383_E_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (9439, 9744);
IF OBJECT_ID('planiranje.bkp_383_E_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_383_E_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (9439, 9744));
IF OBJECT_ID('planiranje.bkp_383_E_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_383_E_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (9439, 9744);
IF OBJECT_ID('planiranje.bkp_383_E_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_383_E_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (9439, 9744);
IF OBJECT_ID('planiranje.bkp_383_E_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_383_E_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (9439, 9744) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (9439, 9744)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (9439, 9744);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (9439, 9744) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9439 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'9439: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9744 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-25 10:53:33') INSERT @Greske VALUES (N'9744: stanje je promenjeno posle pripreme ili ima najavu');

-- ---- 9744 PRIPOJEN 9439
UPDATE planiranje.tmpDokument SET JobID = 9439 WHERE JobID = 9744;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 9439 WHERE JobID = 9744;
UPDATE planiranje.tmpTeretnica SET JobID = 9439, Izmenjeno = SYSDATETIME() WHERE JobID = 9744;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 9439,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 9439: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 9439 (' + @V + N'): list istog voza 40E (UID 5163) – najava UID 5058' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9744 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'9744 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9744, NULL, N'PripojenPoslu', NULL, N'9439', NULL, 'ISPRAVKA', @V + N': list istog voza 40E (UID 5163) – najava UID 5058', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET PlatilacID = 1857, PreuzimaOdID = 1647, Bruto1 = 602.990, Duzina1 = 449.20, Neto1 = 0.000, Tara1 = 602.990, SerijaKola1 = N'Ua', Referenca = N'40E', PredajePartneruID = 2246, StanjeGrupe1 = N'STIGLA', PosiljalacID1 = 1794, PrimalacID1 = 2246, UtovarnoMesto1ID = 405, PoslednjiDokumentID = 58263, ImaGreske = 1, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9439;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 9439: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'PlatilacID', NULL, N'1857', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1857', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'PlatilacID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'PreuzimaOdID', NULL, N'1647', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1647', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'PreuzimaOdID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'Bruto1', N'600.000', N'602.990', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'602.990', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'Bruto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'Duzina1', N'450.00', N'449.20', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'449.20', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'Duzina1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'Neto1', NULL, N'0.000', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'0.000', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'Tara1', NULL, N'602.990', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'602.990', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'SerijaKola1', NULL, N'Ua', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'Ua', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'SerijaKola1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'Referenca', NULL, N'40E', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'40E', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'Referenca' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'PredajePartneruID', NULL, N'2246', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'2246', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'PredajePartneruID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'StanjeGrupe1', N'NAJAVLJENO', N'STIGLA', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'STIGLA', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'StanjeGrupe1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'PosiljalacID1', NULL, N'1794', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1794', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'PosiljalacID1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'PrimalacID1', NULL, N'2246', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'2246', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'PrimalacID1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'UtovarnoMesto1ID', NULL, N'405', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'405', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'UtovarnoMesto1ID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'PoslednjiDokumentID', N'56783', N'58263', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'58263', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'PoslednjiDokumentID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9439, NULL, N'ImaGreske', N'0', N'1', 58263, 'ISPRAVKA', @V + N': preuzeto iz lista (posao 9744, UID 5163)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1', DokumentID = 58263, Izmenjeno = SYSDATETIME() WHERE JobID = 9439 AND Kolona = N'ImaGreske' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9744 AND PripojenPoslu = 9439 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 9744 nije pripojen 9439');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 9439 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 9439: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9798 AND RB BETWEEN 1 AND 30), -1) <> 30 INSERT @Greske VALUES (N'provera – 9798: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9798), -1) <> 30 INSERT @Greske VALUES (N'provera – 9798: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9798), -1) <> 30 INSERT @Greske VALUES (N'provera – 9798: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9798), -1) <> 0 INSERT @Greske VALUES (N'provera – 9798: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9798), -1) <> 602.99 INSERT @Greske VALUES (N'provera – 9798: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9798), -1) <> 449.2 INSERT @Greske VALUES (N'provera – 9798: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9439 AND BrojKola1 = 30), -1) <> 1 INSERT @Greske VALUES (N'provera – 9439: BrojKola1 nije 30');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9439 AND Bruto1 = 602.99), -1) <> 1 INSERT @Greske VALUES (N'provera – 9439: Bruto1 nije 602.99');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9439 AND StanjeGrupe1 = N'STIGLA'), -1) <> 1 INSERT @Greske VALUES (N'provera – 9439: StanjeGrupe1 nije STIGLA');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9439 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 9439: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9439 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 9439: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (9439, 9744);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (9439, 9744) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
