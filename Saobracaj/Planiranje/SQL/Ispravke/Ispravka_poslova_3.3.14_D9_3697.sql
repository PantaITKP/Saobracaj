-- Ispravka_poslova_3.3.14_D9_3697.sql – CimProvera 3.3.14 (PROMPT_v3.3.14 D9 / N16; COMMIT dozvoljen promptom kada proba prođe).
--  Tranzit RO39 Ferest (Busca ↔ Ortisoara, istih 28 kola): posao 3697 = prazan prolaz Busca → Ortisoara (grupa 1) i, po ispravci 3.3.9 F7 i pravilu 1.1.1 / C1,
--  povratak istih kola Ortisoara → Busca kao grupa 2 (StanjeGrupe2 STIGLA, ali bez teretnice i bez masa – nacrt CIM-a iz UID 2605).
--  Konačni CIM povratka (UID 3803, 15.12.) otvorio je nov tranzit 6316 (grupa 1, NIJE_POTREBNA) – isti povratak istih 28 kola je u dva posla.
--  Ujednačenje po C1 (kao 1866 ← 3473): 6316 se pripaja poslu 3697 kao grupa 2 – teretnica 6196, dokumenti, događaji i zapisi TL (smer 2) prelaze na 3697,
--  prazna polja grupe 2 posla 3697 se popunjavaju iz 6316; 6316 se ne briše (PRIPOJEN, PripojenPoslu = 3697).
--  Rezervne kopije planiranje.bkp_3314_d9_* PRE transakcije. Ručno menjana polja se ne diraju (STOP ako postoje).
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
DECLARE @Vreme nvarchar(20) = CONVERT(nvarchar(10), @Sad, 104) + N' ' + LEFT(CONVERT(nvarchar(8), @Sad, 108), 5);

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (3697, 6316) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 6316 AND StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'NIJE_POTREBNA' AND VrstaPosla = 'TRANZIT' AND PripojenPoslu IS NULL)
BEGIN SELECT 'STOP: 6316 nije u očekivanom stanju (već pripojen?)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3697 AND StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'STIGLA' AND VrstaPosla = 'TRANZIT')
BEGIN SELECT 'STOP: 3697 nije u očekivanom stanju' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 3697 AND Grupa = 2)
BEGIN SELECT 'STOP: 3697 već ima teretnicu grupe 2' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (3697, 6316) AND RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjana polja' AS Greska; RETURN; END
-- ista kola: sva kola teretnice 6196 su kola teretnice 3614 (grupa 1 posla 3697)
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON b.BrojKola = a.BrojKola WHERE a.BrojTeretnice = 6196 AND b.BrojTeretnice = 3614) <> 28
BEGIN SELECT 'STOP: kola 6196 i 3614 nisu ista (28)' AS Greska; RETURN; END
-- kola 6196 nisu aktivna ni u jednom trećem poslu
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON b.BrojKola = a.BrojKola JOIN planiranje.tmpTeretnica t ON t.ID = b.BrojTeretnice
           JOIN planiranje.tmpJobs j ON j.ID = t.JobID
           WHERE a.BrojTeretnice = 6196 AND t.JobID NOT IN (3697, 6316) AND t.ZamenjenaTeretnicaID IS NULL AND ISNULL(j.StanjeGrupe1, '') <> 'PRIPOJEN' AND j.Izvor = 'Agent')
BEGIN SELECT 'STOP: ista kola u trećem aktivnom poslu' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, NHM2, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, PosiljalacID2, PrimalacID2 FROM planiranje.tmpJobs WHERE ID IN (3697, 6316);
SELECT 'PRE' AS Stanje, ID, JobID, Grupa FROM planiranje.tmpTeretnica WHERE JobID IN (3697, 6316);

