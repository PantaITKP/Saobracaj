-- =============================================================================================
-- Ispravka_poslova_3.2.6.sql – CimProvera 3.2.6, tačka G4/G5 (PROMPT_v3.2.6)
-- Poslovi agenta: 2001 (lažan posao iz CMR-a, UID 1305), 1936 (UID 1219, „LOKO CIM … SUBOTICA, 3 wg.docx“ – samo uputna), 1933 (referenca „Référer eur“),
-- 1935 (CUV „Debrecen, 2 wagons“ – upisano 10 kola, tara odbijena).
--
-- NE POKRETATI BEZ ODOBRENJA KORISNIKA.
-- - Samo planiranje.tmp*; svaki red uz Izvor = @Izvor ('Agent'). Matični podaci se ne diraju.
-- - Polje posla se menja samo ako ima vrednost iz kolone „staro“ i ako NIJE ručno izmenjeno (tmpJobsPolje.RucnoIzmenjeno = 1 → preskače se).
--   Stanje 28.11. (upit samo za čitanje): nijedno polje ova 4 posla nije ručno.
-- - Sve u jednoj transakciji. Stanje PRE i POSLE se ispisuje UNUTAR transakcije (pre COMMIT/ROLLBACK) – proba sa ROLLBACK pokazuje rezultat.
--   Za probu: na kraju zameniti COMMIT sa ROLLBACK.
-- - Brisanje (DELETE) samo poslova 2001 i 1936, i to tek kada ništa drugo nije vezano za njih (dokumenti, teretnice, događaji); inače ROLLBACK i poruka.
--   Redovi samog posla (tmpJobsPolje – poreklo polja, tmpJobsIstorija – istorija posla) se brišu zajedno sa poslom.
-- - Istorija se ne dopisuje; razlog izmene ide u Napomenu posla (1933, 1935).
--
-- Posao / red                                   staro                                              → novo                               Razlog
-- tmpJobsDogadjaj 4745 (posao 2001, BROJ_VOZA HER-SAD86, „… trailer on HER-SAD 86.“)                → DELETE (ili JobID 1858)            A/B3: posao 1858 već ima isti događaj
--                                                (1858 već ima isti red 4744 iz UID 1304 – prevezivanje bi napravilo duplikat; ako ga nema, red se preveže na 1858)
-- tmpDokument 12692 (4255_001.pdf, UID 1305)    JobID 2001, TipDokumenta CIM, KljucPosiljke sadrzaj:… → JobID NULL, OSTALO, NULL         A: CMR – bez posla (kao ostali prilozi tog maila)
-- tmpDokument 12688, 12690, 12694, 12696, 12698, 12700, 12702 (CMR iz UID 1304, 1305, 1307, 1310)  TipDokumenta CIM → OSTALO   A: CMR (3.2.6 ih čita kao CMR); JobID je već NULL
-- tmpJobs 2001                                  posao „samo uputna Milatovac“                         → DELETE                             A/B1: lažan posao iz CMR-a
-- tmpJobsDogadjaj 4527–4530 (posao 1936)        BROJ_KOLA 2/8/2/3 – isti redovi postoje na 1934/1935  → DELETE                             duplikati događaja posla maila
-- tmpDokument 12238 (LOKO CIM … 3 wg.docx)      JobID 1936                                           → JobID NULL                         B1: list ispod minimuma (ručna provera)
-- tmpJobs 1936                                  posao „samo uputna Subotica“                          → DELETE                             B1
-- 1933  Referenca                               „Référer eur“                                         → NULL                               B (3.2.5): referenca bez cifre
-- 1933  KljucPosiljke                           ref:REFEREREUR|1251|270                                → @Kljuc1933                          ključ koji 3.2.6 računa za isti list (bez lažne reference) – isti list ponovo ne otvara nov posao
-- 1935  BrojKola2                               10                                                    → 2                                  G5: r18 CUV-a ima 2 broja kola (37 80 7923 340-9, 37 80 7923 346-6); „10“ je iz r21 („10 empty P wagon“)
-- 1795  (OPCIONO, zakomentarisano) posao iz „Transport instructions.pdf“ (UID 1060) → DELETE; dokument 11252 → bez posla, OSTALO
-- 1935  Tara2 / Bruto2                          NULL / NULL                                           → 74,450 / 74,450                    G5: r25 74.450 kg = 37,200 + 37,250 t (r18); prazna kola – bruto = tara, neto 0 (već 0)
-- =============================================================================================
SET NOCOUNT ON;
SET ARITHABORT ON;
SET ANSI_WARNINGS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

