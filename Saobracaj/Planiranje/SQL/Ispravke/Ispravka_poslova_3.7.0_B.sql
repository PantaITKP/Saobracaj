-- Ispravka 3.7.0, odeljak B (PROMPT_v3.7.0 B: N56, N50, N52; provera Claude Code 21.12.2026. na bazi, ANALIZA i originalima). Menja samo šemu planiranje.
-- N56 (UID 4466 „Документи и наява“, 16-vagon cim-kumur_0001.pdf, Cinkoturk → Crveni Krst, 16 listova r62 75 085423 0075 0036xx):
--       list 13 (r62 …003681, r10 „Crveni - Sirbistan RS“ – delimično pročitan naziv) otvorio je posao 8751 (uputna 371 Crvenka) – jedan voz = jedan posao:
--       8751 PRIPOJEN 8750; kola lista 13 (31755379632-5, neto 60,280 t) dodata u teretnicu 8788 kao RB 16; posao 8750: BrojKola1 16, Neto1 797,480 t (zbir 16 listova).
-- N50 („train notice no. 6/2026“, Celuloza Małaszewicze → Pančevo varoš): isti voz u tri posla – 8549 (sken 4254: OCR „PANCEVO“ → 247, r13 ranija ruta Horgoš),
--       8650 (4314 / 4442, ruta Kelebia – Subotica, uputna 405 Pančevo varoš = original r10 „PANCEVO VAROS“) i 8648 (4295, CUV 07/2026, 5 praznih kola).
--       Spisak „R7 Małaszewicze .xls“ (33 kola) = 28 natovarenih (06/2026) + 5 praznih (07/2026, sva u teretnici 8681) – jedan voz, jedan posao 8650:
--       8549 i 8648 PRIPOJEN 8650; teretnica 8681 Zamenjena (8787), tara 5 praznih kola prepisana u 8787; mase 8650 iz oba lista: r25 „N. 1 340 969 / B. 1 938 189“
--       (bilo: neto 1.938,189 – bruto kao neto, uzrok ispravljen u kodu) + 5 praznih (tara 103,950 t): Neto1 1.340,969, Tara1 701,170, Bruto1 2.042,139 t.
-- N52 (UID 4420 „CIT23 010BARNIS26.xlsx“): spisak dolaska Bar → Niš (posao 8652) upisan je kao verzija 3 teretnice 7611 (grupa 2 posla 6705, odlazak 010NISBAR26):
--       7611 vraćena na verziju 2 (neto i VRNP 18 kola iz istorije, DokumentID 47734); nova teretnica grupe 1 posla 8652 sa 18 kola iz 52933 (otpravna 27, uputna 226).
-- Izmenio = 'Ispravka 3.7.0', istorija razlog ISPRAVKA. Poslovi bez NajavaID i bez ručno menjanih polja (provereno 21.12.).
-- Rezervne kopije: planiranje.bkp_370_B_tmpJobs, bkp_370_B_tmpTeretnica, bkp_370_B_tmpTeretnicaStavke, bkp_370_B_tmpDokument, bkp_370_B_tmpJobsDogadjaj.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.7.0';

IF OBJECT_ID('planiranje.bkp_370_B_tmpJobs') IS NULL
    SELECT j.* INTO planiranje.bkp_370_B_tmpJobs FROM planiranje.tmpJobs j WHERE j.ID IN (8750, 8751, 8549, 8648, 8650, 6705, 8652);
IF OBJECT_ID('planiranje.bkp_370_B_tmpTeretnica') IS NULL
    SELECT t.* INTO planiranje.bkp_370_B_tmpTeretnica FROM planiranje.tmpTeretnica t WHERE t.ID IN (8788, 8681, 8787, 7611) OR t.JobID IN (8751, 8549, 8648, 8652);
IF OBJECT_ID('planiranje.bkp_370_B_tmpTeretnicaStavke') IS NULL
    SELECT s.* INTO planiranje.bkp_370_B_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice IN (8788, 8681, 8787, 7611);
