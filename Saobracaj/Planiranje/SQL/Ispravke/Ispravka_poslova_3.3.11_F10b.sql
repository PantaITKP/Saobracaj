-- Ispravka_poslova_3.3.11_F10b.sql – CimProvera 3.3.11 F10b (V4, V10; PROMPT_v3.3.11 F10b). 4544 – bez izmene (posao već ima mase iz reda „Ukupno“ 368,48; 4 broja kola
--  RB 14–17 zaista ne prolaze kontrolnu cifru – greška dokumenta, INTERNO ostaje).
--  4052 (UID 2889, 9.12. „RE: Status najave“, CUV for the train ex280 Portogruaro Caorle-Rimski Sancevi.pdf, str. 3–7, FS raspored – tekst PDF-a):
--    28 praznih kola, TARA CRR po kolima u tonama (20.320 …), PESO NETTO 0, TOTALE DISTINTA tara 565080,0 kg = bruto. Sada: tara stavki 0, Tara1 i Bruto1 prazni.
--    Treba: tara po 28 stavki (teretnica 3970, isti redosled kao u PDF-u), Tara1 = Bruto1 = 565,08, Neto1 0 ostaje.
--  4545 (UID 3049, Prahovo br.2.pdf, CIT 23 str. 2 – sken; pročitano sa slike strane, Σ provereno: 1 089 300 / 474 700 / 1 564 000 kg, svaki red bruto = neto + tara):
--    Neto1 je 11.12. 19:44 (NOVA_VERZIJA_CIM, UID 3288 „PRAHOVO 08“) udvostručen 1089,3 → 2178,6: PRAHOVO08 je ISTI list (isti CIT 23, r62 56 120063 3080 069035;
--    drugi komplet sa OCR r62 „06903“ sabran kao drugi list). Tara stavki teretnice 4518: 0 na RB 1–9, a na RB 10–21 = redni broj (10…21) – greška čitača; neto stavki 0.
--    Treba: Neto1 1089,3, Tara1 474,7, Bruto1 1564,0; neto/tara po 21 stavci.
--  tmpJobsPolje (Neto1/Tara1/Bruto1) se usklađuje samo kada polje nije ručno menjano. Istorija „Ispravka 3.3.11 F10b“. Rezervne kopije planiranje.bkp_3311_f10b_* PRE transakcije.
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

DECLARE @M TABLE (JobID int NOT NULL, BrojKola nvarchar(40) NOT NULL, Tara decimal(18,3) NOT NULL, Neto decimal(18,3) NOT NULL, PRIMARY KEY (JobID, BrojKola));
INSERT @M (JobID, BrojKola, Tara, Neto) VALUES
(4052, N'33870762515-2', 20.320, 0.000),
(4052, N'33870762509-5', 20.320, 0.000),
(4052, N'33870762496-5', 20.140, 0.000),
(4052, N'33879339470-5', 20.000, 0.000),
(4052, N'33870762528-5', 20.320, 0.000),
(4052, N'33840764643-3', 19.880, 0.000),
(4052, N'33870762522-8', 20.300, 0.000),
(4052, N'33870768127-0', 20.200, 0.000),
(4052, N'33870762505-3', 20.300, 0.000),
(4052, N'33870762527-7', 20.340, 0.000),
(4052, N'33870762569-9', 20.260, 0.000),
(4052, N'37840764086-1', 19.740, 0.000),
(4052, N'33870762502-0', 20.320, 0.000),
(4052, N'33870768129-6', 20.200, 0.000),
(4052, N'33840764605-2', 19.810, 0.000),
(4052, N'33879332711-9', 20.100, 0.000),
(4052, N'33879345909-4', 20.490, 0.000),
(4052, N'33870762503-8', 20.420, 0.000),
(4052, N'33879334013-8', 19.650, 0.000),
(4052, N'33840764615-1', 19.910, 0.000),
(4052, N'33870762548-3', 20.420, 0.000),
(4052, N'33870762512-9', 20.380, 0.000),
(4052, N'33870762508-7', 20.300, 0.000),
(4052, N'33870762498-1', 20.300, 0.000),
(4052, N'33870768153-6', 20.200, 0.000),
(4052, N'33840764352-1', 20.360, 0.000),
(4052, N'33870762521-0', 20.300, 0.000),
(4052, N'33879333822-3', 19.800, 0.000),
(4545, N'31545962475-7', 22.900, 51.900),
(4545, N'31545964174-4', 21.900, 52.000),
(4545, N'31545961155-6', 22.500, 51.950),
(4545, N'31545954961-6', 22.400, 52.750),
(4545, N'31545963675-1', 22.700, 51.700),
(4545, N'31545968368-8', 23.000, 51.450),
(4545, N'31545968260-7', 22.700, 51.950),
(4545, N'31545947153-0', 22.500, 51.950),
(4545, N'31545947782-6', 22.600, 51.800),
(4545, N'31545964560-4', 22.200, 51.750),
(4545, N'31545966070-2', 22.800, 52.000),
(4545, N'31545968848-9', 22.600, 51.850),
(4545, N'31545961364-4', 22.500, 51.950),
(4545, N'31545954834-5', 22.700, 51.700),
(4545, N'31545949166-0', 22.400, 51.850),
(4545, N'31545963878-1', 22.900, 52.000),
(4545, N'31545949643-8', 22.800, 51.900),
(4545, N'31545964339-3', 22.900, 51.850),
(4545, N'31545953961-7', 22.800, 51.750),
(4545, N'31545968253-2', 22.700, 51.650),
(4545, N'31545959667-4', 22.200, 51.600);

