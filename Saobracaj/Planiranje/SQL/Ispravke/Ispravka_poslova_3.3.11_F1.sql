-- Ispravka_poslova_3.3.11_F1.sql – CimProvera 3.3.11 F1 (B1 / #136 iz 3.3.9: jedna teretnica grupe, uputna po stavci; PROMPT_v3.3.11 F1).
--  3698 (UID 2614 / 2674, BC_GR07, Sajószentpéter → Sindos / Thriasio): dve aktivne teretnice grupe 1 su DVA DELA ISTOG VOZA (različita kola, 15 + 15 = 30 = BrojKola1),
--  nijedna nije stara verzija druge: 3616 = Thriasio (12.06_Triassio.xls → GG061.xlsx), 3617 = Sindos (12.06_SINDOS..xls → GG060.xlsx). Uputna stavki 3617 je 1051 – treba 1048.
--  1865 (UID 1169, 11.23, Sajószentpéter → Sindos / Thriasio): 1711 = Sindos (11.23_SINDOS..xls, K200 S, Kol65 S), 1722 = Thriasio (11.23_Triassio.xls, K200 T, Kol65 T);
--  Uputna stavki obe teretnice je NULL – treba 1048 (Sindos) / 1051 (Thriasio). Odredište po CIM-ovima (0081266237/41/46 Sindos; 38/42/48/52 Thriasio; 2674: 19/33/34 Sindos, 23/30 Thriasio).
-- Ispravka (kao 3.3.9 F8):
--   * stavke teretnice sa višim ID dopisane u teretnicu sa nižim ID (RB 16–30); ODLUKA: deo sa nižim ID teretnice je prvi – stvarni redosled delova u vozu
--     nije poznat iz dokumenata (3698: Thriasio RB 1–15, Sindos RB 16–30; 1865: Sindos RB 1–15, Thriasio RB 16–30);
--   * Uputna = Uvozna po stavci (Sindos 1048, Thriasio 1051) + red istorije „uputna sa spiska: <kola>“ (marker koji agent čuva – UpisUBazu.UputnaPoKolima / StaniceTeretnice),
--     da sledeća obrada ne prepiše uputnu uputnom posla;
--   * druga teretnica Zamenjena = 1, ZamenjenaTeretnicaID = prva (ne briše se); dokumenti druge teretnice → prva;
--   * StanicaDo prve teretnice = 274 Preševo gr. (deo puta KP tranzita: Stanica1 329 → Stanica3 274).
-- Polja posla se ne menjaju. Istorija „Ispravka 3.3.11 F1“. Rezervne kopije planiranje.bkp_3311_f1_* PRE transakcije.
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
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (3698, 1865) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID IN (3698, 1865) AND Izvor = 'Agent') <> 2
BEGIN SELECT 'STOP: poslovi 3698 / 1865 ne postoje' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID IN (3616, 3617) AND JobID = 3698 AND Grupa = 1 AND Zamenjena = 0 AND Izvor = 'Agent') <> 2
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID IN (1711, 1722) AND JobID = 1865 AND Grupa = 1 AND Zamenjena = 0 AND Izvor = 'Agent') <> 2
BEGIN SELECT 'STOP: teretnice 3616/3617 ili 1711/1722 nisu u očekivanom stanju (skripta je već izvršena?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID IN (3698, 1865) AND Zamenjena = 0 AND ID NOT IN (3616, 3617, 1711, 1722))
BEGIN SELECT 'STOP: posao ima još neku aktivnu teretnicu' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616) <> 15 OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3617) <> 15
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711) <> 15 OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1722) <> 15
BEGIN SELECT 'STOP: broj stavki nije 15 po teretnici' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON b.BrojTeretnice = 3617 AND b.BrojKola = a.BrojKola WHERE a.BrojTeretnice = 3616)
   OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON b.BrojTeretnice = 1722 AND b.BrojKola = a.BrojKola WHERE a.BrojTeretnice = 1711)
BEGIN SELECT 'STOP: delovi voza imaju ista kola' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3616, 3617) AND ISNULL(Uputna, 0) <> 1051)
   OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (1711, 1722) AND Uputna IS NOT NULL)
