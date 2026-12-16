-- Ispravka_poslova_3.3.14_A.sql – CimProvera 3.3.14 (PROMPT_v3.3.14 tačke A1, A3, A6; COMMIT dozvoljen promptom kada proba prođe).
--  A1 (N5, UID 3760): posao 6312 otvoren iz Word ugovora „KP - TMK-TRAIN Kft..docx“ (tekst ugovora, nije CIM) – posao se briše (DELETE uz bkp),
--      dokument 40112 ostaje bez posla kao OSTALO (kao 1795 u 3.2.7).
--  A3 (N6, UID 3735): posao 6311 – EMU vozila CRRC su roba (NHM 8603), teretnica 6193 ima 1 stavku umesto 7. Stavke 6 vozila se kopiraju iz ponovne obrade
--      3.3.14 (Izvor Provera, teretnica @TerProvera – redosled spiska), putnička kola 51792070076-5 postaju RB 7; BrojKola1 6 → 7, Duzina1 = zbir stavki.
--  A6 (N15): 1932 – Duzina2 448,68 → zbir aktivnih stavki 168,04 (12 kola);
--      4788 – teretnice 3375 → 4917 → 4766 → 3375 u krugu zamena (0 aktivnih stavki): 4766 (28 kola, 602,33 / 1.250,93 = Tara2/Neto2) ponovo aktivna;
--      2298 (O8) – grupa 1 ima 59 stavki za 30 kola: „ZAHTEV ZA OM BROJ“ (2156, 29 kola) je samo dopuna (3.3.5 C3) → Zamenjena; dužine sa nje se upisuju
--      u prazna polja GG055 (2248). 1854, 3481, 4544: nema duplih kola (broj kola ≠ stavki zbog nepročitanih kola) – bez izmene, vidi izveštaj.
--  Rezervne kopije planiranje.bkp_3314_a_* PRE transakcije. Ručno menjana polja se ne diraju (STOP).
SET NOCOUNT ON; SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
IF OBJECT_ID('tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
CREATE TABLE #Cfg (Potvrdi bit, TerProvera int);
INSERT #Cfg VALUES (0, 6198); -- POTVRDI, teretnica ponovne obrade 3735 (Izvor Provera)
GO
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @Potvrdi bit = (SELECT TOP 1 Potvrdi FROM #Cfg), @TerProvera int = (SELECT TOP 1 TerProvera FROM #Cfg);
DECLARE @Sad datetime2(0) = SYSDATETIME();

-- ---------------------------------------------------------------- provere pre
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (6312, 6311, 1932, 4788, 2298) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (6312, 6311, 1932, 4788, 2298) AND RucnoIzmenjeno = 1 AND Kolona IN ('BrojKola1', 'Duzina1', 'Duzina2', 'BrojKola2'))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 6312) OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 6312) OR EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj WHERE JobID = 6312)
   OR EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 6312 AND ID <> 40112)
BEGIN SELECT 'STOP: 6312 nije u očekivanom stanju' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6193) <> 1
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.ID = @TerProvera AND t.Izvor = 'Provera') <> 7
BEGIN SELECT 'STOP: 6193 nema 1 stavku ili teretnica ponovne obrade nema 7' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID IN (3375, 4766, 4917) AND JobID = 4788 HAVING COUNT(*) = 3 AND SUM(CAST(Zamenjena AS int)) = 3)
BEGIN SELECT 'STOP: 4788 – teretnice nisu sve zamenjene' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 2156 AND JobID = 2298 AND ISNULL(Zamenjena, 0) = 0 AND Referenca LIKE N'ZAHTEV ZA OM%')
BEGIN SELECT 'STOP: 2298 – teretnica 2156 nije aktivni ZAHTEV ZA OM' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke a WHERE a.BrojTeretnice = 2156 AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke b WHERE b.BrojTeretnice IN (2248, 2249) AND b.BrojKola = a.BrojKola))
BEGIN SELECT 'STOP: 2156 ima kola koja nisu na GG055/GG057' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, BrojKola1, BrojKola2, Duzina1, Duzina2, Tara1, Tara2, Neto1, Neto2 FROM planiranje.tmpJobs WHERE ID IN (6312, 6311, 1932, 4788, 2298);
SELECT 'PRE' AS Stanje, t.JobID, t.ID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID
WHERE t.JobID IN (6311, 1932, 4788, 2298) GROUP BY t.JobID, t.ID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID ORDER BY t.JobID, t.ID;

