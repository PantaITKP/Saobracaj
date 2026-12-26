-- Ispravka 3.8.3, D (PROMPT_v3.8.3, odeljak S). Menja samo semu planiranje; generisano iz stanja od 26.12.2026.
-- 9745 (UID 5178): dva lista CUV Louky nad Olsi - Bor teretna (SKM_...362.pdf 17 kola 687,9 t; SKM_...390.pdf 16 kola 637,3 t) su jedan voz: 33 kola, neto 1.325,2, tara 743,0, bruto 2.068,2 t (r25 i spisak oba lista). Platilac ostaje.
-- Rezervne kopije: planiranje.bkp_383_D_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.3', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_383_D_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_383_D_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (9745);
IF OBJECT_ID('planiranje.bkp_383_D_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_383_D_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (9745);
IF OBJECT_ID('planiranje.bkp_383_D_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_383_D_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (9745));
IF OBJECT_ID('planiranje.bkp_383_D_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_383_D_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (9745);
IF OBJECT_ID('planiranje.bkp_383_D_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_383_D_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (9745);
IF OBJECT_ID('planiranje.bkp_383_D_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_383_D_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (9745) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (9745)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (9745);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (9745) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9745 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-25 11:39:37') INSERT @Greske VALUES (N'9745: stanje je promenjeno posle pripreme ili ima najavu');

DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9799;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT * FROM (VALUES
  (1, 9799, NULL, NULL, N'33565424131-4', N'E', 4.00, NULL, 22.200, 40.050, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (2, 9799, NULL, NULL, N'31545949417-7', N'E', 4.00, NULL, 22.700, 40.200, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (3, 9799, NULL, NULL, N'31545969247-3', N'E', 4.00, NULL, 23.300, 39.850, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (4, 9799, NULL, NULL, N'31545964057-1', N'E', 4.00, NULL, 22.100, 40.250, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (5, 9799, NULL, NULL, N'31545964563-8', N'E', 4.00, NULL, 22.500, 40.000, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (6, 9799, NULL, NULL, N'31545947492-2', N'E', 4.00, NULL, 22.500, 40.300, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (7, 9799, NULL, NULL, N'33565424151-2', N'E', 4.00, NULL, 22.300, 41.400, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (8, 9799, NULL, NULL, N'31545964135-5', N'E', 4.00, NULL, 22.600, 40.800, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (9, 9799, NULL, NULL, N'31545963847-6', N'E', 4.00, 14.000, 22.800, 43.350, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (10, 9799, NULL, NULL, N'31545963873-2', N'E', 4.00, NULL, 22.100, 39.850, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (11, 9799, NULL, NULL, N'31545957856-5', N'E', 4.00, NULL, 21.800, 40.300, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (12, 9799, NULL, NULL, N'31545954744-6', N'E', 4.00, NULL, 22.200, 39.950, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (13, 9799, NULL, NULL, N'33565424209-8', N'E', 4.00, 14.040, 22.200, 41.000, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (14, 9799, NULL, NULL, N'31545947065-6', N'E', 4.00, NULL, 22.900, 40.250, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (15, 9799, NULL, NULL, N'33565424237-9', N'E', 4.00, NULL, 22.200, 40.750, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (16, 9799, NULL, NULL, N'31545966063-7', N'E', 4.00, NULL, 22.800, 39.700, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (17, 9799, NULL, NULL, N'31545966079-3', N'E', 4.00, NULL, 22.900, 39.900, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58268, 'Agent'),
  (18, 9799, NULL, NULL, N'33565424158-7', N'E', 4.00, NULL, 22.200, 39.350, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (19, 9799, NULL, NULL, N'31545956872-3', N'E', 4.00, 14.000, 22.200, 39.300, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (20, 9799, NULL, NULL, N'33565424002-7', N'E', 4.00, NULL, 22.900, 38.350, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (21, 9799, NULL, NULL, N'33565423964-9', N'E', 4.00, NULL, 22.900, 39.750, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (22, 9799, NULL, NULL, N'31545962883-2', N'E', 4.00, NULL, 22.600, 38.900, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (23, 9799, NULL, NULL, N'31545962457-5', N'E', 4.00, NULL, 22.600, 40.050, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (24, 9799, NULL, NULL, N'33565423891-4', N'E', 4.00, NULL, 22.700, 39.450, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (25, 9799, NULL, NULL, N'31545963268-5', N'E', 4.00, NULL, 22.600, 40.050, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (26, 9799, NULL, NULL, N'31545966040-5', N'E', 4.00, NULL, 22.400, 40.750, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (27, 9799, NULL, NULL, N'31545949211-4', N'E', 4.00, NULL, 22.700, 40.500, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (28, 9799, NULL, NULL, N'31545963445-9', N'E', 4.00, NULL, 22.700, 41.050, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (29, 9799, NULL, NULL, N'31545968163-3', N'E', 4.00, NULL, 23.100, 40.700, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (30, 9799, NULL, NULL, N'31545961550-8', N'E', 4.00, NULL, 22.600, 39.900, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (31, 9799, NULL, NULL, N'33565424118-1', N'E', 4.00, 14.040, 22.600, 39.550, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (32, 9799, NULL, NULL, N'31545953950-0', N'E', 4.00, NULL, 21.600, 40.200, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent'),
  (33, 9799, NULL, NULL, N'31545968080-9', N'E', 4.00, NULL, 22.500, 39.450, 0.00, 0.000, 0.00, 0.00, N'2704', 365, 56, NULL, NULL, 0.00, 56, 1290, NULL, N'501361', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58271, 'Agent')) x(RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor);
SET @n = @@ROWCOUNT; IF @n <> 33 INSERT @Greske VALUES (N'stavke 9799: ' + CONVERT(nvarchar(10), @n) + N' umesto 33');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9745, 9799, N'Stavke', N'17', N'33', 58268, 'ISPRAVKA', @V + N': 33 kola: 17 + 16 (oba lista)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 9799, Izmenjeno = SYSDATETIME() WHERE ID = 9800;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9800 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 9799 WHERE TeretnicaID = 9800;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9745, 9800, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': jedna teretnica voza (9799)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET BrojKola1 = 33, Neto1 = 1325.200, Tara1 = 743.000, Bruto1 = 2068.200, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9745;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 9745: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9745, NULL, N'BrojKola1', N'16', N'33', 58268, 'ISPRAVKA', @V + N': zbir oba lista (UID 5178)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'33', DokumentID = 58268, Izmenjeno = SYSDATETIME() WHERE JobID = 9745 AND Kolona = N'BrojKola1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9745, NULL, N'Neto1', N'637.300', N'1325.200', 58268, 'ISPRAVKA', @V + N': zbir oba lista (UID 5178)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1325.200', DokumentID = 58268, Izmenjeno = SYSDATETIME() WHERE JobID = 9745 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9745, NULL, N'Tara1', N'360.900', N'743.000', 58268, 'ISPRAVKA', @V + N': zbir oba lista (UID 5178)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'743.000', DokumentID = 58268, Izmenjeno = SYSDATETIME() WHERE JobID = 9745 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9745, NULL, N'Bruto1', N'998.200', N'2068.200', 58268, 'ISPRAVKA', @V + N': zbir oba lista (UID 5178)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'2068.200', DokumentID = 58268, Izmenjeno = SYSDATETIME() WHERE JobID = 9745 AND Kolona = N'Bruto1' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 9745 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 9745: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9799 AND RB BETWEEN 1 AND 33), -1) <> 33 INSERT @Greske VALUES (N'provera – 9799: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9799), -1) <> 33 INSERT @Greske VALUES (N'provera – 9799: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9799), -1) <> 33 INSERT @Greske VALUES (N'provera – 9799: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9799), -1) <> 1325.2 INSERT @Greske VALUES (N'provera – 9799: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9799), -1) <> 743.0 INSERT @Greske VALUES (N'provera – 9799: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9745 AND BrojKola1 = 33), -1) <> 1 INSERT @Greske VALUES (N'provera – 9745: BrojKola1 nije 33');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9745 AND Bruto1 = 2068.2), -1) <> 1 INSERT @Greske VALUES (N'provera – 9745: Bruto1 nije 2068.2');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9745 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 9745: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9745 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 9745: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (9745);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (9745) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
