-- Ispravka 3.5.0, odeljak A (PROMPT_v3.5.0 A3/A4 + Q2; provera Claude Code 17.12.2026. na bazi i originalima). Menja samo šemu planiranje.
-- A3.1 (posao 3697, grupa 2: 56 stavki za 28 kola): teretnica 6623 („CIT23 … (RO39).pdf“, UID 3891) je isti spisak kao 6196 („26_CIT23 … (RO39).xlsm“,
--       UID 3803; 28/28 istih kola) – 6623 Zamenjena (ZamenjenaTeretnicaID 6196; Excel je bolji izvor), Duzina2 = zbir aktivnih stavki (414,40 m).
-- A4.3 (N28, UID 3941 → 5813): VrstaPosla NEPOTPUN → TRANZIT, StanjeGrupe2 → NIJE_POTREBNA i Stanica3ID 329 upisani iz OCR strana 0,71–0,73 (uputna „Bedgugen“).
--       Original (UID 3919/3941, ANALIZA 080): primalac Euro Gas Subotica (r4), r57 „SRB: KP … Vrsac br. – Subotica“, naslov „New train Brazi – Subotica“ →
--       dolazak u Suboticu: VrstaPosla NEPOTPUN, StanjeGrupe2 CEKA, Stanica3ID NULL (vrednosti pre 3941).
-- A4.4 (N29): prazne (zamenjene) teretnice na poslovima se odvezuju (JobID NULL); dokument 36894 koji je pokazivao na praznu 5745 → 5748 (aktivna teretnica).
-- A4.6 (N31): lanac pripajanja – posao pripojen poslu koji je i sam pripojen dobija krajnji posao (6713 → 4052).
-- A4.7 (N27, odluka korisnika 17.12. 08:30 „A“ – jedan posao): najave 6313 (48008, 12 kola, 950 t) i 6703 (48086, 12 kola, 960 t) pripajaju se poslu 6704
--       (CIM, 24 kola, 1.910,95 t ≈ 950 + 960) – PRIPOJEN, dokumenti i događaji najava na 6704, napomena najava na 6704. Posao lista ostaje.
-- Q2 (odluka 17.12. 08:18): Kukujevci 384 i 1525 su sinonimi za 1572 „Kukujevci - Erdevik“ – tmpSinonimi (STANICA). Poslova sa 384/1525 nema (provereno 17.12.).
-- F0.5: Izmenio = 'Ispravka 3.5.0', istorija razlog ISPRAVKA (OP_933 pokrenut).
-- Rezervne kopije: planiranje.bkp_350_A_tmpJobs, bkp_350_A_tmpTeretnica, bkp_350_A_tmpDokument, bkp_350_A_tmpJobsDogadjaj.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.5.0';

-- lanci pripajanja (A4.6) i prazne teretnice (A4.4) – izračunato pre izmena
IF OBJECT_ID('tempdb..#lanac') IS NOT NULL DROP TABLE #lanac;
SELECT j.ID, j.PripojenPoslu AS Stari, CAST(NULL AS int) AS Krajnji INTO #lanac
FROM planiranje.tmpJobs j JOIN planiranje.tmpJobs k ON k.ID = j.PripojenPoslu WHERE j.Izvor = 'Agent' AND k.PripojenPoslu IS NOT NULL;
DECLARE @i int = 0;
UPDATE l SET Krajnji = k.PripojenPoslu FROM #lanac l JOIN planiranje.tmpJobs k ON k.ID = l.Stari;
WHILE @i < 10 AND EXISTS (SELECT 1 FROM #lanac l JOIN planiranje.tmpJobs k ON k.ID = l.Krajnji WHERE k.PripojenPoslu IS NOT NULL AND k.PripojenPoslu <> l.ID)
BEGIN
    UPDATE l SET Krajnji = k.PripojenPoslu FROM #lanac l JOIN planiranje.tmpJobs k ON k.ID = l.Krajnji WHERE k.PripojenPoslu IS NOT NULL AND k.PripojenPoslu <> l.ID;
    SET @i += 1;
END;
IF OBJECT_ID('tempdb..#prazne') IS NOT NULL DROP TABLE #prazne;
SELECT t.ID, t.JobID, t.ZamenjenaTeretnicaID INTO #prazne FROM planiranje.tmpTeretnica t
WHERE t.Izvor = 'Agent' AND t.JobID IS NOT NULL AND ISNULL(t.Zamenjena, 0) = 1 AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID);

