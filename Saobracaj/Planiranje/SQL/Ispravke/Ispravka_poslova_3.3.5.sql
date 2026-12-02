-- Ispravka_poslova_3.3.5.sql – CimProvera 3.3.5 (PROMPT_v3.3.5 deo H): greške iz rada 2.12.2026.
--  H1 1730 / 3211 (voz 280, Eurolog, Stara Pazova → Portogruaro): CIT 23 natovarenog voza od 2.12. 08:47 (UID 1856) je upisan kao grupa 2 STAROG posla 1730
--        (280F od 25.11., UID 904/1198) – pravilo „samo CIT 23“ važi samo za prazna kola. Grupa 2 posla 1730 se vraća na stanje pre 08:47 (iz tmpJobsIstorija:
--        BrojKola2, Tara2, Neto2, Bruto2, Duzina2, SerijaKola2 su bili NULL); događaj maila 1856 prelazi na 3211. Teretnica 3076 (CIT 23, 27 kola) je već na 3211
--        (12:29), OCR spisak 3078 (26 kola) je već zamenjen (Zamenjena = 1) – proverava se. 3211: platilac EurologSystem (1857), Referenca „280F“.
--  H2 1731 / teretnica 3079 (26G742, Bunge Granolis, Subotica → Carmagnola): teretnica bez posla (Odjava + CIT 23) se vezuje kao grupa 2 posla 1731 (CIM 26G742,
--        UID 1925); mase grupe 2 sa spiska: 27 kola, tara 553,240 / neto 1.686,700 / bruto 2.239,940 (= „Ukupno“ na Odjavi 087 i zbir stavki); stanice teretnice
--        Subotica (328) → Subotica gr. (329). Tara stavki 3079 nije brisana (zbir 553,24 – istorija 15:57 menja samo VRNP i RB) – ništa se ne vraća.
--  H3 teretnica 1797 (posao 1933): „ZAHTEV ZA OM BROJ ID 1741“ (UID 1853, 2.12. 08:37) je obrisao taru 12 stavki – vraća se iz tmpJobsIstorija (StaraVrednost).
--        Teretnica 2433 (posao 2610): ZAHTEV ZA OM 1758 je dopisao samo RID 1005 (tara nije menjana) – ništa se ne vraća.
--  (H4 2296 – posebna skripta Razdvajanje_2296_3.3.5.sql, NE pokreće se bez potvrde korisnika.)
-- Ručno menjana polja i poslovi sa NajavaID se ne diraju (granica 5). Rezervna kopija planiranje.bkp_335_* PRE transakcije; @Potvrdi = 0 proba (ROLLBACK), 1 = COMMIT.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;

-- (SET opcije u posebnom batch-u: ceo sledeći batch se prevodi pre izvršavanja)
GO
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
DECLARE @Ko nvarchar(50) = N'Ispravka 3.3.5';

DECLARE @Poslovi TABLE (ID int PRIMARY KEY);
INSERT @Poslovi VALUES (1730),(3211),(1731),(1933);

-- granica 5: posao sa NajavaID, ručno menjanim poljima ili tuđi posao se ne dira
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL OR j.Izvor <> 'Agent')
BEGIN
    SELECT 'STOP: posao sa NajavaID ili koji nije agentov' AS Greska, j.ID FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL OR j.Izvor <> 'Agent';
    RETURN;
END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi) AND RucnoIzmenjeno = 1)
BEGIN
    SELECT 'STOP: posao ima ručno menjana polja – ispravku uskladiti' AS Greska, JobID, Kolona FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi) AND RucnoIzmenjeno = 1;
    RETURN;
END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3079 AND JobID IS NOT NULL AND JobID <> 1731)
BEGIN
    SELECT 'STOP: teretnica 3079 je u međuvremenu vezana za drugi posao' AS Greska, ID, JobID FROM planiranje.tmpTeretnica WHERE ID = 3079;
    RETURN;
END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3076 AND JobID IS NOT NULL AND JobID NOT IN (1730, 3211))
BEGIN
    SELECT 'STOP: teretnica 3076 je u međuvremenu vezana za drugi posao' AS Greska, ID, JobID FROM planiranje.tmpTeretnica WHERE ID = 3076;
    RETURN;
