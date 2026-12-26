-- Ispravka 3.8.3, A (PROMPT_v3.8.3, odeljak S). Menja samo semu planiranje; generisano iz stanja od 26.12.2026.
-- 9431 + 9432 -> 9431: UID 4975 (24.12.), EXA 24499.pdf (14 kola) i EXA 24500.pdf (15 kola), r18 WAGENLISTE, r25 742.732,5 / 321.790 i 797.842,5 / 345.000 kg.
-- Jedan voz Lukavac - Chop, KP 052/26: 29 kola redom listova (24499, 24500); neto 1.540,569, tara 666,790, bruto 2.207,359 t, 407,16 m (CIT 23).
-- 4812 / 9431: UID 5003 (24.12. 10:56, new loaded train from Bosnia, ETA Subotica 27.12. 02:00) je u niti voza 4812 (predat 14.12.), a jedini voz sa listovima od 24.12. je 9431 (UID 4975).
-- ETA1 posla 4812 vraca se na 14.12. 02:00 (vrednost od 13.12.), a dogadjaj 16348 i ETA1 27.12. 02:00 idu na 9431.
-- Rezervne kopije: planiranje.bkp_383_A_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.3', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_383_A_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_383_A_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (9431, 9432, 4812);
IF OBJECT_ID('planiranje.bkp_383_A_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_383_A_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (9431, 9432, 4812);
IF OBJECT_ID('planiranje.bkp_383_A_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_383_A_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (9431, 9432, 4812));
IF OBJECT_ID('planiranje.bkp_383_A_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_383_A_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (9431, 9432, 4812);
IF OBJECT_ID('planiranje.bkp_383_A_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_383_A_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (9431, 9432, 4812);
IF OBJECT_ID('planiranje.bkp_383_A_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_383_A_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (9431, 9432, 4812) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (9431, 9432, 4812)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (9431, 9432, 4812);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (9431, 9432, 4812) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9431 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-25 10:32:33') INSERT @Greske VALUES (N'9431: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9432 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-24 09:39:07') INSERT @Greske VALUES (N'9432: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 4812 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-24 11:03:42') INSERT @Greske VALUES (N'4812: stanje je promenjeno posle pripreme ili ima najavu');

DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9474;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT * FROM (VALUES
  (1, 9474, NULL, NULL, N'37805946192-1', N'E', 4.00, 14.040, 23.200, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (2, 9474, NULL, NULL, N'37805931042-5', N'E', 4.00, 14.040, 22.980, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (3, 9474, NULL, NULL, N'37805931536-6', N'E', 4.00, 14.040, 22.600, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (4, 9474, NULL, NULL, N'37805931408-8', N'E', 4.00, 14.040, 23.200, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (5, 9474, NULL, NULL, N'37805931051-6', N'E', 4.00, 14.040, 23.270, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (6, 9474, NULL, NULL, N'37805931312-2', N'E', 4.00, 14.040, 23.120, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (7, 9474, NULL, NULL, N'31805931483-7', N'E', 4.00, 14.040, 23.050, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (8, 9474, NULL, NULL, N'37805946101-2', N'E', 4.00, 14.040, 22.500, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (9, 9474, NULL, NULL, N'37805931061-5', N'E', 4.00, 14.040, 22.500, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (10, 9474, NULL, NULL, N'37805931418-7', N'E', 4.00, 14.040, 23.050, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (11, 9474, NULL, NULL, N'37805931537-4', N'E', 4.00, 14.040, 22.300, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (12, 9474, NULL, NULL, N'37805931241-3', N'E', 4.00, 14.040, 23.130, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (13, 9474, NULL, NULL, N'37805931192-8', N'E', 4.00, 14.040, 23.790, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (14, 9474, NULL, NULL, N'37805931521-8', N'E', 4.00, 14.040, 23.100, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56756, 'Agent'),
  (15, 9474, NULL, NULL, N'37805931175-3', N'E', 4.00, 14.040, 23.650, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (16, 9474, NULL, NULL, N'37805931026-8', N'E', 4.00, 14.040, 23.300, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (17, 9474, NULL, NULL, N'31805946153-9', N'E', 4.00, 14.040, 23.160, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (18, 9474, NULL, NULL, N'31805931135-3', N'E', 4.00, 14.040, 23.100, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (19, 9474, NULL, NULL, N'37805931468-2', N'E', 4.00, 14.040, 22.400, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (20, 9474, NULL, NULL, N'37805946147-5', N'E', 4.00, 14.040, 23.100, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (21, 9474, NULL, NULL, N'37805931126-6', N'E', 4.00, 14.040, 22.500, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (22, 9474, NULL, NULL, N'31805931489-4', N'E', 4.00, 14.040, 23.030, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (23, 9474, NULL, NULL, N'31805931172-6', N'E', 4.00, 14.040, 23.150, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (24, 9474, NULL, NULL, N'37805931109-2', N'E', 4.00, 14.040, 22.400, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (25, 9474, NULL, NULL, N'37805931352-8', N'E', 4.00, 14.040, 23.620, 52.605, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (26, 9474, NULL, NULL, N'37805931052-4', N'E', 4.00, 14.040, 22.950, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (27, 9474, NULL, NULL, N'37805931081-3', N'E', 4.00, 14.040, 22.800, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (28, 9474, NULL, NULL, N'37805931085-4', N'E', 4.00, 14.040, 23.000, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent'),
  (29, 9474, NULL, NULL, N'37805931212-4', N'E', 4.00, 14.040, 22.840, 53.857, 0.00, 0.000, 0.00, 0.00, N'2836', 1623, 1413, NULL, NULL, 0.00, 1413, 463, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56757, 'Agent')) x(RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor);
SET @n = @@ROWCOUNT; IF @n <> 29 INSERT @Greske VALUES (N'stavke 9474: ' + CONVERT(nvarchar(10), @n) + N' umesto 29');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9431, 9474, N'Stavke', N'15', N'29', 56756, 'ISPRAVKA', @V + N': 29 kola po CIT 23 oba lista (EXA 24499 + EXA 24500)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 9474, Izmenjeno = SYSDATETIME() WHERE ID = 9475;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9475 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 9474 WHERE TeretnicaID = 9475;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9432, 9475, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': jedna teretnica voza (9474)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET Neto1 = 1540.569, Tara1 = 666.790, Bruto1 = 2207.359, Duzina1 = 407.16, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9431;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 9431: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9431, NULL, N'Neto1', N'797.839', N'1540.569', 56757, 'ISPRAVKA', @V + N': zbir CIT 23 oba lista (UID 4975)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1540.569', DokumentID = 56757, Izmenjeno = SYSDATETIME() WHERE JobID = 9431 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9431, NULL, N'Tara1', N'345.000', N'666.790', 56757, 'ISPRAVKA', @V + N': zbir CIT 23 oba lista (UID 4975)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'666.790', DokumentID = 56757, Izmenjeno = SYSDATETIME() WHERE JobID = 9431 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9431, NULL, N'Bruto1', N'1142.839', N'2207.359', 56757, 'ISPRAVKA', @V + N': zbir CIT 23 oba lista (UID 4975)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'2207.359', DokumentID = 56757, Izmenjeno = SYSDATETIME() WHERE JobID = 9431 AND Kolona = N'Bruto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9431, NULL, N'Duzina1', N'210.60', N'407.16', 56757, 'ISPRAVKA', @V + N': zbir CIT 23 oba lista (UID 4975)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'407.16', DokumentID = 56757, Izmenjeno = SYSDATETIME() WHERE JobID = 9431 AND Kolona = N'Duzina1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET ETA1 = N'2026-12-14 02:00:00', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 4812;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 4812: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (4812, NULL, N'ETA1', N'2026-12-27 02:00:00', N'2026-12-14 02:00:00', NULL, 'ISPRAVKA', @V + N': ETA 27.12. 02:00 iz UID 5003 je voz 9431; vracena vrednost od 13.12.', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'2026-12-14 02:00:00', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 4812 AND Kolona = N'ETA1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET ETA1 = N'2026-12-27 02:00:00', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9431;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 9431: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9431, NULL, N'ETA1', NULL, N'2026-12-27 02:00:00', NULL, 'ISPRAVKA', @V + N': ETA Subotica 27.12. 02:00 (UID 5003)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'2026-12-27 02:00:00', DokumentID = NULL, Izmenjeno = SYSDATETIME() WHERE JobID = 9431 AND Kolona = N'ETA1' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 9431 WHERE ID = 16348 AND JobID = 4812;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'dogadjaj 16348: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
-- ---- 9432 PRIPOJEN 9431
UPDATE planiranje.tmpDokument SET JobID = 9431 WHERE JobID = 9432;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 9431 WHERE JobID = 9432;
UPDATE planiranje.tmpTeretnica SET JobID = 9431, Izmenjeno = SYSDATETIME() WHERE JobID = 9432;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 9431,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 9431: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 9431 (' + @V + N'): drugi list istog voza (EXA 24499.pdf, 14 kola), UID 4975' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9432 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'9432 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9432, NULL, N'PripojenPoslu', NULL, N'9431', NULL, 'ISPRAVKA', @V + N': drugi list istog voza (EXA 24499.pdf, 14 kola), UID 4975', SYSDATETIME(), 'Agent');

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9432 AND PripojenPoslu = 9431 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 9432 nije pripojen 9431');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 9431 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 9431: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9474 AND RB BETWEEN 1 AND 29), -1) <> 29 INSERT @Greske VALUES (N'provera – 9474: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9474), -1) <> 29 INSERT @Greske VALUES (N'provera – 9474: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9474), -1) <> 29 INSERT @Greske VALUES (N'provera – 9474: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9474), -1) <> 1540.569 INSERT @Greske VALUES (N'provera – 9474: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9474), -1) <> 666.79 INSERT @Greske VALUES (N'provera – 9474: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9474), -1) <> 407.16 INSERT @Greske VALUES (N'provera – 9474: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9431 AND BrojKola1 = 29), -1) <> 1 INSERT @Greske VALUES (N'provera – 9431: BrojKola1 nije 29');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9431 AND Bruto1 = 2207.359), -1) <> 1 INSERT @Greske VALUES (N'provera – 9431: Bruto1 nije 2207.359');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9431 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 9431: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9431 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 9431: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (9431, 9432, 4812);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (9431, 9432, 4812) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
