-- Ispravka_poslova_3.3.12_Y2.sql – CimProvera 3.3.12 (PROMPT_v3.3.12 Y1/Y2; COMMIT dozvoljen promptom kada proba prođe).
--  Posao 3702 (SBGT26_SRB05 Batevo → Zamjevo, CIM 22 38250-7 0022 15107-6): UID 2679 je list pročitan OCR-om (referenca „SBGT26_SRBOS“, ključ ref:SBGT26SRBOS),
--  UID 3451 je nova verzija istog lista iz teksta PDF-a (referenca „SBGT26_SRB05“, pun r62). Zbog O/0 i S/5 nova verzija nije prepoznata kao ista (R-L427):
--  zapis TL je dodat uz stari (27 + 27 = „54 kola“), posao nije osvežen. Teretnica 3623 je ispravna (27 stavki, tara 728,320, neto 1.337,500).
--  Ispravka: Referenca → SBGT26_SRB05, KljucPosiljke → r62 ključ, mase grupe 1 iz spiska (CIT 23 merodavan): 1.337,500 / 728,320 / 2.065,820;
--  stari zapis TL (ref) se briše, a NHM 1201 prelazi na zapis r62 (kao DopuniZapis u kodu). Ručno menjana polja (Platilac, Stanica1, Primalac1, NapomenaKorisnika1) se ne diraju.
-- Rezervne kopije planiranje.bkp_3312_y2_* PRE transakcije.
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
DECLARE @Kljuc nvarchar(200) = N'r62:22-382507-0022-151076';

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3702 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3702 AND Referenca = N'SBGT26_SRBOS' AND KljucPosiljke = N'ref:SBGT26SRBOS|539|141' AND Neto1 = 1338.256 AND Tara1 = 727.629 AND Bruto1 = 2065.882 AND BrojKola1 = 27)
BEGIN SELECT 'STOP: 3702 nije u očekivanom stanju' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona IN ('Referenca','KljucPosiljke','Neto1','Tara1','Bruto1') AND (RucnoIzmenjeno = 1 OR ISNULL(Izmenio, N'') NOT IN (N'', N'CimProvera')))
BEGIN SELECT 'STOP: polje ručno menjano' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE KljucPosiljke = @Kljuc)
BEGIN SELECT 'STOP: ključ r62 već postoji na drugom poslu' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica t WHERE t.ID = 3623 AND t.JobID = 3702 AND ISNULL(t.Zamenjena, 0) = 0
               AND (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 3623) = 27
               AND (SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 3623) = 728.320
               AND (SELECT SUM(s.Neto) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 3623) = 1337.500)
BEGIN SELECT 'STOP: teretnica 3623 nije 27 stavki / 728,320 / 1.337,500' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, Referenca, KljucPosiljke, BrojKola1, Neto1, Tara1, Bruto1 FROM planiranje.tmpJobs WHERE ID = 3702;
SELECT 'PRE' AS Stanje, ID, Kolona, Vrednost, Pouzdanost, LEFT(TekstIzDokumenta, 100) Tekst FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND (Kolona IN ('Referenca','KljucPosiljke','Neto1','Tara1','Bruto1') OR Kolona LIKE 'TL:%');