IF OBJECT_ID('planiranje.bkp_370_B_tmpDokument') IS NULL
    SELECT d.* INTO planiranje.bkp_370_B_tmpDokument FROM planiranje.tmpDokument d WHERE d.JobID IN (8751, 8549, 8648);
IF OBJECT_ID('planiranje.bkp_370_B_tmpJobsDogadjaj') IS NULL
    SELECT e.* INTO planiranje.bkp_370_B_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj e WHERE e.JobID IN (8751, 8549, 8648);

SELECT N'PRE' Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, BrojKola1, Tara1, Neto1, Bruto1, Izmenio
FROM planiranje.tmpJobs WHERE ID IN (8750, 8751, 8549, 8648, 8650, 6705, 8652);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Verzija, t.Zamenjena, t.DokumentID, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki
FROM planiranje.tmpTeretnica t WHERE t.ID IN (8788, 8681, 8787, 7611) OR t.JobID IN (8751, 8549, 8648, 8652);

BEGIN TRANSACTION;
DECLARE @n1 int, @n2 int, @n3 int, @n4 int, @n5 int, @n6 int, @n7 int, @n8 int, @n9 int, @n10 int, @n11 int, @n12 int;
-- ručno menjana polja i najave: ništa od ovoga se ne radi ako ih ima
DECLARE @rucno int = (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID IN (8750, 8751, 8549, 8648, 8650, 6705, 8652) AND RucnoIzmenjeno = 1)
                   + (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID IN (8750, 8751, 8549, 8648, 8650, 6705, 8652) AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
                   + (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE (JobID IN (8750, 8751, 8549, 8648, 8650, 6705, 8652) OR TeretnicaID IN (8788, 8681, 8787, 7611)) AND Razlog = 'RUCNO');

-- ---------------------------------------------------------------- N56: 8751 → 8750, kola lista 13 u teretnicu 8788
DECLARE @kola13 nvarchar(20) = N'31755379632-5';
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba,
       RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska,
       OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT 16, s.BrojTeretnice, s.Uvrstena, s.Otkacena, @kola13, s.Serija, s.BrojOsovina, NULL, s.Tara, 60.280, s.G, s.P, s.R, s.RR, s.VRNP, s.Otpravna, s.Uputna, s.Reon, NULL,
       s.RucKoc, s.Uvozna, s.Izvozna, s.RID, s.Dokument, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, s.Obavezna, s.PrivremenoPopisana, s.LLPapuce, s.DokumentID, s.Izvor
FROM planiranje.tmpTeretnicaStavke s
WHERE s.BrojTeretnice = 8788 AND s.RB = 15 AND @rucno = 0
  AND (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8788) = 15
  -- (ista kola su i u teretnici 4520 bez posla od 10.12. – raniji obrt, ne dira se)
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke x JOIN planiranje.tmpTeretnica tx ON tx.ID = x.BrojTeretnice
                  WHERE REPLACE(x.BrojKola, N'-', N'') = REPLACE(@kola13, N'-', N'') AND ISNULL(tx.Zamenjena, 0) = 0 AND tx.Kreirano >= '20261215');
SET @n1 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 8750, 8788, N'BrojKola', NULL, @kola13, 53428, 'ISPRAVKA', @V + N' (N56): kola lista 13 (r62 …003681) – isti voz, RB 16', SYSDATETIME(), 'Agent' WHERE @n1 = 1;
UPDATE planiranje.tmpTeretnica SET Napomena = LEFT(@V + N' (N56): dodata kola lista 13 (31755379632-5, RB 16) – 16 listova jednog voza'
       + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE N' | ' + Napomena END, 2000), Izmenjeno = SYSDATETIME()
