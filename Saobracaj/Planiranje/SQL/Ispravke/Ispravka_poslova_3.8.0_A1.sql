-- Ispravka 3.8.0, A1 (odgovor korisnika na pitanje iz 3.7.0: kasniji obrt sa samo odlaskom i drugom oznakom ne blokira par 3496 + 3699).
-- Posle postavljanja 3.8.0 (23.12. 00:10) noćna provera na suvo i dalje daje samo predlog: ista 17 kola su aktivna i u poslu 8652
-- (dolazak 20.12. – sledeći obrt, posle odlaska 3699 07.12.). Zaštita „ista kola u trećem poslu“ ne razlikuje kasniji obrt (predlog za 3.8.1).
-- Spajanje: 3699 (grupa 2, odlazak 008NISBAR26, Niš 225 → Bar) se pripaja poslu 3496 (grupa 1, dolazak 007BARNIS26, Niš 226; Niš = Niš ranžirna, A6a 3.6.0).
-- Isto pravilo kao kod (ParoviPoslova.PlanSpajanja + SpojiPoslove, g = 2): kolone grupe 2 i strane grupe 2 (UputnaID, Stanica3ID, PredajeOperateruID),
-- pošiljalac/primalac grupe 2 iz 3699 kada nisu prazne; zajedničke kolone samo kada su prazne u 3496; StanjeGrupe2 = STIGLA; teretnice, dokumenti, događaji
-- i zapisi TL prelaze na 3496; 3699 se NE briše – PRIPOJEN (PripojenPoslu = 3496).
-- STOP (ništa se ne menja) ako: NajavaID na bilo kom poslu, ručno menjano polje, 3699 već pripojen, 3496 nema StanjeGrupe2 = CEKA, 3699 nema StanjeGrupe1 = CEKA.
-- Izmenio = 'Ispravka 3.8.0', istorija razlog ISPRAVKA. Rezervne kopije: planiranje.bkp_380_A1_tmpJobs, _tmpTeretnica, _tmpDokument, _tmpJobsDogadjaj, _tmpJobsPolje.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.0';
DECLARE @K int = 3496, @D int = 3699;

IF OBJECT_ID('planiranje.bkp_380_A1_tmpJobs') IS NULL
    SELECT j.* INTO planiranje.bkp_380_A1_tmpJobs FROM planiranje.tmpJobs j WHERE j.ID IN (3496, 3699);
IF OBJECT_ID('planiranje.bkp_380_A1_tmpTeretnica') IS NULL
    SELECT t.* INTO planiranje.bkp_380_A1_tmpTeretnica FROM planiranje.tmpTeretnica t WHERE t.JobID IN (3496, 3699);
IF OBJECT_ID('planiranje.bkp_380_A1_tmpDokument') IS NULL
    SELECT d.* INTO planiranje.bkp_380_A1_tmpDokument FROM planiranje.tmpDokument d WHERE d.JobID IN (3496, 3699);
IF OBJECT_ID('planiranje.bkp_380_A1_tmpJobsDogadjaj') IS NULL
    SELECT e.* INTO planiranje.bkp_380_A1_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj e WHERE e.JobID IN (3496, 3699);
IF OBJECT_ID('planiranje.bkp_380_A1_tmpJobsPolje') IS NULL
    SELECT p.* INTO planiranje.bkp_380_A1_tmpJobsPolje FROM planiranje.tmpJobsPolje p WHERE p.JobID IN (3496, 3699);

SELECT N'PRE' Stanje, ID, VrstaPosla, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, PosiljalacID2, PrimalacID2,
       BrojKola1, Neto1, BrojKola2, Neto2, Bruto2, Tara2, Referenca, Izmenio
FROM planiranje.tmpJobs WHERE ID IN (3496, 3699);
SELECT N'PRE' Stanje, JobID, COUNT(*) Teretnica FROM planiranje.tmpTeretnica WHERE JobID IN (3496, 3699) GROUP BY JobID;
SELECT N'PRE' Stanje, JobID, COUNT(*) Dokumenata FROM planiranje.tmpDokument WHERE JobID IN (3496, 3699) GROUP BY JobID;

