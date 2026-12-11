-- Ispravka_poslova_3.3.9_F6.sql – CimProvera 3.3.9 F6 (V1, V6, V15; PROMPT_v3.3.9 F6; COMMIT dozvoljen promptom 11.12.).
--  Voz 291 (Prigrevica → Revere) je 10.12. pogrešno upisan u posao 3488 (CUV 1 kola Vrbas → Sl. Brod) kao „nova verzija“ (ključ ref:291F iz praznog
--  „1.CIM_291_1.pdf“ UID 2205). Ispravka:
--   * teretnica 4515 (28 kola, CIT 23 voza 291) i dokumenti UID 2985/3002/3027/3028/3041 (K200, Kol65) i 2205 (prazan CIM_291) → posao 4543 (voz 291);
--   * zapis TL ref:291F|276|400 (UID 2205) → 4543; događaji BROJ_VOZA 291 i ID_NAJAVE 1767 → 4543; Referenca 4543 „7“ (r8 pogrešno pročitana sa skena) → 291F;
--   * 3488 vraćen na stanje pre 10.12. 09:52: Referenca NULL, PrimalacID2 NULL, Neto2 NULL (NHM2 24794 i ImaGreske 1 su već kao pre); aktivna teretnica 4266 (1 kola);
--   * CUV 72 25502 3212 17670-1 („za dva vagona“, UID 3041 – 338407643430 i 338407646003, Prigrevica → Sl. Brod): dokument → posao 4051 (isti obrt kola
--     338407643430, CUV UID 2875); zapis TL se NE prenosi (zbir bi bio 3 kola – 4051 ima 1) – broj kola 4051 i drugo kolo potvrđuje korisnik (izveštaj).
-- Ispravke se NE označavaju kao ručne; istorija „Ispravka 3.3.9 F6“. Rezervna kopija planiranje.bkp_339f6_* PRE transakcije. Pokretanje: Pokreni-OpSql.ps1 (proba), pa -Potvrdi.
SET NOCOUNT ON; SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
IF OBJECT_ID('tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
CREATE TABLE #Cfg (Potvrdi bit);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @Potvrdi bit = (SELECT TOP 1 Potvrdi FROM #Cfg);
DECLARE @Sad datetime2(0) = SYSDATETIME();

-- zaštite
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (3488, 4543, 4051) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 4515 AND JobID = 3488)
BEGIN SELECT 'STOP: teretnica 4515 nije na poslu 3488 (skripta je već izvršena?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (3488, 4543) AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1 AND Kolona IN ('Referenca', 'PrimalacID2', 'Neto2'))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, Referenca, BrojKola2, Neto2, Tara2, Bruto2, NHM2, PrimalacID2, ImaGreske, StanjeGrupe1, StanjeGrupe2 FROM planiranje.tmpJobs WHERE ID IN (3488, 4543, 4051);
SELECT 'PRE' AS Stanje, ID, JobID, Grupa, Zamenjena FROM planiranje.tmpTeretnica WHERE ID IN (4515, 4266);