-- ------------------------------------------------------------------------------------------- PARAMETRI
DECLARE @Izvor varchar(10), @J2001 int, @J1936 int, @J1933 int, @J1935 int, @J1858 int, @DogHer int, @DokCmr2001 int, @DokLoko int, @DokCuv1935 int, @Korisnik nvarchar(100);
SELECT @Izvor = 'Agent', @J2001 = 2001, @J1936 = 1936, @J1933 = 1933, @J1935 = 1935, @J1858 = 1858, @DogHer = 4745, @DokCmr2001 = 12692, @DokLoko = 12238, @DokCuv1935 = 12240,
       @Korisnik = N'Ispravka 3.2.6';
DECLARE @Kljuc1933 nvarchar(200);
SET @Kljuc1933 = N'list:nor|referer eur|povelyanovo bulgaria|seu prahovo serbia';   -- ključ koji 3.2.6 računa za list UID 1214 (G4 test, korak 1)
-- CMR dokumenti upisani kao CIM (UID 1304, 1305, 1307, 1310)
DECLARE @Cmr TABLE (ID int PRIMARY KEY);
INSERT @Cmr (ID) VALUES (12688); INSERT @Cmr (ID) VALUES (12690); INSERT @Cmr (ID) VALUES (12692); INSERT @Cmr (ID) VALUES (12694);
INSERT @Cmr (ID) VALUES (12696); INSERT @Cmr (ID) VALUES (12698); INSERT @Cmr (ID) VALUES (12700); INSERT @Cmr (ID) VALUES (12702);

BEGIN TRANSACTION;

-- ------------------------------------------------------------------------------------------- stanje PRE (unutar transakcije)
SELECT 'PRE' AS Stanje, ID, Izvor, Referenca, KljucPosiljke, OtpravnaID, UputnaID, BrojKola1, BrojKola2, Neto2, Tara2, Bruto2, LEFT(Napomena, 80) AS Napomena
FROM planiranje.tmpJobs WHERE ID IN (@J1933, @J1935, @J1936, @J2001, @J1858) ORDER BY ID;
SELECT 'PRE' AS Stanje, 'dokument' AS Vrsta, ID, JobID, TipDokumenta AS Info, ImeFajla AS Opis FROM planiranje.tmpDokument WHERE (JobID IN (@J1936, @J2001) OR ID IN (SELECT ID FROM @Cmr)) AND Izvor = @Izvor
UNION ALL SELECT 'PRE', 'dogadjaj', ID, JobID, Tip, LEFT(ISNULL(Recenica, ''), 80) FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (@J1936, @J2001) AND Izvor = @Izvor
UNION ALL SELECT 'PRE', 'teretnica', ID, JobID, '', '' FROM planiranje.tmpTeretnica WHERE JobID IN (@J1936, @J2001)
UNION ALL SELECT 'PRE', 'istorija', COUNT(*), JobID, '', '' FROM planiranje.tmpJobsIstorija WHERE JobID IN (@J1936, @J2001) GROUP BY JobID
UNION ALL SELECT 'PRE', 'polje', COUNT(*), JobID, '', '' FROM planiranje.tmpJobsPolje WHERE JobID IN (@J1936, @J2001) GROUP BY JobID
ORDER BY 2, 4, 3;

-- ------------------------------------------------------------------------------------------- 2001 (UID 1305, CMR 4255_001.pdf)
-- događaj HER-SAD86: posao 1858 već ima isti red (UID 1304) → duplikat se briše; ako ga nema, preveže se na 1858
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj g WHERE g.ID = @DogHer AND g.JobID = @J2001 AND g.Izvor = @Izvor AND g.Recenica LIKE N'%HER-SAD 86%'
           AND EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj h WHERE h.JobID = @J1858 AND h.Tip = g.Tip AND ISNULL(h.Vrednost, '') = ISNULL(g.Vrednost, '') AND ISNULL(h.Recenica, '') = ISNULL(g.Recenica, '')))
    DELETE FROM planiranje.tmpJobsDogadjaj WHERE ID = @DogHer AND JobID = @J2001 AND Izvor = @Izvor;