BEGIN SELECT 'STOP: uputna stavki nije u očekivanom stanju' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (3698, 1865) AND TeretnicaID IN (3616, 3617, 1711, 1722) AND (RucnoIzmenjeno = 1 OR ISNULL(Izmenio, N'') NOT IN (N'', N'CimProvera')))
BEGIN SELECT 'STOP: ručno menjano polje teretnice' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 1048 AND Drzava = N'GR' AND Naziv LIKE N'SINDOS%') OR NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 1051 AND Drzava = N'GR' AND Naziv LIKE N'Thriasio%')
   OR NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 274 AND Drzava = N'SRB' AND Kod = N'110288')
BEGIN SELECT 'STOP: šifarnik stanica (1048 / 1051 / 274) nije očekivan' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, t.StanicaOd, t.StanicaDo, t.Verzija,
       (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki,
       (SELECT COUNT(*) FROM planiranje.tmpDokument d WHERE d.TeretnicaID = t.ID) Dokumenata
FROM planiranje.tmpTeretnica t WHERE t.ID IN (3616, 3617, 1711, 1722) ORDER BY t.ID;
SELECT 'PRE' AS Stanje, BrojTeretnice, ISNULL(CAST(Uputna AS varchar(10)), 'NULL') Uputna, ISNULL(CAST(Uvozna AS varchar(10)), 'NULL') Uvozna, COUNT(*) Stavki, MIN(RB) MinRB, MAX(RB) MaxRB
FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3616, 3617, 1711, 1722) GROUP BY BrojTeretnice, Uputna, Uvozna ORDER BY BrojTeretnice;

