-- Ispravka_poslova_3.3.9_F10.sql – CimProvera 3.3.9 F10 (V14, posao 4549; PROMPT_v3.3.9 F10; COMMIT dozvoljen promptom 11.12.).
--  UID 3102 „Dokumentacija za predaju ID 1770 Novi Sad“: „CIT 23.xls 29 vagona.pdf“ (KP obrazac) ima taru u tonama, 23,3 t po kolima, „Ukupno“ 675,70 –
--  čitač 3.3.8 je odbacivao mase ispod 1.000 (kg), pa grupa 2 nije imala taru ni bruto. 3.3.9 (TabelaKola) čita taru u tonama – ponovna obrada UID 3102
--  daje Tara2 = Bruto2 = 675,700 t, Neto2 0. Ispravka: stavke teretnice 4521 bez tare dobijaju 23,3 t i neto 0 (prazna kola), zaglavlje 4549 Tara2/Bruto2 675,700.
--  Ostali poslovi iz F10 (4052, 4544, 4545) → 3.3.10 (čitač nije menjan za njih).
-- Ispravke se NE označavaju kao ručne; istorija „Ispravka 3.3.9 F10“. Rezervna kopija planiranje.bkp_339f10_* PRE transakcije.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4549 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4549 AND Tara2 IS NULL AND Bruto2 IS NULL AND BrojKola2 = 29)
BEGIN SELECT 'STOP: 4549 nije u očekivanom stanju (Tara2/Bruto2 već upisani?)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 4521 AND JobID = 4549 AND ISNULL(Zamenjena, 0) = 0)
BEGIN SELECT 'STOP: teretnica 4521 nije aktivna teretnica posla 4549' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 4549 AND RucnoIzmenjeno = 1 AND (Kolona IN ('Tara2', 'Bruto2', 'Neto2') OR TeretnicaID = 4521))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, BrojKola2, Neto2, Tara2, Bruto2 FROM planiranje.tmpJobs WHERE ID = 4549;
SELECT 'PRE' AS Stanje, COUNT(*) Stavki, SUM(Tara) Tara, SUM(CASE WHEN ISNULL(Tara, 0) = 0 THEN 1 ELSE 0 END) BezTare FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4521;

IF OBJECT_ID('planiranje.bkp_339f10_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_339f10_tmpJobs FROM planiranje.tmpJobs WHERE ID = 4549;
IF OBJECT_ID('planiranje.bkp_339f10_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_339f10_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4521;

BEGIN TRANSACTION;

UPDATE planiranje.tmpTeretnicaStavke SET Tara = 23.3, Neto = 0 WHERE BrojTeretnice = 4521 AND ISNULL(Tara, 0) = 0;
DECLARE @tara decimal(18,3) = (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4521);
UPDATE planiranje.tmpJobs SET Neto2 = 0, Tara2 = @tara, Bruto2 = @tara, Izmenjeno = @Sad WHERE ID = 4549;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4549, 4521, 'Tara', NULL, '23.3 × 29', 'IZRACUNATO', N'Ispravka 3.3.9 F10 (V14): tara kola sa „CIT 23.xls 29 vagona.pdf“ (UID 3102) u tonama – 23,3 t po kolima, Ukupno 675,70 t; čitač 3.3.8 je nije pročitao', @Sad),
       (4549, NULL, 'Tara2', NULL, CAST(@tara AS nvarchar(30)), 'IZRACUNATO', N'Ispravka 3.3.9 F10 (V14): zbir tare spiska (prazna kola – neto 0, bruto = tara)', @Sad),
       (4549, NULL, 'Bruto2', NULL, CAST(@tara AS nvarchar(30)), 'IZRACUNATO', N'Ispravka 3.3.9 F10 (V14): prazna kola – bruto = tara', @Sad);

SELECT 'POSLE' AS Stanje, ID, BrojKola2, Neto2, Tara2, Bruto2 FROM planiranje.tmpJobs WHERE ID = 4549;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF ABS(@tara - 675.700) > 0.01 INSERT @Greske VALUES (N'zbir tare ≠ 675,700 (Ukupno na spisku)');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4521 AND ISNULL(Tara, 0) = 0) INSERT @Greske VALUES (N'stavka bez tare');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4549 AND Bruto2 = Tara2 + Neto2) INSERT @Greske VALUES (N'bruto ≠ neto + tara');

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
