-- Ispravka_poslova_3.3.11_F3.sql – CimProvera 3.3.11 F3 (D4; PROMPT_v3.3.6 L8 / 3.3.9 D4 / 3.3.10 F3).
--  3483 (UID 2171, 4.12. „RE: CUV KP Alesd“, CUV Alesd 1258 → Surčin 332, Holcim, prazna kola): prilog CIT_23.xls (tmpDokument 23077) je razvrstan kao OSTALO,
--  bez posla – zato 3483 nema teretnicu i BrojKola1 je prazan (mase su ispravne: Neto1 0, Tara1 = Bruto1 511,865 iz r25 CUV-a).
--  CIT_23.xls (Sheet1, CIT-23, Vršac gr. – Stamora Moravita gr., Holcim Romania → Holcim Srbija Beočin): 29 praznih kola „37 80 932 …“ (empty wagon, NHM 9922, 4 osovine),
--  tara po kolima u tonama, Σ 511,865 t = Tara1; sva kola prolaze kontrolnu cifru UIC i nisu ni u jednoj drugoj teretnici.
-- Ispravka (ono što bi čitač L47+ upisao pri obradi UID 2171):
--   * nova teretnica grupe 1 (Izvor Agent, Korisnik CimProvera, Prijemna 1, Predajna 0, Prevozna 0 – kao sve agentove teretnice), StanicaOd 94 Vršac gr., StanicaDo 332 Surčin,
--     DokumentID 23077, Napomena „CIT_23.xls, str. 1“, KljucSpiska „kola:<sha256 12-cifrenih brojeva>|p#20261204“ (isti oblik kao UpisUBazu.KljucSpiska), Referenca = naslov maila;
--   * 29 stavki redom spiska: Serija U (BrojKolaUic.Slovo za „93“), 4 osovine, Duzina iz istorije dbo.TeretnicaStavke (poslednja upisana za ta kola, 5–50 m; kao agent „istorija“),
--     Tara po kolima, Neto 0, VRNP 9922, Otpravna 94, Uputna = Uvozna 332, Izvozna 1258, G/P/R/RR/RucKoc 0 (kao agent), Dokument NULL (CUV nema r62 u ključu, xls nema broj otpravljanja);
--   * tmpJobs.BrojKola1 NULL → 29 (+ tmpJobsPolje BrojKola1 = 29 ako nije ručno menjano); tmpDokument 23077: OSTALO → SPISAK_KOLA, JobID 3483, TeretnicaID nova.
--   * PrimalacID1 (ručni unos, teodora 4.12.) se NE dira.
-- Istorija „Ispravka 3.3.11 F3“. Rezervne kopije planiranje.bkp_3311_f3_* PRE transakcije.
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

DECLARE @K TABLE (RB int PRIMARY KEY, BrojKola nvarchar(40) NOT NULL, Tara decimal(18,3) NOT NULL);
INSERT @K (RB, BrojKola, Tara) VALUES
(1, N'37809327391-0', 17.640), (2, N'37809327388-6', 17.840), (3, N'37809326714-4', 17.700), (4, N'37809326758-1', 17.720), (5, N'37809327385-2', 17.690),
(6, N'37809327386-0', 17.260), (7, N'37809327381-1', 17.650), (8, N'37809327389-4', 17.640), (9, N'37809327395-1', 17.600), (10, N'37809327400-9', 17.580),
(11, N'37809326754-0', 17.660), (12, N'37809327393-6', 17.900), (13, N'37809327392-8', 17.980), (14, N'37809327382-9', 17.880), (15, N'37809327372-0', 17.600),
(16, N'37809327371-2', 17.400), (17, N'37809326729-2', 17.720), (18, N'37809327383-7', 17.580), (19, N'37809326736-7', 17.660), (20, N'37809327377-9', 17.720),
(21, N'37809327396-9', 17.335), (22, N'37809327399-3', 17.920), (23, N'37809326738-3', 17.680), (24, N'37809327373-8', 17.960), (25, N'37809327390-2', 17.600),
(26, N'37809327387-8', 17.470), (27, N'37809327378-7', 17.320), (28, N'37809326735-9', 17.680), (29, N'37809327380-3', 17.480);

