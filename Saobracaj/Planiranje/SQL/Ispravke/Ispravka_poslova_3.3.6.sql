-- Ispravka_poslova_3.3.6.sql – CimProvera 3.3.6 (PROMPT_v3.3.6 tačka F3–F10, odluka korisnika 6.12. u 23:53: COMMIT kada provere prođu).
-- Vrednosti su potvrđene ponovnom obradom verzijom 3.3.6 (Izvor = 'Alat' / zlatni skup) – vidi IZVESTAJ_v3.3.6.md.
--  F3  3474 (UID 2070): PlatilacID 1580 BUDAMAR LOGISTICS → 3355 BUDAMAR SOUTH (platilac deonice SRB, E5a); Neto2 0, Bruto2 = Tara2 786,100 (masa robe 0 na CIT 23, E5b).
--      NHM2 23654 = 8606.99 ostaje (proveren). Stavke teretnice 3372 već imaju neto 0 i taru 786,100.
--  F5  voz 284: 3485 (grupa 2, 28 kola, 1.867,88 / 557,22 / 2.425,10, teretnica 3383, UID 2169/2199/2209/2212) → 2295 (CIM_284 UID 1617); 3486 i 3487 (bez dokumenata) se brišu.
--      Uputna 2295 ostaje 480 Poggio Rusco (3485 je imao 1366 – pogrešno).
--  F7  Futog voz 15: 3492 (grupa 2, 28 kola, 1.597,64 / 557,06 / 2.154,70, teretnica 3386, UID 2238/2259) → 1857; 3494 se briše – dokumenti prelaze na 1857,
--      teretnice 3390 (Sbizhub, 24, već zamenjena) i 3391 (Kol65 UID 2353, 27 kola – drugi voz) ostaju bez posla (JobID NULL) uz napomenu.
--  F8  Surčin: 3493 → 2612 (teretnica 3388 grupe 2, 35 kola, dokumenti UID 2261/2271); polja grupe 2 posla 2612 ostaju (samo prazna se popunjavaju).
--  F4 (3477) – posebna skripta iz ponovne obrade; F6 (3488/3490), F9 (3482) – nisu jednoznačni, samo izveštaj; F10 (3483) – ima ručno menjano polje, ne dira se.
-- Ručno menjana polja i poslovi sa NajavaID se ne diraju (granica 5). Rezervna kopija planiranje.bkp_336f_* PRE transakcije; @Potvrdi = 0 proba (ROLLBACK), 1 = COMMIT.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
DECLARE @Ko nvarchar(50) = N'Ispravka 3.3.6';

DECLARE @Poslovi TABLE (ID int PRIMARY KEY);
INSERT @Poslovi VALUES (3474),(2295),(3485),(3486),(3487),(1857),(3492),(3494),(2612),(3493);

-- granica 5
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL OR j.Izvor <> 'Agent')
BEGIN
    SELECT 'STOP: posao sa NajavaID ili koji nije agentov' AS Greska, j.ID FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL OR j.Izvor <> 'Agent';
    RETURN;
END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi) AND RucnoIzmenjeno = 1)
BEGIN
    SELECT 'STOP: posao ima ručno menjana polja' AS Greska, JobID, Kolona FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi) AND RucnoIzmenjeno = 1;
    RETURN;
END
IF (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi)) <> 10
BEGIN
    SELECT 'STOP: nisu svi poslovi u bazi (skripta je već izvršena?)' AS Greska, ID FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi);
    RETURN;
END

-- rezervna kopija (van transakcije – ostaje i posle ROLLBACK-a)
IF OBJECT_ID('planiranje.bkp_336f_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_336f_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_336f_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_336f_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_336f_tmpJobsIstorija') IS NULL SELECT * INTO planiranje.bkp_336f_tmpJobsIstorija FROM planiranje.tmpJobsIstorija WHERE JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_336f_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_336f_tmpTeretnica FROM planiranje.tmpTeretnica WHERE JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_336f_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_336f_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_336f_tmpJobsDogadjaj') IS NULL SELECT * INTO planiranje.bkp_336f_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (SELECT ID FROM @Poslovi);
SELECT 'rezervna kopija' AS Korak, (SELECT COUNT(*) FROM planiranje.bkp_336f_tmpJobs) Poslova, (SELECT COUNT(*) FROM planiranje.bkp_336f_tmpJobsPolje) Polja,
       (SELECT COUNT(*) FROM planiranje.bkp_336f_tmpJobsIstorija) Istorija, (SELECT COUNT(*) FROM planiranje.bkp_336f_tmpTeretnica) Teretnica,
       (SELECT COUNT(*) FROM planiranje.bkp_336f_tmpDokument) Dokumenata, (SELECT COUNT(*) FROM planiranje.bkp_336f_tmpJobsDogadjaj) Dogadjaja;

