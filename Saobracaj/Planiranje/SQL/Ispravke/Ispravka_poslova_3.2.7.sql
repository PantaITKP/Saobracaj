-- =============================================================================================
-- Ispravka_poslova_3.2.7.sql – CimProvera 3.2.7 (PROMPT_v3.2.7, tačke A5, D i E3)
--
-- NE POKRETATI BEZ ODOBRENJA KORISNIKA.
-- - Samo planiranje.tmp* (tmpJobs, tmpJobsPolje, tmpDokument, tmpJobsIstorija); svaki red uz Izvor = @Izvor ('Agent'). Matični podaci se ne diraju.
-- - Polje posla se menja samo ako ima vrednost iz kolone „staro“ i ako NIJE ručno izmenjeno (tmpJobsPolje.RucnoIzmenjeno = 1 → preskače se).
--   Stanje 29.11. (upit samo za čitanje): nijedno polje poslova 1963 i 1854 nije ručno.
-- - Jedna transakcija; stanje PRE i POSLE se ispisuje UNUTAR transakcije (pre COMMIT/ROLLBACK) – proba sa ROLLBACK pokazuje rezultat.
--   Za probu: na kraju zameniti COMMIT sa ROLLBACK.
-- - Istorija se ne dopisuje; razlog izmene ide u Napomenu posla.
--
-- Posao / red                                  staro                                        → novo                                Razlog
-- 1963  BrojKola2 / Neto2 / Tara2 / Bruto2     54 / 3053,640 / 580,840 / 2109,187           → 27 / 1526,820 / 580,260 / 2107,080   A: isti list (GIPS.pdf, UID 1356) upisan drugi put pod
--                                                                                                                                   ključem „list:…“ i sabran sa zapisom „r62:…“. Vrednosti:
--                                                                                                                                   r25 CIM-a UID 1239 (digitalni CIM OV.pdf) = spisak O-v9.xls
--                                                                                                                                   (teretnica 1827: 27 kola, 1526,820 / 580,260 / 2107,080);
--                                                                                                                                   overena verzija (1344) je isti list – njen r25 je sken (tara i
--                                                                                                                                   bruto OCR-om bez jedinice: 0,580 / 2,107 t), pa nije pouzdanija
-- 1963  tmpJobsPolje TL:list:logistic … (ID 57415)                                          → DELETE                             lažni drugi zapis istog lista – inače bi ga sledeći upis
--                                                                                                                                   ponovo sabrao
-- 1963  tmpJobsPolje BrojKola2/Neto2/Tara2/Bruto2 (poreklo)  vrednosti udvostručene          → 27 / 1526.82 / 580.26 / 2107.08
-- 1854  BrojKola1                              2                                            → 28                                 E3: „2“ je OCR šum „# j 2 Lag)“ na kraju r21 (protumačen kao
--                                                                                                                                   2 kola serije L…); Wykaz wagonów (UID 1087, str. 2) ima 28 kola
--                                                                                                                                   (redni brojevi 1–28, sve kontrolne cifre ispravne; 26 od njih je
--                                                                                                                                   i na spisku praznih kola 1868 za povratak)
-- 1854  tmpJobsPolje TL:r62:51-070409-2154-14331 (ID 48646)  JSON "bk":2, "se":"L"         → "bk":28, "se":""
-- 1854  Neto1 / Tara1 / Bruto1 (OPCIONO, zakomentarisano)    NULL                           → 1119,600 / 626,250 / 1745,850       zbir 28 redova Wagenliste – pročitao Claude sa slike strane
--                                                                                                                                   (OCR agenta spisak nije pročitao) – uključiti posle provere
-- 1795  (OPCIONO, zakomentarisano) posao iz „Transport instructions.pdf“ (UID 1060) → DELETE  D: uputstvo za prevoz; 3.2.7 ga više ne otvara (G2)
-- =============================================================================================
SET NOCOUNT ON;
SET ARITHABORT ON;
SET ANSI_WARNINGS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

-- ------------------------------------------------------------------------------------------- PARAMETRI
DECLARE @Izvor varchar(10), @J1963 int, @TlLazni int, @J1854 int, @Tl1854 int, @Korisnik nvarchar(100);
SELECT @Izvor = 'Agent', @J1963 = 1963, @TlLazni = 57415, @J1854 = 1854, @Tl1854 = 48646, @Korisnik = N'Ispravka 3.2.7';

BEGIN TRANSACTION;

-- ------------------------------------------------------------------------------------------- stanje PRE (unutar transakcije)
SELECT 'PRE' AS Stanje, ID, Izvor, BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, LEFT(Napomena, 80) AS Napomena FROM planiranje.tmpJobs WHERE ID IN (@J1963, @J1854) ORDER BY ID;
SELECT 'PRE' AS Stanje, ID, JobID, Kolona, LEFT(Vrednost, 60) AS Vrednost, LEFT(TekstIzDokumenta, 160) AS TekstIzDokumenta, RucnoIzmenjeno FROM planiranje.tmpJobsPolje
WHERE JobID IN (@J1963, @J1854) AND TeretnicaID IS NULL AND (Kolona LIKE 'TL:%' OR Kolona IN ('BrojKola1', 'Neto1', 'Tara1', 'Bruto1', 'BrojKola2', 'Neto2', 'Tara2', 'Bruto2')) ORDER BY JobID, Kolona;