-- rezervna kopija (van transakcije)
IF OBJECT_ID('planiranje.bkp_339f6_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_339f6_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (3488, 4543, 4051);
IF OBJECT_ID('planiranje.bkp_339f6_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_339f6_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID IN (4515, 4266);
IF OBJECT_ID('planiranje.bkp_339f6_tmpDokument') IS NULL SELECT ID, UID, ImeFajla, JobID, TeretnicaID, Grupa INTO planiranje.bkp_339f6_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (3488, 4543, 4051) OR ID IN (30300, 30301);
IF OBJECT_ID('planiranje.bkp_339f6_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_339f6_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (3488, 4543, 4051);
IF OBJECT_ID('planiranje.bkp_339f6_tmpJobsDogadjaj') IS NULL SELECT * INTO planiranje.bkp_339f6_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (3488, 4543);

BEGIN TRANSACTION;

-- 1. teretnica voza 291 → 4543
UPDATE planiranje.tmpTeretnica SET JobID = 4543, Grupa = 2, Izmenjeno = @Sad WHERE ID = 4515;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4543, 4515, 'JobID', '3488', '4543', 'IZRACUNATO', N'Ispravka 3.3.9 F6 (V1/V6): teretnica voza 291 (28 kola, CIT 23) premeštena sa posla 3488 na posao voza 291', @Sad),
       (3488, 4515, 'JobID', '3488', '4543', 'IZRACUNATO', N'Ispravka 3.3.9 F6 (V1): teretnica 4515 nije teretnica ovog posla (voz 291 Prigrevica → Revere) – premeštena na 4543', @Sad);

-- 2. dokumenti voza 291 → 4543; CUV 17670-1 → 4051
UPDATE planiranje.tmpDokument SET JobID = 4543 WHERE ID IN (30277, 30278, 30286, 30292, 30293, 30300, 30301, 23088) AND Izvor = 'Agent';
UPDATE planiranje.tmpDokument SET JobID = 4051, TeretnicaID = NULL WHERE ID = 30299 AND Izvor = 'Agent';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4543, 'Dokument', '3488', '4543', 'IZRACUNATO', N'Ispravka 3.3.9 F6: dokumenti voza 291 (UID 2205 CIM_291, 2985 CIT 23, 3002, 3027, 3028, 3041 K200/Kol65) premešteni sa posla 3488', @Sad),
       (4051, 'Dokument', '3488', '4051', 'IZRACUNATO', N'Ispravka 3.3.9 F6 (V15): CUV 72 25502 3212 17670-1 (UID 3041, 2 prazna kola 338407643430 i 338407646003, Prigrevica → Sl. Brod) – isti obrt kola 338407643430; broj kola posla nije menjan (proveriti drugo kolo)', @Sad);

-- 3. zapisi TL: ref:291F → 4543; r62 CUV 17670-1 uklonjen iz 3488 (u rezervnoj kopiji i istoriji)
UPDATE planiranje.tmpJobsPolje SET JobID = 4543 WHERE JobID = 3488 AND TeretnicaID IS NULL AND Kolona = 'TL:ref:291F|276|400';
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 3488 AND TeretnicaID IS NULL AND Kolona = 'TL:r62:72-255026-3212-176701';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (3488, 'TL:r62:72-255026-3212-176701', N'CUV 2 kola', NULL, 'IZRACUNATO', N'Ispravka 3.3.9 F6 (V15): zapis lista CUV 17670-1 nije list ovog posla – uklonjen (bkp_339f6_tmpJobsPolje); dokument je na poslu 4051', @Sad),
       (4543, 'TL:ref:291F|276|400', NULL, N'CIM 291F', 'IZRACUNATO', N'Ispravka 3.3.9 F6 (V1): zapis praznog CIM_291 (UID 2205) premešten sa posla 3488', @Sad);

-- 4. događaji voza 291 i ID najave 1767 (Prigrevica) → 4543
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 4543 WHERE ID IN (10341, 10363, 10364) AND JobID = 3488;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4543, 'Dogadjaj', '3488', '4543', 'DOGADJAJ', N'Ispravka 3.3.9 F6: događaji BROJ_VOZA 291 (2) i ID_NAJAVE 1767 premešteni sa posla 3488', @Sad);

