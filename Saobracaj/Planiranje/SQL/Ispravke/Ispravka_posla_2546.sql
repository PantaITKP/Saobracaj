-- Ispravka_posla_2546.sql – CimProvera, posao 2546 (voz br. 06 Zvornik Novi – Slatina RO, TCL; UID 1557 + 1726), 1.12.2026.
-- Šta radi:
--  * teretnica 2154: 25 kola redom iz CIT 23 (CIM ALRO 6.pdf, str. 2), RB 1–25, neto/tara po kolima, osovine 4, VRNP 2818
--    (agent je 25 kola iz Excela UID 1557 zamenio sa 14 kola iz OCR-a). Kola 21 = 33559305393-7 (CIT 23; u Excelu je 5397-7, ne prolazi kontrolnu cifru).
--  * posao 2546: 25 kola, neto 1.329,570 / tara 649,780 / bruto 1.979,350, dužina iz stavki, otpravna Zvornik Novi, uputna Slatina (RO),
--    pošiljalac 1669 (Nova Alumina d.o.o. Zvornik – odluka korisnika 1.12.), referenca „KP 42/26“ (r7). Platilac OSTAJE PRAZAN (r7: za ŽS deonicu „KP UIC 3212“ = greška dokumenta).
--  * OP_Stanice: dodaje Zvornik Novi (44 44590-8) i Slatina RO (53 12895-9) samo ako ih nema (po šifri ili nazivu).
--  * tmpSinonimi: PARTNER „NOVA ALUMINA“ → 1669.
--  * dužina po kolima: postojeća stavka istih kola → dbo.TeretnicaStavke (samo čitanje) → prosek iste serije (prvih 7 cifara) u ovom spisku.
-- Menja samo šemu planiranje. dbo i Partnerji se samo čitaju. Ništa se ne prebacuje u najavu.
-- Rezervna kopija planiranje.bkp_2546_* PRE transakcije. @Potvrdi = 0 proba (ROLLBACK), 1 = COMMIT.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;

DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
DECLARE @Ko nvarchar(50) = N'Ispravka 2546';
DECLARE @Job int = 2546, @Ter int = 2154, @DokCim int = 16355;

-- uslovi pre početka
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Job AND Izvor = 'Agent' AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND VrstaPosla = 'TRANZIT' AND Stanica1ID = 1623 AND Stanica3ID = 94)
BEGIN SELECT 'STOP: posao 2546 nije u očekivanom stanju (agent, TRANZIT Brasina gr. → Vršac gr., bez NajavaID)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = @Ter AND JobID = @Job)
BEGIN SELECT 'STOP: teretnica 2154 nije vezana za posao 2546' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE ID = @DokCim AND UID = 1726 AND ImeFajla = N'CIM ALRO 6.pdf')
BEGIN SELECT 'STOP: dokument 16355 nije CIM ALRO 6.pdf (UID 1726)' AS Greska; RETURN; END