-- zaštite
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (4052, 4545) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4052 AND Izvor = 'Agent' AND BrojKola1 = 28 AND Neto1 = 0 AND Tara1 IS NULL AND Bruto1 IS NULL)
BEGIN SELECT 'STOP: 4052 nije u očekivanom stanju (mase već upisane?)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4545 AND Izvor = 'Agent' AND BrojKola1 = 21 AND Neto1 = 2178.6 AND Tara1 IS NULL AND Bruto1 IS NULL)
BEGIN SELECT 'STOP: 4545 nije u očekivanom stanju (mase već ispravljene?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (4052, 4545) AND TeretnicaID IS NULL AND Kolona IN ('Neto1', 'Tara1', 'Bruto1') AND (RucnoIzmenjeno = 1 OR ISNULL(Izmenio, N'') NOT IN (N'', N'CimProvera')))
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE TeretnicaID IN (3970, 4518) AND (RucnoIzmenjeno = 1 OR ISNULL(Izmenio, N'') NOT IN (N'', N'CimProvera')))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3970 AND JobID = 4052 AND Zamenjena = 0 AND Izvor = 'Agent')
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 4518 AND JobID = 4545 AND Zamenjena = 0 AND Izvor = 'Agent')
   OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID IN (4052, 4545) AND Zamenjena = 0 AND ID NOT IN (3970, 4518))
BEGIN SELECT 'STOP: teretnice 3970 / 4518 nisu jedine aktivne' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN @M m ON m.JobID = 4052 AND m.BrojKola = s.BrojKola WHERE s.BrojTeretnice = 3970 AND s.Tara = 0 AND s.Neto = 0) <> 28
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3970) <> 28
BEGIN SELECT 'STOP: stavke 3970 nisu 28 kola iz PDF-a sa tarom 0' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN @M m ON m.JobID = 4545 AND m.BrojKola = s.BrojKola WHERE s.BrojTeretnice = 4518 AND s.Neto = 0 AND (s.Tara = 0 OR s.Tara = s.RB)) <> 21
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4518) <> 21
BEGIN SELECT 'STOP: stavke 4518 nisu 21 kola sa skena sa pogrešnom tarom (0 / RB)' AS Greska; RETURN; END
IF (SELECT SUM(Tara) FROM @M WHERE JobID = 4052) <> 565.080 OR (SELECT SUM(Tara) FROM @M WHERE JobID = 4545) <> 474.700 OR (SELECT SUM(Neto) FROM @M WHERE JobID = 4545) <> 1089.300
BEGIN SELECT 'STOP: zbir mape nije 565,08 / 474,7 / 1089,3' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, BrojKola1, Neto1, Tara1, Bruto1 FROM planiranje.tmpJobs WHERE ID IN (4052, 4545);
SELECT 'PRE' AS Stanje, BrojTeretnice, COUNT(*) Stavki, SUM(Tara) Tara, SUM(Neto) Neto FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3970, 4518) GROUP BY BrojTeretnice;