ELSE
    UPDATE planiranje.tmpJobsDogadjaj SET JobID = @J1858 WHERE ID = @DogHer AND JobID = @J2001 AND Izvor = @Izvor AND Recenica LIKE N'%HER-SAD 86%';
-- ostali događaji 2001 sa „HER-SAD 86“ (ako ih ima) → 1858
UPDATE planiranje.tmpJobsDogadjaj SET JobID = @J1858 WHERE JobID = @J2001 AND Izvor = @Izvor AND Recenica LIKE N'%HER-SAD 86%';
-- CMR: bez posla (dokument ostaje, kao ostali prilozi maila 1305 – faktura, EX), vrsta OSTALO, bez ključa pošiljke
UPDATE planiranje.tmpDokument SET JobID = NULL, KljucPosiljke = NULL WHERE ID = @DokCmr2001 AND JobID = @J2001 AND Izvor = @Izvor;
UPDATE d SET TipDokumenta = 'OSTALO' FROM planiranje.tmpDokument d WHERE d.ID IN (SELECT ID FROM @Cmr) AND d.Izvor = @Izvor AND d.TipDokumenta = 'CIM';

-- ------------------------------------------------------------------------------------------- 1936 (UID 1219, LOKO CIM … SUBOTICA, 3 wg.docx)
-- BROJ_KOLA iz teksta maila (2 / 8 / 2 / 3) – isti redovi postoje i na poslovima 1934 i 1935 istog maila → brišu se samo kada postoje i drugde
DELETE g FROM planiranje.tmpJobsDogadjaj g
WHERE g.JobID = @J1936 AND g.Izvor = @Izvor
  AND EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj h WHERE h.JobID <> @J1936 AND h.JobID IS NOT NULL AND h.Tip = g.Tip AND ISNULL(h.Vrednost, '') = ISNULL(g.Vrednost, '') AND ISNULL(h.Recenica, '') = ISNULL(g.Recenica, ''));
UPDATE planiranje.tmpDokument SET JobID = NULL, KljucPosiljke = NULL WHERE ID = @DokLoko AND JobID = @J1936 AND Izvor = @Izvor;

-- ------------------------------------------------------------------------------------------- brisanje 2001 i 1936 – samo kada ništa drugo nije vezano
DECLARE @Razlog nvarchar(300);
SET @Razlog = NULL;
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @J2001 AND Izvor = @Izvor) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @J1936 AND Izvor = @Izvor)
    SET @Razlog = N'posao 2001 ili 1936 ne postoji ili nije Izvor = ' + @Izvor;
ELSE IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID IN (@J2001, @J1936)) SET @Razlog = N'tmpDokument još ima redove posla 2001/1936';
ELSE IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID IN (@J2001, @J1936)) SET @Razlog = N'tmpTeretnica ima redove posla 2001/1936';
ELSE IF EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (@J2001, @J1936)) SET @Razlog = N'tmpJobsDogadjaj još ima redove posla 2001/1936 (događaj koji nije duplikat – pogledati ručno)';
IF @Razlog IS NOT NULL
BEGIN
    ROLLBACK TRANSACTION;
    RAISERROR(N'Ispravka 3.2.6 NIJE urađena (ništa nije promenjeno): %s', 16, 1, @Razlog);
    RETURN;
END
DELETE p FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor WHERE p.JobID IN (@J2001, @J1936);
DELETE i FROM planiranje.tmpJobsIstorija i JOIN planiranje.tmpJobs j ON j.ID = i.JobID AND j.Izvor = @Izvor WHERE i.JobID IN (@J2001, @J1936);
DELETE FROM planiranje.tmpJobs WHERE ID IN (@J2001, @J1936) AND Izvor = @Izvor;