-- rezervna kopija (van transakcije – ostaje i posle ROLLBACK-a)
IF OBJECT_ID('planiranje.bkp_2546_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_2546_tmpJobs FROM planiranje.tmpJobs WHERE ID = 2546;
IF OBJECT_ID('planiranje.bkp_2546_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_2546_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID = 2154;
IF OBJECT_ID('planiranje.bkp_2546_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_2546_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 2154;
IF OBJECT_ID('planiranje.bkp_2546_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_2546_tmpDokument FROM planiranje.tmpDokument WHERE Izvor = 'Agent' AND UID IN (1557, 1726);
SELECT 'rezervna kopija' AS Korak, (SELECT COUNT(*) FROM planiranje.bkp_2546_tmpJobs) Poslova, (SELECT COUNT(*) FROM planiranje.bkp_2546_tmpTeretnica) Teretnica,
       (SELECT COUNT(*) FROM planiranje.bkp_2546_tmpTeretnicaStavke) Stavki, (SELECT COUNT(*) FROM planiranje.bkp_2546_tmpDokument) Dokumenata;

IF OBJECT_ID('tempdb..#k') IS NOT NULL DROP TABLE #k;
CREATE TABLE #k (RB int PRIMARY KEY, BrojKola nvarchar(20) COLLATE DATABASE_DEFAULT NOT NULL, Neto decimal(18,3) NOT NULL, Tara decimal(18,3) NOT NULL,
                 Duzina decimal(18,3) NULL, Serija nvarchar(20) COLLATE DATABASE_DEFAULT NULL, DuzinaIzvor nvarchar(40) COLLATE DATABASE_DEFAULT NULL);
INSERT #k (RB, BrojKola, Neto, Tara) VALUES
(1, N'33559305398-6', 53.000, 26.850),
(2, N'83569322377-7', 53.245, 24.405),
(3, N'83569306820-6', 52.700, 26.750),
(4, N'83569306738-0', 53.400, 26.350),
(5, N'83569307283-6', 53.500, 24.000),
(6, N'83569307218-2', 53.300, 24.500),
(7, N'83569308439-3', 52.555, 24.695),
(8, N'83569323386-7', 53.270, 24.730),
(9, N'83569322470-0', 54.130, 25.170),
(10, N'83569321209-3', 54.075, 24.725),
(11, N'83569307048-3', 53.795, 24.705),
(12, N'83569305019-6', 54.130, 24.920),
(13, N'33559305368-9', 53.000, 26.850),
(14, N'33559305378-8', 52.400, 27.100),
(15, N'33559305399-4', 53.470, 26.430),
(16, N'33559305357-2', 53.480, 26.070),
(17, N'33559305395-2', 53.410, 26.290),
(18, N'33559305391-1', 52.400, 27.400),
(19, N'33559305356-4', 52.450, 27.100),
(20, N'33559305388-7', 53.000, 26.900),
(21, N'33559305393-7', 53.000, 26.800),
(22, N'33559305374-7', 52.900, 26.700),
(23, N'33559305361-4', 53.000, 26.500),
(24, N'33559305362-2', 52.960, 26.940),
(25, N'33559305396-0', 53.000, 26.900);

BEGIN TRANSACTION;

SELECT 'PRE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica3ID, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, PlatilacID, PosiljalacID1, PrimalacID1, Referenca FROM planiranje.tmpJobs WHERE ID = @Job;
SELECT 'PRE stavke' AS Stanje, RB, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, VRNP FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @Ter ORDER BY RB;

-- 1) stanice: Zvornik Novi (ŽRS 44 44590-8) i Slatina (CFR 53 12895-9)
DECLARE @Zv int = (SELECT TOP 1 ID FROM planiranje.OP_Stanice
                   WHERE REPLACE(REPLACE(ISNULL(Kod, ''), ' ', ''), '-', '') IN ('44445908', '4444590') OR REPLACE(REPLACE(ISNULL(UIC, ''), ' ', ''), '-', '') IN ('44445908', '4444590')
                      OR Naziv IN (N'Zvornik Novi', N'Novi Zvornik') ORDER BY ID);
DECLARE @Sl int = (SELECT TOP 1 ID FROM planiranje.OP_Stanice
                   WHERE REPLACE(REPLACE(ISNULL(Kod, ''), ' ', ''), '-', '') IN ('53128959', '5312895') OR REPLACE(REPLACE(ISNULL(UIC, ''), ' ', ''), '-', '') IN ('53128959', '5312895')
                      OR (Naziv = N'Slatina' AND (Drzava IN (N'RO', N'ROU', N'RUM', N'ROM', N'ROMANIA') OR REPLACE(ISNULL(Kod, ''), ' ', '') LIKE '53%')) ORDER BY ID);
DECLARE @DrzBA nvarchar(10) = ISNULL((SELECT TOP 1 Drzava FROM planiranje.OP_Stanice WHERE Drzava IS NOT NULL AND REPLACE(ISNULL(Kod, ''), ' ', '') LIKE '44%' GROUP BY Drzava ORDER BY COUNT(*) DESC), N'BIH');
DECLARE @DrzRO nvarchar(10) = ISNULL((SELECT TOP 1 Drzava FROM planiranje.OP_Stanice WHERE Drzava IS NOT NULL AND REPLACE(ISNULL(Kod, ''), ' ', '') LIKE '53%' GROUP BY Drzava ORDER BY COUNT(*) DESC), N'RO');
IF @Zv IS NULL
BEGIN
    INSERT planiranje.OP_Stanice (Naziv, Kod, Drzava, Granicna, Aktivna, Izvor, Kreirano, Kreirao) VALUES (N'Zvornik Novi', N'44 44590-8', @DrzBA, 0, 1, N'RUCNO', SYSDATETIME(), @Ko);
    SET @Zv = SCOPE_IDENTITY();
    SELECT 'OP_Stanice: dodata' AS Korak, @Zv AS ID, N'Zvornik Novi' AS Naziv, N'44 44590-8' AS Kod, @DrzBA AS Drzava;
END
IF @Sl IS NULL
BEGIN
    INSERT planiranje.OP_Stanice (Naziv, Kod, Drzava, Granicna, Aktivna, Izvor, Kreirano, Kreirao) VALUES (N'Slatina', N'53 12895-9', @DrzRO, 0, 1, N'RUCNO', SYSDATETIME(), @Ko);
    SET @Sl = SCOPE_IDENTITY();
    SELECT 'OP_Stanice: dodata' AS Korak, @Sl AS ID, N'Slatina' AS Naziv, N'53 12895-9' AS Kod, @DrzRO AS Drzava;
END
SELECT 'stanice' AS Korak, s.ID, s.Naziv, s.Kod, s.Drzava FROM planiranje.OP_Stanice s WHERE s.ID IN (@Zv, @Sl);

-- 2) dužina i serija po kolima
UPDATE k SET Duzina = s.Duzina, Serija = s.Serija, DuzinaIzvor = N'postojeća stavka'
FROM #k k CROSS APPLY (SELECT TOP 1 x.Duzina, x.Serija FROM planiranje.tmpTeretnicaStavke x
                       WHERE x.BrojTeretnice = @Ter AND REPLACE(REPLACE(x.BrojKola, ' ', ''), '-', '') = REPLACE(k.BrojKola, '-', '') AND x.Duzina > 0) s;
