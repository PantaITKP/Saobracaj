-- Ispravka 3.8.3, C (PROMPT_v3.8.3, odeljak S). Menja samo semu planiranje; generisano iz stanja od 26.12.2026.
-- 5813 / 9434 / 9435 / 9743 -> 5813. Dolazak: teretnica 5748 (UID 3603, Doc raf Euro Gas 1/2, 24 kola) vraca se kao aktivna; tara 5 kola koja je nedostajala i duzina jednih - iz K200.pdf (UID 5187, ista kola).
-- Odlazak Subotica - Zahony: UID 5187 K200.pdf i Kol65.pdf - 24 kola: 1-9 propilen (otpravljanje 186700, NHM 290122), 10-14 mix (186701, NHM 271119), 15-17 (186703) i 18-24 (186702) prazna neociscena.
-- K200: neto 588,55, tara 773,4, bruto 1.361,95 t. RID 23/1077 i 23/1965 na poslu i po kolima.
-- Rezervne kopije: planiranje.bkp_383_C_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.3', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_383_C_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_383_C_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (5813, 9434, 9435, 9743);
IF OBJECT_ID('planiranje.bkp_383_C_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_383_C_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (5813, 9434, 9435, 9743);
IF OBJECT_ID('planiranje.bkp_383_C_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_383_C_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (5813, 9434, 9435, 9743));
IF OBJECT_ID('planiranje.bkp_383_C_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_383_C_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (5813, 9434, 9435, 9743);
IF OBJECT_ID('planiranje.bkp_383_C_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_383_C_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (5813, 9434, 9435, 9743);
IF OBJECT_ID('planiranje.bkp_383_C_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_383_C_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (5813, 9434, 9435, 9743) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (5813, 9434, 9435, 9743)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (5813, 9434, 9435, 9743);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (5813, 9434, 9435, 9743) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 5813 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-25 09:32:17') INSERT @Greske VALUES (N'5813: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9434 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-24 11:03:36') INSERT @Greske VALUES (N'9434: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9435 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-24 11:11:06') INSERT @Greske VALUES (N'9435: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9743 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-25 09:32:17') INSERT @Greske VALUES (N'9743: stanje je promenjeno posle pripreme ili ima najavu');

DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT * FROM (VALUES
  (1, 5748, NULL, NULL, N'33807921246-4', N'Z', 4.00, 16.100, 29.900, 40.050, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (2, 5748, NULL, NULL, N'33807921505-3', N'Z', 4.00, 16.100, 31.500, 39.050, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (3, 5748, NULL, NULL, N'33807813934-6', N'Z', 4.00, 18.000, 33.450, 40.500, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (4, 5748, NULL, NULL, N'33807819011-7', N'Z', 4.00, 18.000, 33.350, 40.500, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (5, 5748, NULL, NULL, N'33807921217-5', N'Z', 4.00, 16.000, 30.000, 40.000, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (6, 5748, NULL, NULL, N'33807921385-0', N'Z', 4.00, 15.980, 31.350, 39.000, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (7, 5748, NULL, NULL, N'33807921408-0', N'Z', 4.00, 15.800, 31.250, 39.000, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (8, 5748, NULL, NULL, N'33807921456-9', N'Z', 4.00, 15.800, 31.400, 39.000, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (9, 5748, NULL, NULL, N'33807818119-9', N'Z', 4.00, 16.100, 33.050, 44.950, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (10, 5748, NULL, NULL, N'33807921236-5', N'Z', 4.00, 16.000, 29.950, 39.000, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (11, 5748, NULL, NULL, N'33807921274-6', N'Z', 4.00, 15.800, 31.750, 39.000, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (12, 5748, NULL, NULL, N'33807818414-4', N'Z', 4.00, 18.000, 32.950, 44.000, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (13, 5748, NULL, NULL, N'33807921467-6', N'Z', 4.00, 15.800, 31.250, 39.000, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (14, 5748, NULL, NULL, N'33807921494-0', N'Z', 4.00, 15.800, 31.200, 39.000, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (15, 5748, NULL, NULL, N'37807813005-1', N'Z', 4.00, 15.800, 33.950, 43.350, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (16, 5748, NULL, NULL, N'37847818493-0', N'Z', 4.00, 15.800, 32.200, 44.100, 0.00, 0.000, 0.00, 0.00, N'2901', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1077', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36893, 'Agent'),
  (17, 5748, NULL, NULL, N'33807818399-7', N'Z', 4.00, 18.000, 33.000, 43.550, 0.00, 0.000, 0.00, 0.00, N'2711', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1965', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36894, 'Agent'),
  (18, 5748, NULL, NULL, N'33807818411-0', N'Z', 4.00, 18.000, 32.700, 43.500, 0.00, 0.000, 0.00, 0.00, N'2711', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1965', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36894, 'Agent'),
  (19, 5748, NULL, NULL, N'33807819002-6', N'Z', 4.00, 18.000, 33.250, 43.500, 0.00, 0.000, 0.00, 0.00, N'2711', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1965', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36894, 'Agent'),
  (20, 5748, NULL, NULL, N'37807813016-8', N'Z', 4.00, 18.000, 33.950, 44.000, 0.00, 0.000, 0.00, 0.00, N'2711', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1965', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36894, 'Agent'),
  (21, 5748, NULL, NULL, N'33807819000-0', N'Z', 4.00, 18.000, 33.300, 43.500, 0.00, 0.000, 0.00, 0.00, N'2711', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1965', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36894, 'Agent'),
  (22, 5748, NULL, NULL, N'37807813020-0', N'Z', 4.00, 18.000, 34.200, 44.000, 0.00, 0.000, 0.00, 0.00, N'2711', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1965', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36894, 'Agent'),
  (23, 5748, NULL, NULL, N'37847818491-4', N'Z', 4.00, 18.800, 32.200, 44.000, 0.00, 0.000, 0.00, 0.00, N'2711', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1965', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36894, 'Agent'),
  (24, 5748, NULL, NULL, N'37847818497-1', N'Z', 4.00, 18.800, 32.300, 43.500, 0.00, 0.000, 0.00, 0.00, N'2711', 94, 328, NULL, NULL, 0.00, 328, 482, N'23/1965', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 36894, 'Agent')) x(RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor);
SET @n = @@ROWCOUNT; IF @n <> 24 INSERT @Greske VALUES (N'stavke 5748: ' + CONVERT(nvarchar(10), @n) + N' umesto 24');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, 5748, N'Stavke', N'24', N'24', 36893, 'ISPRAVKA', @V + N': dolazak 24 kola (UID 3603); tara 5 kola i duzina 1 iz K200 (UID 5187); RID po kolima', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 0, ZamenjenaTeretnicaID = NULL, Izmenjeno = SYSDATETIME() WHERE ID = 5748;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 5748: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 5748 WHERE ID IN (36893, 36894, 42957, 42964, 42969, 49256, 49257);
DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT * FROM (VALUES
  (1, 9797, NULL, NULL, N'33807818414-4', N'Z', 4.00, 18.000, 32.950, 44.000, 0.00, 0.000, 0.00, 0.00, N'2901', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186700', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (2, 9797, NULL, NULL, N'33807921467-6', N'Z', 4.00, 15.800, 31.250, 39.000, 0.00, 0.000, 0.00, 0.00, N'2901', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186700', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (3, 9797, NULL, NULL, N'33807921494-0', N'Z', 4.00, 15.800, 31.200, 39.000, 0.00, 0.000, 0.00, 0.00, N'2901', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186700', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (4, 9797, NULL, NULL, N'37807813005-1', N'Z', 4.00, 15.800, 33.950, 43.350, 0.00, 0.000, 0.00, 0.00, N'2901', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186700', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (5, 9797, NULL, NULL, N'37847818493-0', N'Z', 4.00, 15.800, 32.200, 44.100, 0.00, 0.000, 0.00, 0.00, N'2901', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186700', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (6, 9797, NULL, NULL, N'33807813934-6', N'Z', 4.00, 18.000, 33.450, 40.500, 0.00, 0.000, 0.00, 0.00, N'2901', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186700', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (7, 9797, NULL, NULL, N'33807819011-7', N'Z', 4.00, 18.000, 33.350, 40.500, 0.00, 0.000, 0.00, 0.00, N'2901', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186700', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (8, 9797, NULL, NULL, N'33807921246-4', N'Z', 4.00, 16.100, 29.900, 40.050, 0.00, 0.000, 0.00, 0.00, N'2901', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186700', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (9, 9797, NULL, NULL, N'33807921505-3', N'Z', 4.00, 16.100, 31.500, 39.050, 0.00, 0.000, 0.00, 0.00, N'2901', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186700', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (10, 9797, NULL, NULL, N'33807818411-0', N'Z', 4.00, 18.000, 32.700, 43.500, 0.00, 0.000, 0.00, 0.00, N'2711', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1965', N'186701', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (11, 9797, NULL, NULL, N'37807813016-8', N'Z', 4.00, 18.000, 33.950, 44.000, 0.00, 0.000, 0.00, 0.00, N'2711', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1965', N'186701', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (12, 9797, NULL, NULL, N'37807813020-0', N'Z', 4.00, 18.000, 34.200, 44.000, 0.00, 0.000, 0.00, 0.00, N'2711', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1965', N'186701', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (13, 9797, NULL, NULL, N'37847818491-4', N'Z', 4.00, 18.800, 32.200, 44.000, 0.00, 0.000, 0.00, 0.00, N'2711', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1965', N'186701', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (14, 9797, NULL, NULL, N'37847818497-1', N'Z', 4.00, 18.800, 32.300, 43.500, 0.00, 0.000, 0.00, 0.00, N'2711', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1965', N'186701', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 58275, 'Agent'),
  (15, 9797, NULL, NULL, N'33807818399-7', N'Z', 4.00, 18.000, 33.000, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1965', N'186703', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56772, 'Agent'),
  (16, 9797, NULL, NULL, N'33807819000-0', N'Z', 4.00, 18.000, 33.300, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1965', N'186703', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56772, 'Agent'),
  (17, 9797, NULL, NULL, N'33807819002-6', N'Z', 4.00, 18.000, 33.250, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1965', N'186703', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56772, 'Agent'),
  (18, 9797, NULL, NULL, N'33807818119-9', N'Z', 4.00, 16.100, 33.050, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186702', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56773, 'Agent'),
  (19, 9797, NULL, NULL, N'33807921217-5', N'Z', 4.00, 16.000, 30.000, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186702', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56773, 'Agent'),
  (20, 9797, NULL, NULL, N'33807921236-5', N'Z', 4.00, 16.000, 29.950, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186702', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56773, 'Agent'),
  (21, 9797, NULL, NULL, N'33807921274-6', N'Z', 4.00, 15.800, 31.750, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186702', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56773, 'Agent'),
  (22, 9797, NULL, NULL, N'33807921385-0', N'Z', 4.00, 18.000, 31.350, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186702', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56773, 'Agent'),
  (23, 9797, NULL, NULL, N'33807921408-0', N'Z', 4.00, 15.800, 31.250, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186702', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56773, 'Agent'),
  (24, 9797, NULL, NULL, N'33807921456-9', N'Z', 4.00, 15.800, 31.400, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 328, 435, NULL, NULL, 0.00, 435, 328, N'23/1077', N'186702', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 56773, 'Agent')) x(RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor);
SET @n = @@ROWCOUNT; IF @n <> 24 INSERT @Greske VALUES (N'stavke 9797: ' + CONVERT(nvarchar(10), @n) + N' umesto 24');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, 9797, N'Stavke', N'9', N'24', 58275, 'ISPRAVKA', @V + N': odlazak 24 kola redom K200 (UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Grupa = 2, StanicaOd = 328, StanicaDo = 329, Izmenjeno = SYSDATETIME() WHERE ID = 9797;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9797: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpTeretnica SET ZamenjenaTeretnicaID = 9797 WHERE ID = 9477;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 9797, Izmenjeno = SYSDATETIME() WHERE ID = 9478;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9478 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 9797 WHERE TeretnicaID = 9478;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9435, 9478, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': jedna teretnica odlaska (9797)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 9797, Izmenjeno = SYSDATETIME() WHERE ID = 9796;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9796 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 9797 WHERE TeretnicaID = 9796;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9743, 9796, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': jedna teretnica odlaska (9797)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET Duzina1 = 406.48, RIDBroj1 = N'23/1077, 23/1965', BrojKola2 = 24, Neto2 = 588.550, Tara2 = 773.400, Bruto2 = 1361.950, Duzina2 = 408.50, RIDBroj2 = N'23/1077, 23/1965', UtovarnoMesto2Tekst = N'Ind.Kolosek Integral', Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 5813;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 5813: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'Duzina1', N'149.40', N'406.48', 58275, 'ISPRAVKA', @V + N': K200 celog voza (UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'406.48', DokumentID = 58275, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'Duzina1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'RIDBroj1', N'23/1077', N'23/1077, 23/1965', 58275, 'ISPRAVKA', @V + N': K200 celog voza (UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'23/1077, 23/1965', DokumentID = 58275, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'RIDBroj1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'BrojKola2', N'15', N'24', 58275, 'ISPRAVKA', @V + N': K200 celog voza (UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'24', DokumentID = 58275, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'BrojKola2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'Neto2', N'23.000', N'588.550', 58275, 'ISPRAVKA', @V + N': K200 celog voza (UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'588.550', DokumentID = 58275, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'Tara2', NULL, N'773.400', 58275, 'ISPRAVKA', @V + N': K200 celog voza (UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'773.400', DokumentID = 58275, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'Bruto2', NULL, N'1361.950', 58275, 'ISPRAVKA', @V + N': K200 celog voza (UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1361.950', DokumentID = 58275, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'Bruto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'Duzina2', NULL, N'408.50', 58275, 'ISPRAVKA', @V + N': K200 celog voza (UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'408.50', DokumentID = 58275, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'Duzina2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'RIDBroj2', N'23/1965', N'23/1077, 23/1965', 58275, 'ISPRAVKA', @V + N': K200 celog voza (UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'23/1077, 23/1965', DokumentID = 58275, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'RIDBroj2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (5813, NULL, N'UtovarnoMesto2Tekst', NULL, N'Ind.Kolosek Integral', 58275, 'ISPRAVKA', @V + N': K200 celog voza (UID 5187)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'Ind.Kolosek Integral', DokumentID = 58275, Izmenjeno = SYSDATETIME() WHERE JobID = 5813 AND Kolona = N'UtovarnoMesto2Tekst' AND RucnoIzmenjeno = 0;
-- ---- 9435 PRIPOJEN 5813
UPDATE planiranje.tmpDokument SET JobID = 5813 WHERE JobID = 9435;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 5813 WHERE JobID = 9435;
UPDATE planiranje.tmpTeretnica SET JobID = 5813, Izmenjeno = SYSDATETIME() WHERE JobID = 9435;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 5813,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 5813: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 5813 (' + @V + N'): 5 od 24 kola istog odlaska (CUV 5 vagona.pdf, UID 5002; K200 UID 5187)' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9435 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'9435 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9435, NULL, N'PripojenPoslu', NULL, N'5813', NULL, 'ISPRAVKA', @V + N': 5 od 24 kola istog odlaska (CUV 5 vagona.pdf, UID 5002; K200 UID 5187)', SYSDATETIME(), 'Agent');
-- ---- 9743 PRIPOJEN 5813
UPDATE planiranje.tmpDokument SET JobID = 5813 WHERE JobID = 9743;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 5813 WHERE JobID = 9743;
UPDATE planiranje.tmpTeretnica SET JobID = 5813, Izmenjeno = SYSDATETIME() WHERE JobID = 9743;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 5813,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 5813: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 5813 (' + @V + N'): mix, otpravljanje 186701 – isti odlazak (UID 5147; K200 UID 5187)' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9743 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'9743 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9743, NULL, N'PripojenPoslu', NULL, N'5813', NULL, 'ISPRAVKA', @V + N': mix, otpravljanje 186701 – isti odlazak (UID 5147; K200 UID 5187)', SYSDATETIME(), 'Agent');

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9435 AND PripojenPoslu = 5813 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 9435 nije pripojen 5813');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9743 AND PripojenPoslu = 5813 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 9743 nije pripojen 5813');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5813 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748 AND RB BETWEEN 1 AND 24), -1) <> 24 INSERT @Greske VALUES (N'provera – 5748: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748), -1) <> 24 INSERT @Greske VALUES (N'provera – 5748: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748), -1) <> 24 INSERT @Greske VALUES (N'provera – 5748: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748), -1) <> 999.05 INSERT @Greske VALUES (N'provera – 5748: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5748), -1) <> 773.4 INSERT @Greske VALUES (N'provera – 5748: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5813 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797 AND RB BETWEEN 1 AND 24), -1) <> 24 INSERT @Greske VALUES (N'provera – 9797: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797), -1) <> 24 INSERT @Greske VALUES (N'provera – 9797: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797), -1) <> 24 INSERT @Greske VALUES (N'provera – 9797: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797), -1) <> 588.55 INSERT @Greske VALUES (N'provera – 9797: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797), -1) <> 773.4 INSERT @Greske VALUES (N'provera – 9797: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9797), -1) <> 408.5 INSERT @Greske VALUES (N'provera – 9797: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND BrojKola1 = 24), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: BrojKola1 nije 24');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND BrojKola2 = 24), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: BrojKola2 nije 24');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND Bruto2 = 1361.95), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: Bruto2 nije 1361.95');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND RIDBroj2 = N'23/1077, 23/1965'), -1) <> 1 INSERT @Greske VALUES (N'provera – 5813: RIDBroj2 nije 23/1077, 23/1965');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5813: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 5813 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 5813: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (5813, 9434, 9435, 9743);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (5813, 9434, 9435, 9743) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
