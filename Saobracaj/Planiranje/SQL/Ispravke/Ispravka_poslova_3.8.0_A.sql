-- Ispravka 3.8.0, odeljak A (PROMPT_v3.8.0: A2, A4, B6 N57/N58; provera Claude Code 22.12.2026. na bazi, ANALIZA i rezultatima arhive v370c). Menja samo šemu planiranje.
-- N57 (UID 4672): isti list dvaput – sken 1147_001.pdf (r62 „79 2179“, Novi Sad 230) otvorio je 8857, digitalni T-ZIZ-TP007 (Novi Sad ranžirna 231) 8858 sa 23 kola;
--       neto 220,052 kod oba. Novi Sad = Novi Sad ranžirna (A14, odluka 22.12. „da“) → 8857 PRIPOJEN 8858, dokument prelazi na 8858.
-- N58 (UID 4690/4696): najava 8860 (487 → 230, 27 kola) u niti posla 8859 (487 → 231, 27 kola). 8859 ima NajavaID1 261862 i ručne izmene (granica 5) – NE MENJA SE;
--       samo 8860 dobija PRIPOJEN 8859 (dokument ostaje na 8860).
-- A2 (odluka 21.12. 09:07): voz Fiorentina di Piombino – 24 kola za tri stanice = jedan posao 5812 sa 24 stavke, uputna po stavci:
--       12 Kragujevac (179), 6 Madžari (MK – tranzit kroz Srbiju, uputna stavke = izlaz Preševo gr. 274, deo puta KP), 6 Beograd Centar (41; „Belgrade-Prokop“).
--       Teretnica 6189 (18 stavki) je imala neto kola u koloni Tara (zbir „tare“ 1–12 = 316,096 = neto r25 Kragujevac; 13–18 = 224,033 = neto Madžari) – Neto ← Tara,
--       Tara prazna (tara po kolima nije na spisku; tara lista je samo u zbiru). Kola Beograda (6) iz teretnice 6190 (posao 6310, uputna 1590 Dobre Strane – pogrešno)
--       dodata kao RB 19–24 (redosled spiska 5744), neto po kolima iz 5744. 6190 Zamenjena → 6189; 6310 PRIPOJEN 5812.
--       Mase 5812 iz r25 tri lista: N 316 096 + 224 033 + 130 054 = 670,183 t; B 600 136 + 370 783 + 274 824 = 1.245,743 t; T 575,560 t.
-- A4 (8548, UID 4245 „PRIMER ID 241940“, priprema@ – primer, ne pošiljka): posao se briše uz bkp; dokumenti posla brišu se kada ništa drugo ne pokazuje na njih,
--       inače se samo odvezuju (JobID NULL); istorija i polja posla se brišu (presedan 6312, 3.3.14 A1).
-- Izmenio = 'Ispravka 3.8.0', istorija razlog ISPRAVKA.
-- Rezervne kopije: planiranje.bkp_380_A_tmpJobs, _tmpTeretnica, _tmpTeretnicaStavke, _tmpDokument, _tmpJobsDogadjaj, _tmpJobsIstorija, _tmpJobsPolje.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.0';

IF OBJECT_ID('planiranje.bkp_380_A_tmpJobs') IS NULL
    SELECT j.* INTO planiranje.bkp_380_A_tmpJobs FROM planiranje.tmpJobs j WHERE j.ID IN (8857, 8858, 8859, 8860, 5812, 6310, 8548);
IF OBJECT_ID('planiranje.bkp_380_A_tmpTeretnica') IS NULL
    SELECT t.* INTO planiranje.bkp_380_A_tmpTeretnica FROM planiranje.tmpTeretnica t WHERE t.JobID IN (8857, 8858, 8859, 8860, 5812, 6310, 8548);
IF OBJECT_ID('planiranje.bkp_380_A_tmpTeretnicaStavke') IS NULL
    SELECT s.* INTO planiranje.bkp_380_A_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice IN (5744, 6189, 6190, 7223);
IF OBJECT_ID('planiranje.bkp_380_A_tmpDokument') IS NULL
    SELECT d.* INTO planiranje.bkp_380_A_tmpDokument FROM planiranje.tmpDokument d WHERE d.JobID IN (8857, 8860, 6310, 8548);