WHERE ID = 8788 AND @n1 = 1;
UPDATE planiranje.tmpDokument SET JobID = 8750 WHERE JobID = 8751 AND @n1 = 1;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 8750 WHERE JobID = 8751 AND @n1 = 1;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 8750,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 8750: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 8750 (' + @V + N', N56): list 13 istog voza (Cinkoturk → Crveni Krst, 16 listova); „Crveni“ je delimično pročitan naziv, ne Crvenka'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8751 AND PripojenPoslu IS NULL AND @n1 = 1;
SET @n2 = @@ROWCOUNT;
UPDATE planiranje.tmpJobs SET BrojKola1 = 16, Neto1 = 797.480, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8750 AND BrojKola1 = 15 AND Neto1 = 737.200 AND @n2 = 1;
SET @n3 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 8750, NULL, k, s, n, 53428, 'ISPRAVKA', @V + N' (N56): zbir 16 listova voza (posao 8751 pripojen)', SYSDATETIME(), 'Agent'
FROM (VALUES (N'BrojKola1', N'15', N'16'), (N'Neto1', N'737.200', N'797.480')) x(k, s, n) WHERE @n3 = 1;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 8751, NULL, N'PripojenPoslu', NULL, N'8750', 53428, 'ISPRAVKA', @V + N' (N56): jedan voz = jedan posao', SYSDATETIME(), 'Agent' WHERE @n2 = 1;

-- ---------------------------------------------------------------- N50: 8549 i 8648 → 8650; teretnica 8681 → 8787; mase 8650
UPDATE s SET Tara = p.Tara
FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnicaStavke p ON p.BrojTeretnice = 8681 AND REPLACE(p.BrojKola, N'-', N'') = REPLACE(s.BrojKola, N'-', N'')
WHERE s.BrojTeretnice = 8787 AND ISNULL(s.Tara, 0) = 0 AND p.Tara > 0 AND @rucno = 0
  AND (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8787) = 33;
SET @n4 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 8650, 8787, N'Tara', N'0', CONVERT(nvarchar(20), s.Tara), 52867, 'ISPRAVKA', s.BrojKola + N' – ' + @V + N' (N50): prazna kola CUV 07/2026 (teretnica 8681)', SYSDATETIME(), 'Agent'
FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnicaStavke p ON p.BrojTeretnice = 8681 AND REPLACE(p.BrojKola, N'-', N'') = REPLACE(s.BrojKola, N'-', N'')
WHERE s.BrojTeretnice = 8787 AND @n4 = 5;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 8787, Izmenjeno = SYSDATETIME() WHERE ID = 8681 AND ISNULL(Zamenjena, 0) = 0 AND @n4 = 5;
SET @n5 = @@ROWCOUNT;
UPDATE planiranje.tmpDokument SET JobID = 8650 WHERE JobID IN (8549, 8648) AND @n5 = 1;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 8650 WHERE JobID IN (8549, 8648) AND @n5 = 1;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 8650,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 8650: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 8650 (' + @V + N', N50): ' + CASE ID WHEN 8549 THEN N'sken istog lista 06/2026 (OCR „PANCEVO“ bez „VAROS“, ranija ruta Horgoš)'
                                                                   ELSE N'5 praznih kola (CUV 07/2026) u istom vozu – spisak R7 33 = 28 + 5' END
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID IN (8549, 8648) AND PripojenPoslu IS NULL AND @n5 = 1;
SET @n6 = @@ROWCOUNT;
UPDATE planiranje.tmpJobs SET Neto1 = 1340.969, Tara1 = 701.170, Bruto1 = 2042.139, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8650 AND BrojKola1 = 33 AND Neto1 = 1938.189 AND @n6 = 2;
SET @n7 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 8650, NULL, k, s, n, 52876, 'ISPRAVKA', @V + N' (N50): r25 „N. 1 340 969 / B. 1 938 189“ + 5 praznih kola (tara 103,950 t); 8549 i 8648 pripojeni', SYSDATETIME(), 'Agent'
FROM (VALUES (N'Neto1', N'1938.189', N'1340.969'), (N'Tara1', NULL, N'701.170'), (N'Bruto1', NULL, N'2042.139')) x(k, s, n) WHERE @n7 = 1;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT j, NULL, N'PripojenPoslu', NULL, N'8650', NULL, 'ISPRAVKA', @V + N' (N50): isti voz 06/2026 – jedan posao', SYSDATETIME(), 'Agent'
FROM (VALUES (8549), (8648)) x(j) WHERE @n6 = 2;