END
-- 1730: grupa 2 se vraća samo ako je pre 02.12. 08:47 bila prazna (istorija: BrojKola2, Tara2, Neto2, Bruto2, Duzina2, SerijaKola2 iz NULL)
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija h WHERE h.JobID = 1730 AND h.Kolona IN ('BrojKola2','Tara2','Neto2','Bruto2','Duzina2','SerijaKola2')
           AND h.Vreme >= '2026-12-02T08:46:00' AND h.Vreme < '2026-12-02T08:48:00' AND h.StaraVrednost IS NOT NULL)
BEGIN
    SELECT 'STOP: grupa 2 posla 1730 pre 08:47 nije bila prazna – ispravku uskladiti' AS Greska;
    RETURN;
END

-- rezervna kopija (van transakcije – ostaje i posle ROLLBACK-a)
IF OBJECT_ID('planiranje.bkp_335_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_335_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_335_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_335_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi) OR TeretnicaID IN (1797, 3079);
IF OBJECT_ID('planiranje.bkp_335_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_335_tmpTeretnica FROM planiranje.tmpTeretnica WHERE JobID IN (SELECT ID FROM @Poslovi) OR ID IN (3076, 3078, 3079, 1797, 2433);
IF OBJECT_ID('planiranje.bkp_335_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_335_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (SELECT ID FROM planiranje.bkp_335_tmpTeretnica);
IF OBJECT_ID('planiranje.bkp_335_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_335_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (SELECT ID FROM @Poslovi) OR TeretnicaID IN (3076, 3078, 3079, 1797, 2433);
IF OBJECT_ID('planiranje.bkp_335_tmpJobsDogadjaj') IS NULL SELECT * INTO planiranje.bkp_335_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (SELECT ID FROM @Poslovi) OR DokumentID IN (SELECT ID FROM planiranje.tmpDokument WHERE TeretnicaID IN (3076, 3079));
SELECT 'rezervna kopija' AS Korak, (SELECT COUNT(*) FROM planiranje.bkp_335_tmpJobs) Poslova, (SELECT COUNT(*) FROM planiranje.bkp_335_tmpJobsPolje) Polja,
       (SELECT COUNT(*) FROM planiranje.bkp_335_tmpTeretnica) Teretnica, (SELECT COUNT(*) FROM planiranje.bkp_335_tmpTeretnicaStavke) Stavki,
       (SELECT COUNT(*) FROM planiranje.bkp_335_tmpDokument) Dokumenata, (SELECT COUNT(*) FROM planiranje.bkp_335_tmpJobsDogadjaj) Dogadjaja;

BEGIN TRANSACTION;

SELECT 'PRE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2, BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, SerijaKola2, PlatilacID, Referenca
FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;
SELECT 'PRE teretnice' AS Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki,
       (SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Tara, (SELECT SUM(s.Neto) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Neto
FROM planiranje.tmpTeretnica t WHERE t.ID IN (3076, 3078, 3079, 1797, 2433) ORDER BY t.ID;

-- ------------------------------------------------------------------------------------------- H1 – 1730: grupa 2 na stanje pre 2.12. 08:47 (vrednosti iz istorije: sve su bile NULL)
UPDATE planiranje.tmpJobs SET BrojKola2 = NULL, Tara2 = NULL, Neto2 = NULL, Bruto2 = NULL, Duzina2 = NULL, SerijaKola2 = NULL, Izmenio = @Ko, Izmenjeno = SYSDATETIME() WHERE ID = 1730 AND Izvor = 'Agent';
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 1730 AND TeretnicaID IS NULL AND RucnoIzmenjeno = 0 AND DokumentID = 20761 AND Kolona IN ('BrojKola2','Tara2','Neto2','Bruto2','Duzina2','SerijaKola2');
INSERT planiranje.tmpJobsIstorija (JobID, Razlog, Napomena, Vreme) VALUES (1730, 'SPISAK_KOLA', @Ko + N': grupa 2 vraćena na stanje pre 02.12. 08:47 – CIT 23 natovarenog voza 280 od 02.12. (UID 1856) pripada poslu 3211 (CIM 280F istog voza), ne starom poslu 280F od 25.11. (samo CIT 23 važi samo za prazna kola; šatl – drugi obrt)', SYSDATETIME());
-- događaj maila 1856 (BROJ_VOZA 280) prelazi na posao 3211
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 3211 WHERE JobID = 1730 AND DokumentID IN (SELECT ID FROM planiranje.tmpDokument WHERE Izvor = 'Agent' AND UID = 1856);
UPDATE planiranje.tmpDokument SET JobID = 3211 WHERE Izvor = 'Agent' AND UID = 1856 AND (JobID IS NULL OR JobID = 1730);
-- 3211: jedna aktivna teretnica (3076, CIT 23 Excel, 27 kola), OCR spisak 3078 zamenjen; platilac i referenca
UPDATE planiranje.tmpTeretnica SET JobID = 3211, Grupa = 2 WHERE ID = 3076;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 3076 WHERE ID = 3078 AND ISNULL(Zamenjena, 0) = 0;
UPDATE planiranje.tmpJobs SET PlatilacID = 1857, Izmenio = @Ko, Izmenjeno = SYSDATETIME() WHERE ID = 3211 AND Izvor = 'Agent' AND PlatilacID IS NULL;
UPDATE planiranje.tmpJobs SET Referenca = N'280F', Izmenio = @Ko, Izmenjeno = SYSDATETIME() WHERE ID = 3211 AND Izvor = 'Agent' AND Referenca = N'280 F';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES
    (3211, 'PlatilacID', NULL, N'1857', 'NOVA_VERZIJA_CIM', @Ko + N': r7 „Frachtzahler auf KP, GPR, SŽ-TP ist EurologSystem doo Beograd“ (API) – platilac EurologSystem; „in care of ENSIGNE doo“ nije platilac', SYSDATETIME()),
    (3211, 'Referenca', N'280 F', N'280F', 'NOVA_VERZIJA_CIM', @Ko + N': referenca normalizovana (isti voz 280F)', SYSDATETIME());

-- ------------------------------------------------------------------------------------------- H2 – 1731 / teretnica 3079 (26G742) kao grupa 2
UPDATE planiranje.tmpTeretnica SET JobID = 1731, Grupa = 2, StanicaOd = ISNULL(StanicaOd, 328), StanicaDo = ISNULL(StanicaDo, 329), Izmenjeno = SYSDATETIME() WHERE ID = 3079;
UPDATE planiranje.tmpDokument SET JobID = 1731 WHERE TeretnicaID = 3079 AND JobID IS NULL AND Izvor = 'Agent';
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 1731 WHERE JobID IS NULL AND DokumentID IN (SELECT ID FROM planiranje.tmpDokument WHERE TeretnicaID = 3079 AND Izvor = 'Agent');
UPDATE planiranje.tmpJobs SET BrojKola2 = 27, Tara2 = 553.240, Neto2 = 1686.700, Bruto2 = 2239.940, StanjeGrupe2 = 'STIGLA', Izmenio = @Ko, Izmenjeno = SYSDATETIME()
WHERE ID = 1731 AND Izvor = 'Agent' AND Tara2 IS NULL AND Neto2 IS NULL AND Bruto2 IS NULL;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES
    (1731, 3079, 'JobID', NULL, N'1731', 'SPISAK_KOLA', @Ko + N': spisak voza 26G742 (Odjava natovarenih vagona + CIT 23, 27 kola) vezan kao grupa 2 posla 1731 (CIM 26G742, UID 1925)', SYSDATETIME()),
    (1731, NULL, 'Tara2', NULL, N'553.24', 'SPISAK_KOLA', @Ko + N': mase grupe 2 sa spiska (CIT 23 merodavan): 27 kola, 553,240 / 1.686,700 / 2.239,940 (Ukupno na Odjavi)', SYSDATETIME());

-- ------------------------------------------------------------------------------------------- H3 – teretnica 1797: tara stavki pre „ZAHTEV ZA OM“ (istorija 02.12. 08:37)
UPDATE s SET s.Tara = CAST(h.StaraVrednost AS decimal(18,3))
FROM planiranje.tmpTeretnicaStavke s
JOIN planiranje.tmpJobsIstorija h ON h.TeretnicaID = 1797 AND h.Kolona = 'Tara' AND h.Napomena = s.BrojKola AND h.NovaVrednost = '0' AND h.StaraVrednost IS NOT NULL
     AND h.Vreme >= '2026-12-02T08:36:00' AND h.Vreme < '2026-12-02T08:39:00'
WHERE s.BrojTeretnice = 1797 AND ISNULL(s.Tara, 0) = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Razlog, Napomena, Vreme) VALUES (1933, 1797, 'SPISAK_KOLA', @Ko + N': tara 12 stavki vraćena iz istorije – „ZAHTEV ZA OM BROJ ID 1741“ (UID 1853) nije nova verzija teretnice, samo dopuna (RID 1005 ostaje)', SYSDATETIME());

-- ------------------------------------------------------------------------------------------- POSLE i provera uslova
SELECT 'POSLE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2, BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, SerijaKola2, PlatilacID, Referenca
FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;
SELECT 'POSLE teretnice' AS Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki,
       (SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Tara, (SELECT SUM(s.Neto) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Neto
FROM planiranje.tmpTeretnica t WHERE t.ID IN (3076, 3078, 3079, 1797, 2433) ORDER BY t.ID;

DECLARE @Greske TABLE (Uslov nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1730 AND BrojKola2 IS NULL AND Tara2 IS NULL AND Neto2 IS NULL AND Bruto2 IS NULL AND Duzina2 IS NULL) INSERT @Greske VALUES (N'1730: grupa 2 nije vraćena');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3211 AND PlatilacID = 1857 AND Referenca = N'280F' AND BrojKola2 = 27 AND Tara2 = 544.435 AND Neto2 = 1840.450 AND Bruto2 = 2384.885) INSERT @Greske VALUES (N'3211: platilac, referenca, mase grupe 2');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3076) <> 27 OR (SELECT JobID FROM planiranje.tmpTeretnica WHERE ID = 3076) <> 3211 INSERT @Greske VALUES (N'3076: 27 stavki, posao 3211');
-- (provere ispod nisu u modelu suve provere – zbir tare, aktivne teretnice i grupa; rade u probi u bazi)
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3211 AND ISNULL(Zamenjena, 0) = 0) <> 1 INSERT INTO @Greske VALUES (N'3211: tačno jedna aktivna teretnica');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3076 AND JobID = 3211 AND Grupa = 2 AND ISNULL(Zamenjena, 0) = 0) INSERT INTO @Greske VALUES (N'3076: aktivna teretnica grupe 2 posla 3211');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1731 AND BrojKola2 = 27 AND Tara2 = 553.240 AND Neto2 = 1686.700 AND Bruto2 = 2239.940 AND StanjeGrupe2 = 'STIGLA') INSERT @Greske VALUES (N'1731: mase grupe 2');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3079) <> 27 OR (SELECT JobID FROM planiranje.tmpTeretnica WHERE ID = 3079) <> 1731 INSERT @Greske VALUES (N'3079: 27 stavki, posao 1731');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1797) <> 12 OR (SELECT JobID FROM planiranje.tmpTeretnica WHERE ID = 1797) <> 1933 INSERT @Greske VALUES (N'1797: 12 stavki, posao 1933');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3079 AND JobID = 1731 AND Grupa = 2) INSERT INTO @Greske VALUES (N'3079: grupa 2 posla 1731');
IF ABS(ISNULL((SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3079), 0) - 553.240) > 0.01 INSERT INTO @Greske VALUES (N'3079: tara 553,24');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1797 AND ISNULL(Tara, 0) = 0) INSERT INTO @Greske VALUES (N'1797: tara stavki nije vraćena');
IF ABS(ISNULL((SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1797), 0) - 420.550) > 0.01 INSERT INTO @Greske VALUES (N'1797: zbir tare 420,55');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL)) INSERT INTO @Greske VALUES (N'posao sa NajavaID je menjan');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice IN (3076, 3079, 1797) GROUP BY s.BrojTeretnice HAVING MIN(s.RB) <> 1 OR MAX(s.RB) <> COUNT(*) OR COUNT(DISTINCT s.RB) <> COUNT(*)) INSERT INTO @Greske VALUES (N'RB nije 1…N');

IF EXISTS (SELECT 1 FROM @Greske)
BEGIN
    SELECT 'PROVERA PALA – ROLLBACK' AS Ishod, Uslov FROM @Greske;
    ROLLBACK TRANSACTION;
END
ELSE IF @Potvrdi = 1 BEGIN COMMIT TRANSACTION; SELECT 'COMMIT' AS Ishod; END
ELSE BEGIN ROLLBACK TRANSACTION; SELECT 'PROBA – ROLLBACK (provera prošla; za upis @Potvrdi = 1)' AS Ishod; END
