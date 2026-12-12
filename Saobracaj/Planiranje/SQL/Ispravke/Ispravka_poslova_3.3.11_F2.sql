-- Ispravka_poslova_3.3.11_F2.sql – CimProvera 3.3.11 F2 (B2 iz 3.3.9: spisak iz istog maila u grupi svog lista; PROMPT_v3.3.11 F2).
--  1933 (CIM-CUV Povelyanovo 1251 → Prahovo 270 → Povelyanovo): grupa 1 ima TRI aktivne teretnice – 1797 (12 punih kola, ZAHTEV ZA OM BROJ Prahovo.xlsx / 4519.xlsx / CIM + CIT 1),
--  1798 (12 punih kola, CIM + CIT 2) i 4514 (24 prazna kola, Kol65.pdf, UID 2968, 10.12.). 4514 je spisak praznih kola CUV-a iz UID 2652 (grupa 2: Prahovo → Povelyanovo,
--  r18 tara 829,85) – upisan u grupu 1 „jer grupa nije određena“. Grupa 2 nema teretnicu.
-- Ispravka:
--   * 4514 → grupa 2: StanicaOd 270, StanicaDo 119 (deo puta odlaska Stanica2 → Stanica3), Otpravna stavki 119 → 270, VRNP 9922 (prazna kola),
--     RID 268/1005 (prazne neočišćene cisterne amonijaka – RIDBroj2 posla, jedan RID grupe), dokument 30271 (Kol65.pdf) Grupa 2;
--   * grupa 1 = jedna teretnica 1797 (24 stavke): stavke 1798 dopisane kao RB 13–24, Uputna NULL → 270 (kao 1797); 1798 Zamenjena (ne briše se), dokumenti 12232 i 23197 (UID 2487, bez JobID) → 1797;
--     marker istorije „uputna sa spiska: <kola>“ za svih 24 (uputna lista grupe 1 je 270, uputna posla je 1251 – agent je ne sme prepisati).
-- Polja posla se NE menjaju (BrojKola2 24, Neto2 0, Tara2 = Bruto2 829,85 su već upisani ispravkom 3.3.7 F22). Istorija „Ispravka 3.3.11 F2“.
-- Rezervne kopije planiranje.bkp_3311_f2_* PRE transakcije.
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
DECLARE @Marker nvarchar(40) = N'uputna sa spiska: ';

-- zaštite
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1933 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1933 AND Izvor = 'Agent' AND Stanica2ID = 270 AND Stanica3ID = 119 AND BrojKola1 = 24 AND BrojKola2 = 24
               AND Neto2 = 0 AND Tara2 = 829.85 AND Bruto2 = 829.85 AND RIDBroj2 = N'268/1005')
BEGIN SELECT 'STOP: posao 1933 nije u očekivanom stanju' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 4514 AND JobID = 1933 AND Grupa = 1 AND Zamenjena = 0 AND Izvor = 'Agent' AND StanicaOd = 119 AND StanicaDo = 270)
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID IN (1797, 1798) AND JobID = 1933 AND Grupa = 1 AND Zamenjena = 0 AND Izvor = 'Agent') <> 2
BEGIN SELECT 'STOP: teretnice 4514 / 1797 / 1798 nisu u očekivanom stanju (skripta je već izvršena?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 1933 AND Zamenjena = 0 AND (Grupa = 2 OR ID NOT IN (4514, 1797, 1798)))
BEGIN SELECT 'STOP: posao već ima teretnicu grupe 2 ili još neku aktivnu teretnicu' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4514 AND Otpravna = 119 AND Uputna = 1251 AND Tara > 0 AND Neto = 0) <> 24
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1797 AND Uputna = 270) <> 12
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1798 AND Uputna IS NULL) <> 12
BEGIN SELECT 'STOP: stavke nisu u očekivanom stanju' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON b.BrojKola = a.BrojKola AND b.BrojTeretnice <> a.BrojTeretnice
           WHERE a.BrojTeretnice IN (4514, 1797, 1798) AND b.BrojTeretnice IN (4514, 1797, 1798))