-- rezervne kopije (van transakcije)
IF OBJECT_ID('planiranje.bkp_3311_f10b_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3311_f10b_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (4052, 4545);
IF OBJECT_ID('planiranje.bkp_3311_f10b_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_3311_f10b_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3970, 4518);
IF OBJECT_ID('planiranje.bkp_3311_f10b_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3311_f10b_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (4052, 4545) AND TeretnicaID IS NULL AND Kolona IN ('Neto1', 'Tara1', 'Bruto1');

BEGIN TRANSACTION;

-- 1. stavke
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT m.JobID, s.BrojTeretnice, 'Tara', CAST(s.Tara AS nvarchar(30)), CAST(m.Tara AS nvarchar(30)), 'IZRACUNATO',
       N'Ispravka 3.3.11 F10b: tara kola sa spiska (' + CASE WHEN m.JobID = 4052 THEN N'FS CUV ex280, TARA CRR' ELSE N'CIT 23 Prahovo br.2, sken' END + N') – ' + s.BrojKola, @Sad
FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice JOIN @M m ON m.JobID = t.JobID AND m.BrojKola = s.BrojKola
WHERE s.BrojTeretnice IN (3970, 4518) AND ISNULL(s.Tara, -1) <> m.Tara
UNION ALL
SELECT m.JobID, s.BrojTeretnice, 'Neto', CAST(s.Neto AS nvarchar(30)), CAST(m.Neto AS nvarchar(30)), 'IZRACUNATO', N'Ispravka 3.3.11 F10b: neto kola sa CIT 23 Prahovo br.2 (sken) – ' + s.BrojKola, @Sad
FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice JOIN @M m ON m.JobID = t.JobID AND m.BrojKola = s.BrojKola
WHERE s.BrojTeretnice IN (3970, 4518) AND ISNULL(s.Neto, -1) <> m.Neto;

UPDATE s SET Tara = m.Tara, Neto = m.Neto
FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice JOIN @M m ON m.JobID = t.JobID AND m.BrojKola = s.BrojKola
WHERE s.BrojTeretnice IN (3970, 4518);

-- 2. posao
UPDATE planiranje.tmpJobs SET Tara1 = 565.080, Bruto1 = 565.080, Izmenjeno = @Sad WHERE ID = 4052 AND Tara1 IS NULL AND Bruto1 IS NULL AND Neto1 = 0;
UPDATE planiranje.tmpJobs SET Neto1 = 1089.300, Tara1 = 474.700, Bruto1 = 1564.000, Izmenjeno = @Sad WHERE ID = 4545 AND Neto1 = 2178.6 AND Tara1 IS NULL AND Bruto1 IS NULL;
UPDATE p SET Vrednost = v.Vrednost, Pouzdanost = 90, Izmenjeno = @Sad
FROM planiranje.tmpJobsPolje p JOIN (SELECT 4052 JobID, 'Tara1' Kolona, N'565.08' Vrednost UNION ALL SELECT 4052, 'Bruto1', N'565.08'
                                      UNION ALL SELECT 4545, 'Neto1', N'1089.3' UNION ALL SELECT 4545, 'Tara1', N'474.7' UNION ALL SELECT 4545, 'Bruto1', N'1564') v
     ON v.JobID = p.JobID AND v.Kolona = p.Kolona
WHERE p.TeretnicaID IS NULL AND p.RucnoIzmenjeno = 0 AND ISNULL(p.Izmenio, N'') IN (N'', N'CimProvera');
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4052, 'Tara1', NULL, '565.08', 'IZRACUNATO', N'Ispravka 3.3.11 F10b (V4): tara = Σ TARA CRR 28 kola (FS CUV ex280, TOTALE DISTINTA 565080 kg), prazna kola', @Sad),
       (4052, 'Bruto1', NULL, '565.08', 'IZRACUNATO', N'Ispravka 3.3.11 F10b (V4): bruto = tara (prazna kola, neto 0)', @Sad),
       (4545, 'Neto1', '2178.6', '1089.3', 'IZRACUNATO', N'Ispravka 3.3.11 F10b (V10): PRAHOVO08 (UID 3288) je isti list kao Prahovo br.2 (r62 …069035) – neto nije zbir dva lista; TOTAL 1 089 300 kg', @Sad),
       (4545, 'Tara1', NULL, '474.7', 'IZRACUNATO', N'Ispravka 3.3.11 F10b (V10): tara CIT 23 Prahovo br.2, TOTAL 474 700 kg', @Sad),
       (4545, 'Bruto1', NULL, '1564', 'IZRACUNATO', N'Ispravka 3.3.11 F10b (V10): bruto CIT 23 Prahovo br.2, TOTAL 1 564 000 kg (= neto + tara)', @Sad);

-- POSLE
SELECT 'POSLE' AS Stanje, ID, BrojKola1, Neto1, Tara1, Bruto1 FROM planiranje.tmpJobs WHERE ID IN (4052, 4545);
SELECT 'POSLE' AS Stanje, BrojTeretnice, COUNT(*) Stavki, SUM(Tara) Tara, SUM(Neto) Neto FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3970, 4518) GROUP BY BrojTeretnice;

-- provera
DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4052 AND Neto1 = 0 AND Tara1 = 565.08 AND Bruto1 = 565.08 AND BrojKola1 = 28) INSERT @Greske VALUES (N'4052 mase nisu 0 / 565,08 / 565,08');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4545 AND Neto1 = 1089.3 AND Tara1 = 474.7 AND Bruto1 = 1564 AND BrojKola1 = 21) INSERT @Greske VALUES (N'4545 mase nisu 1089,3 / 474,7 / 1564');
IF (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3970) <> (SELECT Tara1 FROM planiranje.tmpJobs WHERE ID = 4052)
   OR (SELECT SUM(Neto) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3970) <> 0 INSERT @Greske VALUES (N'Σ stavki 3970 ≠ posao 4052');