BEGIN TRANSACTION;

SELECT 'PRE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2, BrojKola1, BrojKola2, Neto2, Tara2, Bruto2, NHM2, PlatilacID, BrojPonude
FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;

-- ------------------------------------------------------------------------------------------- F3: 3474
UPDATE planiranje.tmpJobs SET PlatilacID = 3355, Neto2 = 0, Bruto2 = Tara2, Izmenio = @Ko, Izmenjeno = SYSDATETIME()
WHERE ID = 3474 AND Izvor = 'Agent' AND PlatilacID = 1580 AND Tara2 = 786.100;
INSERT planiranje.tmpJobsIstorija (JobID, Razlog, Napomena, Vreme)
VALUES (3474, 'NOVA_VERZIJA_CIM', @Ko + N': PlatilacID 1580 BUDAMAR LOGISTICS → 3355 BUDAMAR SOUTH (r7: platilac deonice SRB; „für MAV strecke ist …“ je druga deonica); Neto2 0, Bruto2 = Tara2 786,100 (CIT 23: masa robe 0)', SYSDATETIME());

-- ------------------------------------------------------------------------------------------- spajanja (F5, F7, F8)
DECLARE @Spajanja TABLE (RB int IDENTITY, Keep int, Drop_ int, Polja bit, Opis nvarchar(400));
INSERT @Spajanja (Keep, Drop_, Polja, Opis) VALUES
    (2295, 3485, 1, N'voz 284 (COFCO, Novi Sad ranž. → Poggio Rusco): isti broj voza i ista Stanica2; JCI/CIM/dokumentacija 4.12. su nova verzija odlaska (3.3.6 K8)'),
    (2295, 3486, 0, N'voz 284: drugi duplikat istog lista (nesigurna r62 „45500“), bez dokumenata'),
    (2295, 3487, 0, N'voz 284: tranzitni duplikat (Stanica1 382 → 480), bez dokumenata'),
    (1857, 3492, 1, N'Futog voz 15 pšenica (Ferest 1584, ponuda 5856): CIM 72 24003-6 3212 17590-0, 28 kola – grupa 2 posla 1857 (3.3.6 L2)'),
    (1857, 3494, 0, N'Futog voz 15: duplikat odlaska (Sbizhub / Kol65) – teretnice 3390 i 3391 ostaju bez posla'),
    (2612, 3493, 0, N'Surčin → Sturovo prazna kola (35): aviso i dokumentacija za predaju pripadaju poslu 2612 (3.3.6 L3) – polja grupe 2 posla 2612 ostaju');