IF COL_LENGTH('dbo.TeretnicaStavke', 'BrojKola') IS NOT NULL AND COL_LENGTH('dbo.TeretnicaStavke', 'Duzina') IS NOT NULL
    EXEC sp_executesql N'UPDATE k SET Duzina = s.Duzina, DuzinaIzvor = N''dbo.TeretnicaStavke''
        FROM #k k CROSS APPLY (SELECT MAX(x.Duzina) AS Duzina FROM dbo.TeretnicaStavke x
                               WHERE REPLACE(REPLACE(x.BrojKola, '' '', ''''), ''-'', '''') = REPLACE(k.BrojKola, ''-'', '''') AND x.Duzina > 0) s
        WHERE k.Duzina IS NULL AND s.Duzina IS NOT NULL;';
UPDATE k SET Duzina = (SELECT AVG(k2.Duzina) FROM #k k2 WHERE LEFT(k2.BrojKola, 7) = LEFT(k.BrojKola, 7) AND k2.Duzina IS NOT NULL), DuzinaIzvor = N'prosek serije'
FROM #k k WHERE k.Duzina IS NULL;
UPDATE k SET Serija = ISNULL((SELECT TOP 1 x.Serija FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice = @Ter AND x.Serija IS NOT NULL GROUP BY x.Serija ORDER BY COUNT(*) DESC),
                             (SELECT SerijaKola1 FROM planiranje.tmpJobs WHERE ID = @Job))
FROM #k k WHERE k.Serija IS NULL;
SELECT 'nove stavke' AS Korak, RB, BrojKola, Neto, Tara, Duzina, Serija, DuzinaIzvor FROM #k ORDER BY RB;

-- 3) teretnica 2154: stavke iz CIT 23 (jedino brisanje u skripti – stare stavke ove teretnice; rezervna kopija bkp_2546_tmpTeretnicaStavke)
DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @Ter;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, RucKoc, VRNP, RID, Primedba, NamernaGreska, Popisana, DokumentID, Otpravna, Uputna, Izvozna, Uvozna, Dokument)
SELECT k.RB, @Ter, k.BrojKola, k.Serija, 4.00, k.Duzina, k.Tara, k.Neto, 0, 0, 0, 0, 0, N'2818', NULL, NULL, 0, 0, @DokCim, 1623, @Sl, @Zv, @Sl, N'18663'
FROM #k k ORDER BY k.RB;
UPDATE planiranje.tmpTeretnica SET StanicaOd = 1623, StanicaDo = 94, Napomena = N'CIM ALRO 6.pdf, str. 2 – CIT 23 (Ispravka 2546)', DokumentID = @DokCim, Verzija = Verzija + 1, Izmenjeno = SYSDATETIME() WHERE ID = @Ter;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Razlog, Napomena, Vreme)
VALUES (@Job, @Ter, 'SPISAK_KOLA', @Ko + N': stavke zamenjene – 25 kola redom iz CIT 23 (CIM ALRO 6.pdf str. 2), RB 1–25; bilo 14 kola iz OCR-a', SYSDATETIME());

-- Excel spisak iz UID 1557 pripada ovom poslu
UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @Job), TeretnicaID = ISNULL(TeretnicaID, @Ter)
WHERE Izvor = 'Agent' AND UID = 1557 AND ImeFajla = N'alro slatina iskaz 6.xlsx';

-- 4) posao 2546 (ručno menjana polja se ne diraju)
DECLARE @Duz decimal(18,2) = CASE WHEN EXISTS (SELECT 1 FROM #k WHERE Duzina IS NULL) THEN NULL ELSE (SELECT SUM(Duzina) FROM #k) END;
DECLARE @Old nvarchar(100);

SET @Old = (SELECT CAST(BrojKola1 AS nvarchar(100)) FROM planiranje.tmpJobs WHERE ID = @Job);
UPDATE planiranje.tmpJobs SET BrojKola1 = 25, Izmenjeno = SYSDATETIME() WHERE ID = @Job AND BrojKola1 = 14 AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @Job AND Kolona = 'BrojKola1' AND RucnoIzmenjeno = 1);
IF @@ROWCOUNT > 0 INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES (@Job, 'BrojKola1', @Old, '25', 'SPISAK_KOLA', @Ko + N': CIT 23 i Excel – 25 kola (r21 „25 / VAGONA“)', SYSDATETIME());

SET @Old = (SELECT CAST(Tara1 AS nvarchar(100)) FROM planiranje.tmpJobs WHERE ID = @Job);
UPDATE planiranje.tmpJobs SET Tara1 = 649.780, Izmenjeno = SYSDATETIME() WHERE ID = @Job AND Tara1 = 359.185 AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @Job AND Kolona = 'Tara1' AND RucnoIzmenjeno = 1);
IF @@ROWCOUNT > 0 INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES (@Job, 'Tara1', @Old, '649.780', 'SPISAK_KOLA', @Ko + N': zbir tare CIT 23 (25 kola)', SYSDATETIME());

UPDATE planiranje.tmpJobs SET Bruto1 = 1979.350, Izmenjeno = SYSDATETIME() WHERE ID = @Job AND Bruto1 IS NULL AND Neto1 = 1329.570 AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @Job AND Kolona = 'Bruto1' AND RucnoIzmenjeno = 1);
IF @@ROWCOUNT > 0 INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES (@Job, 'Bruto1', NULL, '1979.350', 'SPISAK_KOLA', @Ko + N': bruto CIT 23 = neto 1.329,570 + tara 649,780', SYSDATETIME());

SET @Old = (SELECT CAST(Duzina1 AS nvarchar(100)) FROM planiranje.tmpJobs WHERE ID = @Job);
UPDATE planiranje.tmpJobs SET Duzina1 = @Duz, Izmenjeno = SYSDATETIME() WHERE ID = @Job AND (Duzina1 = 208.10 OR Duzina1 IS NULL) AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @Job AND Kolona = 'Duzina1' AND RucnoIzmenjeno = 1);
IF @@ROWCOUNT > 0 INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES (@Job, 'Duzina1', @Old, CAST(@Duz AS nvarchar(100)), 'SPISAK_KOLA', @Ko + N': zbir dužina 25 kola (bilo 14 kola)', SYSDATETIME());

UPDATE planiranje.tmpJobs SET OtpravnaID = @Zv, Izmenjeno = SYSDATETIME() WHERE ID = @Job AND OtpravnaID IS NULL AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @Job AND Kolona = 'OtpravnaID' AND RucnoIzmenjeno = 1);
IF @@ROWCOUNT > 0 INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES (@Job, 'OtpravnaID', NULL, CAST(@Zv AS nvarchar(100)), 'NOVA_VERZIJA_CIM', @Ko + N': Zvornik Novi (r13, r17 44 44590-8, r57, CIT 23)', SYSDATETIME());

UPDATE planiranje.tmpJobs SET UputnaID = @Sl, Izmenjeno = SYSDATETIME() WHERE ID = @Job AND UputnaID IS NULL AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @Job AND Kolona = 'UputnaID' AND RucnoIzmenjeno = 1);
IF @@ROWCOUNT > 0 INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES (@Job, 'UputnaID', NULL, CAST(@Sl AS nvarchar(100)), 'NOVA_VERZIJA_CIM', @Ko + N': Slatina RO (r10, r12 53 12895-9, CIT 23)', SYSDATETIME());

UPDATE planiranje.tmpJobs SET PosiljalacID1 = 1669, Izmenjeno = SYSDATETIME() WHERE ID = @Job AND PosiljalacID1 IS NULL AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @Job AND Kolona = 'PosiljalacID1' AND RucnoIzmenjeno = 1);
IF @@ROWCOUNT > 0 INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES (@Job, 'PosiljalacID1', NULL, '1669', 'NOVA_VERZIJA_CIM', @Ko + N': Nova Alumina d.o.o. Zvornik = 1669 (odluka korisnika 1.12.)', SYSDATETIME());

UPDATE planiranje.tmpJobs SET Referenca = N'KP 42/26', Izmenjeno = SYSDATETIME() WHERE ID = @Job AND Referenca IS NULL AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @Job AND Kolona = 'Referenca' AND RucnoIzmenjeno = 1);
IF @@ROWCOUNT > 0 INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES (@Job, 'Referenca', NULL, 'KP 42/26', 'NOVA_VERZIJA_CIM', @Ko + N': r7 „CIM 6: ŽRS 89/26, KP 42/26, DBC RO 26/26“ – naš broj pošiljke', SYSDATETIME());

-- 5) sinonim partnera (odluka korisnika 1.12.): „Nova Alumina d.o.o. Zvornik“ → 1669
UPDATE planiranje.tmpSinonimi SET CiljniID = 1669, Izvor = N'odluka 01.12.2026 (Nova Alumina d.o.o. Zvornik → 1669)' WHERE Tip = 'PARTNER' AND TekstNormalizovan = N'NOVA ALUMINA';
IF @@ROWCOUNT = 0 INSERT planiranje.tmpSinonimi (Tip, TekstNormalizovan, CiljniID, Izvor) VALUES ('PARTNER', N'NOVA ALUMINA', 1669, N'odluka 01.12.2026 (Nova Alumina d.o.o. Zvornik → 1669)');

SELECT 'POSLE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica3ID, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, PlatilacID, PosiljalacID1, PrimalacID1, Referenca FROM planiranje.tmpJobs WHERE ID = @Job;
SELECT 'POSLE stavke' AS Stanje, COUNT(*) Stavki, MIN(RB) RbOd, MAX(RB) RbDo, SUM(Tara) Tara, SUM(Neto) Neto, SUM(Duzina) Duzina FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @Ter;

-- provera
DECLARE @Greske TABLE (Uslov nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Job AND BrojKola1 = 25 AND Neto1 = 1329.570 AND Tara1 = 649.780 AND Bruto1 = 1979.350 AND ABS(Bruto1 - Neto1 - Tara1) < 0.001) INSERT @Greske VALUES (N'2546: 25 kola, 1.329,570 / 649,780 / 1.979,350');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Job AND OtpravnaID = @Zv AND UputnaID = @Sl AND Stanica1ID = 1623 AND Stanica3ID = 94 AND VrstaPosla = 'TRANZIT') INSERT @Greske VALUES (N'2546: Zvornik Novi → Slatina, Brasina gr. → Vršac gr.');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Job AND PosiljalacID1 = 1669 AND Referenca = N'KP 42/26' AND PlatilacID IS NULL) INSERT @Greske VALUES (N'2546: pošiljalac 1669, referenca KP 42/26, platilac prazan');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @Ter) <> 25 INSERT @Greske VALUES (N'teretnica 2154: 25 stavki');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @Ter HAVING MIN(RB) <> 1 OR MAX(RB) <> COUNT(*) OR COUNT(DISTINCT RB) <> COUNT(*)) INSERT @Greske VALUES (N'teretnica 2154: RB 1…25');
IF ISNULL(ABS((SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @Ter) - 649.780), 1) > 0.001 OR ISNULL(ABS((SELECT SUM(Neto) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @Ter) - 1329.570), 1) > 0.001 INSERT @Greske VALUES (N'teretnica 2154: zbir tare 649,780 i neta 1.329,570');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @Ter AND RB = 1 AND BrojKola = N'33559305398-6')
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @Ter AND RB = 21 AND BrojKola = N'33559305393-7') INSERT @Greske VALUES (N'teretnica 2154: redosled (RB 1 = 33559305398-6, RB 21 = 33559305393-7)');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Job AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL)) INSERT @Greske VALUES (N'posao sa NajavaID');

IF EXISTS (SELECT 1 FROM @Greske)
BEGIN
    SELECT 'PROVERA PALA – ROLLBACK' AS Ishod, Uslov FROM @Greske;
    ROLLBACK TRANSACTION;
END
ELSE IF @Potvrdi = 1 BEGIN COMMIT TRANSACTION; SELECT 'COMMIT' AS Ishod; END
ELSE BEGIN ROLLBACK TRANSACTION; SELECT 'PROBA – ROLLBACK (provera prošla; za upis @Potvrdi = 1)' AS Ishod; END

DROP TABLE #k;