BEGIN TRANSACTION;
DECLARE @stop int =
      (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID IN (3496, 3699) AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
    + (SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID IN (3496, 3699) AND RucnoIzmenjeno = 1)
    + (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID IN (3496, 3699) AND Razlog = 'RUCNO')
    + CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3699 AND PripojenPoslu IS NULL AND StanjeGrupe1 = N'CEKA' AND StanjeGrupe2 = N'STIGLA') THEN 0 ELSE 1 END
    + CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3496 AND PripojenPoslu IS NULL AND StanjeGrupe1 = N'STIGLA' AND StanjeGrupe2 = N'CEKA') THEN 0 ELSE 1 END
    + CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE PripojenPoslu = 3699) THEN 1 ELSE 0 END;
DECLARE @n1 int = 0, @n2 int = 0, @n3 int = 0, @n4 int = 0, @n5 int = 0, @n6 int = 0;

-- vrsta posla: grupa sa samo praznim kolima (VRNP 992x) = CUV, inače CIM (isto kao SpojiPoslove kada zapisi TL ne daju vrstu)
DECLARE @o1 nvarchar(3) = CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice
                                            WHERE t.JobID IN (3496, 3699) AND t.Grupa = 1 AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(s.VRNP, '') NOT LIKE '992%') THEN N'CIM' ELSE N'CUV' END;
DECLARE @o2 nvarchar(3) = CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice
                                            WHERE t.JobID IN (3496, 3699) AND t.Grupa = 2 AND ISNULL(t.Zamenjena, 0) = 0 AND ISNULL(s.VRNP, '') NOT LIKE '992%') THEN N'CIM' ELSE N'CUV' END;

-- kolone posla koji ostaje (pre izmene) – za istoriju
SELECT * INTO #pre FROM planiranje.tmpJobs WHERE ID = 3496;

UPDATE k SET
    NHM2 = ISNULL(d.NHM2, k.NHM2), Bruto2 = ISNULL(d.Bruto2, k.Bruto2), BrojKola2 = ISNULL(d.BrojKola2, k.BrojKola2), Duzina2 = ISNULL(d.Duzina2, k.Duzina2),
    Neto2 = ISNULL(d.Neto2, k.Neto2), RIDBroj2 = ISNULL(NULLIF(d.RIDBroj2, N''), k.RIDBroj2), OMBroj2 = ISNULL(NULLIF(d.OMBroj2, N''), k.OMBroj2),
    SerijaKola2 = ISNULL(NULLIF(d.SerijaKola2, N''), k.SerijaKola2), Tara2 = ISNULL(d.Tara2, k.Tara2),
    UputnaID = ISNULL(d.UputnaID, k.UputnaID), Stanica3ID = ISNULL(d.Stanica3ID, k.Stanica3ID), PredajeOperateruID = ISNULL(d.PredajeOperateruID, k.PredajeOperateruID),
    PosiljalacID2 = ISNULL(d.PosiljalacID2, k.PosiljalacID2), PrimalacID2 = ISNULL(d.PrimalacID2, k.PrimalacID2),
    PlatilacID = ISNULL(k.PlatilacID, d.PlatilacID), OrganizatorID = ISNULL(k.OrganizatorID, d.OrganizatorID), TipPrevozaID = ISNULL(k.TipPrevozaID, d.TipPrevozaID),
    BrojPonude = ISNULL(NULLIF(k.BrojPonude, N''), d.BrojPonude), Referenca = ISNULL(NULLIF(k.Referenca, N''), d.Referenca),
    PredajePartneruID = ISNULL(k.PredajePartneruID, d.PredajePartneruID), ETD = ISNULL(k.ETD, d.ETD), Status = ISNULL(k.Status, d.Status),
    KPTovarniList = CASE WHEN ISNULL(d.KPTovarniList, 0) = 1 THEN 1 ELSE k.KPTovarniList END,
    ImaGreske = CASE WHEN ISNULL(d.ImaGreske, 0) = 1 THEN 1 ELSE k.ImaGreske END,
    NapomenaKorisnika2 = ISNULL(NULLIF(k.NapomenaKorisnika2, N''), d.NapomenaKorisnika2),
    StanjeGrupe2 = N'STIGLA', VrstaPosla = @o1 + N'-' + @o2,
    Napomena = LEFT(N'Spojen sa poslom 3699 (grupa 2): ' + @V + N' (A1, odluka korisnika iz 3.7.0) – 17/18 istih kola, primalac dolaska = pošiljalac odlaska (2109 MBOX), ponuda 8926; posao 8652 (dolazak 20.12.) je sledeći obrt'
               + CASE WHEN ISNULL(k.Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + k.Napomena END, 2000),
    Izmenio = @V, Izmenjeno = SYSDATETIME()
FROM planiranje.tmpJobs k CROSS JOIN planiranje.tmpJobs d
WHERE k.ID = 3496 AND d.ID = 3699 AND @stop = 0;
SET @n1 = @@ROWCOUNT;

-- poreklo kolona koje su upisane prelazi sa 3699 (kao SpojiPoslove), pa zapisi TL kojih na 3496 nema
DECLARE @kol TABLE (Kolona nvarchar(128));
INSERT @kol (Kolona) VALUES (N'NHM2'), (N'Bruto2'), (N'BrojKola2'), (N'Duzina2'), (N'Neto2'), (N'RIDBroj2'), (N'OMBroj2'), (N'SerijaKola2'), (N'Tara2'),
    (N'UputnaID'), (N'Stanica3ID'), (N'PredajeOperateruID'), (N'PosiljalacID2'), (N'PrimalacID2');
DELETE p FROM planiranje.tmpJobsPolje p
WHERE p.JobID = 3496 AND p.TeretnicaID IS NULL AND p.Kolona IN (SELECT Kolona FROM @kol) AND @n1 = 1
  AND EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje q WHERE q.JobID = 3699 AND q.TeretnicaID IS NULL AND q.Kolona = p.Kolona);
