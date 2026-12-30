-- Ispravka 8754 i 3703, 30.12.2026, B (PROMPT_8754_i_3703_30.12.md, tacka 3). Menja samo semu planiranje; generisano iz stanja od 30.12.2026. u 08:39.
-- Dolazak: OM 4600/26 je za 10 kola (UID 2793), 4608/26 za 11 kola (UID 2963); vise brojeva se pise sa ; kao RID (N170). Za kola 33807818092-8 i 33877813561-0 broj nije nadjen.
-- Povratak: OM 4729/26 za svih 23 kola (UID 4483). RID ostaje 268/1005 - UN 1002 u zahtevu je greska, prevozi se amonijak.
-- Rezervne kopije: planiranje.bkp_387_B_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 30.12.2026', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_387_B_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_387_B_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (3703);
IF OBJECT_ID('planiranje.bkp_387_B_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_387_B_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (3703);
IF OBJECT_ID('planiranje.bkp_387_B_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_387_B_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3703));
IF OBJECT_ID('planiranje.bkp_387_B_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_387_B_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (3703);
IF OBJECT_ID('planiranje.bkp_387_B_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_387_B_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (3703);
IF OBJECT_ID('planiranje.bkp_387_B_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_387_B_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (3703) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (3703)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, UputnaID, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3703);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3703) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; oznaka najave mora biti ista
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 3703 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-30 00:09:34') INSERT @Greske VALUES (N'3703: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpJobs SET OMBroj1 = N'4600/26;4608/26', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3703;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3703: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3703, NULL, N'OMBroj1', N'4600/26', N'4600/26;4608/26', 30270, 'ISPRAVKA', @V + N': drugi OM broj za 11 kola (UID 2963)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'4600/26;4608/26', DokumentID = 30270, Izmenjeno = SYSDATETIME() WHERE JobID = 3703 AND Kolona = N'OMBroj1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET OMBroj2 = N'4729/26', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3703;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3703: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3703, NULL, N'OMBroj2', NULL, N'4729/26', 53433, 'ISPRAVKA', @V + N': OM broj povratka iz odgovora RID-a (UID 4483)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'4729/26', DokumentID = 53433, Izmenjeno = SYSDATETIME() WHERE JobID = 3703 AND Kolona = N'OMBroj2' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND OMBroj1 = N'4600/26;4608/26'), -1) <> 1 INSERT @Greske VALUES (N'provera – 3703: OMBroj1 nije 4600/26;4608/26');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND OMBroj2 = N'4729/26'), -1) <> 1 INSERT @Greske VALUES (N'provera – 3703: OMBroj2 nije 4729/26');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND RIDBroj1 = N'268/1005'), -1) <> 1 INSERT @Greske VALUES (N'provera – 3703: RIDBroj1 nije 268/1005');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND RIDBroj2 = N'268/1005'), -1) <> 1 INSERT @Greske VALUES (N'provera – 3703: RIDBroj2 nije 268/1005');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND BrojKola1 = 23), -1) <> 1 INSERT @Greske VALUES (N'provera – 3703: BrojKola1 nije 23');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND BrojKola2 = 23), -1) <> 1 INSERT @Greske VALUES (N'provera – 3703: BrojKola2 nije 23');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3703: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3703 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.010), -1) <> 0 INSERT @Greske VALUES (N'provera – 3703: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3703 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3703: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8789 AND RB BETWEEN 1 AND 23), -1) <> 23 INSERT @Greske VALUES (N'provera – 8789: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8789), -1) <> 23 INSERT @Greske VALUES (N'provera – 8789: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8789), -1) <> 23 INSERT @Greske VALUES (N'provera – 8789: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8789), -1) <> 941.75 INSERT @Greske VALUES (N'provera – 8789: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8789), -1) <> 727.85 INSERT @Greske VALUES (N'provera – 8789: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8789), -1) <> 395.7 INSERT @Greske VALUES (N'provera – 8789: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3703 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3703: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8798 AND RB BETWEEN 1 AND 23), -1) <> 23 INSERT @Greske VALUES (N'provera – 8798: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8798), -1) <> 23 INSERT @Greske VALUES (N'provera – 8798: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8798), -1) <> 23 INSERT @Greske VALUES (N'provera – 8798: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8798), -1) <> 0 INSERT @Greske VALUES (N'provera – 8798: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8798), -1) <> 797.53 INSERT @Greske VALUES (N'provera – 8798: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8798), -1) <> 395.7 INSERT @Greske VALUES (N'provera – 8798: zbir Duzina');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, UputnaID, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (3703);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (3703) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