-- 5. zaglavlje 3488 – stanje pre 10.12. 09:52; 4543 – broj voza
DECLARE @r3488 nvarchar(100), @p3488 int, @n3488 decimal(18,3), @r4543 nvarchar(100);
SELECT @r3488 = Referenca, @p3488 = PrimalacID2, @n3488 = Neto2 FROM planiranje.tmpJobs WHERE ID = 3488;
SELECT @r4543 = Referenca FROM planiranje.tmpJobs WHERE ID = 4543;
UPDATE planiranje.tmpJobs SET Referenca = NULL, PrimalacID2 = NULL, Neto2 = NULL, Izmenjeno = @Sad WHERE ID = 3488;
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 3488 AND TeretnicaID IS NULL AND RucnoIzmenjeno = 0 AND Kolona IN ('Referenca', 'PrimalacID2', 'Neto2');
UPDATE planiranje.tmpJobs SET Referenca = N'291F', Izmenjeno = @Sad WHERE ID = 4543;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (3488, 'Referenca', @r3488, NULL, 'IZRACUNATO', N'Ispravka 3.3.9 F6 (V1): broj voza 291F je iz lista drugog posla (4543) – vraćeno stanje pre 10.12. 09:52', @Sad),
       (3488, 'PrimalacID2', CAST(@p3488 AS nvarchar(20)), NULL, 'IZRACUNATO', N'Ispravka 3.3.9 F6 (V1): primalac voza 291 (Preti Mangimi) – vraćeno stanje pre 10.12. 09:52', @Sad),
       (3488, 'Neto2', CAST(@n3488 AS nvarchar(30)), NULL, 'IZRACUNATO', N'Ispravka 3.3.9 F6 (V15): neto iz CUV 17670-1 (UID 3041) – vraćeno stanje pre 10.12. 09:52', @Sad),
       (4543, 'Referenca', @r4543, N'291F', 'IZRACUNATO', N'Ispravka 3.3.9 F6: r8 „7“ pogrešno pročitana sa skena (UID 3002); broj voza 291F (JCI i CIM UID 3028, CIT 23 UID 2985)', @Sad);

-- POSLE + provera
SELECT 'POSLE' AS Stanje, ID, Referenca, BrojKola2, Neto2, Tara2, Bruto2, NHM2, PrimalacID2, ImaGreske, StanjeGrupe1, StanjeGrupe2 FROM planiranje.tmpJobs WHERE ID IN (3488, 4543, 4051);
SELECT 'POSLE' AS Stanje, t.ID, t.JobID, t.Grupa, ISNULL(t.Zamenjena, 0) Zamenjena, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki FROM planiranje.tmpTeretnica t WHERE t.JobID IN (3488, 4543, 4051);
SELECT 'POSLE' AS Stanje, JobID, COUNT(*) Dokumenata FROM planiranje.tmpDokument WHERE JobID IN (3488, 4543, 4051) GROUP BY JobID;
SELECT 'POSLE' AS Stanje, JobID, Kolona FROM planiranje.tmpJobsPolje WHERE JobID IN (3488, 4543, 4051) AND Kolona LIKE 'TL:%' ORDER BY JobID;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3488 AND ISNULL(Zamenjena, 0) = 0) <> 1 INSERT @Greske VALUES (N'3488 nema tačno jednu aktivnu teretnicu');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 4543 AND ISNULL(Zamenjena, 0) = 0 AND Grupa = 2) <> 1 INSERT @Greske VALUES (N'4543 nema tačno jednu aktivnu teretnicu grupe 2');
IF (SELECT BrojKola2 FROM planiranje.tmpJobs WHERE ID = 4543) <> (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4515) INSERT @Greske VALUES (N'4543 broj kola ≠ stavki 4515');
IF (SELECT BrojKola2 FROM planiranje.tmpJobs WHERE ID = 3488) <> (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4266) INSERT @Greske VALUES (N'3488 broj kola ≠ stavki 4266');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 3488 AND Kolona LIKE 'TL:%' AND Kolona <> 'TL:r62:72-233064-3212-175201') INSERT @Greske VALUES (N'3488 ima tuđ zapis TL');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 3488 AND UID IN (2985, 3002, 3011, 3027, 3028, 3041)) INSERT @Greske VALUES (N'3488 ima dokument voza 291');

IF EXISTS (SELECT 1 FROM @Greske)
BEGIN
    SELECT 'PROVERA PALA' AS Rezultat, Opis FROM @Greske;
    ROLLBACK TRANSACTION;
    PRINT 'ROLLBACK (provera pala)';
END
ELSE IF @Potvrdi = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT 'COMMIT';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT 'PROBA – ROLLBACK (provera prošla)';
END