IF OBJECT_ID('planiranje.bkp_380_A_tmpJobsDogadjaj') IS NULL
    SELECT e.* INTO planiranje.bkp_380_A_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj e WHERE e.JobID IN (8857, 8860, 6310, 8548);
IF OBJECT_ID('planiranje.bkp_380_A_tmpJobsIstorija') IS NULL
    SELECT h.* INTO planiranje.bkp_380_A_tmpJobsIstorija FROM planiranje.tmpJobsIstorija h WHERE h.JobID = 8548;
IF OBJECT_ID('planiranje.bkp_380_A_tmpJobsPolje') IS NULL
    SELECT p.* INTO planiranje.bkp_380_A_tmpJobsPolje FROM planiranje.tmpJobsPolje p WHERE p.JobID = 8548;

SELECT N'PRE' Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, OtpravnaID, UputnaID, Stanica2ID, BrojKola1, Neto1, Tara1, Bruto1, NajavaID1, Izmenio
FROM planiranje.tmpJobs WHERE ID IN (8857, 8858, 8859, 8860, 5812, 6310, 8548);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Verzija, t.Zamenjena, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki,
       (SELECT SUM(s.Neto) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Neto, (SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Tara
FROM planiranje.tmpTeretnica t WHERE t.JobID IN (5812, 6310);

BEGIN TRANSACTION;
DECLARE @n1 int, @n2 int, @n3 int, @n4 int, @n5 int, @n6 int, @n7 int, @n8 int, @n9 int, @n10 int, @n11 int, @n12 int;
-- ručno menjana polja i najave (osim 8859, koji se ne menja): ništa se ne radi ako ih ima
DECLARE @rucno int = (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID IN (8857, 8858, 8860, 5812, 6310, 8548) AND RucnoIzmenjeno = 1)
                   + (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID IN (8857, 8858, 8860, 5812, 6310, 8548) AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
                   + (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE (JobID IN (8857, 8858, 8860, 5812, 6310, 8548) OR TeretnicaID IN (6189, 6190)) AND Razlog = 'RUCNO');
DECLARE @j8859 nvarchar(400) = (SELECT ISNULL(CAST(StanjeGrupe1 AS nvarchar(50)), N'') + N'|' + ISNULL(CAST(StanjeGrupe2 AS nvarchar(50)), N'') + N'|' + ISNULL(CAST(PripojenPoslu AS nvarchar(20)), N'') + N'|' + ISNULL(CAST(BrojKola1 AS nvarchar(20)), N'') + N'|' + ISNULL(CAST(Neto1 AS nvarchar(40)), N'') + N'|' + ISNULL(CAST(Bruto1 AS nvarchar(40)), N'') + N'|' + ISNULL(CAST(NajavaID1 AS nvarchar(20)), N'') + N'|' + ISNULL(CAST(Izmenio AS nvarchar(100)), N'') + N'|' + ISNULL(CONVERT(nvarchar(30), Izmenjeno, 121), N'') FROM planiranje.tmpJobs WHERE ID = 8859);

-- ---------------------------------------------------------------- N57: 8857 → 8858
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 8858,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 8858: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 8858 (' + @V + N', N57): sken istog lista (1147_001.pdf, r62 „79 2179“) – digitalni T-ZIZ-TP007, isti neto 220,052 t; Novi Sad = Novi Sad ranžirna (A14)'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8857 AND PripojenPoslu IS NULL AND Neto1 = 220.052 AND @rucno = 0
  AND EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 8858 AND PripojenPoslu IS NULL AND Neto1 = 220.052 AND BrojKola1 = 23);
SET @n1 = @@ROWCOUNT;
UPDATE planiranje.tmpDokument SET JobID = 8858 WHERE JobID = 8857 AND @n1 = 1;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 8858 WHERE JobID = 8857 AND @n1 = 1;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 8857, NULL, N'PripojenPoslu', NULL, N'8858', NULL, 'ISPRAVKA', @V + N' (N57): jedan list = jedan posao (sken i digitalni primerak)', SYSDATETIME(), 'Agent' WHERE @n1 = 1;

-- ---------------------------------------------------------------- N58: 8860 → 8859 (8859 se ne menja)
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 8859,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 8859: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 8859 (' + @V + N', N58): najava u niti maila posla 8859 (isti voz, 27 kola, Novi Sad = Novi Sad ranžirna); 8859 je već prebačen u najavu – ETA proveriti ručno'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8860 AND PripojenPoslu IS NULL AND StanjeGrupe1 = N'NAJAVLJENO' AND BrojKola1 = 27 AND @rucno = 0
  AND EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 8859 AND PripojenPoslu IS NULL AND BrojKola1 = 27 AND OtpravnaID = 487);
SET @n2 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 8860, NULL, N'PripojenPoslu', NULL, N'8859', NULL, 'ISPRAVKA', @V + N' (N58): najava istog voza u niti posla 8859', SYSDATETIME(), 'Agent' WHERE @n2 = 1;

-- ---------------------------------------------------------------- A2: 5812 – 24 stavke, uputna po stavci; 6310 → 5812
-- (a) 6189: neto kola je bio upisan u Tara (RB 1–18)
UPDATE planiranje.tmpTeretnicaStavke SET Neto = Tara, Tara = NULL
WHERE BrojTeretnice = 6189 AND @rucno = 0
  AND (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6189) = 18
  AND (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6189 AND RB BETWEEN 1 AND 12) = 316.096
  AND (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6189 AND RB BETWEEN 13 AND 18) = 224.033;
SET @n3 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 5812, 6189, N'Neto', N'(Tara) ' + CONVERT(nvarchar(20), s.Neto), CONVERT(nvarchar(20), s.Neto), s.DokumentID, 'ISPRAVKA', s.BrojKola + N' – ' + @V + N' (A2): neto kola je bio u koloni Tara (zbir = neto r25)', SYSDATETIME(), 'Agent'
FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 6189 AND @n3 = 18;
-- (b) Madžari (MK): uputna stavke = izlaz iz Srbije (deo puta KP)
UPDATE planiranje.tmpTeretnicaStavke SET Uputna = 274, Primedba = N'Madžari (MK) – tranzit kroz Srbiju'
WHERE BrojTeretnice = 6189 AND RB BETWEEN 13 AND 18 AND Uputna = 179 AND @n3 = 18;
SET @n4 = @@ROWCOUNT;
-- (c) Beograd Centar: 6 kola iz 6190, RB 19–24 redom spiska 5744, neto iz 5744
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba,
       RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska,
       OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT o.RB, 6189, s.Uvrstena, s.Otkacena, s.BrojKola, s.Serija, s.BrojOsovina, s.Duzina, NULL, o.Tara, s.G, s.P, s.R, s.RR, s.VRNP, s.Otpravna, 41, s.Reon, N'Beograd Centar (Prokop)',
       s.RucKoc, s.Uvozna, s.Izvozna, s.RID, s.Dokument, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, s.Obavezna, s.PrivremenoPopisana, s.LLPapuce, s.DokumentID, s.Izvor
FROM planiranje.tmpTeretnicaStavke s
JOIN planiranje.tmpTeretnicaStavke o ON o.BrojTeretnice = 5744 AND o.BrojKola = s.BrojKola AND o.RB BETWEEN 19 AND 24
WHERE s.BrojTeretnice = 6190 AND @n4 = 6
  AND (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6190) = 6
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice = 6189 AND x.BrojKola = s.BrojKola);
SET @n5 = @@ROWCOUNT;
UPDATE planiranje.tmpTeretnicaStavke SET Primedba = N'Kragujevac' WHERE BrojTeretnice = 6189 AND RB BETWEEN 1 AND 12 AND ISNULL(Primedba, N'') = N'' AND @n5 = 6;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 6189, Izmenjeno = SYSDATETIME() WHERE ID = 6190 AND ISNULL(Zamenjena, 0) = 0 AND @n5 = 6;
SET @n6 = @@ROWCOUNT;
UPDATE planiranje.tmpTeretnica SET Napomena = LEFT(@V + N' (A2): jedan voz za tri stanice – 12 Kragujevac, 6 Madžari (MK, tranzit, uputna Preševo gr.), 6 Beograd Centar (iz 6190)'
       + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE N' | ' + Napomena END, 2000), Izmenjeno = SYSDATETIME()
