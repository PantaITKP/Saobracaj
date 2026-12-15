-- Ispravka_poslova_3.3.13_B5_5813.sql – CimProvera 3.3.13 (PROMPT_v3.3.13 tačka B5; COMMIT dozvoljen promptom kada proba prođe).
--  UID 3603 Euro Gas („FW: Ponuda za transport“): 5 CIM listova (propylene str. 13, 27, 41, 55 i Top Mix str. 19), svaki za GRUPU kola – r18 samo prvo kolo,
--  r25 zbir grupe (2, 7, 2, 5 i 8 kola = 24, bruto 1.772,45 t). Agent je brojao 1 kola po listu (5) i spiskove sa ≥ 3 kola proglasio tuđim (SpisakTudjihKola) –
--  teretnice 5745 (8), 5746 (7), 5747 (5) bez posla; posao 5813 ima teretnicu 5748 (4 kola), BrojKola1 5, Neto1 160,1 (samo dva lista sa neto).
--  Ispravka: stavke 5746, 5747, 5745 se premeštaju u teretnicu 5748 (redom listova u PDF-u: propylene pa Top Mix), RB 1…24; te tri teretnice dobijaju JobID 5813
--  i Zamenjena = 1 (trag); posao 5813: BrojKola1 24, Neto1 999,05 (= bruto 1.772,45 − tara 773,4), Bruto1 1.772,45; Tara1 773,4 ostaje.
--  NHM1 ostaje 2901 (propylene); Top Mix 2711 (UN 1965) ide u istoriju. Redosled kola između listova nije siguran – proverava korisnik. bkp_3313_b5_*.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 5813 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 5813 AND BrojKola1 = 5 AND Neto1 = 160.1 AND Tara1 = 773.4)
BEGIN SELECT 'STOP: 5813 nije u očekivanom stanju (već ispravljen?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID IN (5745, 5746, 5747) AND JobID IS NOT NULL)
BEGIN SELECT 'STOP: teretnice 5745–5747 već imaju posao' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (5745, 5746, 5747, 5748)) <> 24
BEGIN SELECT 'STOP: nije 24 stavke' AS Greska; RETURN; END
IF (SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (5745, 5746, 5747, 5748)) <> 24
BEGIN SELECT 'STOP: ista kola na dva spiska' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 5813 AND RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, BrojKola1, NHM1, Neto1, Tara1, Bruto1 FROM planiranje.tmpJobs WHERE ID = 5813;

IF OBJECT_ID('planiranje.bkp_3313_b5_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3313_b5_tmpJobs FROM planiranje.tmpJobs WHERE ID = 5813;
IF OBJECT_ID('planiranje.bkp_3313_b5_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3313_b5_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 5813;
IF OBJECT_ID('planiranje.bkp_3313_b5_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3313_b5_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID IN (5745, 5746, 5747, 5748);
IF OBJECT_ID('planiranje.bkp_3313_b5_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_3313_b5_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (5745, 5746, 5747, 5748);

BEGIN TRANSACTION;

;WITH r AS (SELECT ID, ROW_NUMBER() OVER (ORDER BY CASE BrojTeretnice WHEN 5748 THEN 1 WHEN 5746 THEN 2 WHEN 5747 THEN 3 ELSE 4 END, RB, ID) n
            FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (5745, 5746, 5747, 5748))
UPDATE s SET RB = r.n, BrojTeretnice = 5748 FROM planiranje.tmpTeretnicaStavke s JOIN r ON r.ID = s.ID;
UPDATE planiranje.tmpTeretnica SET JobID = 5813, Grupa = 1, Zamenjena = 1 WHERE ID IN (5745, 5746, 5747);
UPDATE planiranje.tmpJobs SET BrojKola1 = 24, Neto1 = 999.050, Bruto1 = 1772.450, Izmenjeno = @Sad WHERE ID = 5813;
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'BrojKola1' THEN N'24' WHEN 'Neto1' THEN N'999.050' ELSE N'1772.450' END,
       TekstIzDokumenta = N'5 CIM listova po grupi kola (r25: 140,5 + 498,7 + 147,8 + 371,0 + 614,45 t bruto; tara 773,4 t), spiskovi 2+7+2+5+8 kola – ispravka 3.3.13 B5', Izmenjeno = @Sad
WHERE JobID = 5813 AND TeretnicaID IS NULL AND Kolona IN ('BrojKola1', 'Neto1', 'Bruto1') AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (5813, 5748, NULL, NULL, NULL, 'IZRACUNATO', N'Ispravka 3.3.13 B5: stavke spiskova 5746 (7), 5747 (5), 5745 (8, Top Mix NHM 2711 UN 1965) premeštene u 5748 – 24 kola; redosled između listova proveriti', @Sad),
       (5813, NULL, 'BrojKola1', '5', '24', 'IZRACUNATO', N'Ispravka 3.3.13 B5: CIM po grupi kola, ne po vagonu', @Sad),
       (5813, NULL, 'Neto1', '160.100', '999.050', 'IZRACUNATO', N'Ispravka 3.3.13 B5: bruto 1772,45 − tara 773,4', @Sad),
       (5813, NULL, 'Bruto1', NULL, '1772.450', 'IZRACUNATO', N'Ispravka 3.3.13 B5: zbir r25 pet listova', @Sad);

SELECT 'POSLE' AS Stanje, ID, BrojKola1, NHM1, Neto1, Tara1, Bruto1 FROM planiranje.tmpJobs WHERE ID = 5813;
SELECT 'POSLE' AS Stanje, BrojTeretnice, COUNT(*) Stavki, MIN(RB) RBmin, MAX(RB) RBmax FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (5745, 5746, 5747, 5748) GROUP BY BrojTeretnice;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748) <> 24 OR (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748) <> 24 INSERT @Greske VALUES (N'5748 nije 24 / RB 1–24');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 5813 AND BrojKola1 = 24 AND Neto1 = 999.05 AND Tara1 = 773.4 AND Bruto1 = 1772.45) INSERT @Greske VALUES (N'5813 nije 24 / 999,05');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 5813 AND ABS(Bruto1 - Neto1 - Tara1) < 0.001) INSERT @Greske VALUES (N'bruto ≠ neto + tara');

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
