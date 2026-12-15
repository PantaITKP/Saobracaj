-- Ispravka_poslova_3.3.13_A_2546.sql – CimProvera 3.3.13 (PROMPT_v3.3.13 tačka A = Z1 iz PROMPT_v3.3.12.1; COMMIT dozvoljen promptom kada proba prođe).
--  Z1: UID 3479 (13.12. 17:45, „Dokumentacija za predaju ID 1818 Vrsac gr.-Brasina gr“) je teretnicu praznog povratka 5171 (grupa 2 posla 2546 od
--  pripajanja 5181 → 2546, 12.12. 15:19) prebacio u grupu 1 (istorija 94063 „spisak prebačen u grupu 1“) i grupi 1 upisao prazna kola:
--  NHM1 15967 → 24794, Neto1 1.329,57 → 0, Tara1 649,78 → 638,6, Bruto1 1.979,35 → 638,6 (istorija 94065–94068). Uzrok: tranzit = „samo grupa 1“
--  (UpisVoza, samoGrupa1) i kada je povratak pripojen kao grupa 2 – ispravljeno u 3.3.13 (SamoGrupa1Spiska).
--  Vraća se: teretnica 5171 → Grupa 2; grupa 1 na vrednosti iz istorije (StaraVrednost 94065–94068); polja (tmpJobsPolje) grupe 1 sa dokumenta 35343.
--  Grupa 2 (25 praznih, 638,6 t, NHM 24794 = 9922) ostaje. Ručno menjana polja i NapomenaKorisnika se ne diraju. Rezervne kopije planiranje.bkp_3313_a_* PRE transakcije.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2546 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2546 AND NHM1 = 24794 AND Neto1 = 0 AND Tara1 = 638.6 AND Bruto1 = 638.6 AND BrojKola1 = 25)
BEGIN SELECT 'STOP: 2546 nije u očekivanom stanju (već ispravljen?)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 5171 AND JobID = 2546 AND Grupa = 1 AND ISNULL(Zamenjena, 0) = 0)
BEGIN SELECT 'STOP: teretnica 5171 nije u očekivanom stanju' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE ID = 94065 AND JobID = 2546 AND Kolona = 'NHM1' AND StaraVrednost = '15967')
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE ID = 94066 AND JobID = 2546 AND Kolona = 'Bruto1' AND StaraVrednost = '1979.35')
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE ID = 94067 AND JobID = 2546 AND Kolona = 'Neto1' AND StaraVrednost = '1329.57')
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE ID = 94068 AND JobID = 2546 AND Kolona = 'Tara1' AND StaraVrednost = '649.78')
BEGIN SELECT 'STOP: istorija 94065–94068 nije kao očekivano' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 2546 AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1 AND Kolona IN ('NHM1', 'Neto1', 'Tara1', 'Bruto1'))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, BrojKola1, NHM1, Neto1, Tara1, Bruto1, BrojKola2, NHM2, Neto2, Tara2, Bruto2, CAST(NapomenaKorisnika1 AS nvarchar(100)) NapKor1 FROM planiranje.tmpJobs WHERE ID = 2546;
SELECT 'PRE' AS Stanje, t.ID, t.Grupa, COUNT(s.ID) Stavki, SUM(s.Tara) Tara, SUM(s.Neto) Neto FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID = 2546 GROUP BY t.ID, t.Grupa;

