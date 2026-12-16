-- Ispravka 3.3.14.1 (B5, korisnik 16.12. 09:27): poznati poslovi agenta koji su imali u.m. – stanica pravca = X, utovarno mesto = Y.
-- Menja SAMO planiranje.tmpJobs (Stanica2ID i UtovarnoMesto1/2), planiranje.tmpJobsPolje (poreklo) i planiranje.tmpJobsIstorija (red IZRACUNATO).
-- Ostala polja posla i teretnice se ne menjaju. Poslovi sa NajavaID1/2, PRIPOJEN i ručno menjana polja se ne diraju (uslov u UPDATE-u).
-- Rezervna kopija: planiranje.bkp_33141_tmpJobs, planiranje.bkp_33141_tmpJobsPolje (pravi se pre transakcije).
-- Zahteva OP_932 (kolone UtovarnoMesto1ID/2ID/1Tekst/2Tekst).
--   1729 pravac 1: Šid (u.m. Kukujevci)            Stanica2 381 ostaje, UtovarnoMesto1 = 1572 Kukujevci - Erdevik
--   1730 pravac 2: Ruma (u.m. Stara Pazova)        Stanica2 324 → 301 Ruma, UtovarnoMesto2 = 324 Stara Pazova
--   1852 pravac 1+2: Šid (u.m. Kukujevci)          Stanica2 381 ostaje, UtovarnoMesto1 = UtovarnoMesto2 = 1572
--   2295 pravac 2: Novi Sad ranžirna (u.m. Luka)   Stanica2 231 ostaje, UtovarnoMesto2Tekst = Luka (nije u šifarniku)
--   3211 pravac 2: Ruma (u.m. Stara Pazova)        Stanica2 324 → 301 Ruma, UtovarnoMesto2 = 324 (OtpravnaID 324 iz šifre r62 ostaje)
--   6309 pravac 2: Vreoci (utovarne Lazarevac)     Stanica2 194 → 91 Vreoci, UtovarnoMesto2 = 194 Lazarevac
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF COL_LENGTH('planiranje.tmpJobs', 'UtovarnoMesto1ID') IS NULL BEGIN RAISERROR('Nema OP_932 (UtovarnoMesto1ID) – prekid.', 16, 1); RETURN; END;

DECLARE @p TABLE (JobID int, Pravac int, S2Pre int, S2Posle int, UmID int NULL, UmTekst nvarchar(200) NULL, Izvor nvarchar(400));
INSERT @p VALUES
 (1729, 1, 381, 381, 1572, NULL, N'r10/r12 „SID (U.M. KUKUJEVCI)“'),
 (1730, 2, 324, 301, 324,  NULL, N'r16 „RUMA (U.M. STARA PAZOVA)“'),
 (1852, 1, 381, 381, 1572, NULL, N'r10/r12 „SID (U.M. KUKUJEVCI)“'),
 (1852, 2, 381, 381, 1572, NULL, N'spisak „1.64-276F-2026_SID (u.m. KUKUJEVCI) - SEZANA_VILLA OPICINA_287.pdf“ (UID 1077)'),
 (2295, 2, 231, 231, NULL, N'Luka', N'r16 „NOVI SAD RANZIRNA (U.M. LUKA)“'),
 (3211, 2, 324, 301, 324,  NULL, N'r16 „RUMA (U M STARA PAZOVA)“ (UID 1856)'),
 (6309, 2, 194, 91,  194,  NULL, N'r16 „npe803 - Vreoci (utovarne Lazerevac)“');

-- rezervne kopije (pre transakcije; ponovno pokretanje ne prepisuje prvu kopiju)
IF OBJECT_ID('planiranje.bkp_33141_tmpJobs') IS NULL
    SELECT j.* INTO planiranje.bkp_33141_tmpJobs FROM planiranje.tmpJobs j WHERE j.ID IN (SELECT JobID FROM @p);