DECLARE @Keep int, @Drop int, @Polja bit, @Opis nvarchar(400);
DECLARE @i int = 1, @n int = (SELECT COUNT(*) FROM @Spajanja);
WHILE @i <= @n
BEGIN
    SELECT @Keep = Keep, @Drop = Drop_, @Polja = Polja, @Opis = Opis FROM @Spajanja WHERE RB = @i;
    -- grupa 2: samo prazna polja se popunjavaju (uputna / Stanica3 posla koji ostaje se ne menjaju kada postoje)
    IF @Polja = 1
        UPDATE k SET k.NHM2 = ISNULL(k.NHM2, d.NHM2), k.Bruto2 = ISNULL(k.Bruto2, d.Bruto2), k.BrojKola2 = ISNULL(k.BrojKola2, d.BrojKola2), k.Duzina2 = ISNULL(k.Duzina2, d.Duzina2),
                     k.Neto2 = ISNULL(k.Neto2, d.Neto2), k.Tara2 = ISNULL(k.Tara2, d.Tara2), k.RIDBroj2 = ISNULL(k.RIDBroj2, d.RIDBroj2), k.OMBroj2 = ISNULL(k.OMBroj2, d.OMBroj2),
                     k.SerijaKola2 = ISNULL(k.SerijaKola2, d.SerijaKola2), k.PosiljalacID2 = ISNULL(k.PosiljalacID2, d.PosiljalacID2), k.PrimalacID2 = ISNULL(k.PrimalacID2, d.PrimalacID2),
                     k.UputnaID = ISNULL(k.UputnaID, d.UputnaID), k.Stanica3ID = ISNULL(k.Stanica3ID, d.Stanica3ID), k.PredajeOperateruID = ISNULL(k.PredajeOperateruID, d.PredajeOperateruID),
                     k.StanjeGrupe2 = 'STIGLA'
        FROM planiranje.tmpJobs k CROSS JOIN planiranje.tmpJobs d WHERE k.ID = @Keep AND d.ID = @Drop;
    UPDATE k SET k.PlatilacID = ISNULL(k.PlatilacID, d.PlatilacID), k.BrojPonude = ISNULL(NULLIF(k.BrojPonude, ''), d.BrojPonude), k.Referenca = ISNULL(NULLIF(k.Referenca, ''), d.Referenca),
                 k.KPTovarniList = CASE WHEN k.KPTovarniList = 1 OR d.KPTovarniList = 1 THEN 1 ELSE k.KPTovarniList END,
                 k.ImaGreske = CASE WHEN k.ImaGreske = 1 OR d.ImaGreske = 1 THEN 1 ELSE 0 END,
                 k.Napomena = LEFT(ISNULL(k.Napomena + CHAR(13) + CHAR(10), N'') + N'Spojen sa poslom ' + CAST(@Drop AS nvarchar(12)) + N': ' + @Opis, 4000),
                 k.Izmenio = CASE WHEN k.Izmenio = 'admin' THEN k.Izmenio ELSE @Ko END, k.Izmenjeno = SYSDATETIME()
    FROM planiranje.tmpJobs k CROSS JOIN planiranje.tmpJobs d WHERE k.ID = @Keep AND d.ID = @Drop;
    -- poreklo polja: redovi koje posao koji ostaje nema prelaze (kolone grupe 2, TL:*), redovi teretnica idu sa teretnicom
    UPDATE planiranje.tmpJobsPolje SET JobID = @Keep WHERE JobID = @Drop AND TeretnicaID IS NULL AND @Polja = 1
        AND Kolona NOT IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @Keep AND TeretnicaID IS NULL);
    UPDATE planiranje.tmpJobsPolje SET JobID = @Keep WHERE JobID = @Drop AND TeretnicaID IS NOT NULL AND @Drop <> 3494;
    IF @Drop = 3494
    BEGIN
        UPDATE planiranje.tmpTeretnica SET JobID = NULL,
               Napomena = LEFT(ISNULL(Napomena + N'; ', N'') + @Ko + N': bez posla – posao 3494 (duplikat Futog voz 15) spojen u 1857; važi CIT 23 sa 28 kola (teretnica 3386)', 4000)
        WHERE JobID = 3494;
        DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 3494 AND TeretnicaID IS NOT NULL;
    END
    ELSE
        UPDATE planiranje.tmpTeretnica SET JobID = @Keep WHERE JobID = @Drop;
    UPDATE planiranje.tmpDokument SET JobID = @Keep WHERE JobID = @Drop;
    UPDATE planiranje.tmpJobsDogadjaj SET JobID = @Keep WHERE JobID = @Drop;
    UPDATE planiranje.tmpJobsIstorija SET JobID = @Keep WHERE JobID = @Drop;
    INSERT planiranje.tmpJobsIstorija (JobID, Razlog, Napomena, Vreme)
    VALUES (@Keep, 'PAR_GRUPA', LEFT(@Ko + N': posao ' + CAST(@Drop AS nvarchar(12)) + N' pripojen poslu ' + CAST(@Keep AS nvarchar(12)) + N' – ' + @Opis + N'; posao ' + CAST(@Drop AS nvarchar(12)) + N' je obrisan', 400), SYSDATETIME());
    DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @Drop;
    DELETE FROM planiranje.tmpJobs WHERE ID = @Drop AND Izvor = 'Agent';
    SET @i = @i + 1;
END