-- ------------------------------------------------------------------------------------------- 1795 (UID 1060, „Transport instructions.pdf“) – OPCIONO, ZAKOMENTARISANO
-- Uključuje korisnik (ukloniti /* i */) ako se slaže. „Transport instructions.pdf“ je uputstvo za prevoz, ne tovarni list; čitač ga je prepoznao kao CUV (obrazac
-- K-505, 218 natpisa), a r12 ima šifru stanice 21132204 (Lyshchitsy, Belarus), pa 3.2.6 iz tog maila i dalje otvara posao (proveren UID 1060, suvo, 28.11.).
-- Stanje 28.11. (samo čitanje): dokument 11252 (CUV, UID 1060), tmpJobsPolje 25 (nijedno ručno), tmpJobsIstorija 2, bez teretnica i događaja.
-- Iste provere kao za 2001/1936: Izvor = 'Agent', posao još postoji, nijedno polje ručno, posle odvezivanja dokumenta ništa drugo nije vezano – inače ROLLBACK.
/*
DECLARE @J1795 int, @Dok1795 int;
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
    RAISERROR(N'Ispravka 3.2.6 NIJE urađena (ništa nije promenjeno): %s', 16, 1, @Razlog);
    RETURN;
END
DELETE p FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor WHERE p.JobID = @J1795;
DELETE i FROM planiranje.tmpJobsIstorija i JOIN planiranje.tmpJobs j ON j.ID = i.JobID AND j.Izvor = @Izvor WHERE i.JobID = @J1795;
DELETE FROM planiranje.tmpJobs WHERE ID = @J1795 AND Izvor = @Izvor;
SELECT 'POSLE' AS Stanje, COUNT(*) AS PoslaJos FROM planiranje.tmpJobs WHERE ID = @J1795;
SELECT 'POSLE' AS Stanje, ID, JobID, TipDokumenta, ImeFajla FROM planiranje.tmpDokument WHERE ID = @Dok1795;
*/

-- ------------------------------------------------------------------------------------------- 1933 (Povelyanovo → Prahovo, 24 kola)
UPDATE j SET Referenca = NULL, Izmenio = @Korisnik, Izmenjeno = SYSDATETIME(),
       Napomena = LEFT(N'Ispravka 3.2.6: r8 „Référer eur“ nije referenca (B) – NULL; ključ pošiljke kao u 3.2.6' + ISNULL(CHAR(13) + CHAR(10) + j.Napomena, ''), 2000)
FROM planiranje.tmpJobs j
WHERE j.ID = @J1933 AND j.Izvor = @Izvor AND j.Referenca = N'Référer eur'
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = j.ID AND p.TeretnicaID IS NULL AND p.Kolona = 'Referenca' AND p.RucnoIzmenjeno = 1);
UPDATE j SET KljucPosiljke = @Kljuc1933
FROM planiranje.tmpJobs j
WHERE j.ID = @J1933 AND j.Izvor = @Izvor AND j.KljucPosiljke = N'ref:REFEREREUR|1251|270' AND @Kljuc1933 NOT LIKE N'$%'
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = j.ID AND p.TeretnicaID IS NULL AND p.Kolona = 'KljucPosiljke' AND p.RucnoIzmenjeno = 1);
UPDATE planiranje.tmpDokument SET KljucPosiljke = @Kljuc1933 WHERE JobID = @J1933 AND Izvor = @Izvor AND KljucPosiljke = N'ref:REFEREREUR|1251|270' AND @Kljuc1933 NOT LIKE N'$%';
UPDATE p SET Vrednost = NULL
FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor
WHERE p.JobID = @J1933 AND p.TeretnicaID IS NULL AND p.Kolona = 'Referenca' AND p.RucnoIzmenjeno = 0 AND j.Referenca IS NULL;
UPDATE p SET Vrednost = @Kljuc1933
FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor
WHERE p.JobID = @J1933 AND p.TeretnicaID IS NULL AND p.Kolona = 'KljucPosiljke' AND p.RucnoIzmenjeno = 0 AND j.KljucPosiljke = @Kljuc1933;