WHERE ID = 6189 AND @n6 = 1;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 5812, 6189, N'BrojKola', NULL, s.BrojKola, s.DokumentID, 'ISPRAVKA', @V + N' (A2): kola Beograd Centar (6190), RB ' + CONVERT(nvarchar(5), s.RB), SYSDATETIME(), 'Agent'
FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 6189 AND s.RB BETWEEN 19 AND 24 AND @n6 = 1;
-- (d) 6310 → 5812, dokumenti i događaji
UPDATE planiranje.tmpDokument SET JobID = 5812 WHERE JobID = 6310 AND @n6 = 1;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 5812 WHERE JobID = 6310 AND @n6 = 1;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 5812,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 5812: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 5812 (' + @V + N', A2): isti voz (Trasporto N. 449687) – 24 kola za tri stanice, jedan posao (odluka 21.12.)'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 6310 AND PripojenPoslu IS NULL AND @n6 = 1;
SET @n7 = @@ROWCOUNT;
-- (e) mase 5812 iz r25 tri lista
UPDATE planiranje.tmpJobs SET BrojKola1 = 24, Neto1 = 670.183, Tara1 = 575.560, Bruto1 = 1245.743,
       Napomena = LEFT(N'INTERNO (' + @V + N', A2): 6 kola za Madžari (MK) – tranzit kroz Srbiju (uputna stavki Preševo gr.); 6 kola Beograd Centar; 12 Kragujevac'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 5812 AND BrojKola1 = 18 AND Neto1 = 316.096 AND @n7 = 1;
SET @n8 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 5812, NULL, k, s, n, 53465, 'ISPRAVKA', @V + N' (A2): r25 tri lista (Kragujevac, Madžari, Beograd); 6310 pripojen', SYSDATETIME(), 'Agent'
FROM (VALUES (N'BrojKola1', N'18', N'24'), (N'Neto1', N'316.096', N'670.183'), (N'Tara1', N'284.040', N'575.560'), (N'Bruto1', N'600.136', N'1245.743')) x(k, s, n) WHERE @n8 = 1;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 6310, NULL, N'PripojenPoslu', NULL, N'5812', NULL, 'ISPRAVKA', @V + N' (A2): jedan voz = jedan posao', SYSDATETIME(), 'Agent' WHERE @n8 = 1;

-- ---------------------------------------------------------------- A4: 8548 (primer, ne pošiljka) – brisanje
DECLARE @dok8548 TABLE (ID int);
INSERT @dok8548 SELECT ID FROM planiranje.tmpDokument WHERE JobID = 8548;
DECLARE @ok8548 bit = CASE WHEN @rucno = 0
    AND EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 8548 AND Izvor = 'Agent' AND NajavaID1 IS NULL AND NajavaID2 IS NULL)
    AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE PripojenPoslu = 8548)
    AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 8548)
    AND (SELECT COUNT(*) FROM @dok8548) = 7
    AND NOT EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 8548 AND ISNULL(Naslov, N'') <> N'PRIMER ID 241940') THEN 1 ELSE 0 END;