IF OBJECT_ID('planiranje.bkp_350_A_tmpJobs') IS NULL
    SELECT j.* INTO planiranje.bkp_350_A_tmpJobs FROM planiranje.tmpJobs j WHERE j.ID IN (3697, 5813, 6313, 6703, 6704, 6713, 4052) OR j.ID IN (SELECT ID FROM #lanac);
IF OBJECT_ID('planiranje.bkp_350_A_tmpTeretnica') IS NULL
    SELECT t.* INTO planiranje.bkp_350_A_tmpTeretnica FROM planiranje.tmpTeretnica t WHERE t.ID IN (6196, 6623) OR t.ID IN (SELECT ID FROM #prazne);
IF OBJECT_ID('planiranje.bkp_350_A_tmpDokument') IS NULL
    SELECT d.* INTO planiranje.bkp_350_A_tmpDokument FROM planiranje.tmpDokument d WHERE d.JobID IN (6313, 6703, 6704) OR d.ID = 36894;
IF OBJECT_ID('planiranje.bkp_350_A_tmpJobsDogadjaj') IS NULL
    SELECT e.* INTO planiranje.bkp_350_A_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj e WHERE e.JobID IN (6313, 6703, 6704);

SELECT N'PRE' Stanje, ID, VrstaPosla, StanjeGrupe1, StanjeGrupe2, Stanica3ID, PripojenPoslu, BrojKola2, Duzina2, Izmenio FROM planiranje.tmpJobs WHERE ID IN (3697, 5813, 6313, 6703, 6704, 6713);
SELECT N'PRE lanac' Stanje, * FROM #lanac;
SELECT N'PRE prazne' Stanje, * FROM #prazne;

BEGIN TRANSACTION;
DECLARE @n1 int, @n2 int, @n3 int, @n4 int, @n5 int, @n6 int, @n7 int, @n8 int, @n9 int;

-- A3.1
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 6196, Izmenjeno = SYSDATETIME() WHERE ID = 6623 AND JobID = 3697 AND ISNULL(Zamenjena, 0) = 0;
SET @n1 = @@ROWCOUNT;
UPDATE planiranje.tmpJobs SET Duzina2 = (SELECT SUM(s.Duzina) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 6196) WHERE ID = 3697
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = 3697 AND p.TeretnicaID IS NULL AND p.RucnoIzmenjeno = 1 AND p.Kolona = 'Duzina2');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (3697, 6623, N'Zamenjena', N'0', N'1', 42944, 'ISPRAVKA', @V + N' (A3.1): teretnica 6623 (CIT23 … (RO39).pdf) je isti spisak kao 6196 (… .xlsm, 28/28 istih kola) – zamenjena; grupa 2 ima 28 stavki', SYSDATETIME(), 'Agent'),
       (3697, NULL, N'Duzina2', N'828,80', N'414,40', NULL, 'ISPRAVKA', @V + N' (A3.1): dužina grupe 2 iz aktivne teretnice 6196', SYSDATETIME(), 'Agent');

-- A4.3
UPDATE planiranje.tmpJobs SET VrstaPosla = N'NEPOTPUN', StanjeGrupe2 = N'CEKA',
       Stanica3ID = CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = 5813 AND p.TeretnicaID IS NULL AND p.RucnoIzmenjeno = 1 AND p.Kolona = 'Stanica3ID') THEN Stanica3ID ELSE NULL END