IF OBJECT_ID('planiranje.bkp_3312_y2_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3312_y2_tmpJobs FROM planiranje.tmpJobs WHERE ID = 3702;
IF OBJECT_ID('planiranje.bkp_3312_y2_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3312_y2_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL;

BEGIN TRANSACTION;

UPDATE planiranje.tmpJobs SET Referenca = N'SBGT26_SRB05', KljucPosiljke = @Kljuc, Neto1 = 1337.500, Tara1 = 728.320, Bruto1 = 2065.820, Izmenjeno = @Sad WHERE ID = 3702;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'SBGT26_SRB05', Pouzdanost = 98, TekstIzDokumenta = N'r8 SBGT26_SRB05 (tekst PDF-a UID 3451; ispravka 3.3.12 Y2 – OCR „SBGT26_SRBOS“)', Izmenjeno = @Sad
WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona = 'Referenca' AND ISNULL(RucnoIzmenjeno, 0) = 0;
UPDATE planiranje.tmpJobsPolje SET Vrednost = @Kljuc, Izmenjeno = @Sad WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona = 'KljucPosiljke' AND ISNULL(RucnoIzmenjeno, 0) = 0;
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'Neto1' THEN N'1337.500' WHEN 'Tara1' THEN N'728.320' ELSE N'2065.820' END, Pouzdanost = 98,
       TekstIzDokumenta = N'zbir spiska eFbDocument_1797171848152.pdf (27 kola; r25 1.337.500 kg) – ispravka 3.3.12 Y2', Izmenjeno = @Sad
WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona IN ('Neto1','Tara1','Bruto1') AND ISNULL(RucnoIzmenjeno, 0) = 0;
-- zapis TL: stari (ref, OCR) se briše, novi (r62) preuzima NHM 1201
UPDATE planiranje.tmpJobsPolje SET TekstIzDokumenta = REPLACE(REPLACE(TekstIzDokumenta, N'"n4":"","nid":null', N'"n4":"1201","nid":14193'), N'"Grupa":""', N'"Grupa":"1201"'), Vrednost = REPLACE(Vrednost, N'NHM ,', N'NHM 1201,'), Izmenjeno = @Sad
WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona = N'TL:r62:22-382507-0022-151076';
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona = N'TL:ref:SBGT26SRBOS|539|141';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES
 (3702, 'Referenca', N'SBGT26_SRBOS', N'SBGT26_SRB05', 'IZRACUNATO', N'Ispravka 3.3.12 Y2 (R-L427): nova verzija iz teksta PDF-a (UID 3451), OCR je pročitao O/S umesto 0/5', @Sad),
 (3702, 'KljucPosiljke', N'ref:SBGT26SRBOS|539|141', @Kljuc, 'IZRACUNATO', N'Ispravka 3.3.12 Y2 (R-L427): ključ po punom r62 nove verzije', @Sad),
 (3702, 'Neto1', N'1338.256', N'1337.500', 'IZRACUNATO', N'Ispravka 3.3.12 Y2: mase nove verzije spiska (CIT 23 merodavan)', @Sad),
 (3702, 'Tara1', N'727.629', N'728.320', 'IZRACUNATO', N'Ispravka 3.3.12 Y2: mase nove verzije spiska (CIT 23 merodavan)', @Sad),
 (3702, 'Bruto1', N'2065.882', N'2065.820', 'IZRACUNATO', N'Ispravka 3.3.12 Y2: mase nove verzije spiska (CIT 23 merodavan)', @Sad);

SELECT 'POSLE' AS Stanje, ID, Referenca, KljucPosiljke, BrojKola1, Neto1, Tara1, Bruto1 FROM planiranje.tmpJobs WHERE ID = 3702;
SELECT 'POSLE' AS Stanje, ID, Kolona, Vrednost, Pouzdanost, LEFT(TekstIzDokumenta, 100) Tekst FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND (Kolona IN ('Referenca','KljucPosiljke','Neto1','Tara1','Bruto1') OR Kolona LIKE 'TL:%');

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3702 AND Referenca = N'SBGT26_SRB05' AND KljucPosiljke = @Kljuc AND Neto1 = 1337.500 AND Tara1 = 728.320 AND Bruto1 = 2065.820 AND BrojKola1 = 27 AND PlatilacID = 2251 AND Stanica1ID = 329 AND PrimalacID1 = 2864)
  INSERT @Greske VALUES (N'3702 nije u ciljnom stanju (ili su se menjala ručna polja)');
IF ABS((SELECT Bruto1 - Neto1 - Tara1 FROM planiranje.tmpJobs WHERE ID = 3702)) > 0.001 INSERT @Greske VALUES (N'bruto ≠ neto + tara');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%') <> 1 INSERT @Greske VALUES (N'zapisa TL nije tačno 1');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND Kolona = N'TL:r62:22-382507-0022-151076' AND TekstIzDokumenta LIKE N'%"n4":"1201"%' AND TekstIzDokumenta LIKE N'%"bk":27%') INSERT @Greske VALUES (N'zapis TL r62 nema NHM 1201 / 27 kola');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = 3702 AND Napomena LIKE N'Ispravka 3.3.12 Y2%') <> 5 INSERT @Greske VALUES (N'istorija Y2 nije 5 redova');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 3702 AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1) <> (SELECT COUNT(*) FROM planiranje.bkp_3312_y2_tmpJobsPolje WHERE RucnoIzmenjeno = 1) INSERT @Greske VALUES (N'ručna polja promenjena');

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
