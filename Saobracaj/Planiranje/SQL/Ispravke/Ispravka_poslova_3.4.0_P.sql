-- Ispravka 3.4.0, odeljak P (ispravke uočene u radu 16.12.; provera Claude-a na originalima 16.12. 16:30). Menja samo šemu planiranje.
-- P1  (UID 3876, R-L499): teretnica 4918 (CIT23 009NISBAR26, odlazak iz Niša 11.12.) i njena 3 dokumenta vraćaju se sa 6705 na 4934 – dolazak 009BARNIS26 16.12.
--      je početak sledećeg obrta (1.12. 12:50, #11). Kolone tmpJobs nisu bile menjane premeštanjem (istorija 118629) – ne vraćaju se.
-- P2  (UID 3882/3942, R-L500/R-L501): VDD.pdf (42940) nije spisak kola – TipDokumenta JCI, bez teretnice (stavke 6622 su iz vykaz-a 42936, ne diraju se);
--      prateći dokumenti (OSTALO/T1/JCI) maila sa tačno jednim poslom dobijaju JobID tog posla – isto pravilo kao kod 3.4.0 (PriloziPosiljkeUPosao), za celu bazu.
-- P3  (UID 3906, 3763, R-L502): CIT 7 „285.1E-KP“ (42954) → posao 3471: uputna i Stanica2 Vrbas (88) → Odžaci (233, 72 25003-5); CIT 7 „281.1E-HŽC“ (42953)
--      i raniji „281.1E-KP“ (40113) → posao 4835 (polja 4835 je korisnik već ručno ispravio 16.12. 13:43 – ne diraju se). 6714/6715 se ne spajaju.
--      Najava Grampet (UID 3880, Polesella – Sremska Mitrovica, prijem na Šidu 20.12. u 23:00) → događaj ETA za 6714 i ETA1 (samo jer je prazno).
-- P3a (UID 3900/3937/3947): posao 6713 iz najave HŽ (Rimski Šančevi → Portogruaro Caorle 1001, 17.12. 08:00, 28 kola) je isti voz 296 kao 6315
--      (KP najava 261807 „voz 296“ = „Dokumentacija za predaju ID 1807“ posla 6315; Portogruaro Caorle 960 i 1001 su ista stanica) → 6713 PRIPOJEN poslu 6315.
-- F0.5: svaki pogođen posao dobija Izmenio = 'Ispravka 3.4.0' i red u tmpJobsIstorija (razlog IZRACUNATO – CHECK još nema ISPRAVKA, vidi OP_933 predlog).
-- Rezervne kopije: planiranje.bkp_340_P_tmpJobs, bkp_340_P_tmpTeretnica, bkp_340_P_tmpDokument.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.4.0';

-- dokumenti klase P2 (prateći dokumenti maila sa jednim poslom)
IF OBJECT_ID('tempdb..#p2') IS NOT NULL DROP TABLE #p2;
;WITH m AS (SELECT UID, Sanduce, COUNT(DISTINCT JobID) nj, MIN(JobID) j FROM planiranje.tmpDokument WHERE Izvor = 'Agent' AND JobID IS NOT NULL GROUP BY UID, Sanduce)
SELECT d.ID, m.j AS JobID INTO #p2 FROM planiranje.tmpDokument d JOIN m ON m.UID = d.UID AND m.Sanduce = d.Sanduce AND m.nj = 1
WHERE d.Izvor = 'Agent' AND d.JobID IS NULL AND d.TipDokumenta IN ('OSTALO', 'T1', 'JCI') AND d.ID <> 42940;

IF OBJECT_ID('planiranje.bkp_340_P_tmpJobs') IS NULL
    SELECT j.* INTO planiranje.bkp_340_P_tmpJobs FROM planiranje.tmpJobs j WHERE j.ID IN (4934, 6705, 3471, 4835, 6714, 6713, 6315, 6712) OR j.ID IN (SELECT JobID FROM #p2);
IF OBJECT_ID('planiranje.bkp_340_P_tmpTeretnica') IS NULL
    SELECT t.* INTO planiranje.bkp_340_P_tmpTeretnica FROM planiranje.tmpTeretnica t WHERE t.ID IN (4918, 6622);
IF OBJECT_ID('planiranje.bkp_340_P_tmpDokument') IS NULL
    SELECT d.* INTO planiranje.bkp_340_P_tmpDokument FROM planiranje.tmpDokument d WHERE d.ID IN (32353, 33224, 33225, 42940, 42953, 42954, 40113) OR d.JobID = 6713 OR d.ID IN (SELECT ID FROM #p2);

SELECT N'PRE' Stanje, ID, JobID, Grupa FROM planiranje.tmpTeretnica WHERE ID = 4918;
SELECT N'PRE' Stanje, ID, JobID, TeretnicaID, TipDokumenta, ImeFajla FROM planiranje.tmpDokument WHERE ID IN (32353, 33224, 33225, 42940, 42953, 42954, 40113);
SELECT N'PRE' Stanje, ID, UputnaID, Stanica2ID, ETA1, ETA2, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, Izmenio FROM planiranje.tmpJobs WHERE ID IN (3471, 6713, 6714, 6315);
SELECT N'PRE P2 klasa' Stanje, COUNT(*) Dokumenata, COUNT(DISTINCT JobID) Poslova FROM #p2;

BEGIN TRANSACTION;
DECLARE @n1 int, @n2 int, @n3 int, @n4 int, @n5 int, @n6 int, @n7 int, @n8 int, @n9 int;

-- P1
UPDATE planiranje.tmpTeretnica SET JobID = 4934 WHERE ID = 4918 AND JobID = 6705 AND Grupa = 2;
SET @n1 = @@ROWCOUNT;
UPDATE planiranje.tmpDokument SET JobID = 4934, PutanjaFajla = REPLACE(PutanjaFajla, N'\Agent CIM\6705\', N'\Agent CIM\4934\')
WHERE ID IN (32353, 33224, 33225) AND JobID = 6705 AND TeretnicaID = 4918;
SET @n2 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (4934, 4918, N'JobID', N'6705', N'4934', 32353, 'IZRACUNATO', @V + N' (P1): teretnica 4918 vraćena sa posla 6705 – dolazak 009BARNIS26 16.12. posle odlaska 009NISBAR26 11.12. je sledeći obrt (#11)', SYSDATETIME(), 'Agent'),
       (6705, 4918, N'JobID', N'6705', N'4934', 32353, 'IZRACUNATO', @V + N' (P1): teretnica 4918 (odlazak 11.12., ranijeg obrta) vraćena na posao 4934; 6705 čeka svoj odlazak', SYSDATETIME(), 'Agent');

-- P2
UPDATE planiranje.tmpDokument SET TipDokumenta = 'JCI', TeretnicaID = NULL WHERE ID = 42940 AND JobID = 6712 AND TeretnicaID = 6622 AND TipDokumenta = 'SPISAK_KOLA'
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s WHERE s.DokumentID = 42940) AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica t WHERE t.DokumentID = 42940);
SET @n3 = @@ROWCOUNT;
UPDATE d SET JobID = p.JobID FROM planiranje.tmpDokument d JOIN #p2 p ON p.ID = d.ID WHERE d.JobID IS NULL;
SET @n4 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT p.JobID, NULL, NULL, NULL, NULL, NULL, 'IZRACUNATO', LEFT(@V + N' (P2): ' + CAST(COUNT(*) AS nvarchar(10)) + N' pratećih dokumenata maila (faktura, carinski, T1 …) vezano za posao – pravilo 3.4.0 (jedini posao maila)', 400), SYSDATETIME(), 'Agent'
FROM #p2 p GROUP BY p.JobID;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (6712, 6622, N'TipDokumenta', N'SPISAK_KOLA', N'JCI', 42940, 'IZRACUNATO', @V + N' (P2): VDD.pdf je izvozni prateći dokument (vývozní doprovodný doklad), nije spisak kola', SYSDATETIME(), 'Agent');

-- P3
UPDATE planiranje.tmpDokument SET JobID = 3471, PutanjaFajla = N'\\192.168.1.6\ai\Agent CIM\3471\285.1E-KP-12-26-CIT7.1.pdf' WHERE ID = 42954 AND JobID IS NULL AND TipDokumenta = 'CIT7';
SET @n5 = @@ROWCOUNT;
UPDATE planiranje.tmpDokument SET JobID = 4835, PutanjaFajla = N'\\192.168.1.6\ai\Agent CIM\4835\281.1E-HZC-12-26-CIT7.2.pdf' WHERE ID = 42953 AND JobID IS NULL AND TipDokumenta = 'CIT7';
SET @n6 = @@ROWCOUNT;
UPDATE planiranje.tmpDokument SET JobID = 4835 WHERE ID = 40113 AND JobID IS NULL AND TipDokumenta = 'CIT7';
SET @n6 = @n6 + @@ROWCOUNT;
UPDATE planiranje.tmpJobs SET UputnaID = 233, Stanica2ID = 233 WHERE ID = 3471 AND UputnaID = 88 AND Stanica2ID = 88
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = 3471 AND p.TeretnicaID IS NULL AND p.RucnoIzmenjeno = 1 AND p.Kolona IN ('UputnaID', 'Stanica2ID'));
SET @n7 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (3471, NULL, N'UputnaID', N'88', N'233', 42954, 'CIT7', @V + N' (P3): CIT 7 285.1E-KP (UID 3906) – novo mesto isporuke Odžaci 72 25003-5 (Box 10/12)', SYSDATETIME(), 'Agent'),
       (3471, NULL, N'Stanica2ID', N'88', N'233', 42954, 'CIT7', @V + N' (P3): CIT 7 285.1E-KP – Stanica2 dolaska CUV = nova uputna Odžaci', SYSDATETIME(), 'Agent'),
       (4835, NULL, NULL, NULL, NULL, 42953, 'CIT7', @V + N' (P3): CIT 7 281.1E-HŽC (UID 3906) i 281.1E-KP (UID 3763) vezani za posao (voz 281E); polja je korisnik već ručno ispravio 16.12.', SYSDATETIME(), 'Agent');
-- najava Grampet → 6714 (događaj ETA + ETA1 samo kada je prazno)
DECLARE @dokG int = (SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE UID = 3880 AND Izvor = 'Agent' ORDER BY ID);
INSERT planiranje.tmpJobsDogadjaj (JobID, DokumentID, Tip, MestoID, MestoTekst, Vreme, VremeTekst, VremenskaZona, Vrednost, Recenica, Jezik, Pouzdanost, Kreirano, Izvor, Grupa)
SELECT 6714, @dokG, 'ETA', 382, N'Šid', '2026-12-20T23:00:00', N'20.12.2026 23:00', 'CET', NULL,
       N'Najava Grampet (UID 3880): Polesella – Sremska Mitrovica, prijem na Šidu 20.12. u 23:00 (' + @V + N', P3)', 'sr', 90, SYSDATETIME(), 'Agent', 1
WHERE NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj WHERE JobID = 6714 AND Tip = 'ETA' AND Vreme = '2026-12-20T23:00:00');
SET @n8 = @@ROWCOUNT;
UPDATE planiranje.tmpJobs SET ETA1 = '2026-12-20T23:00:00' WHERE ID = 6714 AND ETA1 IS NULL;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (6714, NULL, N'ETA1', NULL, N'20.12.2026 23:00', @dokG, 'DOGADJAJ', @V + N' (P3): najava Grampet (UID 3880) – prijem na Šidu 20.12. u 23:00; 6714 nije par sa 6715', SYSDATETIME(), 'Agent');

