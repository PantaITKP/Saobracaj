-- Ispravka_poslova_3.3.13_B1_2231.sql – CimProvera 3.3.13 (PROMPT_v3.3.13 tačka B1; COMMIT dozvoljen promptom kada proba prođe).
--  B1: UID 3645 (14.12. 15:53, „CIT 23.xls“) – Excel ima dva lista: „CIT 23“ (zaglavlje Spisak kola – Wagenliste, 33 vidljiva kola = tovarni list) i
--  pomoćni list bez ijednog natpisa (31 drugih kola, samo broj i tara). Agent ih je sabrao: teretnica 5752 = 64 stavke, BrojKola2 33 → 64.
--  Ponovna obrada sa 3.3.13 (15.12. 00:59, Izvor Provera, mailovi 1454, 2000, 2091, 2749, 3645, 3663): teretnica 33 kola (5801) – ista 33 kola kao u 5752.
--  Ispravka: iz 5752 se brišu (DELETE) stavke koje nisu u spisku CIT 23 (lista sa natpisima); RB 1…33 po postojećem redosledu; BrojKola2 64 → 33.
--  Mase grupe 2 (Tara2 = Bruto2 677,26 iz konačnog CUV-a UID 3663, Neto2 0) se ne menjaju (otvoreno pitanje: CIT 23 -32.pdf 32 kola / Excel 33 kola).
--  Rezervne kopije planiranje.bkp_3313_b1_* PRE transakcije. Ručno menjana polja se ne diraju.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2231 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2231 AND BrojKola2 = 64)
BEGIN SELECT 'STOP: 2231 nije u očekivanom stanju (već ispravljen?)' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5752) <> 64
BEGIN SELECT 'STOP: teretnica 5752 nema 64 stavke' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 2231 AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1 AND Kolona = 'BrojKola2')
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

-- 33 kola lista „CIT 23“ (redovi 29–61 lista sa zaglavljem; isti skup kao teretnica ponovne obrade 3.3.13)
DECLARE @Kola TABLE (BrojKola nvarchar(40) PRIMARY KEY);
INSERT @Kola VALUES
 (N'31785300690-4'),(N'31785300943-7'),(N'31785300986-6'),(N'31785301046-8'),(N'31785300584-9'),(N'31785300643-3'),(N'31785301060-9'),(N'31785301051-8'),
 (N'31785300630-0'),(N'31785300681-3'),(N'31785300944-5'),(N'31785300576-5'),(N'31785300139-2'),(N'31785300942-9'),(N'31785300803-3'),(N'31785300910-6'),
 (N'31785300384-4'),(N'31785300596-3'),(N'31785300712-6'),(N'31785300795-1'),(N'31785300772-0'),(N'31785300935-3'),(N'31785300748-0'),(N'31785300962-7'),
 (N'31785300710-0'),(N'31785300717-5'),(N'31785300829-8'),(N'31785300967-6'),(N'31785300851-2'),(N'31785300733-2'),(N'31785300792-8'),(N'31785300455-2'),
 (N'31785300407-3');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN @Kola k ON k.BrojKola = s.BrojKola WHERE s.BrojTeretnice = 5752) <> 33
BEGIN SELECT 'STOP: u 5752 nisu sva 33 kola lista CIT 23' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, BrojKola2, NHM2, Neto2, Tara2, Bruto2 FROM planiranje.tmpJobs WHERE ID = 2231;
SELECT 'PRE' AS Stanje, COUNT(*) Stavki, SUM(Tara) Tara, MIN(RB) RBmin, MAX(RB) RBmax FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5752;

IF OBJECT_ID('planiranje.bkp_3313_b1_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3313_b1_tmpJobs FROM planiranje.tmpJobs WHERE ID = 2231;
IF OBJECT_ID('planiranje.bkp_3313_b1_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_3313_b1_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5752;
IF OBJECT_ID('planiranje.bkp_3313_b1_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3313_b1_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 2231;

BEGIN TRANSACTION;

DECLARE @Obrisano int;
DELETE s FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 5752 AND NOT EXISTS (SELECT 1 FROM @Kola k WHERE k.BrojKola = s.BrojKola);
SET @Obrisano = @@ROWCOUNT;
;WITH r AS (SELECT ID, ROW_NUMBER() OVER (ORDER BY RB, ID) n FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5752)
UPDATE s SET RB = r.n FROM planiranje.tmpTeretnicaStavke s JOIN r ON r.ID = s.ID;
UPDATE planiranje.tmpJobs SET BrojKola2 = 33, Izmenjeno = @Sad WHERE ID = 2231;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'33', Rubrika = N'spisak', TekstIzDokumenta = N'CIT 23.xls, list „CIT 23“: 33 kola (= tovarni list) – ispravka 3.3.13 B1', Izmenjeno = @Sad
WHERE JobID = 2231 AND TeretnicaID IS NULL AND Kolona = 'BrojKola2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (2231, 5752, NULL, NULL, NULL, 'IZRACUNATO', N'Ispravka 3.3.13 B1: obrisano ' + CAST(@Obrisano AS nvarchar(10)) + N' kola pomoćnog lista Excel-a bez natpisa (CIT 23.xls) – nisu deo spiska; RB 1–33', @Sad),
       (2231, NULL, 'BrojKola2', '64', '33', 'IZRACUNATO', N'Ispravka 3.3.13 B1: 64 = list CIT 23 (33) + pomoćni list (31) sabrani; tovarni list 33', @Sad);

SELECT 'POSLE' AS Stanje, ID, BrojKola2, NHM2, Neto2, Tara2, Bruto2 FROM planiranje.tmpJobs WHERE ID = 2231;
SELECT 'POSLE' AS Stanje, COUNT(*) Stavki, SUM(Tara) Tara, MIN(RB) RBmin, MAX(RB) RBmax FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5752;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF @Obrisano <> 31 INSERT @Greske VALUES (N'obrisano nije 31');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2231 AND BrojKola2 = 33) INSERT @Greske VALUES (N'BrojKola2 nije 33');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5752) <> 33 INSERT @Greske VALUES (N'5752 nema 33 stavke');
IF (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5752) <> 33 OR (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5752) <> 33 INSERT @Greske VALUES (N'RB nije 1–33');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN planiranje.bkp_3313_b1_tmpJobs b ON b.ID = j.ID WHERE ISNULL(j.Tara2, -1) <> ISNULL(b.Tara2, -1) OR ISNULL(j.Neto2, -1) <> ISNULL(b.Neto2, -1) OR ISNULL(j.Bruto2, -1) <> ISNULL(b.Bruto2, -1)) INSERT @Greske VALUES (N'mase promenjene');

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