SELECT 'POSLE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2, BrojKola1, BrojKola2, Neto2, Tara2, Bruto2, NHM2, PlatilacID, BrojPonude
FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;
SELECT 'POSLE teretnice' AS Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki
FROM planiranje.tmpTeretnica t WHERE t.ID IN (SELECT ID FROM planiranje.bkp_336f_tmpTeretnica) ORDER BY t.JobID, t.ID;
SELECT 'POSLE dokumenti' AS Stanje, JobID, COUNT(*) Dokumenata FROM planiranje.tmpDokument WHERE ID IN (SELECT ID FROM planiranje.bkp_336f_tmpDokument) GROUP BY JobID ORDER BY JobID;

-- ------------------------------------------------------------------------------------------- provere
DECLARE @Greske TABLE (Opis nvarchar(400));
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (3485, 3486, 3487, 3492, 3494, 3493)) INSERT @Greske VALUES (N'spojeni posao i dalje postoji');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID IN (3485, 3486, 3487, 3492, 3494, 3493))
   OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID IN (3485, 3486, 3487, 3492, 3494, 3493))
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (3485, 3486, 3487, 3492, 3494, 3493))
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija WHERE JobID IN (3485, 3486, 3487, 3492, 3494, 3493))
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (3485, 3486, 3487, 3492, 3494, 3493)) INSERT @Greske VALUES (N'ostali su redovi spojenog posla');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3474 AND PlatilacID = 3355 AND Neto2 = 0 AND Tara2 = 786.100 AND Bruto2 = 786.100) INSERT @Greske VALUES (N'F3 3474');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2295 AND UputnaID = 480 AND Stanica2ID = 231 AND BrojKola2 = 28 AND Neto2 = 1867.880 AND Tara2 = 557.220 AND Bruto2 = 2425.100) INSERT @Greske VALUES (N'F5 2295 polja');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3383 AND JobID = 2295) INSERT @Greske VALUES (N'F5 teretnica 3383');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE Izvor = 'Agent' AND UID IN (2169, 2199, 2209, 2212) AND ISNULL(JobID, 0) <> 2295 AND ID IN (SELECT ID FROM planiranje.bkp_336f_tmpDokument)) INSERT @Greske VALUES (N'F5 dokumenti');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1857 AND UputnaID = 1386 AND BrojKola2 = 28 AND Neto2 = 1597.640 AND Tara2 = 557.060 AND Bruto2 = 2154.700 AND PlatilacID = 1584) INSERT @Greske VALUES (N'F7 1857 polja');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3386 AND JobID = 1857) INSERT @Greske VALUES (N'F7 teretnica 3386');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID IN (3390, 3391) AND JobID IS NOT NULL) INSERT @Greske VALUES (N'F7 teretnice 3494');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2612 AND BrojKola1 = 35 AND BrojKola2 = 35 AND UputnaID = 496) INSERT @Greske VALUES (N'F8 2612 polja');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3388 AND JobID = 2612) INSERT @Greske VALUES (N'F8 teretnica 3388');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE Izvor = 'Agent' AND UID IN (2261, 2271) AND ISNULL(JobID, 0) <> 2612 AND ID IN (SELECT ID FROM planiranje.bkp_336f_tmpDokument)) INSERT @Greske VALUES (N'F8 dokumenti');
-- posao koji ostaje: bruto = neto + tara (grupa 2)
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (3474, 2295, 1857, 2612) AND Neto2 IS NOT NULL AND Tara2 IS NOT NULL AND Bruto2 IS NOT NULL AND ABS(Bruto2 - Neto2 - Tara2) > 0.01) INSERT @Greske VALUES (N'bruto ≠ neto + tara');

IF EXISTS (SELECT 1 FROM @Greske)
BEGIN
    SELECT 'PROVERA PALA' AS Ishod, Opis FROM @Greske;
    ROLLBACK;
    RAISERROR(N'Ispravka 3.3.6: provera pala – ROLLBACK', 16, 1);
    RETURN;
END
IF @Potvrdi = 1 BEGIN COMMIT; SELECT 'COMMIT (provere prošle)' AS Ishod; END
ELSE BEGIN ROLLBACK; SELECT 'PROBA – ROLLBACK (provera prošla)' AS Ishod; END