-- ------------------------------------------------------------------------------------------- 1963 (Šabac → Visonta, GIPS)
UPDATE j SET BrojKola2 = 27, Neto2 = 1526.820, Tara2 = 580.260, Bruto2 = 2107.080, Izmenio = @Korisnik, Izmenjeno = SYSDATETIME(),
       Napomena = LEFT(N'Ispravka 3.2.7: isti tovarni list (GIPS.pdf, UID 1356) je bio sabran dvaput (54 kola) – vraćeno na 27 kola, 1.526,82 / 580,26 / 2.107,08 t (r25 = spisak O-v9)' + ISNULL(CHAR(13) + CHAR(10) + j.Napomena, ''), 2000)
FROM planiranje.tmpJobs j
WHERE j.ID = @J1963 AND j.Izvor = @Izvor AND j.BrojKola2 = 54 AND j.Neto2 = 3053.640 AND j.Tara2 = 580.840 AND j.Bruto2 = 2109.187
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = j.ID AND p.TeretnicaID IS NULL AND p.Kolona IN ('BrojKola2', 'Neto2', 'Tara2', 'Bruto2') AND p.RucnoIzmenjeno = 1);
DELETE p FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor
WHERE p.ID = @TlLazni AND p.JobID = @J1963 AND p.TeretnicaID IS NULL AND p.Kolona = N'TL:list:logistic consulting point doo|5 ax|sabac serbia|visonta eromu hungary' AND j.BrojKola2 = 27;
UPDATE p SET Vrednost = CASE p.Kolona WHEN 'BrojKola2' THEN '27' WHEN 'Neto2' THEN '1526.82' WHEN 'Tara2' THEN '580.26' ELSE '2107.08' END,
       Izmenio = @Korisnik, Izmenjeno = SYSDATETIME()
FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor
WHERE p.JobID = @J1963 AND p.TeretnicaID IS NULL AND p.Kolona IN ('BrojKola2', 'Neto2', 'Tara2', 'Bruto2') AND p.RucnoIzmenjeno = 0 AND j.BrojKola2 = 27;

-- ------------------------------------------------------------------------------------------- 1854 (Zabrze → Bor, grupa 1)
UPDATE j SET BrojKola1 = 28, Izmenio = @Korisnik, Izmenjeno = SYSDATETIME(),
       Napomena = LEFT(N'Ispravka 3.2.7: grupa 1 – 28 kola po Wykaz wagonów (UID 1087, str. 2); „2“ je bio OCR šum u r21' + ISNULL(CHAR(13) + CHAR(10) + j.Napomena, ''), 2000)
FROM planiranje.tmpJobs j
WHERE j.ID = @J1854 AND j.Izvor = @Izvor AND j.BrojKola1 = 2
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = j.ID AND p.TeretnicaID IS NULL AND p.Kolona = 'BrojKola1' AND p.RucnoIzmenjeno = 1);
UPDATE p SET TekstIzDokumenta = REPLACE(REPLACE(p.TekstIzDokumenta, N'"bk":2,', N'"bk":28,'), N'"se":"L"', N'"se":""'),
       Vrednost = REPLACE(p.Vrednost, N'CIM, 2 kola', N'CIM, 28 kola')
FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor
WHERE p.ID = @Tl1854 AND p.JobID = @J1854 AND p.Kolona = N'TL:r62:51-070409-2154-14331' AND p.TekstIzDokumenta LIKE N'%"bk":2,%' AND j.BrojKola1 = 28;
UPDATE p SET Vrednost = '28', Rubrika = 'spisak (Wykaz wagonów)', Izmenio = @Korisnik, Izmenjeno = SYSDATETIME()
FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor
WHERE p.JobID = @J1854 AND p.TeretnicaID IS NULL AND p.Kolona = 'BrojKola1' AND p.RucnoIzmenjeno = 0 AND j.BrojKola1 = 28;