WHERE ID = 5813 AND VrstaPosla = N'TRANZIT' AND StanjeGrupe2 = N'NIJE_POTREBNA' AND Stanica2ID = 328 AND UputnaID = 328
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.JobID = 5813 AND p.TeretnicaID IS NULL AND p.RucnoIzmenjeno = 1 AND p.Kolona IN ('VrstaPosla', 'StanjeGrupe2'));
SET @n2 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (5813, NULL, N'VrstaPosla', N'TRANZIT', N'NEPOTPUN', 42969, 'ISPRAVKA', @V + N' (A4.3, N28): vrsta iz nesigurnog OCR-a (0,71–0,73, uputna nečitljiva) vraćena; original: primalac Euro Gas Subotica, KP Vršac – Subotica (dolazak)', SYSDATETIME(), 'Agent'),
       (5813, NULL, N'StanjeGrupe2', N'NIJE_POTREBNA', N'CEKA', 42969, 'ISPRAVKA', @V + N' (A4.3): dolazak – grupa 2 (odlazak) čeka', SYSDATETIME(), 'Agent'),
       (5813, NULL, N'Stanica3ID', N'329', NULL, 42969, 'ISPRAVKA', @V + N' (A4.3): dolazak nema Stanicu3 (grupa 2)', SYSDATETIME(), 'Agent');

-- A4.4
UPDATE d SET TeretnicaID = 5748 FROM planiranje.tmpDokument d WHERE d.ID = 36894 AND d.TeretnicaID = 5745;
SET @n3 = @@ROWCOUNT;
UPDATE t SET JobID = NULL, Izmenjeno = SYSDATETIME() FROM planiranje.tmpTeretnica t JOIN #prazne p ON p.ID = t.ID
WHERE NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) AND NOT EXISTS (SELECT 1 FROM planiranje.tmpDokument d WHERE d.TeretnicaID = t.ID);
SET @n4 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT p.JobID, p.ID, N'JobID', CAST(p.JobID AS nvarchar(12)), NULL, NULL, 'ISPRAVKA', @V + N' (A4.4, N29): prazna zamenjena teretnica odvezana od posla (posao nema praznih teretnica)', SYSDATETIME(), 'Agent' FROM #prazne p;

-- A4.6
UPDATE j SET PripojenPoslu = l.Krajnji, Izmenjeno = SYSDATETIME() FROM planiranje.tmpJobs j JOIN #lanac l ON l.ID = j.ID WHERE l.Krajnji IS NOT NULL AND l.Krajnji <> j.ID;
SET @n5 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT l.ID, NULL, N'PripojenPoslu', CAST(l.Stari AS nvarchar(12)), CAST(l.Krajnji AS nvarchar(12)), NULL, 'ISPRAVKA', @V + N' (A4.6, N31): posao ' + CAST(l.Stari AS nvarchar(12)) + N' je pripojen poslu ' + CAST(l.Krajnji AS nvarchar(12)) + N' – preusmereno na krajnji posao', SYSDATETIME(), 'Agent'
FROM #lanac l WHERE l.Krajnji IS NOT NULL;