IF OBJECT_ID('planiranje.bkp_3314_d9_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3314_d9_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (3697, 6316);
IF OBJECT_ID('planiranje.bkp_3314_d9_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3314_d9_tmpTeretnica FROM planiranje.tmpTeretnica WHERE JobID IN (3697, 6316);
IF OBJECT_ID('planiranje.bkp_3314_d9_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_3314_d9_tmpDokument FROM planiranje.tmpDokument WHERE JobID = 6316;
IF OBJECT_ID('planiranje.bkp_3314_d9_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3314_d9_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (3697, 6316) AND TeretnicaID IS NULL;
IF OBJECT_ID('planiranje.bkp_3314_d9_tmpJobsDogadjaj') IS NULL SELECT * INTO planiranje.bkp_3314_d9_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE JobID = 6316;

BEGIN TRANSACTION;
-- 1) prazna polja grupe 2 posla 3697 iz grupe 1 posla 6316
UPDATE k SET
    Neto2 = ISNULL(k.Neto2, d.Neto1), Tara2 = ISNULL(k.Tara2, d.Tara1), Bruto2 = ISNULL(k.Bruto2, d.Bruto1), Duzina2 = ISNULL(k.Duzina2, d.Duzina1),
    NHM2 = ISNULL(k.NHM2, d.NHM1), BrojKola2 = ISNULL(k.BrojKola2, d.BrojKola1),
    PosiljalacID2 = ISNULL(k.PosiljalacID2, d.PosiljalacID1), PrimalacID2 = ISNULL(k.PrimalacID2, d.PrimalacID1),
    Napomena = LEFT(N'Spojen sa poslom 6316 (grupa 2, povratak Ortisoara → Busca, ista 28 kola): ispravka 3.3.14 D9' + CASE WHEN ISNULL(k.Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + k.Napomena END, 2000),
    Izmenjeno = @Sad
FROM planiranje.tmpJobs k CROSS JOIN planiranje.tmpJobs d WHERE k.ID = 3697 AND d.ID = 6316;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT 3697, NULL, x.Kolona, NULL, x.Nova, 'PAR_GRUPA', N'Ispravka 3.3.14 D9: iz posla 6316 (grupa 2, povratak istih 28 kola)', @Sad
FROM (SELECT 'Neto2' Kolona, CONVERT(nvarchar(30), Neto1) Nova FROM planiranje.tmpJobs WHERE ID = 6316
      UNION ALL SELECT 'Tara2', CONVERT(nvarchar(30), Tara1) FROM planiranje.tmpJobs WHERE ID = 6316
      UNION ALL SELECT 'Bruto2', CONVERT(nvarchar(30), Bruto1) FROM planiranje.tmpJobs WHERE ID = 6316
      UNION ALL SELECT 'Duzina2', CONVERT(nvarchar(30), Duzina1) FROM planiranje.tmpJobs WHERE ID = 6316) x
WHERE x.Nova IS NOT NULL;

-- 2) poreklo polja grupe 1 posla 6316 postaje poreklo grupe 2 posla 3697 (samo za kolone koje 3697 nema)
UPDATE p SET JobID = 3697, Kolona = REPLACE(p.Kolona, '1', '2')
FROM planiranje.tmpJobsPolje p
WHERE p.JobID = 6316 AND p.TeretnicaID IS NULL AND p.Kolona IN ('Neto1', 'Tara1', 'Bruto1', 'Duzina1', 'PosiljalacID1', 'PrimalacID1')
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje q WHERE q.JobID = 3697 AND q.TeretnicaID IS NULL AND q.Kolona = REPLACE(p.Kolona, '1', '2'));

-- 3) zapisi TL povratka prelaze na 3697 kao smer 2 (grupa 2)
UPDATE p SET JobID = 3697, Vrednost = REPLACE(p.Vrednost, N'grupa 1:', N'grupa 2:'), TekstIzDokumenta = REPLACE(p.TekstIzDokumenta, N'"sm":1,', N'"sm":2,')
FROM planiranje.tmpJobsPolje p
WHERE p.JobID = 6316 AND p.TeretnicaID IS NULL AND p.Kolona LIKE 'TL:%'
  AND p.Kolona NOT IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = 3697 AND TeretnicaID IS NULL);
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 6316 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%';

-- 4) teretnica, dokumenti, događaji
UPDATE planiranje.tmpTeretnica SET JobID = 3697, Grupa = 2, Izmenjeno = @Sad WHERE ID = 6196 AND JobID = 6316;
UPDATE planiranje.tmpDokument SET JobID = 3697 WHERE JobID = 6316;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 3697 WHERE JobID = 6316;

-- 5) 6316 se zatvara (PRIPOJEN), ne briše
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'PRIPOJEN', StanjeGrupe2 = 'PRIPOJEN', PripojenPoslu = 3697,
    KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 3697: ' + KljucPosiljke, 200) END,
    Napomena = LEFT(N'Pripojen poslu 3697, ' + @Vreme + N' (grupa 2): ispravka 3.3.14 D9 – povratak istih 28 kola tranzita RO39 (1.1.1 / C1)' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
    Izmenjeno = @Sad
WHERE ID = 6316;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (3697, 6196, NULL, NULL, NULL, 'PAR_GRUPA', N'Ispravka 3.3.14 D9: posao 6316 (povratak Ortisoara → Busca, ista 28 kola) pripojen kao grupa 2; teretnica 6196 → grupa 2; 6316 zatvoren (PRIPOJEN), nije obrisan', @Sad),
       (6316, NULL, NULL, NULL, NULL, 'PAR_GRUPA', N'Ispravka 3.3.14 D9: pripojen poslu 3697 (grupa 2) – tranzit istih kola u suprotnom smeru je jedan posao (1.1.1 / C1)', @Sad);

SELECT 'POSLE' AS Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, NHM2, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, PosiljalacID2, PrimalacID2 FROM planiranje.tmpJobs WHERE ID IN (3697, 6316);
SELECT 'POSLE' AS Stanje, ID, JobID, Grupa FROM planiranje.tmpTeretnica WHERE JobID IN (3697, 6316);

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 6316 AND StanjeGrupe1 = 'PRIPOJEN' AND PripojenPoslu = 3697) INSERT @Greske VALUES (N'6316 nije PRIPOJEN');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3697 AND Grupa = 2 AND ZamenjenaTeretnicaID IS NULL) <> 1 INSERT @Greske VALUES (N'3697 nema tačno jednu aktivnu teretnicu grupe 2');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3697 AND Grupa = 1 AND ZamenjenaTeretnicaID IS NULL) <> 1 INSERT @Greske VALUES (N'3697 nema tačno jednu aktivnu teretnicu grupe 1');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 6316) INSERT @Greske VALUES (N'dokumenti ostali na 6316');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3697 AND Bruto2 IS NOT NULL AND ABS(Bruto2 - (Neto2 + Tara2)) < 0.01) INSERT @Greske VALUES (N'3697 grupa 2: bruto ≠ neto + tara');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 3697 AND Kolona LIKE 'TL:%' AND Vrednost LIKE N'grupa 2:%' AND TekstIzDokumenta LIKE N'%"sm":1,%') INSERT @Greske VALUES (N'zapis TL grupe 2 ima smer 1');
SELECT Opis AS GreskaProvere FROM @Greske;
IF EXISTS (SELECT 1 FROM @Greske) BEGIN ROLLBACK; SELECT 'ROLLBACK – provera nije prošla' AS Ishod; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT 'COMMIT' AS Ishod; END
ELSE BEGIN ROLLBACK; SELECT 'PROBA – ROLLBACK (provera prošla)' AS Ishod; END
GO
