-- Zavrsne ispravke 30.12.2026, B (PROMPT_zavrsne_ispravke_30.12.md, tacka 1). Menja samo semu planiranje; generisano iz stanja od 30.12.2026. u 00:10.
-- 3703, dolazak: OM 4600/26 iz "OM 4600 KP 09.12.2026.xlsx" (UID 2793), voz 48008. Pokriva 10 od 23 kola; 11 kola je pod OM 4608/26 (UID 2963) - nije u zadatku, nije upisano.
-- 3698, povratak: 30 kola iz zahteva UID 5726 su kola teretnice 9252; OM 4826/26 iz tabele "Pozicije kola sa RID materijom" (UID 5739, 5876: Presevo gr - Subotica gr, 30 P).
-- Rezervne kopije: planiranje.bkp_386_B_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 30.12.2026', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_386_B_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_386_B_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (3698, 3703);
IF OBJECT_ID('planiranje.bkp_386_B_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_386_B_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (3698, 3703);
IF OBJECT_ID('planiranje.bkp_386_B_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_386_B_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3698, 3703));
IF OBJECT_ID('planiranje.bkp_386_B_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_386_B_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (3698, 3703);
IF OBJECT_ID('planiranje.bkp_386_B_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_386_B_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (3698, 3703);
IF OBJECT_ID('planiranje.bkp_386_B_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_386_B_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (3698, 3703) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3698, 3703)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, UputnaID, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3698, 3703);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3698, 3703) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; oznaka najave mora biti ista
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 3698 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 23:29:50') INSERT @Greske VALUES (N'3698: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 3703 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-21 16:59:40') INSERT @Greske VALUES (N'3703: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpJobs SET OMBroj1 = N'4600/26', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3703;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3703: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3703, NULL, N'OMBroj1', NULL, N'4600/26', 27200, 'ISPRAVKA', @V + N': OM broj iz odgovora RID-a (UID 2793)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'4600/26', DokumentID = 27200, Izmenjeno = SYSDATETIME() WHERE JobID = 3703 AND Kolona = N'OMBroj1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET OMBroj2 = N'4826/26', RIDBroj2 = N'85/2031;80/1789;80/1824', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3698;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3698: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3698, NULL, N'OMBroj2', NULL, N'4826/26', NULL, 'ISPRAVKA', @V + N': OM broj (UID 5739, 5876) i RID iz zahteva za OM (UID 5726)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'4826/26', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3698 AND Kolona = N'OMBroj2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3698, NULL, N'RIDBroj2', NULL, N'85/2031;80/1789;80/1824', NULL, 'ISPRAVKA', @V + N': OM broj (UID 5739, 5876) i RID iz zahteva za OM (UID 5726)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'85/2031;80/1789;80/1824', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 3698 AND Kolona = N'RIDBroj2' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID = 9252 AND JobID = 3698 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3698: teretnica 9252 nije aktivna');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND OMBroj1 = N'4600/26'), -1) <> 1 INSERT @Greske VALUES (N'provera – 3703: OMBroj1 nije 4600/26');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3703: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3703: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3698 AND OMBroj2 = N'4826/26'), -1) <> 1 INSERT @Greske VALUES (N'provera – 3698: OMBroj2 nije 4826/26');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3698 AND RIDBroj2 = N'85/2031;80/1789;80/1824'), -1) <> 1 INSERT @Greske VALUES (N'provera – 3698: RIDBroj2 nije 85/2031;80/1789;80/1824');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3698 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3698: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3698 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3698: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, UputnaID, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3698, 3703);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3698, 3703) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