DELETE FROM planiranje.tmpJobsDogadjaj WHERE JobID = 8548 AND @ok8548 = 1;
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 8548 AND @ok8548 = 1;
DELETE FROM planiranje.tmpJobsIstorija WHERE JobID = 8548 AND @ok8548 = 1;
UPDATE planiranje.tmpJobs SET PoslednjiDokumentID = NULL WHERE ID = 8548 AND @ok8548 = 1;
UPDATE planiranje.tmpDokument SET JobID = NULL, KljucPosiljke = NULL WHERE JobID = 8548 AND @ok8548 = 1;
DELETE FROM planiranje.tmpJobs WHERE ID = 8548 AND Izvor = 'Agent' AND @ok8548 = 1;
SET @n9 = @@ROWCOUNT;
-- dokumenti: brišu se samo oni na koje ništa drugo ne pokazuje
DELETE d FROM planiranje.tmpDokument d
WHERE d.ID IN (SELECT ID FROM @dok8548) AND @n9 = 1 AND d.JobID IS NULL
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs x WHERE x.PoslednjiDokumentID = d.ID)
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica x WHERE x.DokumentID = d.ID)
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke x WHERE x.DokumentID = d.ID)
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj x WHERE x.DokumentID = d.ID)
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje x WHERE x.DokumentID = d.ID)
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsIstorija x WHERE x.DokumentID = d.ID);
SET @n10 = @@ROWCOUNT;

