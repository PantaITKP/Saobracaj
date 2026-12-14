-- Ispravka_poslova_3.3.11_F20.sql – CimProvera 3.3.11 (PROMPT_v3.3.11 X1 / F20; COMMIT dozvoljen promptom kada proba prođe).
--  X1 (#151, #152): posao 4812 (UID 3180, Lukavac#3 → Chop, kalcinirana soda NHM 2836, utovaren voz) upisan je kao prazna kola: SKM str. 2 pročitan kao CUV
--  („X u kućici CUV; NHM robe: CIM“), pa je neto sa spiska upisan kao tara (Tara1 = Bruto1 = 686,369, NHM1 → 24794 / 9922), a drugi list istog voza
--  (EXA 23629, r25 688.875 / 300.610 / 989.485 kg) nije sabran (isti ključ zapisa „ref:KP0482026|463|1413“).
--  Ponovna obrada sa 3.3.11 (Izvor Alat, 12.12. 14:16): NHM1 16086, BrojKola1 26, Neto1 1.375,245, Tara1 602,890, Bruto1 1.978,135 t (zbir r25 oba lista:
--  686,370 + 688,875 / 302,280 + 300,610 / 988,650 + 989,485). Stavke teretnice 4791 (26 kola) su iste kao u ponovnoj obradi – ne diraju se.
--  Zapis TL: „p“ (prazna) → false; dodaje se zapis drugog lista „ref:KP0482026|463|1413|m:989485“ (dokument 31662, EXA 23629) – kao što 3.3.11 upisuje.
-- Ručno menjana polja se ne diraju (zaštita). Istorija „Ispravka 3.3.11 F20“. Rezervne kopije planiranje.bkp_3311_f20_* PRE transakcije.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4812 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4812 AND NHM1 = 24794 AND Tara1 = 686.369 AND Bruto1 = 686.369 AND BrojKola1 = 26)
BEGIN SELECT 'STOP: 4812 nije u očekivanom stanju (već ispravljen?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 4812 AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1 AND Kolona IN ('NHM1', 'Neto1', 'Tara1', 'Bruto1', 'BrojKola1'))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE ID = 137786 AND JobID = 4812 AND TekstIzDokumenta LIKE N'%"p":true,%')
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 4812 AND Kolona = N'TL:ref:KP0482026|463|1413|m:989485')
BEGIN SELECT 'STOP: zapis TL nije u očekivanom stanju' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, BrojKola1, NHM1, Neto1, Tara1, Bruto1 FROM planiranje.tmpJobs WHERE ID = 4812;
SELECT 'PRE' AS Stanje, ID, Kolona, Vrednost, LEFT(TekstIzDokumenta, 120) Tekst FROM planiranje.tmpJobsPolje WHERE JobID = 4812 AND TeretnicaID IS NULL AND (Kolona LIKE 'TL:%' OR Kolona IN ('NHM1', 'Neto1', 'Tara1', 'Bruto1'));