-- ---------------------------------------------------------------- rezervne kopije
IF OBJECT_ID('planiranje.bkp_3314_a_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3314_a_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (6312, 6311, 1932, 4788, 2298);
IF OBJECT_ID('planiranje.bkp_3314_a_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3314_a_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (6312, 6311, 1932, 4788, 2298);
IF OBJECT_ID('planiranje.bkp_3314_a_tmpJobsIstorija') IS NULL SELECT * INTO planiranje.bkp_3314_a_tmpJobsIstorija FROM planiranje.tmpJobsIstorija WHERE JobID = 6312;
IF OBJECT_ID('planiranje.bkp_3314_a_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_3314_a_tmpDokument FROM planiranje.tmpDokument WHERE ID = 40112;
IF OBJECT_ID('planiranje.bkp_3314_a_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3314_a_tmpTeretnica FROM planiranje.tmpTeretnica WHERE JobID IN (6311, 4788, 2298) OR ID = @TerProvera;
IF OBJECT_ID('planiranje.bkp_3314_a_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_3314_a_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (6193, 2156, 2248, 2249, @TerProvera);

BEGIN TRANSACTION;

-- A1: 6312
UPDATE planiranje.tmpDokument SET JobID = NULL, KljucPosiljke = NULL, TipDokumenta = 'OSTALO' WHERE ID = 40112 AND JobID = 6312;
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 6312;
DELETE FROM planiranje.tmpJobsIstorija WHERE JobID = 6312;
DELETE FROM planiranje.tmpJobs WHERE ID = 6312 AND Izvor = 'Agent';

-- A3: 6311 – 6 vozila iz ponovne obrade (redosled spiska), putnička kola RB 7
DECLARE @kol nvarchar(max) = STUFF((SELECT ', ' + QUOTENAME(c.name) FROM sys.columns c WHERE c.object_id = OBJECT_ID('planiranje.tmpTeretnicaStavke')
    AND c.is_identity = 0 AND c.is_computed = 0 AND c.name NOT IN ('BrojTeretnice', 'Izvor') ORDER BY c.column_id FOR XML PATH('')), 1, 2, '');
DECLARE @sql nvarchar(max) = N'INSERT planiranje.tmpTeretnicaStavke (BrojTeretnice, Izvor, ' + @kol + N') SELECT 6193, ''Agent'', ' + @kol
    + N' FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @tp AND LEFT(REPLACE(BrojKola, '' '', ''''), 2) = ''94'' ORDER BY RB';
IF COL_LENGTH('planiranje.tmpTeretnicaStavke', 'Izvor') IS NULL
    SET @sql = N'INSERT planiranje.tmpTeretnicaStavke (BrojTeretnice, ' + @kol + N') SELECT 6193, ' + @kol
        + N' FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @tp AND LEFT(REPLACE(BrojKola, '' '', ''''), 2) = ''94'' ORDER BY RB';
EXEC sp_executesql @sql, N'@tp int', @tp = @TerProvera;
UPDATE s SET RB = 7, Duzina = ISNULL(s.Duzina, p.Duzina), VRNP = CASE WHEN ISNULL(s.VRNP, '') = '' THEN p.VRNP ELSE s.VRNP END
FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnicaStavke p ON p.BrojTeretnice = @TerProvera AND p.BrojKola = s.BrojKola
WHERE s.BrojTeretnice = 6193 AND s.BrojKola = '51792070076-5';
UPDATE planiranje.tmpJobs SET BrojKola1 = 7, Duzina1 = (SELECT SUM(Duzina) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6193), Izmenjeno = @Sad WHERE ID = 6311;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'7', TekstIzDokumenta = N'CIM r21: 6 EMU vozila + 1 putnička kola; CIT 23 7 kola – ispravka 3.3.14 A3', Izmenjeno = @Sad
WHERE JobID = 6311 AND TeretnicaID IS NULL AND Kolona = 'BrojKola1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (6311, 6193, NULL, NULL, NULL, 'IZRACUNATO', N'Ispravka 3.3.14 A3: EMU vozila (NHM 8603) su roba na sopstvenim točkovima – 6 stavki dodato iz spiska „CIT 23 Koper-Zemun train EMU 04 05.xlsx“', @Sad),
       (6311, NULL, 'BrojKola1', '6', '7', 'IZRACUNATO', N'Ispravka 3.3.14 A3: 6 vozila + 1 putnička kola', @Sad);

-- A6: 1932 dužina
UPDATE planiranje.tmpJobs SET Duzina2 = (SELECT SUM(s.Duzina) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 1932 AND ISNULL(t.Zamenjena, 0) = 0 AND t.Grupa = 2), Izmenjeno = @Sad WHERE ID = 1932;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (1932, NULL, 'Duzina2', '448.68', '168.04', 'IZRACUNATO', N'Ispravka 3.3.14 A6: dužina = zbir aktivnih stavki (12 kola) – SQL 3.3.13 C1 nije osvežio dužinu', @Sad);

-- A6: 4788 krug zamena
UPDATE planiranje.tmpTeretnica SET Zamenjena = 0, ZamenjenaTeretnicaID = NULL, Izmenjeno = @Sad WHERE ID = 4766 AND JobID = 4788;
UPDATE planiranje.tmpTeretnica SET ZamenjenaTeretnicaID = 4766, Izmenjeno = @Sad WHERE ID IN (3375, 4917) AND JobID = 4788;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4788, 4766, 'Zamenjena', '1', '0', 'IZRACUNATO', N'Ispravka 3.3.14 A6: teretnice 3375 → 4917 → 4766 → 3375 su se zamenile u krugu (0 aktivnih); 4766 (28 kola = BrojKola2, Tara2/Neto2) ponovo aktivna', @Sad);

-- A6 / O8: 2298 ZAHTEV ZA OM BROJ samo dopunjuje
UPDATE b SET Duzina = a.Duzina FROM planiranje.tmpTeretnicaStavke b JOIN planiranje.tmpTeretnicaStavke a ON a.BrojTeretnice = 2156 AND a.BrojKola = b.BrojKola
WHERE b.BrojTeretnice IN (2248, 2249) AND ISNULL(b.Duzina, 0) = 0 AND a.Duzina > 0;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 2248, Izmenjeno = @Sad WHERE ID = 2156 AND JobID = 2298;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (2298, 2156, 'Zamenjena', '0', '1', 'IZRACUNATO', N'Ispravka 3.3.14 A6/O8: „ZAHTEV ZA OM BROJ“ (29 kola) samo dopunjuje spiskove GG055/GG057 (dužine upisane u prazna polja) – 59 → 30 aktivnih stavki', @Sad);

-- ---------------------------------------------------------------- posle
SELECT 'POSLE' AS Stanje, ID, BrojKola1, BrojKola2, Duzina1, Duzina2, Tara1, Tara2, Neto1, Neto2 FROM planiranje.tmpJobs WHERE ID IN (6312, 6311, 1932, 4788, 2298);
SELECT 'POSLE' AS Stanje, t.JobID, t.ID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID
WHERE t.JobID IN (6311, 1932, 4788, 2298) GROUP BY t.JobID, t.ID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID ORDER BY t.JobID, t.ID;
SELECT 'POSLE 6193' AS Stanje, RB, BrojKola, Tara, Neto, Duzina, VRNP FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6193 ORDER BY RB;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 6312) INSERT @Greske VALUES (N'6312 postoji');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE ID = 40112 AND JobID IS NOT NULL) INSERT @Greske VALUES (N'dokument 40112 ima posao');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6193) <> 7 INSERT @Greske VALUES (N'6193 nema 7 stavki');
IF (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6193) <> 7 OR (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6193) <> 7 INSERT @Greske VALUES (N'6193 RB nije 1–7');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 6311 AND BrojKola1 = 7) INSERT @Greske VALUES (N'6311 BrojKola1 nije 7');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1932 AND Duzina2 BETWEEN 168 AND 168.1) INSERT @Greske VALUES (N'1932 Duzina2 nije 168,04');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 4788 AND ISNULL(t.Zamenjena, 0) = 0) <> 28 INSERT @Greske VALUES (N'4788 nema 28 aktivnih stavki');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 2298 AND ISNULL(t.Zamenjena, 0) = 0 AND t.Grupa = 1) <> 30 INSERT @Greske VALUES (N'2298 nema 30 aktivnih stavki');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 2298 AND ISNULL(t.Zamenjena, 0) = 0 AND t.Grupa = 1)
   <> (SELECT COUNT(DISTINCT s.BrojKola) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 2298 AND ISNULL(t.Zamenjena, 0) = 0 AND t.Grupa = 1) INSERT @Greske VALUES (N'2298 ima dupla kola');
SELECT Opis AS GreskaProvere FROM @Greske;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN ROLLBACK; SELECT 'ROLLBACK – provera nije prošla' AS Ishod; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT 'COMMIT' AS Ishod; END
ELSE BEGIN ROLLBACK; SELECT 'PROBA – ROLLBACK (provera prošla)' AS Ishod; END
GO