IF OBJECT_ID('planiranje.bkp_3313_a_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3313_a_tmpJobs FROM planiranje.tmpJobs WHERE ID = 2546;
IF OBJECT_ID('planiranje.bkp_3313_a_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3313_a_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 2546 AND TeretnicaID IS NULL;
IF OBJECT_ID('planiranje.bkp_3313_a_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3313_a_tmpTeretnica FROM planiranje.tmpTeretnica WHERE JobID = 2546;

BEGIN TRANSACTION;

UPDATE planiranje.tmpTeretnica SET Grupa = 2 WHERE ID = 5171 AND JobID = 2546;
UPDATE planiranje.tmpJobs SET NHM1 = 15967, Neto1 = 1329.570, Tara1 = 649.780, Bruto1 = 1979.350, Izmenjeno = @Sad WHERE ID = 2546;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (2546, 5171, 'Grupa', '1', '2', 'IZRACUNATO', N'Ispravka 3.3.13 A (Z1): teretnica praznog povratka (5181 pripojen kao grupa 2) vraćena u grupu 2 – UID 3479 ju je pogrešno prebacio u grupu 1', @Sad),
       (2546, NULL, 'NHM1', '24794', '15967', 'IZRACUNATO', N'Ispravka 3.3.13 A (Z1): vraćeno stanje pre UID 3479 (istorija 94065)', @Sad),
       (2546, NULL, 'Neto1', '0', '1329.57', 'IZRACUNATO', N'Ispravka 3.3.13 A (Z1): vraćeno stanje pre UID 3479 (istorija 94067)', @Sad),
       (2546, NULL, 'Tara1', '638.6', '649.78', 'IZRACUNATO', N'Ispravka 3.3.13 A (Z1): vraćeno stanje pre UID 3479 (istorija 94068)', @Sad),
       (2546, NULL, 'Bruto1', '638.6', '1979.35', 'IZRACUNATO', N'Ispravka 3.3.13 A (Z1): vraćeno stanje pre UID 3479 (istorija 94066)', @Sad);

UPDATE planiranje.tmpJobsPolje SET Vrednost = N'15967', Rubrika = N'istorija', Pouzdanost = 90, DokumentID = 16355, TekstIzDokumenta = N'NHM 2818 (CIM ALRO 6) – vraćeno ispravkom 3.3.13 A (Z1)', Izmenjeno = @Sad
WHERE JobID = 2546 AND TeretnicaID IS NULL AND Kolona = 'NHM1' AND RucnoIzmenjeno = 0 AND DokumentID = 35343;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1329.57', Rubrika = N'istorija', Pouzdanost = 90, DokumentID = 16355, TekstIzDokumenta = N'CIT 23 / r25 voz 06: 25 kola, neto 1.329,570 t – vraćeno ispravkom 3.3.13 A (Z1)', Izmenjeno = @Sad
WHERE JobID = 2546 AND TeretnicaID IS NULL AND Kolona = 'Neto1' AND RucnoIzmenjeno = 0 AND DokumentID = 35343;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'649.78', Rubrika = N'istorija', Pouzdanost = 90, DokumentID = 16355, TekstIzDokumenta = N'zbir tare CIT 23 (25 kola) 649,780 t – vraćeno ispravkom 3.3.13 A (Z1)', Izmenjeno = @Sad
WHERE JobID = 2546 AND TeretnicaID IS NULL AND Kolona = 'Tara1' AND RucnoIzmenjeno = 0 AND DokumentID = 35343;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1979.35', Rubrika = N'istorija', Pouzdanost = 90, DokumentID = 16355, TekstIzDokumenta = N'bruto = neto 1.329,570 + tara 649,780 t – vraćeno ispravkom 3.3.13 A (Z1)', Izmenjeno = @Sad
WHERE JobID = 2546 AND TeretnicaID IS NULL AND Kolona = 'Bruto1' AND RucnoIzmenjeno = 0 AND DokumentID = 35343;

SELECT 'POSLE' AS Stanje, ID, BrojKola1, NHM1, Neto1, Tara1, Bruto1, BrojKola2, NHM2, Neto2, Tara2, Bruto2 FROM planiranje.tmpJobs WHERE ID = 2546;
SELECT 'POSLE' AS Stanje, t.ID, t.Grupa, COUNT(s.ID) Stavki, SUM(s.Tara) Tara, SUM(s.Neto) Neto FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID = 2546 GROUP BY t.ID, t.Grupa;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2546 AND NHM1 = 15967 AND Neto1 = 1329.57 AND Tara1 = 649.78 AND Bruto1 = 1979.35 AND BrojKola1 = 25
               AND NHM2 = 24794 AND Neto2 = 0 AND Tara2 = 638.6 AND Bruto2 = 638.6 AND BrojKola2 = 25) INSERT @Greske VALUES (N'2546 grupa 1 / 2 nije kao očekivano');
IF ABS((SELECT Bruto1 - Neto1 - Tara1 FROM planiranje.tmpJobs WHERE ID = 2546)) > 0.001 INSERT @Greske VALUES (N'bruto1 ≠ neto1 + tara1');
-- broj kola = aktivne stavke po grupi
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 2546 AND t.Grupa = 1 AND ISNULL(t.Zamenjena, 0) = 0) <> 25 INSERT @Greske VALUES (N'grupa 1 nema 25 aktivnih stavki');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 2546 AND t.Grupa = 2 AND ISNULL(t.Zamenjena, 0) = 0) <> 25 INSERT @Greske VALUES (N'grupa 2 nema 25 aktivnih stavki');
IF ABS((SELECT SUM(s.Neto) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 2546 AND t.Grupa = 1 AND ISNULL(t.Zamenjena, 0) = 0) - 1329.57) > 0.01 INSERT @Greske VALUES (N'neto stavki grupe 1 ≠ 1.329,57');
IF ABS((SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 2546 AND t.Grupa = 2 AND ISNULL(t.Zamenjena, 0) = 0) - 638.6) > 0.01 INSERT @Greske VALUES (N'tara stavki grupe 2 ≠ 638,6');
-- ručna polja / NapomenaKorisnika nisu dirani
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN planiranje.bkp_3313_a_tmpJobs b ON b.ID = j.ID WHERE ISNULL(CAST(j.NapomenaKorisnika1 AS nvarchar(max)), '') <> ISNULL(CAST(b.NapomenaKorisnika1 AS nvarchar(max)), '')) INSERT @Greske VALUES (N'NapomenaKorisnika1 promenjena');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p JOIN planiranje.bkp_3313_a_tmpJobsPolje b ON b.ID = p.ID WHERE p.RucnoIzmenjeno = 1 AND ISNULL(p.Vrednost, '') <> ISNULL(b.Vrednost, '')) INSERT @Greske VALUES (N'ručno polje promenjeno');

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