IF OBJECT_ID('planiranje.bkp_3311_f20_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3311_f20_tmpJobs FROM planiranje.tmpJobs WHERE ID = 4812;
IF OBJECT_ID('planiranje.bkp_3311_f20_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3311_f20_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 4812 AND TeretnicaID IS NULL;

BEGIN TRANSACTION;

UPDATE planiranje.tmpJobs SET NHM1 = 16086, Neto1 = 1375.245, Tara1 = 602.890, Bruto1 = 1978.135, Izmenjeno = @Sad WHERE ID = 4812;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4812, 'NHM1', '24794', '16086', 'IZRACUNATO', N'Ispravka 3.3.11 F20 (X1, #151): utovaren voz (r21 „kola tovarene sa kalcinirana soda NHM 2836“, r24 2836) – nisu prazna kola; CUV sa skena ne uključuje logiku praznih kola', @Sad),
       (4812, 'Neto1', '0', '1375.245', 'IZRACUNATO', N'Ispravka 3.3.11 F20 (X1, #152): zbir r25 oba lista istog voza – EXA 23628 686,370 + EXA 23629 688,875 t', @Sad),
       (4812, 'Tara1', '686.369', '602.890', 'IZRACUNATO', N'Ispravka 3.3.11 F20 (X1, #151/#152): 686,369 je bio neto sa spiska upisan kao tara; zbir r25 oba lista 302,280 + 300,610 t', @Sad),
       (4812, 'Bruto1', '686.369', '1978.135', 'IZRACUNATO', N'Ispravka 3.3.11 F20 (X1, #152): zbir r25 oba lista 988,650 + 989,485 t (bruto = neto + tara)', @Sad);

UPDATE planiranje.tmpJobsPolje SET Vrednost = N'16086', Rubrika = N'r24/r21', Pouzdanost = 90, TekstIzDokumenta = N'NHM 2836 (r21/r24) – ispravka 3.3.11 F20', Izmenjeno = @Sad
WHERE JobID = 4812 AND TeretnicaID IS NULL AND Kolona = 'NHM1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1375.245', Rubrika = N'r25/r21', Pouzdanost = 90, DokumentID = 31661, TekstIzDokumenta = N'r25 oba lista: 686,370 + 688,875 t – ispravka 3.3.11 F20', Izmenjeno = @Sad
WHERE JobID = 4812 AND TeretnicaID IS NULL AND Kolona = 'Neto1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'602.890', Rubrika = N'r25/r21', Pouzdanost = 90, TekstIzDokumenta = N'r25 oba lista: 302,280 + 300,610 t – ispravka 3.3.11 F20', Izmenjeno = @Sad
WHERE JobID = 4812 AND TeretnicaID IS NULL AND Kolona = 'Tara1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1978.135', Rubrika = N'r25/r21', Pouzdanost = 90, TekstIzDokumenta = N'r25 oba lista: 988,650 + 989,485 t – ispravka 3.3.11 F20', Izmenjeno = @Sad
WHERE JobID = 4812 AND TeretnicaID IS NULL AND Kolona = 'Bruto1' AND RucnoIzmenjeno = 0;

UPDATE planiranje.tmpJobsPolje SET TekstIzDokumenta = REPLACE(TekstIzDokumenta, N'"p":true,', N'"p":false,'),
       Vrednost = N'grupa 1: CUV, 13 kola, NHM 2836, neto 686.370 t, tara 302.280 t, bruto 988.650 t', Izmenjeno = @Sad
WHERE ID = 137786;
INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, Kandidati, RucnoIzmenjeno, Izmenjeno, Izvor, Izmenio)
SELECT 4812, NULL, N'TL:ref:KP0482026|463|1413|m:989485', N'grupa 1: CIM, 13 kola, NHM 2836, neto 688.875 t, tara 300.610 t, bruto 989.485 t',
       REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(TekstIzDokumenta, N'"p":true,', N'"p":false,'), N'"k":"ref:KP0482026|463|1413"', N'"k":"ref:KP0482026|463|1413|m:989485"'),
               N'"ne":686370.0', N'"ne":688875.0'), N'"ta":302280.0', N'"ta":300610.0'), N'"br":988650.0', N'"br":989485.0'), N'"o":"CUV"', N'"o":"CIM"'), N'"m25":[', N'"m25x":['),
       Rubrika, 31662, Pouzdanost, N'Lukavac#3 - Chop EXA 23629.pdf (ispravka 3.3.11 F20)', 0, @Sad, Izvor, Izmenio
FROM planiranje.tmpJobsPolje WHERE ID = 137786;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4812, NULL, NULL, NULL, 'IZRACUNATO', N'Ispravka 3.3.11 F20 (X1): zapis lista SKM/EXA 23628 – nisu prazna kola; dodat zapis drugog lista istog voza EXA 23629 (688,875 / 300,610 / 989,485 t) – mase se sabiraju', @Sad);

SELECT 'POSLE' AS Stanje, ID, BrojKola1, NHM1, Neto1, Tara1, Bruto1 FROM planiranje.tmpJobs WHERE ID = 4812;
SELECT 'POSLE' AS Stanje, ID, Kolona, Vrednost, LEFT(TekstIzDokumenta, 120) Tekst FROM planiranje.tmpJobsPolje WHERE JobID = 4812 AND TeretnicaID IS NULL AND (Kolona LIKE 'TL:%' OR Kolona IN ('NHM1', 'Neto1', 'Tara1', 'Bruto1'));

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4812 AND NHM1 = 16086 AND Neto1 = 1375.245 AND Tara1 = 602.890 AND Bruto1 = 1978.135 AND BrojKola1 = 26) INSERT @Greske VALUES (N'4812 mase / NHM nisu upisani');
IF ABS((SELECT Bruto1 - Neto1 - Tara1 FROM planiranje.tmpJobs WHERE ID = 4812)) > 0.001 INSERT @Greske VALUES (N'bruto ≠ neto + tara');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 4812 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%' AND TekstIzDokumenta LIKE N'%"p":false,%') <> 2 INSERT @Greske VALUES (N'nisu 2 zapisa TL bez „prazna“');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 4812 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%' AND TekstIzDokumenta NOT LIKE N'{%}') INSERT @Greske VALUES (N'zapis TL nije JSON');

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