-- zaštite
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3483 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3483 AND Izvor = 'Agent' AND BrojKola1 IS NULL AND Neto1 = 0 AND Tara1 = 511.865 AND Bruto1 = 511.865
               AND OtpravnaID = 1258 AND UputnaID = 332 AND Stanica1ID = 94 AND Stanica2ID = 332)
BEGIN SELECT 'STOP: posao 3483 nije u očekivanom stanju (BrojKola1 već upisan?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 3483 AND Zamenjena = 0)
BEGIN SELECT 'STOP: 3483 već ima aktivnu teretnicu' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE ID = 23077 AND UID = 2171 AND Izvor = 'Agent' AND TipDokumenta = 'OSTALO' AND JobID IS NULL AND TeretnicaID IS NULL AND ImeFajla = N'CIT_23.xls')
BEGIN SELECT 'STOP: dokument 23077 nije u očekivanom stanju' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 3483 AND TeretnicaID IS NULL AND Kolona = 'BrojKola1' AND (RucnoIzmenjeno = 1 OR ISNULL(Izmenio, N'') NOT IN (N'', N'CimProvera')))
BEGIN SELECT 'STOP: BrojKola1 ručno menjan' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice AND t.Zamenjena = 0 AND t.Izvor = 'Agent' JOIN @K k ON k.BrojKola = s.BrojKola)
BEGIN SELECT 'STOP: neka kola su već u aktivnoj teretnici' AS Greska; RETURN; END
IF (SELECT SUM(Tara) FROM @K) <> 511.865 OR (SELECT COUNT(*) FROM @K) <> 29
BEGIN SELECT 'STOP: podaci spiska (29 kola, 511,865 t) nisu tačni' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 94 AND Kod = N'210997') OR NOT EXISTS (SELECT 1 FROM planiranje.OP_Stanice WHERE ID = 332 AND Kod = N'162032')
BEGIN SELECT 'STOP: šifarnik stanica (94 / 332) nije očekivan' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, BrojKola1, Neto1, Tara1, Bruto1, NHM1, PrimalacID1, StanjeGrupe1 FROM planiranje.tmpJobs WHERE ID = 3483;
SELECT 'PRE' AS Stanje, ID, UID, TipDokumenta, JobID, TeretnicaID, Grupa, ImeFajla FROM planiranje.tmpDokument WHERE ID = 23077;
SELECT 'PRE' AS Stanje, COUNT(*) Teretnica FROM planiranje.tmpTeretnica WHERE JobID = 3483;