-- A4.7
UPDATE planiranje.tmpDokument SET JobID = 6704 WHERE JobID IN (6313, 6703);
SET @n6 = @@ROWCOUNT;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 6704 WHERE JobID IN (6313, 6703);
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = N'PRIPOJEN', PripojenPoslu = 6704,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 6704: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 6704 (' + @V + N', odluka korisnika 17.12. 08:30 „A“): jedan tovarni list (24 kola, 1.910,95 t) = jedna pošiljka; najave 48008 (12 kola, 950 t) i 48086 (12 kola, 960 t)'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenjeno = SYSDATETIME()
WHERE ID IN (6313, 6703) AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND PripojenPoslu IS NULL AND StanjeGrupe1 = N'NAJAVLJENO';
SET @n7 = @@ROWCOUNT;
UPDATE planiranje.tmpJobs SET Napomena = LEFT(N'Pripojene najave 6313 (voz 48008, 12 kola, 950 t, UID 3780/3867) i 6703 (voz 48086, 12 kola, 960 t, UID 3867) – ' + @V + N', odluka 17.12. „A“'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000)
WHERE ID = 6704;
SET @n8 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (6704, NULL, NULL, NULL, NULL, NULL, 'ISPRAVKA', @V + N' (A4.7, N27): najave 6313 (48008) i 6703 (48086) pripojene – jedan list = jedan posao (odluka 17.12. „A“); poslovi najava su zatvoreni (PRIPOJEN), nisu obrisani', SYSDATETIME(), 'Agent'),
       (6313, NULL, N'PripojenPoslu', NULL, N'6704', NULL, 'ISPRAVKA', @V + N' (A4.7): najava 48008 pripojena poslu 6704 (CIM 24 kola)', SYSDATETIME(), 'Agent'),
       (6703, NULL, N'PripojenPoslu', NULL, N'6704', NULL, 'ISPRAVKA', @V + N' (A4.7): najava 48086 pripojena poslu 6704 (CIM 24 kola)', SYSDATETIME(), 'Agent');

-- Q2
INSERT planiranje.tmpSinonimi (Tip, TekstNormalizovan, CiljniID, Izvor, Kreirano)
SELECT v.Tip, v.T, 1572, N'odluka 17.12.2026 08:18 (Kukujevci 384/1525 = 1572 Kukujevci - Erdevik, CimProvera 3.5.0 Q2)', SYSDATETIME()
FROM (VALUES (N'STANICA', N'KUKUJEVCI'), (N'STANICA', N'KUKUJEVCI ERDEVIK')) v(Tip, T)
WHERE NOT EXISTS (SELECT 1 FROM planiranje.tmpSinonimi s WHERE s.Tip = v.Tip AND s.TekstNormalizovan = v.T);
SET @n9 = @@ROWCOUNT;

-- Izmenio
UPDATE planiranje.tmpJobs SET Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID IN (3697, 5813, 6313, 6703, 6704) OR ID IN (SELECT ID FROM #lanac);

-- provere
DECLARE @e1 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 3697 AND t.Grupa = 2 AND ISNULL(t.Zamenjena, 0) = 0);
DECLARE @e2 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnica t WHERE t.Izvor = 'Agent' AND t.JobID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID));
DECLARE @e3 int = (SELECT COUNT(*) FROM planiranje.tmpJobs j JOIN planiranje.tmpJobs k ON k.ID = j.PripojenPoslu WHERE j.Izvor = 'Agent' AND k.PripojenPoslu IS NOT NULL);
DECLARE @e4 int = (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID IN (6313, 6703));
DECLARE @e5 int = (SELECT PripojenPoslu FROM planiranje.tmpJobs WHERE ID = 6713);
SELECT N'POSLE' Stanje, @n1 A31, @n2 A43, @n3 A44dok, @n4 A44ter, @n5 A46, @n6 A47dok, @n7 A47najave, @n8 A47_6704, @n9 Q2, @e1 Stavki3697G2, @e2 PraznihNaPoslu, @e3 Lanaca, @e4 DokNajava, @e5 P6713;
SELECT N'POSLE' Stanje, ID, VrstaPosla, StanjeGrupe1, StanjeGrupe2, Stanica3ID, PripojenPoslu, BrojKola2, Duzina2, Izmenio FROM planiranje.tmpJobs WHERE ID IN (3697, 5813, 6313, 6703, 6704, 6713);
IF @n1 <> 1 OR @n2 <> 1 OR @n3 <> 1 OR @n7 <> 2 OR @n8 <> 1 OR @e1 <> 28 OR @e2 <> 0 OR @e3 <> 0 OR @e4 <> 0 OR @e5 <> 4052
BEGIN ROLLBACK; RAISERROR('Provera pala – ROLLBACK.', 16, 1); RETURN; END;
IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Ishod; END ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Ishod; END