UPDATE planiranje.tmpJobsPolje SET JobID = 3496 WHERE JobID = 3699 AND TeretnicaID IS NULL AND Kolona IN (SELECT Kolona FROM @kol) AND @n1 = 1;
UPDATE planiranje.tmpJobsPolje SET JobID = 3496
WHERE JobID = 3699 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%' AND @n1 = 1
  AND Kolona NOT IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = 3496 AND TeretnicaID IS NULL);
SET @n2 = @@ROWCOUNT;
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 3699 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%' AND @n1 = 1;
-- polja teretnica (TeretnicaID nije NULL) prate teretnicu
UPDATE planiranje.tmpJobsPolje SET JobID = 3496 WHERE JobID = 3699 AND TeretnicaID IS NOT NULL AND @n1 = 1;

-- teretnice, dokumenti, događaji
UPDATE planiranje.tmpTeretnica SET JobID = 3496 WHERE JobID = 3699 AND @n1 = 1;
SET @n3 = @@ROWCOUNT;
UPDATE planiranje.tmpDokument SET JobID = 3496 WHERE JobID = 3699 AND @n1 = 1;
SET @n4 = @@ROWCOUNT;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 3496 WHERE JobID = 3699 AND @n1 = 1;
SET @n5 = @@ROWCOUNT;

-- 3699 se zatvara (PRIPOJEN), ne briše
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = N'PRIPOJEN', PripojenPoslu = 3496,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 3496: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 3496 (' + @V + N', A1, grupa 2): dolazak 007BARNIS26 i odlazak 008NISBAR26 istih kola = jedan posao (odluka korisnika iz 3.7.0)'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3699 AND @n1 = 1;
SET @n6 = @@ROWCOUNT;