IF (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4518) <> (SELECT Tara1 FROM planiranje.tmpJobs WHERE ID = 4545)
   OR (SELECT SUM(Neto) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4518) <> (SELECT Neto1 FROM planiranje.tmpJobs WHERE ID = 4545) INSERT @Greske VALUES (N'Σ stavki 4518 ≠ posao 4545');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (4052, 4545) AND ABS(Bruto1 - Neto1 - Tara1) > 0.001) INSERT @Greske VALUES (N'bruto ≠ neto + tara');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3970, 4518) AND (Tara < 8 OR Tara > 45)) INSERT @Greske VALUES (N'tara stavke van 8–45 t');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.bkp_3311_f10b_tmpTeretnicaStavke b ON b.ID = s.ID
           WHERE s.BrojTeretnice <> b.BrojTeretnice OR ISNULL(s.RB, -1) <> ISNULL(b.RB, -1) OR s.BrojKola <> b.BrojKola OR ISNULL(s.VRNP, N'') <> ISNULL(b.VRNP, N''))
   INSERT @Greske VALUES (N'promenjena kolona stavke van Tara / Neto');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID IN (4052, 4545) AND Napomena LIKE N'Ispravka 3.3.11 F10b%' AND Vreme = @Sad) <> 5 + 28 + 21 + 21
   INSERT @Greske VALUES (N'istorija F10b nije 75 redova (5 posla + 28 + 21 tara + 21 neto)');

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