-- P3a
UPDATE planiranje.tmpDokument SET JobID = 6315 WHERE JobID = 6713;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 6315 WHERE JobID = 6713;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = N'PRIPOJEN', PripojenPoslu = 6315,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 6315: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 6315 (' + @V + N'): isti voz 296 – KP najava 261807 (ID 1807) = dokumentacija posla 6315; Portogruaro Caorle 960 = 1001'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000)
WHERE ID = 6713 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND PripojenPoslu IS NULL;
SET @n9 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (6315, NULL, NULL, NULL, NULL, NULL, 'PAR_GRUPA', @V + N' (P3a): posao 6713 (najava HŽ, 17.12. 08:00) pripojen – isti voz 296; posao 6713 je zatvoren (PRIPOJEN), nije obrisan', SYSDATETIME(), 'Agent'),
       (6713, NULL, NULL, NULL, NULL, NULL, 'PAR_GRUPA', @V + N' (P3a): pripojen poslu 6315 (isti voz 296)', SYSDATETIME(), 'Agent');

-- F0.5: Izmenio
UPDATE planiranje.tmpJobs SET Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID IN (4934, 6705, 3471, 4835, 6714, 6713, 6315, 6712) OR ID IN (SELECT JobID FROM #p2);

-- provere
DECLARE @e1 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 6705 AND ISNULL(Zamenjena, 0) = 0 AND Grupa = 2);
DECLARE @e2 int = (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = 6705 AND TeretnicaID = 4918);
DECLARE @e3 int = (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = 6713);
DECLARE @e4 int = (SELECT COUNT(*) FROM planiranje.tmpDokument d JOIN #p2 p ON p.ID = d.ID WHERE d.JobID IS NULL);
SELECT N'POSLE' Stanje, @n1 P1_teretnica, @n2 P1_dok, @n3 P2_vdd, @n4 P2_klasa, @n5 P3_3471, @n6 P3_4835, @n7 P3_uputna3471, @n8 P3_eta6714, @n9 P3a_6713, @e1 Ostalo6705G2, @e2 Dok6705, @e3 Dok6713, @e4 P2Ostalo;
SELECT N'POSLE' Stanje, ID, UputnaID, Stanica2ID, ETA1, ETA2, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, Izmenio FROM planiranje.tmpJobs WHERE ID IN (3471, 6713, 6714, 6315, 4934, 6705);
IF @n1 <> 1 OR @n2 <> 3 OR @n3 <> 1 OR @n5 <> 1 OR @n6 <> 2 OR @n7 <> 1 OR @n8 <> 1 OR @n9 <> 1 OR @e1 <> 0 OR @e2 <> 0 OR @e3 <> 0 OR @e4 <> 0
BEGIN ROLLBACK; RAISERROR('Provera pala – ROLLBACK.', 16, 1); RETURN; END;
IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Ishod; END ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Ishod; END