-- rezervne kopije (van transakcije)
IF OBJECT_ID('planiranje.bkp_3311_f3_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3311_f3_tmpJobs FROM planiranje.tmpJobs WHERE ID = 3483;
IF OBJECT_ID('planiranje.bkp_3311_f3_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_3311_f3_tmpDokument FROM planiranje.tmpDokument WHERE ID = 23077;
IF OBJECT_ID('planiranje.bkp_3311_f3_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3311_f3_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 3483 AND TeretnicaID IS NULL AND Kolona = 'BrojKola1';

BEGIN TRANSACTION;

-- 1. teretnica grupe 1
INSERT planiranje.tmpTeretnica (JobID, BrojTeretnice, StanicaOd, StanicaDo, Prijemna, Predajna, Korisnik, Prevozna, Napomena, Carinska, rb, DokumentID, Verzija,
                                KljucSpiska, Referenca, Izmenjeno, Grupa, Zamenjena)
VALUES (3483, NULL, 94, 332, 1, 0, N'CimProvera', 0, N'CIT_23.xls, str. 1 (ispravka 3.3.11 F3)', 0, 0, 23077, 1,
        N'kola:b27de75b56f7baad|p#20261204', N'RE: CUV KP Alesd', @Sad, 1, 0);
DECLARE @T int = SCOPE_IDENTITY();

-- 2. stavke redom spiska
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, RucKoc, Uvozna, Izvozna,
                                      RID, Dokument, NamernaGreska, Popisana, DokumentID)
SELECT k.RB, @T, k.BrojKola, N'U', 4,
       (SELECT TOP 1 d.Duzina FROM dbo.TeretnicaStavke d WHERE d.BrojKola = k.BrojKola AND d.Duzina BETWEEN 5 AND 50 ORDER BY d.ID DESC),
       k.Tara, 0, 0, 0, 0, 0, N'9922', 94, 332, 0, 332, 1258, NULL, NULL, 0, 0, 23077
FROM @K k ORDER BY k.RB;

-- 3. posao i dokument
UPDATE planiranje.tmpJobs SET BrojKola1 = 29, Izmenjeno = @Sad WHERE ID = 3483 AND BrojKola1 IS NULL;
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'29', Pouzdanost = 90, DokumentID = 23077, Izmenjeno = @Sad
WHERE JobID = 3483 AND TeretnicaID IS NULL AND Kolona = 'BrojKola1' AND RucnoIzmenjeno = 0 AND ISNULL(Izmenio, N'') IN (N'', N'CimProvera');
UPDATE planiranje.tmpDokument SET TipDokumenta = 'SPISAK_KOLA', JobID = 3483, TeretnicaID = @T WHERE ID = 23077 AND Izvor = 'Agent';

INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme)
VALUES (3483, @T, 'BrojKola', NULL, N'29', 23077, 'IZRACUNATO', N'Ispravka 3.3.11 F3 (D4): nova teretnica iz CIT_23.xls (UID 2171) – 29 praznih kola, tara 511,865 t, VRNP 9922; dokument 23077 OSTALO → SPISAK_KOLA', @Sad),
       (3483, NULL, 'BrojKola1', NULL, N'29', 23077, 'IZRACUNATO', N'Ispravka 3.3.11 F3 (D4): broj kola sa CIT_23.xls (29 kola; tara spiska = Tara1 511,865)', @Sad);

-- POSLE
SELECT 'POSLE' AS Stanje, ID, BrojKola1, Neto1, Tara1, Bruto1, NHM1, PrimalacID1, StanjeGrupe1 FROM planiranje.tmpJobs WHERE ID = 3483;
SELECT 'POSLE' AS Stanje, ID, UID, TipDokumenta, JobID, TeretnicaID, Grupa, ImeFajla FROM planiranje.tmpDokument WHERE ID = 23077;
SELECT 'POSLE' AS Stanje, t.ID, t.JobID, t.Grupa, t.StanicaOd, t.StanicaDo, t.KljucSpiska, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki,
       (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Tara,
       (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID AND s.Duzina IS NOT NULL) SaDuzinom
FROM planiranje.tmpTeretnica t WHERE t.ID = @T;

-- provera
DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3483 AND Grupa = 1 AND Zamenjena = 0) <> 1 INSERT @Greske VALUES (N'3483 nema tačno jednu aktivnu teretnicu grupe 1');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @T) <> 29 OR (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @T) <> 29
   OR (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @T) <> 29 INSERT @Greske VALUES (N'teretnica nema 29 stavki RB 1…29');
IF (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @T) <> (SELECT Tara1 FROM planiranje.tmpJobs WHERE ID = 3483) INSERT @Greske VALUES (N'Σ tara ≠ Tara1');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @T AND (Neto <> 0 OR Tara NOT BETWEEN 8 AND 45 OR VRNP <> N'9922' OR Otpravna <> 94 OR Uputna <> 332 OR Uvozna <> 332 OR Izvozna <> 1258))
   INSERT @Greske VALUES (N'stavka sa neočekivanim vrednostima');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = @T AND Izvor <> 'Agent') OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @T AND Izvor <> 'Agent')
   INSERT @Greske VALUES (N'Izvor nove teretnice nije Agent');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3483 AND BrojKola1 = 29 AND Neto1 = 0 AND Tara1 = 511.865 AND Bruto1 = 511.865) INSERT @Greske VALUES (N'polja posla nisu 29 / 0 / 511,865');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN planiranje.bkp_3311_f3_tmpJobs b ON b.ID = j.ID WHERE j.ID = 3483 AND ISNULL(j.PrimalacID1, -1) <> ISNULL(b.PrimalacID1, -1))
   INSERT @Greske VALUES (N'PrimalacID1 (ručni) je promenjen');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE ID = 23077 AND TipDokumenta = 'SPISAK_KOLA' AND JobID = 3483 AND TeretnicaID = @T) INSERT @Greske VALUES (N'dokument 23077 nije prebačen');
IF (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = 3483 AND Napomena LIKE N'Ispravka 3.3.11 F3%') <> 2 INSERT @Greske VALUES (N'istorija F3 nije 2 reda');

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