IF OBJECT_ID('planiranje.bkp_33141_tmpJobsPolje') IS NULL
    SELECT f.* INTO planiranje.bkp_33141_tmpJobsPolje FROM planiranje.tmpJobsPolje f WHERE f.TeretnicaID IS NULL AND f.JobID IN (SELECT JobID FROM @p);

SELECT N'PRE' AS Stanje, j.ID, j.Stanica2ID, j.OtpravnaID, j.UtovarnoMesto1ID, j.UtovarnoMesto1Tekst, j.UtovarnoMesto2ID, j.UtovarnoMesto2Tekst, j.Verzija
FROM planiranje.tmpJobs j WHERE j.ID IN (SELECT JobID FROM @p) ORDER BY j.ID;

BEGIN TRANSACTION;

-- zaštita: najava, pripojen, ručno menjano polje → posao se preskače
DECLARE @ok TABLE (JobID int, Pravac int, S2Pre int, S2Posle int, UmID int NULL, UmTekst nvarchar(200) NULL, Izvor nvarchar(400));
INSERT @ok
SELECT p.* FROM @p p JOIN planiranje.tmpJobs j ON j.ID = p.JobID
WHERE j.Izvor = 'Agent' AND j.NajavaID1 IS NULL AND j.NajavaID2 IS NULL AND j.PripojenPoslu IS NULL
  AND ISNULL(j.StanjeGrupe1, N'') <> N'PRIPOJEN' AND ISNULL(j.StanjeGrupe2, N'') <> N'PRIPOJEN'
  AND j.Stanica2ID = p.S2Pre
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje f WHERE f.JobID = p.JobID AND f.TeretnicaID IS NULL AND f.RucnoIzmenjeno = 1
                  AND f.Kolona IN (N'Stanica2ID', N'UtovarnoMesto' + CAST(p.Pravac AS nvarchar(1)) + N'ID', N'UtovarnoMesto' + CAST(p.Pravac AS nvarchar(1)) + N'Tekst'));

SELECT N'PRESKOČENO (zaštita)' AS Stanje, p.JobID, p.Pravac FROM @p p WHERE NOT EXISTS (SELECT 1 FROM @ok o WHERE o.JobID = p.JobID AND o.Pravac = p.Pravac);

-- istorija pre izmene (stara vrednost)
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Izvor)
SELECT o.JobID, N'Stanica2ID', CAST(o.S2Pre AS nvarchar(20)), CAST(o.S2Posle AS nvarchar(20)), 'IZRACUNATO', N'Ispravka 3.3.14.1 (B5): „X (u.m. Y)“ – stanica je X, Y je utovarno mesto; ' + o.Izvor, 'Agent'
FROM (SELECT DISTINCT JobID, S2Pre, S2Posle, Izvor FROM @ok WHERE S2Pre <> S2Posle) o;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Izvor)
SELECT o.JobID, N'UtovarnoMesto' + CAST(o.Pravac AS nvarchar(1)) + CASE WHEN o.UmID IS NULL THEN N'Tekst' ELSE N'ID' END, NULL,
       ISNULL(CAST(o.UmID AS nvarchar(20)), o.UmTekst), 'IZRACUNATO', N'Ispravka 3.3.14.1 (B5): utovarno mesto pravca ' + CAST(o.Pravac AS nvarchar(1)) + N'; ' + o.Izvor, 'Agent'
FROM @ok o;

UPDATE j SET j.Stanica2ID = o.S2Posle, j.Izmenjeno = SYSDATETIME()
FROM planiranje.tmpJobs j JOIN (SELECT DISTINCT JobID, S2Posle FROM @ok) o ON o.JobID = j.ID WHERE j.Stanica2ID <> o.S2Posle;
UPDATE j SET j.UtovarnoMesto1ID = o.UmID, j.UtovarnoMesto1Tekst = o.UmTekst, j.Izmenjeno = SYSDATETIME()
FROM planiranje.tmpJobs j JOIN @ok o ON o.JobID = j.ID AND o.Pravac = 1;
UPDATE j SET j.UtovarnoMesto2ID = o.UmID, j.UtovarnoMesto2Tekst = o.UmTekst, j.Izmenjeno = SYSDATETIME()
FROM planiranje.tmpJobs j JOIN @ok o ON o.JobID = j.ID AND o.Pravac = 2;