-- ---------------------------------------------------------------- provera
SELECT N'POSLE' Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, OtpravnaID, UputnaID, Stanica2ID, BrojKola1, Neto1, Tara1, Bruto1, NajavaID1, Izmenio
FROM planiranje.tmpJobs WHERE ID IN (8857, 8858, 8859, 8860, 5812, 6310, 8548);
SELECT N'POSLE' Stanje, s.Uputna, COUNT(*) Kola, SUM(s.Neto) Neto, SUM(ISNULL(s.Tara, 0)) Tara FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 6189 GROUP BY s.Uputna;
SELECT @n1 N57, @n2 N58, @n3 A2_neto, @n4 A2_madzari, @n5 A2_beograd, @n6 A2_6190, @n7 A2_6310, @n8 A2_mase, @n9 A4_posao, @n10 A4_dokumenti;

DECLARE @Greske TABLE (Opis nvarchar(400));
IF @rucno > 0 INSERT @Greske VALUES (N'ručno menjana polja / najave: ' + CONVERT(nvarchar(10), @rucno));
IF ISNULL(@n1, 0) <> 1 INSERT @Greske VALUES (N'N57: 8857 nije pripojen');
IF ISNULL(@n2, 0) <> 1 INSERT @Greske VALUES (N'N58: 8860 nije pripojen');
IF ISNULL(@n3, 0) <> 18 OR ISNULL(@n4, 0) <> 6 OR ISNULL(@n5, 0) <> 6 OR ISNULL(@n6, 0) <> 1 OR ISNULL(@n7, 0) <> 1 OR ISNULL(@n8, 0) <> 1 INSERT @Greske VALUES (N'A2 nije potpun');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6189) <> 24 INSERT @Greske VALUES (N'A2: 6189 nema 24 stavke');
IF (SELECT SUM(Neto) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6189) <> 670.183 INSERT @Greske VALUES (N'A2: zbir neta 6189 nije 670,183');
IF (SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 6189) <> 24 INSERT @Greske VALUES (N'A2: ista kola dvaput u 6189');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 5812 AND ABS(Neto1 + Tara1 - Bruto1) > 0.001) INSERT @Greske VALUES (N'A2: bruto ≠ neto + tara');
IF ISNULL(@n9, 0) <> 1 OR EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 8548) INSERT @Greske VALUES (N'A4: 8548 nije obrisan');
IF ISNULL((SELECT ISNULL(CAST(StanjeGrupe1 AS nvarchar(50)), N'') + N'|' + ISNULL(CAST(StanjeGrupe2 AS nvarchar(50)), N'') + N'|' + ISNULL(CAST(PripojenPoslu AS nvarchar(20)), N'') + N'|' + ISNULL(CAST(BrojKola1 AS nvarchar(20)), N'') + N'|' + ISNULL(CAST(Neto1 AS nvarchar(40)), N'') + N'|' + ISNULL(CAST(Bruto1 AS nvarchar(40)), N'') + N'|' + ISNULL(CAST(NajavaID1 AS nvarchar(20)), N'') + N'|' + ISNULL(CAST(Izmenio AS nvarchar(100)), N'') + N'|' + ISNULL(CONVERT(nvarchar(30), Izmenjeno, 121), N'') FROM planiranje.tmpJobs WHERE ID = 8859), N'') <> ISNULL(@j8859, N'-')
    INSERT @Greske VALUES (N'8859 (NajavaID) je promenjen');
IF EXISTS (SELECT 1 FROM @Greske) SELECT * FROM @Greske;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