-- istorija: kolone koje su promenjene na 3496 i red na oba posla
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 3496, NULL, x.k, x.s, x.n, NULL, 'ISPRAVKA', @V + N' (A1): iz posla 3699 (grupa 2)', SYSDATETIME(), 'Agent'
FROM #pre p CROSS JOIN planiranje.tmpJobs j
CROSS APPLY (VALUES
    (N'UputnaID', CONVERT(nvarchar(50), p.UputnaID), CONVERT(nvarchar(50), j.UputnaID)),
    (N'Stanica3ID', CONVERT(nvarchar(50), p.Stanica3ID), CONVERT(nvarchar(50), j.Stanica3ID)),
    (N'BrojKola2', CONVERT(nvarchar(50), p.BrojKola2), CONVERT(nvarchar(50), j.BrojKola2)),
    (N'Neto2', CONVERT(nvarchar(50), p.Neto2), CONVERT(nvarchar(50), j.Neto2)),
    (N'Tara2', CONVERT(nvarchar(50), p.Tara2), CONVERT(nvarchar(50), j.Tara2)),
    (N'Bruto2', CONVERT(nvarchar(50), p.Bruto2), CONVERT(nvarchar(50), j.Bruto2)),
    (N'PosiljalacID2', CONVERT(nvarchar(50), p.PosiljalacID2), CONVERT(nvarchar(50), j.PosiljalacID2)),
    (N'PrimalacID2', CONVERT(nvarchar(50), p.PrimalacID2), CONVERT(nvarchar(50), j.PrimalacID2)),
    (N'VrstaPosla', CONVERT(nvarchar(50), p.VrstaPosla), CONVERT(nvarchar(50), j.VrstaPosla)),
    (N'StanjeGrupe2', CONVERT(nvarchar(50), p.StanjeGrupe2), CONVERT(nvarchar(50), j.StanjeGrupe2))) x(k, s, n)
WHERE j.ID = 3496 AND @n6 = 1 AND ISNULL(x.s, N'') <> ISNULL(x.n, N'');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
SELECT 3699, NULL, N'PripojenPoslu', NULL, N'3496', NULL, 'ISPRAVKA', @V + N' (A1): jedan obrt – dolazak 3496 i odlazak 3699 istih kola', SYSDATETIME(), 'Agent' WHERE @n6 = 1;

-- provera
DECLARE @greska nvarchar(400) = NULL;
IF @stop > 0 SET @greska = N'STOP: najava, ručno polje ili stanje poslova nije očekivano – ništa nije menjano';
ELSE IF @n1 <> 1 OR @n6 <> 1 SET @greska = N'posao 3496 ili 3699 nije izmenjen';
ELSE IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3496 AND StanjeGrupe1 = N'STIGLA' AND StanjeGrupe2 = N'STIGLA' AND UputnaID = 27 AND BrojKola2 = 18 AND OtpravnaID = 27)
    SET @greska = N'3496 posle spajanja nema očekivane vrednosti (STIGLA/STIGLA, Otpravna 27, Uputna 27, BrojKola2 18)';
ELSE IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 3699) OR EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 3699)
    SET @greska = N'3699 još ima teretnicu ili dokument';
ELSE IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 3496 AND Grupa = 2) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 3496 AND Grupa = 1)
    SET @greska = N'3496 nema teretnicu obe grupe';

SELECT N'POSLE' Stanje, ID, VrstaPosla, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, PosiljalacID2, PrimalacID2,
       BrojKola1, Neto1, BrojKola2, Neto2, Bruto2, Tara2, Referenca, Izmenio
FROM planiranje.tmpJobs WHERE ID IN (3496, 3699);
SELECT N'POSLE' Stanje, JobID, Grupa, COUNT(*) Teretnica FROM planiranje.tmpTeretnica WHERE JobID IN (3496, 3699) GROUP BY JobID, Grupa;
SELECT @n1 Posao3496, @n2 PoljaTL, @n3 Teretnica, @n4 Dokumenata, @n5 Dogadjaja, @n6 Posao3699, ISNULL(@greska, N'provera prošla') Provera;

IF @greska IS NOT NULL BEGIN ROLLBACK TRANSACTION; SELECT N'ROLLBACK – ' + @greska Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT TRANSACTION; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK TRANSACTION; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
IF OBJECT_ID('tempdb..#pre') IS NOT NULL DROP TABLE #pre;