-- ---------------------------------------------------------------- N52: 7611 nazad na verziju 2; nova teretnica grupe 1 posla 8652
DECLARE @nova TABLE (ID int);
INSERT planiranje.tmpTeretnica (JobID, BrojTeretnice, StanicaOd, StanicaDo, StanicaPopisa, VremeOd, VremeDo, BrojLista, Prijemna, Predajna, Korisnik, Prevozna, RN, Napomena, Carinska, rb,
       DokumentID, Verzija, KljucSpiska, KljucPosiljke, Referenca, Kreirano, Izmenjeno, Grupa, Izvor, Zamenjena, ZamenjenaTeretnicaID, TeretnicaID, TeretnicaOtisak)
OUTPUT INSERTED.ID INTO @nova
SELECT 8652, t.BrojTeretnice, j.Stanica1ID, j.Stanica3ID, NULL, NULL, NULL, NULL, t.Prijemna, t.Predajna, t.Korisnik, t.Prevozna, NULL,
       @V + N' (N52): spisak „CIT23 010BARNIS26.xlsx“ (UID 4420) – dolazak Bar → Niš, ranije pogrešno upisan kao verzija 3 teretnice 7611 (010NISBAR26)', NULL, NULL,
       52933, 1, N'voz:010BARNIS26#20261220', NULL, N'voz 010BARNIS26', SYSDATETIME(), NULL, 1, t.Izvor, 0, NULL, NULL, NULL
FROM planiranje.tmpTeretnica t JOIN planiranje.tmpJobs j ON j.ID = 8652
WHERE t.ID = 7611 AND t.JobID = 6705 AND t.Verzija = 3 AND t.DokumentID = 52933 AND @rucno = 0
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica x WHERE x.JobID = 8652 AND ISNULL(x.Zamenjena, 0) = 0);
SET @n8 = @@ROWCOUNT;
DECLARE @t8652 int = (SELECT ID FROM @nova);
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba,
       RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska,
       OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT s.RB, @t8652, s.Uvrstena, s.Otkacena, s.BrojKola, s.Serija, s.BrojOsovina, s.Duzina, s.Tara, s.Neto, s.G, s.P, s.R, s.RR, s.VRNP, s.Uputna, s.Otpravna, s.Reon, s.Primedba,
       s.RucKoc, s.Izvozna, s.Uvozna, s.RID, s.Dokument, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, s.Obavezna, s.PrivremenoPopisana, s.LLPapuce, 52933, s.Izvor
FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 7611 AND @n8 = 1;
SET @n9 = @@ROWCOUNT;
-- 7611: neto i VRNP iz istorije pre 4420 (DokumentID 52933)
UPDATE s SET Neto = CAST(h.StaraVrednost AS decimal(18, 3))
FROM planiranje.tmpTeretnicaStavke s
JOIN planiranje.tmpJobsIstorija h ON h.TeretnicaID = 7611 AND h.DokumentID = 52933 AND h.Kolona = N'Neto' AND h.Napomena = s.BrojKola
WHERE s.BrojTeretnice = 7611 AND @n9 = 18;
SET @n10 = @@ROWCOUNT;
UPDATE s SET VRNP = h.StaraVrednost
FROM planiranje.tmpTeretnicaStavke s
JOIN planiranje.tmpJobsIstorija h ON h.TeretnicaID = 7611 AND h.DokumentID = 52933 AND h.Kolona = N'VRNP' AND h.Napomena = s.BrojKola
WHERE s.BrojTeretnice = 7611 AND @n10 = 18;
SET @n11 = @@ROWCOUNT;
UPDATE planiranje.tmpTeretnica SET Verzija = 2, DokumentID = 47734, Izmenjeno = SYSDATETIME(),
       Napomena = LEFT(@V + N' (N52): vraćena verzija 2 (CIT23 010NISBAR26.xlsx) – spisak 010BARNIS26 je teretnica ' + CONVERT(nvarchar(12), @t8652) + N' posla 8652'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE N' | ' + Napomena END, 2000)