-- poreklo: Stanica2ID (promenjena) i UtovarnoMesto (novo)
UPDATE f SET f.Vrednost = CAST(o.S2Posle AS nvarchar(50)), f.Rubrika = N'stanica X iz X (u.m. Y) – 3.3.14.1', f.Izmenjeno = SYSDATETIME()
FROM planiranje.tmpJobsPolje f JOIN (SELECT DISTINCT JobID, S2Pre, S2Posle FROM @ok WHERE S2Pre <> S2Posle) o ON o.JobID = f.JobID
WHERE f.TeretnicaID IS NULL AND f.Kolona = N'Stanica2ID' AND f.RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, Pouzdanost, RucnoIzmenjeno, Izvor)
SELECT o.JobID, NULL, N'UtovarnoMesto' + CAST(o.Pravac AS nvarchar(1)) + CASE WHEN o.UmID IS NULL THEN N'Tekst' ELSE N'ID' END,
       ISNULL(CAST(o.UmID AS nvarchar(50)), o.UmTekst), o.Izvor, N'utovarno mesto (ispravka 3.3.14.1)', 100, 0, 'Agent'
FROM @ok o
WHERE NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje f WHERE f.JobID = o.JobID AND f.TeretnicaID IS NULL
                  AND f.Kolona = N'UtovarnoMesto' + CAST(o.Pravac AS nvarchar(1)) + CASE WHEN o.UmID IS NULL THEN N'Tekst' ELSE N'ID' END);

SELECT N'POSLE' AS Stanje, j.ID, j.Stanica2ID, s2.Naziv AS Stanica2, j.UtovarnoMesto1ID, u1.Naziv AS Um1, j.UtovarnoMesto1Tekst, j.UtovarnoMesto2ID, u2.Naziv AS Um2, j.UtovarnoMesto2Tekst
FROM planiranje.tmpJobs j LEFT JOIN planiranje.OP_Stanice s2 ON s2.ID = j.Stanica2ID
LEFT JOIN planiranje.OP_Stanice u1 ON u1.ID = j.UtovarnoMesto1ID LEFT JOIN planiranje.OP_Stanice u2 ON u2.ID = j.UtovarnoMesto2ID
WHERE j.ID IN (SELECT JobID FROM @p) ORDER BY j.ID;

-- provera: svaki pravac iz @ok ima utovarno mesto i Stanica2 = posle
DECLARE @lose int = (SELECT COUNT(*) FROM @ok o JOIN planiranje.tmpJobs j ON j.ID = o.JobID
                     WHERE j.Stanica2ID <> o.S2Posle
                        OR (o.Pravac = 1 AND ISNULL(j.UtovarnoMesto1ID, -1) <> ISNULL(o.UmID, -1))
                        OR (o.Pravac = 2 AND ISNULL(j.UtovarnoMesto2ID, -1) <> ISNULL(o.UmID, -1))
                        OR (o.Pravac = 1 AND ISNULL(j.UtovarnoMesto1Tekst, N'') <> ISNULL(o.UmTekst, N''))
                        OR (o.Pravac = 2 AND ISNULL(j.UtovarnoMesto2Tekst, N'') <> ISNULL(o.UmTekst, N'')));
IF @lose > 0 BEGIN ROLLBACK; RAISERROR('Provera pala (%d) – ROLLBACK.', 16, 1, @lose); RETURN; END;

IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' AS Ishod, (SELECT COUNT(*) FROM @ok) AS Pravaca; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' AS Ishod, (SELECT COUNT(*) FROM @ok) AS Pravaca; END