-- rezervne kopije (van transakcije)
IF OBJECT_ID('planiranje.bkp_3311_f1_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3311_f1_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID IN (3616, 3617, 1711, 1722);
IF OBJECT_ID('planiranje.bkp_3311_f1_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_3311_f1_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3616, 3617, 1711, 1722);
IF OBJECT_ID('planiranje.bkp_3311_f1_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_3311_f1_tmpDokument FROM planiranje.tmpDokument WHERE TeretnicaID IN (3616, 3617, 1711, 1722);

BEGIN TRANSACTION;

-- 1. 3698: Sindos (3617) → 3616, RB 16–30, uputna 1048; Thriasio (3616) uputna 1051 ostaje
UPDATE planiranje.tmpTeretnicaStavke SET BrojTeretnice = 3616, RB = RB + 15, Uputna = 1048, Uvozna = 1048 WHERE BrojTeretnice = 3617;
UPDATE planiranje.tmpTeretnica SET StanicaDo = 274, Verzija = Verzija + 1, Izmenjeno = @Sad WHERE ID = 3616;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 3616, Izmenjeno = @Sad WHERE ID = 3617;
UPDATE planiranje.tmpDokument SET TeretnicaID = 3616 WHERE TeretnicaID = 3617 AND JobID = 3698 AND Izvor = 'Agent';
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme)
SELECT 3698, 3616, 'Uputna', '1051', CAST(s.Uputna AS nvarchar(10)), s.DokumentID, 'IZRACUNATO', @Marker + s.BrojKola, @Sad
FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 3616;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (3698, 3616, 'BrojKola', '15', '30', 'IZRACUNATO', N'Ispravka 3.3.11 F1 (B1, #136): GG061 Thriasio (RB 1–15) i GG060 Sindos (RB 16–30) su delovi istog voza – jedna teretnica 3616, uputna po stavci (1051 / 1048), StanicaDo 274', @Sad),
       (3698, 3617, 'Zamenjena', '0', '1', 'IZRACUNATO', N'Ispravka 3.3.11 F1 (B1): stavke teretnice 3617 (Sindos) dopisane u teretnicu 3616, uputna 1051 → 1048; dokumenti → 3616', @Sad);

-- 2. 1865: Thriasio (1722) → 1711, RB 16–30, uputna 1051; Sindos (1711) uputna 1048
UPDATE planiranje.tmpTeretnicaStavke SET Uputna = 1048, Uvozna = 1048 WHERE BrojTeretnice = 1711;
UPDATE planiranje.tmpTeretnicaStavke SET BrojTeretnice = 1711, RB = RB + 15, Uputna = 1051, Uvozna = 1051 WHERE BrojTeretnice = 1722;
UPDATE planiranje.tmpTeretnica SET StanicaDo = 274, Verzija = Verzija + 1, Izmenjeno = @Sad WHERE ID = 1711;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 1711, Izmenjeno = @Sad WHERE ID = 1722;
UPDATE planiranje.tmpDokument SET TeretnicaID = 1711 WHERE TeretnicaID = 1722 AND JobID = 1865 AND Izvor = 'Agent';
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme)
SELECT 1865, 1711, 'Uputna', NULL, CAST(s.Uputna AS nvarchar(10)), s.DokumentID, 'IZRACUNATO', @Marker + s.BrojKola, @Sad
FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 1711;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (1865, 1711, 'BrojKola', '15', '30', 'IZRACUNATO', N'Ispravka 3.3.11 F1 (B1, #136): 11.23_SINDOS (RB 1–15) i 11.23_Triassio (RB 16–30) su delovi istog voza – jedna teretnica 1711, uputna po stavci (1048 / 1051), StanicaDo 274', @Sad),
       (1865, 1722, 'Zamenjena', '0', '1', 'IZRACUNATO', N'Ispravka 3.3.11 F1 (B1): stavke teretnice 1722 (Thriasio) dopisane u teretnicu 1711, uputna NULL → 1051; dokumenti → 1711', @Sad);

-- POSLE
SELECT 'POSLE' AS Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, t.StanicaOd, t.StanicaDo, t.Verzija,
       (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki,
       (SELECT COUNT(*) FROM planiranje.tmpDokument d WHERE d.TeretnicaID = t.ID) Dokumenata
FROM planiranje.tmpTeretnica t WHERE t.ID IN (3616, 3617, 1711, 1722) ORDER BY t.ID;
SELECT 'POSLE' AS Stanje, BrojTeretnice, Uputna, Uvozna, COUNT(*) Stavki, MIN(RB) MinRB, MAX(RB) MaxRB
FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3616, 1711) GROUP BY BrojTeretnice, Uputna, Uvozna ORDER BY BrojTeretnice, MIN(RB);

-- provera
DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3698 AND Grupa = 1 AND Zamenjena = 0) <> 1 INSERT @Greske VALUES (N'3698 nema tačno jednu aktivnu teretnicu grupe 1');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 1865 AND Grupa = 1 AND Zamenjena = 0) <> 1 INSERT @Greske VALUES (N'1865 nema tačno jednu aktivnu teretnicu grupe 1');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616) <> 30 OR (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616) <> 30
   OR (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616) <> 30 INSERT @Greske VALUES (N'teretnica 3616 nema 30 stavki RB 1…30');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711) <> 30 OR (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711) <> 30
   OR (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711) <> 30 INSERT @Greske VALUES (N'teretnica 1711 nema 30 stavki RB 1…30');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616 AND RB <= 15 AND Uputna = 1051 AND Uvozna = 1051) <> 15
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3616 AND RB > 15 AND Uputna = 1048 AND Uvozna = 1048) <> 15 INSERT @Greske VALUES (N'uputne 3616 nisu 15 × 1051 + 15 × 1048');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711 AND RB <= 15 AND Uputna = 1048 AND Uvozna = 1048) <> 15
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1711 AND RB > 15 AND Uputna = 1051 AND Uvozna = 1051) <> 15 INSERT @Greske VALUES (N'uputne 1711 nisu 15 × 1048 + 15 × 1051');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3617, 1722)) INSERT @Greske VALUES (N'zamenjena teretnica još ima stavke');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE TeretnicaID IN (3617, 1722)) INSERT @Greske VALUES (N'dokument još pokazuje na zamenjenu teretnicu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3617 AND Zamenjena = 1 AND ZamenjenaTeretnicaID = 3616) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 1722 AND Zamenjena = 1 AND ZamenjenaTeretnicaID = 1711)
   INSERT @Greske VALUES (N'Zamenjena / ZamenjenaTeretnicaID nisu upisani');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE ID IN (3616, 1711) AND StanicaDo = 274) <> 2 INSERT @Greske VALUES (N'StanicaDo nije 274');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice IN (3616, 1711)
      AND EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija i WHERE i.TeretnicaID = s.BrojTeretnice AND i.Kolona = 'Uputna' AND i.Napomena = @Marker + s.BrojKola)) <> 60
   INSERT @Greske VALUES (N'marker „uputna sa spiska“ nije upisan za svih 60 stavki');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID IN (3698, 1865) AND Napomena LIKE N'Ispravka 3.3.11 F1%') <> 4 INSERT @Greske VALUES (N'istorija F1 nije 4 reda');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3616, 1711)) <> (SELECT COUNT(*) FROM planiranje.bkp_3311_f1_tmpTeretnicaStavke)
   INSERT @Greske VALUES (N'broj stavki se razlikuje od rezervne kopije');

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