-- 1854 mase grupe 1 – OPCIONO (ukloniti /* i */ posle provere Wagenliste): zbir 28 redova (neto 1.119.600 kg, tara 626.250 kg, bruto 1.745.850 kg)
/*
UPDATE j SET Neto1 = 1119.600, Tara1 = 626.250, Bruto1 = 1745.850, Izmenio = @Korisnik, Izmenjeno = SYSDATETIME()
FROM planiranje.tmpJobs j
WHERE j.ID = @J1854 AND j.Izvor = @Izvor AND j.Neto1 IS NULL AND j.Tara1 IS NULL AND j.Bruto1 IS NULL
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = j.ID AND p.TeretnicaID IS NULL AND p.Kolona IN ('Neto1', 'Tara1', 'Bruto1') AND p.RucnoIzmenjeno = 1);
UPDATE p SET TekstIzDokumenta = REPLACE(p.TekstIzDokumenta, N'"ne":null,"ta":null,"br":null', N'"ne":1119600.0,"ta":626250.0,"br":1745850.0')
FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor
WHERE p.ID = @Tl1854 AND p.JobID = @J1854 AND j.Neto1 = 1119.600;
UPDATE p SET Vrednost = CASE p.Kolona WHEN 'Neto1' THEN '1119.6' WHEN 'Tara1' THEN '626.25' ELSE '1745.85' END, Rubrika = 'spisak (Wykaz wagonów)', Pouzdanost = 90
FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor
WHERE p.JobID = @J1854 AND p.TeretnicaID IS NULL AND p.Kolona IN ('Neto1', 'Tara1', 'Bruto1') AND p.RucnoIzmenjeno = 0 AND j.Neto1 = 1119.600;
*/

-- ------------------------------------------------------------------------------------------- 1795 (UID 1060, „Transport instructions.pdf“) – OPCIONO, ZAKOMENTARISANO
-- Isto kao u 3.2.6 (blok proban na kopiji u Proveri). 3.2.7 ovaj fajl prepoznaje kao uputstvo za prevoz i ne otvara posao (G2).
-- Stanje 28.11.: dokument 11252 (CUV, UID 1060), tmpJobsPolje 25 (nijedno ručno), tmpJobsIstorija 2, bez teretnica i događaja.
/*
DECLARE @J1795 int, @Dok1795 int, @Razlog nvarchar(300);
SELECT @J1795 = 1795, @Dok1795 = 11252;
SELECT 'PRE' AS Stanje, ID, Izvor, KljucPosiljke, OtpravnaID, UputnaID, Stanica1ID, BrojKola1 FROM planiranje.tmpJobs WHERE ID = @J1795;
UPDATE planiranje.tmpDokument SET JobID = NULL, KljucPosiljke = NULL, TipDokumenta = 'OSTALO' WHERE ID = @Dok1795 AND JobID = @J1795 AND Izvor = @Izvor;
SET @Razlog = NULL;
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @J1795 AND Izvor = @Izvor) SET @Razlog = N'posao 1795 ne postoji ili nije Izvor = ' + @Izvor;
ELSE IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @J1795 AND RucnoIzmenjeno = 1) SET @Razlog = N'posao 1795 ima ručno izmenjena polja';
ELSE IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = @J1795) SET @Razlog = N'tmpDokument još ima redove posla 1795';
ELSE IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = @J1795) SET @Razlog = N'tmpTeretnica ima redove posla 1795';
ELSE IF EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj WHERE JobID = @J1795) SET @Razlog = N'tmpJobsDogadjaj ima redove posla 1795';
IF @Razlog IS NOT NULL
BEGIN
    ROLLBACK TRANSACTION;
    RAISERROR(N'Ispravka 3.2.7 NIJE urađena (ništa nije promenjeno): %s', 16, 1, @Razlog);
    RETURN;
END
DELETE p FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor WHERE p.JobID = @J1795;
DELETE i FROM planiranje.tmpJobsIstorija i JOIN planiranje.tmpJobs j ON j.ID = i.JobID AND j.Izvor = @Izvor WHERE i.JobID = @J1795;
DELETE FROM planiranje.tmpJobs WHERE ID = @J1795 AND Izvor = @Izvor;
SELECT 'POSLE' AS Stanje, COUNT(*) AS PoslaJos FROM planiranje.tmpJobs WHERE ID = @J1795;
SELECT 'POSLE' AS Stanje, ID, JobID, TipDokumenta, ImeFajla FROM planiranje.tmpDokument WHERE ID = @Dok1795;
*/

-- ------------------------------------------------------------------------------------------- stanje POSLE (unutar transakcije, pre COMMIT/ROLLBACK)
SELECT 'POSLE' AS Stanje, ID, Izvor, BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, LEFT(Napomena, 80) AS Napomena FROM planiranje.tmpJobs WHERE ID IN (@J1963, @J1854) ORDER BY ID;
SELECT 'POSLE' AS Stanje, ID, JobID, Kolona, LEFT(Vrednost, 60) AS Vrednost, LEFT(TekstIzDokumenta, 160) AS TekstIzDokumenta, RucnoIzmenjeno FROM planiranje.tmpJobsPolje
WHERE JobID IN (@J1963, @J1854) AND TeretnicaID IS NULL AND (Kolona LIKE 'TL:%' OR Kolona IN ('BrojKola1', 'Neto1', 'Tara1', 'Bruto1', 'BrojKola2', 'Neto2', 'Tara2', 'Bruto2')) ORDER BY JobID, Kolona;

COMMIT TRANSACTION;   -- za probu: ROLLBACK TRANSACTION
GO
