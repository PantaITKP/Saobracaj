-- Ispravka 3.8.3, F (PROMPT_v3.8.3, odeljak S). Menja samo semu planiranje; generisano iz stanja od 26.12.2026.
-- 4835 / 6715 / 3471. Dolazak 281E na Rimske Sanceve (CIT 7 281.1E-KP-12-26, UID 3763 i 3906: uputna Rimski Sancevi, Agroglobe, ulaz Sid): spisak Poggio Rusco-Odzaci from the train ex281 iz UID 3763 ima 24 prazna kola, 482.970 kg - teretnica 9256 je imala sadrzaj odlaska (neto 1643,1).
-- Odlazak 306F (UID 4847, CIT-23 for the train no. 306): 24 kola 1.643,1 / 482,97 t (9257). 6715 ima ista 24 kola -> PRIPOJEN 4835; UputnaID 480 koju je unela teodora 23.12. 15:35 prenosi se na 4835 kao rucna vrednost.
-- 3471 (285E, UID 2041, 28 kola, 561,190 t): teretnica 9259 je spisak voza 306 (UID 4847/4900) i pripada poslu 4835.
-- Rezervne kopije: planiranje.bkp_383_F_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.3', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_383_F_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_383_F_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (4835, 6715, 3471);
IF OBJECT_ID('planiranje.bkp_383_F_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_383_F_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (4835, 6715, 3471);
IF OBJECT_ID('planiranje.bkp_383_F_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_383_F_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (4835, 6715, 3471));
IF OBJECT_ID('planiranje.bkp_383_F_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_383_F_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (4835, 6715, 3471);
IF OBJECT_ID('planiranje.bkp_383_F_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_383_F_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (4835, 6715, 3471);
IF OBJECT_ID('planiranje.bkp_383_F_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_383_F_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (4835, 6715, 3471) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (4835, 6715, 3471)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (4835, 6715, 3471);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (4835, 6715, 3471) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 4835 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-23 13:47:50') INSERT @Greske VALUES (N'4835: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 6715 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-23 15:35:32') INSERT @Greske VALUES (N'6715: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 3471 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-23 15:05:20') INSERT @Greske VALUES (N'3471: stanje je promenjeno posle pripreme ili ima najavu');

DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9256;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT * FROM (VALUES
  (1, 9256, NULL, NULL, N'33840764636-7', N'T', 4.00, 14.800, 19.875, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (2, 9256, NULL, NULL, N'33870762540-0', N'T', 4.00, 14.400, 20.140, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (3, 9256, NULL, NULL, N'33870664833-8', N'T', 4.00, 14.800, 19.700, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (4, 9256, NULL, NULL, N'37840764081-2', N'T', 4.00, 14.800, 19.760, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (5, 9256, NULL, NULL, N'33870762531-9', N'T', 4.00, 14.400, 20.300, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (6, 9256, NULL, NULL, N'33870768144-5', N'T', 4.00, 14.800, 20.200, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (7, 9256, NULL, NULL, N'33870664594-6', N'T', 4.00, 16.000, 20.900, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (8, 9256, NULL, NULL, N'37840764980-5', N'T', 4.00, 14.800, 19.780, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (9, 9256, NULL, NULL, N'33840764340-6', N'T', 4.00, 14.400, 20.340, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (10, 9256, NULL, NULL, N'33870762550-9', N'T', 4.00, 14.400, 20.240, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (11, 9256, NULL, NULL, N'33840764599-7', N'T', 4.00, 14.800, 19.860, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (12, 9256, NULL, NULL, N'33870768137-9', N'T', 4.00, 14.800, 20.200, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (13, 9256, NULL, NULL, N'33870664835-3', N'T', 4.00, 14.800, 19.645, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (14, 9256, NULL, NULL, N'33840764349-7', N'T', 4.00, 14.400, 20.340, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (15, 9256, NULL, NULL, N'33840764596-3', N'T', 4.00, 14.800, 19.865, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (16, 9256, NULL, NULL, N'33840764336-4', N'T', 4.00, 14.400, 20.360, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (17, 9256, NULL, NULL, N'33870664583-9', N'T', 4.00, 16.000, 20.900, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (18, 9256, NULL, NULL, N'33879334052-6', N'U', 4.00, 14.900, 20.260, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (19, 9256, NULL, NULL, N'33870664837-9', N'T', 4.00, 14.800, 19.730, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (20, 9256, NULL, NULL, N'33870762562-4', N'T', 4.00, 14.400, 20.180, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (21, 9256, NULL, NULL, N'33840764642-5', N'T', 4.00, 14.800, 19.835, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (22, 9256, NULL, NULL, N'33840764634-2', N'T', 4.00, 14.800, 19.860, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (23, 9256, NULL, NULL, N'33870762519-4', N'T', 4.00, 14.400, 20.380, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent'),
  (24, 9256, NULL, NULL, N'33870762516-0', N'T', 4.00, 14.350, 20.320, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 480, 296, NULL, NULL, 0.00, 296, 480, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 40114, 'Agent')) x(RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor);
SET @n = @@ROWCOUNT; IF @n <> 24 INSERT @Greske VALUES (N'stavke 9256: ' + CONVERT(nvarchar(10), @n) + N' umesto 24');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4835, 9256, N'Stavke', N'24', N'24', 40114, 'ISPRAVKA', @V + N': dolazak 24 prazna kola redom spiska ex281 (UID 3763)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET DokumentID = 40114, Izmenjeno = SYSDATETIME() WHERE ID = 9256;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9256: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 9257, Izmenjeno = SYSDATETIME() WHERE ID = 9258;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9258 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 9257 WHERE TeretnicaID = 9258;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (6715, 9258, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': isti odlazak 306F (posao 6715)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 9257, Izmenjeno = SYSDATETIME() WHERE ID = 9259;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9259 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 9257 WHERE TeretnicaID = 9259;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3471, 9259, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': spisak voza 306, pripada poslu 4835 (UID 4847/4900)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET JobID = 4835, Izmenjeno = SYSDATETIME() WHERE ID = 9259;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9259: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET JobID = 4835 WHERE ID IN (55733, 55734) AND JobID = 3471;
UPDATE planiranje.tmpJobs SET Tara1 = 482.970, Bruto1 = 482.970, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 4835;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 4835: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4835, NULL, N'Tara1', N'562.770', N'482.970', 40114, 'ISPRAVKA', @V + N': spisak dolaska 24 kola, 482.970 kg (UID 3763)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'482.970', DokumentID = 40114, Izmenjeno = SYSDATETIME() WHERE JobID = 4835 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4835, NULL, N'Bruto1', N'562.770', N'482.970', 40114, 'ISPRAVKA', @V + N': spisak dolaska 24 kola, 482.970 kg (UID 3763)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'482.970', DokumentID = 40114, Izmenjeno = SYSDATETIME() WHERE JobID = 4835 AND Kolona = N'Bruto1' AND RucnoIzmenjeno = 0;
-- ---- rucna UputnaID (teodora) prenosi se na 4835
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'480', RucnoIzmenjeno = 1, Izmenio = N'teodora', Izmenjeno = SYSDATETIME() WHERE JobID = 4835 AND Kolona = N'UputnaID';
IF @@ROWCOUNT = 0 INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, Kandidati, RucnoIzmenjeno, Izmenjeno, Izvor, Izmenio)
    SELECT 4835, NULL, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, Kandidati, 1, SYSDATETIME(), Izvor, Izmenio FROM planiranje.tmpJobsPolje WHERE JobID = 6715 AND Kolona = N'UputnaID' AND RucnoIzmenjeno = 1;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4835, NULL, N'UputnaID', N'480', N'480', NULL, 'ISPRAVKA', @V + N': rucna vrednost (teodora, 23.12. 15:35, posao 6715) preneta', SYSDATETIME(), 'Agent');
-- ---- 6715 PRIPOJEN 4835
UPDATE planiranje.tmpDokument SET JobID = 4835 WHERE JobID = 6715;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 4835 WHERE JobID = 6715;
UPDATE planiranje.tmpTeretnica SET JobID = 4835, Izmenjeno = SYSDATETIME() WHERE JobID = 6715;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 4835,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 4835: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 4835 (' + @V + N'): isti odlazak 306F, 24/24 kola (UID 4862/4893)' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 6715 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'6715 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (6715, NULL, N'PripojenPoslu', NULL, N'4835', NULL, 'ISPRAVKA', @V + N': isti odlazak 306F, 24/24 kola (UID 4862/4893)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET BrojKola1 = 28, Duzina1 = 411.90, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 3471;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 3471: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3471, NULL, N'BrojKola1', N'24', N'28', 23014, 'ISPRAVKA', @V + N': dolazak 285E ima 28 kola (UID 2041); spisak voza 306 pripada poslu 4835', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'28', DokumentID = 23014, Izmenjeno = SYSDATETIME() WHERE JobID = 3471 AND Kolona = N'BrojKola1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (3471, NULL, N'Duzina1', N'765.95', N'411.90', 23014, 'ISPRAVKA', @V + N': dolazak 285E ima 28 kola (UID 2041); spisak voza 306 pripada poslu 4835', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'411.90', DokumentID = 23014, Izmenjeno = SYSDATETIME() WHERE JobID = 3471 AND Kolona = N'Duzina1' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = 4835 AND Kolona = N'UputnaID' AND Vrednost = N'480' AND RucnoIzmenjeno = 1), -1) <> 1 INSERT @Greske VALUES (N'provera – 4835: rucna UputnaID');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 6715 AND PripojenPoslu = 4835 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 6715 nije pripojen 4835');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 4835 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 4835: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9256 AND RB BETWEEN 1 AND 24), -1) <> 24 INSERT @Greske VALUES (N'provera – 9256: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9256), -1) <> 24 INSERT @Greske VALUES (N'provera – 9256: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9256), -1) <> 24 INSERT @Greske VALUES (N'provera – 9256: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9256), -1) <> 0 INSERT @Greske VALUES (N'provera – 9256: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9256), -1) <> 482.97 INSERT @Greske VALUES (N'provera – 9256: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 4835 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 4835: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9257 AND RB BETWEEN 1 AND 24), -1) <> 24 INSERT @Greske VALUES (N'provera – 9257: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9257), -1) <> 24 INSERT @Greske VALUES (N'provera – 9257: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9257), -1) <> 24 INSERT @Greske VALUES (N'provera – 9257: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9257), -1) <> 1643.1 INSERT @Greske VALUES (N'provera – 9257: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9257), -1) <> 482.97 INSERT @Greske VALUES (N'provera – 9257: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9257), -1) <> 354.05 INSERT @Greske VALUES (N'provera – 9257: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3471 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 3471: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3369 AND RB BETWEEN 1 AND 28), -1) <> 28 INSERT @Greske VALUES (N'provera – 3369: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3369), -1) <> 28 INSERT @Greske VALUES (N'provera – 3369: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3369), -1) <> 28 INSERT @Greske VALUES (N'provera – 3369: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3369), -1) <> 0 INSERT @Greske VALUES (N'provera – 3369: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3369), -1) <> 561.19 INSERT @Greske VALUES (N'provera – 3369: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4835 AND BrojKola1 = 24), -1) <> 1 INSERT @Greske VALUES (N'provera – 4835: BrojKola1 nije 24');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4835 AND Bruto1 = 482.97), -1) <> 1 INSERT @Greske VALUES (N'provera – 4835: Bruto1 nije 482.97');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4835 AND Bruto2 = 2126.07), -1) <> 1 INSERT @Greske VALUES (N'provera – 4835: Bruto2 nije 2126.07');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4835 AND UputnaID = 480), -1) <> 1 INSERT @Greske VALUES (N'provera – 4835: UputnaID nije 480');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4835 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 4835: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 4835 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 4835: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3471 AND BrojKola1 = 28), -1) <> 1 INSERT @Greske VALUES (N'provera – 3471: BrojKola1 nije 28');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3471 AND Bruto1 = 561.19), -1) <> 1 INSERT @Greske VALUES (N'provera – 3471: Bruto1 nije 561.19');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3471 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3471: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 3471 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 3471: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (4835, 6715, 3471);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (4835, 6715, 3471) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