WHERE ID = 7611 AND @n11 = 18;
SET @n12 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 6705, 7611, N'Verzija', N'3', N'2', 47734, 'ISPRAVKA', @V + N' (N52): spisak suprotnog smera (010BARNIS26) nije verzija teretnice 010NISBAR26 – neto i VRNP 18 kola vraćeni', SYSDATETIME(), 'Agent'
WHERE @n12 = 1;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 8652, @t8652, N'Teretnica', NULL, CONVERT(nvarchar(12), @t8652), 52933, 'ISPRAVKA', @V + N' (N52): teretnica grupe 1 iz CIT23 010BARNIS26.xlsx (18 kola)', SYSDATETIME(), 'Agent'
WHERE @n12 = 1;
UPDATE planiranje.tmpJobs SET Izmenio = @V, Izmenjeno = SYSDATETIME() WHERE ID IN (6705, 8652) AND @n12 = 1;

-- ---------------------------------------------------------------- provere
DECLARE @e1 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8788);
DECLARE @e2 int = (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8788);
DECLARE @e3 int = (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID IN (8751, 8549, 8648) AND StanjeGrupe1 = N'PRIPOJEN');
DECLARE @e4 int = (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID IN (8751, 8549, 8648));
DECLARE @e5 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8650 AND Grupa = 1 AND ISNULL(Zamenjena, 0) = 0);
DECLARE @e6 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8648 AND ISNULL(Zamenjena, 0) = 0);
DECLARE @e7 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7611 AND (VRNP <> N'2502' OR Neto < 40));
DECLARE @e8 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t8652 AND Otpravna = 27 AND Uputna = 226);
-- ista kola ne smeju ostati aktivna u dva aktivna posla iste grupe (8650 / 8648, 8750 / 8751)
DECLARE @e9 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnica ta ON ta.ID = a.BrojTeretnice AND ISNULL(ta.Zamenjena, 0) = 0
                   JOIN planiranje.tmpTeretnicaStavke b ON REPLACE(b.BrojKola, N'-', N'') = REPLACE(a.BrojKola, N'-', N'') AND b.BrojTeretnice <> a.BrojTeretnice
                   JOIN planiranje.tmpTeretnica tb ON tb.ID = b.BrojTeretnice AND ISNULL(tb.Zamenjena, 0) = 0
                   WHERE ta.JobID IN (8650, 8750) AND tb.JobID IN (8549, 8648, 8751));
DECLARE @e10 int = (SELECT ABS(SUM(Bruto1 - Neto1 - Tara1)) FROM planiranje.tmpJobs WHERE ID = 8650);
SELECT N'POSLE' Stanje, @rucno Rucno, @n1 N56Stavka, @n2 N56Pripojen, @n3 N56Mase, @n4 N50Tara, @n5 N50Ter, @n6 N50Pripojeni, @n7 N50Mase,
       @n8 N52Ter, @n9 N52Stavki, @n10 N52Neto, @n11 N52Vrnp, @n12 N52Ver, @e1 Stavki8788, @e2 RB8788, @e3 Pripojenih, @e4 DokPripojenih,
       @e5 AktTer8650G1, @e6 AktTer8648, @e7 Los7611, @e8 Smer8652, @e9 IstaKola, @e10 Invarijanta8650;
SELECT N'POSLE' Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, BrojKola1, Tara1, Neto1, Bruto1, Izmenio FROM planiranje.tmpJobs WHERE ID IN (8750, 8751, 8549, 8648, 8650, 6705, 8652);
IF @rucno <> 0 OR @n1 <> 1 OR @n2 <> 1 OR @n3 <> 1 OR @n4 <> 5 OR @n5 <> 1 OR @n6 <> 2 OR @n7 <> 1 OR @n8 <> 1 OR @n9 <> 18 OR @n10 <> 18 OR @n11 <> 18 OR @n12 <> 1
   OR @e1 <> 16 OR @e2 <> 16 OR @e3 <> 3 OR @e4 <> 0 OR @e5 <> 1 OR @e6 <> 0 OR @e7 <> 0 OR @e8 <> 18 OR @e9 <> 0 OR @e10 > 0.001
BEGIN ROLLBACK; RAISERROR('Provera pala – ROLLBACK.', 16, 1); RETURN; END;
IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Ishod; END ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Ishod; END