BEGIN SELECT 'STOP: teretnice imaju ista kola' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 1933 AND TeretnicaID IN (4514, 1797, 1798) AND (RucnoIzmenjeno = 1 OR ISNULL(Izmenio, N'') NOT IN (N'', N'CimProvera')))
BEGIN SELECT 'STOP: ručno menjano polje teretnice' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE ID = 30271 AND JobID = 1933 AND TeretnicaID = 4514 AND Grupa IS NULL AND Izvor = 'Agent')
BEGIN SELECT 'STOP: dokument 30271 nije u očekivanom stanju' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, RIDBroj2 FROM planiranje.tmpJobs WHERE ID = 1933;
SELECT 'PRE' AS Stanje, t.ID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, t.StanicaOd, t.StanicaDo, t.Verzija,
       (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki, (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Tara
FROM planiranje.tmpTeretnica t WHERE t.ID IN (4514, 1797, 1798) ORDER BY t.ID;

-- rezervne kopije (van transakcije)
IF OBJECT_ID('planiranje.bkp_3311_f2_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3311_f2_tmpJobs FROM planiranje.tmpJobs WHERE ID = 1933;
IF OBJECT_ID('planiranje.bkp_3311_f2_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3311_f2_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID IN (4514, 1797, 1798);
IF OBJECT_ID('planiranje.bkp_3311_f2_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_3311_f2_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (4514, 1797, 1798);
IF OBJECT_ID('planiranje.bkp_3311_f2_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_3311_f2_tmpDokument FROM planiranje.tmpDokument WHERE ID IN (30271, 12232) OR TeretnicaID IN (4514, 1797, 1798);

BEGIN TRANSACTION;

-- 1. 4514 → grupa 2 (odlazak praznih Prahovo → Povelyanovo)
UPDATE planiranje.tmpTeretnica SET Grupa = 2, StanicaOd = 270, StanicaDo = 119, Verzija = Verzija + 1, Izmenjeno = @Sad WHERE ID = 4514;
UPDATE planiranje.tmpTeretnicaStavke SET Otpravna = 270,
       VRNP = CASE WHEN VRNP IS NULL OR LTRIM(VRNP) = N'' THEN N'9922' ELSE VRNP END,
       RID = CASE WHEN RID IS NULL OR LTRIM(RID) = N'' THEN N'268/1005' ELSE RID END
WHERE BrojTeretnice = 4514;
UPDATE planiranje.tmpDokument SET Grupa = 2 WHERE ID = 30271 AND JobID = 1933 AND Izvor = 'Agent';
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme)
VALUES (1933, 4514, 'Grupa', '1', '2', 30271, 'IZRACUNATO', N'Ispravka 3.3.11 F2 (B2): Kol65.pdf (UID 2968, 24 prazna kola, tara 829,85) je spisak CUV-a praznih Prahovo → Povelyanovo (UID 2652) – grupa 2; StanicaOd 270, StanicaDo 119, Otpravna stavki 119 → 270, VRNP 9922, RID 268/1005', @Sad);

-- 2. grupa 1 = jedna teretnica 1797 (CIT 1 RB 1–12, CIT 2 RB 13–24)
UPDATE planiranje.tmpTeretnicaStavke SET BrojTeretnice = 1797, RB = RB + 12, Uputna = 270, Uvozna = 270 WHERE BrojTeretnice = 1798;
UPDATE planiranje.tmpTeretnica SET Verzija = Verzija + 1, Izmenjeno = @Sad WHERE ID = 1797;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 1797, Izmenjeno = @Sad WHERE ID = 1798;
UPDATE planiranje.tmpDokument SET TeretnicaID = 1797 WHERE TeretnicaID = 1798 AND (JobID = 1933 OR JobID IS NULL) AND Izvor = 'Agent';   -- 12232 (CIM + CIT 2) i 23197 (UID 2487, ZAHTEV ZA OM BROJ Prahovo.xlsx, bez JobID)
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme)
SELECT 1933, 1797, 'Uputna', CASE WHEN s.RB > 12 THEN NULL ELSE N'270' END, N'270', s.DokumentID, 'IZRACUNATO', @Marker + s.BrojKola, @Sad
FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 1797;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (1933, 1797, 'BrojKola', '12', '24', 'IZRACUNATO', N'Ispravka 3.3.11 F2 (B1, #136): CIM + CIT 1 (RB 1–12) i CIM + CIT 2 (RB 13–24) istog voza – jedna teretnica grupe 1 (1797), uputna 270', @Sad),
       (1933, 1798, 'Zamenjena', '0', '1', 'IZRACUNATO', N'Ispravka 3.3.11 F2: stavke teretnice 1798 dopisane u 1797 (Uputna NULL → 270); dokumenti 12232 i 23197 → 1797', @Sad);

-- POSLE
SELECT 'POSLE' AS Stanje, ID, BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, RIDBroj2 FROM planiranje.tmpJobs WHERE ID = 1933;
SELECT 'POSLE' AS Stanje, t.ID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, t.StanicaOd, t.StanicaDo, t.Verzija,
       (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki, (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Tara
FROM planiranje.tmpTeretnica t WHERE t.ID IN (4514, 1797, 1798) ORDER BY t.ID;
SELECT 'POSLE' AS Stanje, BrojTeretnice, Otpravna, Uputna, VRNP, RID, COUNT(*) Stavki FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (4514, 1797) GROUP BY BrojTeretnice, Otpravna, Uputna, VRNP, RID;

-- provera
DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 1933 AND Grupa = 1 AND Zamenjena = 0) <> 1 INSERT @Greske VALUES (N'grupa 1 nema tačno jednu aktivnu teretnicu');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 1933 AND Grupa = 2 AND Zamenjena = 0) <> 1 INSERT @Greske VALUES (N'grupa 2 nema tačno jednu aktivnu teretnicu');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1797) <> 24 OR (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1797) <> 24
   OR (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1797) <> 24 INSERT @Greske VALUES (N'teretnica 1797 nema 24 stavke RB 1…24');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1797 AND Uputna = 270 AND Uvozna = 270) <> 24 INSERT @Greske VALUES (N'uputna grupe 1 nije 270 na svih 24');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4514 AND Otpravna = 270 AND Uputna = 1251 AND VRNP = N'9922' AND RID = N'268/1005') <> 24 INSERT @Greske VALUES (N'stavke 4514 nisu 24 × 270 → 1251, 9922, 268/1005');
IF ABS((SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1797) - (SELECT Tara1 FROM planiranje.tmpJobs WHERE ID = 1933)) > 0.01 * (SELECT Tara1 FROM planiranje.tmpJobs WHERE ID = 1933)
   OR ABS((SELECT SUM(Neto) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1797) - (SELECT Neto1 FROM planiranje.tmpJobs WHERE ID = 1933)) > 0.01 * (SELECT Neto1 FROM planiranje.tmpJobs WHERE ID = 1933)
   INSERT @Greske VALUES (N'mase teretnice grupe 1 se ne slažu sa Neto1 / Tara1 (±1 %)');
IF ABS((SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 4514) - (SELECT Tara2 FROM planiranje.tmpJobs WHERE ID = 1933)) > 0.01 INSERT @Greske VALUES (N'tara teretnice grupe 2 ≠ Tara2');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN planiranje.bkp_3311_f2_tmpJobs b ON b.ID = j.ID WHERE j.ID = 1933 AND (ISNULL(j.BrojKola1, -1) <> ISNULL(b.BrojKola1, -1) OR ISNULL(j.Tara1, -1) <> ISNULL(b.Tara1, -1)
           OR ISNULL(j.Neto1, -1) <> ISNULL(b.Neto1, -1) OR ISNULL(j.BrojKola2, -1) <> ISNULL(b.BrojKola2, -1) OR ISNULL(j.Tara2, -1) <> ISNULL(b.Tara2, -1) OR ISNULL(j.UputnaID, -1) <> ISNULL(b.UputnaID, -1)))
   INSERT @Greske VALUES (N'polja posla su se promenila');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1798) OR EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE TeretnicaID = 1798) INSERT @Greske VALUES (N'1798 još ima stavke ili dokumente');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 1798 AND Zamenjena = 1 AND ZamenjenaTeretnicaID = 1797) INSERT @Greske VALUES (N'1798 nije zamenjena');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE ID = 30271 AND Grupa = 2 AND TeretnicaID = 4514) INSERT @Greske VALUES (N'dokument 30271 nije grupa 2');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 1797
      AND EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija i WHERE i.TeretnicaID = 1797 AND i.Kolona = 'Uputna' AND i.Napomena = @Marker + s.BrojKola)) <> 24 INSERT @Greske VALUES (N'marker uputne nije upisan za 24 stavke');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = 1933 AND Napomena LIKE N'Ispravka 3.3.11 F2%') <> 3 INSERT @Greske VALUES (N'istorija F2 nije 3 reda');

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
