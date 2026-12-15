-- Ispravka_poslova_3.3.13_D2_4589.sql – CimProvera 3.3.13 (PROMPT_v3.3.13 tačka D2 / Z2; COMMIT dozvoljen promptom kada proba prođe).
--  Posao 4589 (amonijak, Devnya → Šabac, 25 kola = list 13 kola + list 12 kola). Teretnica 4555 (13 kola, „drugi deo“ / 4643.xlsx) je potpuna.
--  Teretnica 4556 („reexport docs_12wagons.pdf“, OCR) ima 11 od 12 kola: nedostaje 37807819979-1 – prvo kolo „ZAHTEV ZA OM BROJ … prvi deo.xlsx“
--  (UID 3407, list ЗАХТЕВ ЗА ОМ БРОЈ: 12 kola, svih ostalih 11 su u 4556). Ispravka: stavka 37807819979-1 se dodaje kao RB 1 (redosled prvog dela), ostale RB 2…12.
--  Mase po kolima 4556 se ne menjaju (OCR je u koloni neto čitao bruto ~79 t za 6 kola – otvoreno pitanje); mase posla (TL) ostaju. bkp_3313_d2_*.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4589 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4556) <> 11 OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 4589 AND REPLACE(s.BrojKola, '-', '') = '378078199791')
BEGIN SELECT 'STOP: 4556 nije 11 stavki ili kolo već postoji' AS Greska; RETURN; END
-- isto kolo je u poslu 2610 (grupa 2, raniji obrt istih cisterni – odlazak praznih) – drugi obrt, nije sukob; samo prikaz
SELECT 'ISTO KOLO U DRUGOM POSLU (raniji obrt)' AS Info, t.JobID, t.Grupa, s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice
WHERE ISNULL(t.Zamenjena, 0) = 0 AND REPLACE(s.BrojKola, '-', '') = '378078199791' AND t.JobID <> 4589;

SELECT 'PRE' AS Stanje, BrojTeretnice, COUNT(*) Stavki FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (4555, 4556) GROUP BY BrojTeretnice;
IF OBJECT_ID('planiranje.bkp_3313_d2_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_3313_d2_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (4555, 4556);

BEGIN TRANSACTION;

UPDATE planiranje.tmpTeretnicaStavke SET RB = RB + 1 WHERE BrojTeretnice = 4556;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, VRNP, Otpravna, Uputna, RID, NamernaGreska, Popisana, DokumentID, Izvor)
SELECT TOP 1 1, 4556, N'37807819979-1', s.Serija, s.BrojOsovina, s.Duzina, NULL, NULL, s.VRNP, s.Otpravna, s.Uputna, s.RID, 0, 0, 35275, s.Izvor
FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 4556 AND s.BrojKola = N'37807819972-6';
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4589, 4556, NULL, NULL, NULL, 'IZRACUNATO', N'Ispravka 3.3.13 D2: dodato kolo 37807819979-1 (RB 1) iz „ZAHTEV ZA OM BROJ … prvi deo.xlsx“ (UID 3407) – OCR liste 12wagons ga nije pročitao; teretnica 12 kola, posao 13 + 12 = 25', @Sad);

SELECT 'POSLE' AS Stanje, BrojTeretnice, COUNT(*) Stavki, MIN(RB) RBmin, MAX(RB) RBmax FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (4555, 4556) GROUP BY BrojTeretnice;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4556) <> 12 OR (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4556) <> 12 OR (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4556) <> 12 INSERT @Greske VALUES (N'4556 nije 12 / RB 1–12');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 4589 AND ISNULL(t.Zamenjena, 0) = 0) <> 25 INSERT @Greske VALUES (N'posao nema 25 aktivnih stavki');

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