-- ------------------------------------------------------------------------------------------- 1935 (Beograd ranž. → Debrecin, CUV 2 kola)
UPDATE j SET BrojKola2 = 2, Tara2 = 74.450, Bruto2 = 74.450, Izmenio = @Korisnik, Izmenjeno = SYSDATETIME(),
       Napomena = LEFT(N'Ispravka 3.2.6: CUV „Debrecen, 2 wagons“ – r18 ima 2 kola (37,200 + 37,250 t); „10“ je bilo iz opisa robe u r21. Tara i bruto 74,450 t.' + ISNULL(CHAR(13) + CHAR(10) + j.Napomena, ''), 2000)
FROM planiranje.tmpJobs j
WHERE j.ID = @J1935 AND j.Izvor = @Izvor AND j.BrojKola2 = 10 AND j.Tara2 IS NULL AND j.Bruto2 IS NULL AND ISNULL(j.Neto2, 0) = 0
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = j.ID AND p.TeretnicaID IS NULL AND p.Kolona IN ('BrojKola2', 'Tara2', 'Bruto2') AND p.RucnoIzmenjeno = 1);
UPDATE p SET Vrednost = '2', Rubrika = 'r18'
FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID AND j.Izvor = @Izvor
WHERE p.JobID = @J1935 AND p.TeretnicaID IS NULL AND p.Kolona = 'BrojKola2' AND p.RucnoIzmenjeno = 0 AND j.BrojKola2 = 2;
INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, RucnoIzmenjeno, Izmenjeno, Izvor, Izmenio)
SELECT j.ID, NULL, k.Kolona, '74.45', N'r25 74.450 kg (r18: 37.200 kg + 37.250 kg) – prazna kola', 'r25', @DokCuv1935, 90, 0, SYSDATETIME(), @Izvor, @Korisnik
FROM planiranje.tmpJobs j CROSS JOIN (SELECT 'Tara2' AS Kolona UNION ALL SELECT 'Bruto2') k
WHERE j.ID = @J1935 AND j.Izvor = @Izvor AND j.Tara2 = 74.450 AND j.Bruto2 = 74.450
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = j.ID AND p.TeretnicaID IS NULL AND p.Kolona = k.Kolona);

-- ------------------------------------------------------------------------------------------- stanje POSLE (unutar transakcije, pre COMMIT/ROLLBACK)
SELECT 'POSLE' AS Stanje, ID, Izvor, Referenca, KljucPosiljke, OtpravnaID, UputnaID, BrojKola1, BrojKola2, Neto2, Tara2, Bruto2, LEFT(Napomena, 80) AS Napomena
FROM planiranje.tmpJobs WHERE ID IN (@J1933, @J1935, @J1936, @J2001, @J1858) ORDER BY ID;
SELECT 'POSLE' AS Stanje, 'dokument' AS Vrsta, ID, JobID, TipDokumenta AS Info, ImeFajla AS Opis FROM planiranje.tmpDokument WHERE (ID IN (@DokCmr2001, @DokLoko) OR ID IN (SELECT ID FROM @Cmr) OR JobID = @J1933) AND Izvor = @Izvor
UNION ALL SELECT 'POSLE', 'dogadjaj', ID, JobID, Tip, LEFT(ISNULL(Recenica, ''), 80) FROM planiranje.tmpJobsDogadjaj WHERE (JobID IN (@J1936, @J2001) OR ID = @DogHer) AND Izvor = @Izvor
UNION ALL SELECT 'POSLE', 'polje', COUNT(*), JobID, '', '' FROM planiranje.tmpJobsPolje WHERE JobID IN (@J1936, @J2001) GROUP BY JobID
UNION ALL SELECT 'POSLE', 'istorija', COUNT(*), JobID, '', '' FROM planiranje.tmpJobsIstorija WHERE JobID IN (@J1936, @J2001) GROUP BY JobID
ORDER BY 2, 4, 3;
SELECT 'POSLE' AS Stanje, JobID, Kolona, Vrednost, Rubrika, RucnoIzmenjeno FROM planiranje.tmpJobsPolje WHERE (JobID = @J1935 AND Kolona IN ('BrojKola2', 'Tara2', 'Bruto2')) OR (JobID = @J1933 AND Kolona IN ('Referenca', 'KljucPosiljke')) ORDER BY JobID, Kolona;

COMMIT TRANSACTION;   -- za probu: ROLLBACK TRANSACTION
GO
