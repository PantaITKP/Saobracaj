-- Ispravka 3.8.5, A (PROMPT_v3.8.5, odeljak S). Menja samo semu planiranje; generisano iz stanja od 29.12.2026.
-- 10576 -> 8868: isti voz SDEE17, istih 23 kola (dolazak praznih Pancevo varos, odlazak punih Pancevo). Mase svih kola: K200.pdf (UID 5843) i CIT 23 (UID 5723); do sada su nedostajala 3 kola: ...440-1, ...442-7, ...023-5. OM 4829: odgovor IZS (UID 5747).
-- 10966: RailitTpaFrachtbriefCIM01.pdf (UID 5817) ima isti Versandnummer 418065 kao CUV posla: 22 kola, tara 549,650 t. Redosled, serija i duzina: RailitWagenlisteDE.pdf. Mail UID 5895 i dogadjaj 17698 (nit Subotica gr. - Zvornik) bili su na 8868 zbog slike iz potpisa.
-- Vracanje dokumenata 66027 i 66028: JobID i TeretnicaID su bili NULL.
-- Rezervne kopije: planiranje.bkp_385_A_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.5', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_385_A_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_385_A_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (8868, 10576, 10966);
IF OBJECT_ID('planiranje.bkp_385_A_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_385_A_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (8868, 10576, 10966);
IF OBJECT_ID('planiranje.bkp_385_A_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_385_A_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (8868, 10576, 10966));
IF OBJECT_ID('planiranje.bkp_385_A_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_385_A_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (8868, 10576, 10966);
IF OBJECT_ID('planiranje.bkp_385_A_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_385_A_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (8868, 10576, 10966);
IF OBJECT_ID('planiranje.bkp_385_A_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_385_A_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (8868, 10576, 10966) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (8868, 10576, 10966)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (8868, 10576, 10966);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (8868, 10576, 10966) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 8868 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 20:33:07') INSERT @Greske VALUES (N'8868: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10576 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-29 13:47:42') INSERT @Greske VALUES (N'10576: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10966 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'10966: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpTeretnicaStavke SET Neto = 46.350, Tara = 32.145 WHERE BrojTeretnice = 10736 AND BrojKola = N'37847818440-1' AND ISNULL(Neto, 0) = 0 AND ISNULL(Tara, 0) = 0;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'mase 37847818440-1: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpTeretnicaStavke SET Neto = 45.850, Tara = 32.400 WHERE BrojTeretnice = 10736 AND BrojKola = N'37847818442-7' AND ISNULL(Neto, 0) = 0 AND ISNULL(Tara, 0) = 0;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'mase 37847818442-7: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpTeretnicaStavke SET Neto = 43.850, Tara = 32.865 WHERE BrojTeretnice = 10736 AND BrojKola = N'37847818023-5' AND ISNULL(Neto, 0) = 0 AND ISNULL(Tara, 0) = 0;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'mase 37847818023-5: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, 10736, N'Stavke', N'20 kola sa masama', N'23 kola sa masama', 66041, 'ISPRAVKA', @V + N': mase 3 kola iz K200 (UID 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET JobID = 8868 WHERE JobID = 10576 AND TeretnicaID IS NULL AND Kolona = N'TL:r62x:72-210013-3212-185300';
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'TL 10576 -> 8868: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpJobsPolje SET JobID = 8868 WHERE JobID = 10576 AND TeretnicaID IS NULL AND Kolona IN (N'OtpravnaID', N'Stanica2ID', N'Stanica3ID', N'UputnaID', N'PosiljalacID2', N'PrimalacID2', N'NHM2', N'BrojKola2', N'Neto2', N'Tara2', N'Bruto2', N'Duzina2', N'RIDBroj2', N'OMBroj2', N'SerijaKola2')
  AND Kolona NOT IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = 8868 AND TeretnicaID IS NULL);
-- ---- 10576 PRIPOJEN 8868
UPDATE planiranje.tmpDokument SET JobID = 8868 WHERE JobID = 10576;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 8868 WHERE JobID = 10576;
UPDATE planiranje.tmpTeretnica SET JobID = 8868, Izmenjeno = SYSDATETIME() WHERE JobID = 10576;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 8868,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 8868: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 8868 (' + @V + N'): isti voz SDEE17, istih 23 kola, oba mesta Pancevo' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10576 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10576 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10576, NULL, N'PripojenPoslu', NULL, N'8868', NULL, 'ISPRAVKA', @V + N': isti voz SDEE17, istih 23 kola, oba mesta Pancevo', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET StanjeGrupe2 = N'STIGLA', OtpravnaID = 247, Stanica2ID = 247, Stanica3ID = 329, PosiljalacID2 = 1659, NHM2 = 16205, BrojKola2 = 23, Neto2 = 1027.250, Tara2 = 753.035, Bruto2 = 1780.285, Duzina2 = 414.00, RIDBroj2 = N'23/1077', OMBroj2 = N'4829/26', SerijaKola2 = N'Za', VrstaPosla = N'CUV-CIM', KPTovarniList = 1, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8868;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 8868: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'StanjeGrupe2', N'CEKA', N'STIGLA', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'STIGLA', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'StanjeGrupe2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'OtpravnaID', NULL, N'247', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'247', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'OtpravnaID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'Stanica2ID', N'405', N'247', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'247', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'Stanica2ID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'Stanica3ID', NULL, N'329', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'329', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'Stanica3ID' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'PosiljalacID2', NULL, N'1659', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1659', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'PosiljalacID2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'NHM2', NULL, N'16205', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'16205', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'NHM2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'BrojKola2', NULL, N'23', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'23', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'BrojKola2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'Neto2', NULL, N'1027.250', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1027.250', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'Tara2', NULL, N'753.035', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'753.035', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'Bruto2', NULL, N'1780.285', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1780.285', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'Bruto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'Duzina2', NULL, N'414.00', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'414.00', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'Duzina2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'RIDBroj2', NULL, N'23/1077', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'23/1077', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'RIDBroj2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'OMBroj2', NULL, N'4829/26', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'4829/26', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'OMBroj2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'SerijaKola2', NULL, N'Za', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'Za', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'SerijaKola2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'VrstaPosla', N'NEPOTPUN', N'CUV-CIM', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'CUV-CIM', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'VrstaPosla' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, N'KPTovarniList', N'0', N'1', 63810, 'ISPRAVKA', @V + N': odlazak SDEE17 iz posla 10576 (UID 5723, 5747, 5843)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1', DokumentID = 63810, Izmenjeno = SYSDATETIME() WHERE JobID = 8868 AND Kolona = N'KPTovarniList' AND RucnoIzmenjeno = 0;
-- ---- SDS voza (vracanje: JobID = 10576)
UPDATE planiranje.tmpSds SET JobID = 8868 WHERE JobID = 10576;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'tmpSds: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
-- ---- 10966: dokumenti, dogadjaj, teretnica
UPDATE planiranje.tmpDokument SET JobID = 10966 WHERE ID IN (66027, 66028) AND JobID IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 2 INSERT @Greske VALUES (N'dokumenti UID 5817: ' + CONVERT(nvarchar(10), @n) + N' umesto 2');
UPDATE planiranje.tmpDokument SET JobID = 10966 WHERE ID = 66073 AND JobID = 8868;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'dokument UID 5895: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 10966 WHERE ID = 17698 AND JobID = 8868;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'dogadjaj 17698: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpJobs SET Napomena = REPLACE(REPLACE(Napomena, N'ponovljen mail 29.12. 20:31 (isti prilozi)' + NCHAR(10), N''), N'ponovljen mail 29.12. 17:30 (isti prilozi)' + NCHAR(10), N'') WHERE ID = 8868 AND Napomena LIKE N'%29.12. 20:31%' AND Napomena LIKE N'%29.12. 17:30%';
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'napomena 8868: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8868, NULL, NULL, NULL, NULL, 66073, 'ISPRAVKA', @V + N': mailovi 29.12. 17:30 i 20:31 (Subotica gr. - Zvornik) pripadaju poslu 10966', SYSDATETIME(), 'Agent');
DECLARE @T int;
INSERT planiranje.tmpTeretnica (JobID, StanicaOd, StanicaDo, Prijemna, Predajna, Korisnik, Prevozna, Carinska, rb, Napomena, DokumentID, Verzija, KljucSpiska, Referenca, Kreirano, Grupa, Izvor, Zamenjena)
VALUES (10966, 329, 1623, 1, 0, N'CimProvera', 0, 0, 0, @V + N': RailitTpaFrachtbriefCIM01.pdf i RailitWagenlisteDE.pdf (UID 5817)', 66028, 1, N'r62:80-480137-3291-418065#20261229', N'ALFA-010', SYSDATETIME(), 1, 'Agent', 0);
SET @T = SCOPE_IDENTITY();
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, RucKoc, Izvozna, Uvozna, NamernaGreska, Popisana, DokumentID, Izvor)
SELECT RB, @T, BrojKola, N'Uacs', 4, Duzina, Tara, 0, 0, 0, 0, 0, N'9922', 329, 1623, 0, 975, 391, 0, 0, 66028, 'Agent' FROM (VALUES
  (1, N'33559305069-3', 14.400, 25.150),
  (2, N'33559305196-4', 15.200, 24.800),
  (3, N'33559305055-2', 14.400, 24.650),
  (4, N'33559305207-9', 14.400, 25.350),
  (5, N'33559305137-8', 14.400, 25.150),
  (6, N'33559305278-0', 14.400, 24.500),
  (7, N'83569323249-7', 14.400, 24.690),
  (8, N'83569322548-3', 14.400, 25.560),
  (9, N'83569305625-0', 14.400, 24.850),
  (10, N'33559305094-1', 14.400, 25.150),
  (11, N'33559305061-0', 14.400, 24.650),
  (12, N'33559305315-0', 14.400, 25.150),
  (13, N'33559305066-9', 14.400, 25.150),
  (14, N'33559305305-1', 14.400, 25.150),
  (15, N'33559305210-3', 14.400, 25.500),
  (16, N'33559305078-4', 14.400, 25.150),
  (17, N'33559305253-3', 14.400, 24.500),
  (18, N'33559305136-0', 14.400, 24.800),
  (19, N'33559305272-3', 14.400, 24.650),
  (20, N'33559305182-4', 14.000, 25.150),
  (21, N'33559322511-3', 14.400, 25.150),
  (22, N'33559305157-6', 14.400, 24.800)) x(RB, BrojKola, Duzina, Tara);
SET @n = @@ROWCOUNT; IF @n <> 22 INSERT @Greske VALUES (N'stavke 10966: ' + CONVERT(nvarchar(10), @n) + N' umesto 22');
UPDATE planiranje.tmpDokument SET TeretnicaID = @T, Grupa = 1 WHERE ID IN (66027, 66028);
UPDATE planiranje.tmpJobs SET BrojKola1 = 22, Tara1 = 549.650, Bruto1 = 549.650, Duzina1 = 317.20, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10966;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 10966: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10966, NULL, N'BrojKola1', NULL, N'22', 66028, 'ISPRAVKA', @V + N': 22 kola, tara po kolima (UID 5817, isti broj otpravljanja 418065)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'22', DokumentID = 66028, Izmenjeno = SYSDATETIME() WHERE JobID = 10966 AND Kolona = N'BrojKola1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10966, NULL, N'Tara1', NULL, N'549.650', 66028, 'ISPRAVKA', @V + N': 22 kola, tara po kolima (UID 5817, isti broj otpravljanja 418065)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'549.650', DokumentID = 66028, Izmenjeno = SYSDATETIME() WHERE JobID = 10966 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10966, NULL, N'Bruto1', NULL, N'549.650', 66028, 'ISPRAVKA', @V + N': 22 kola, tara po kolima (UID 5817, isti broj otpravljanja 418065)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'549.650', DokumentID = 66028, Izmenjeno = SYSDATETIME() WHERE JobID = 10966 AND Kolona = N'Bruto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10966, NULL, N'Duzina1', NULL, N'317.20', 66028, 'ISPRAVKA', @V + N': 22 kola, tara po kolima (UID 5817, isti broj otpravljanja 418065)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'317.20', DokumentID = 66028, Izmenjeno = SYSDATETIME() WHERE JobID = 10966 AND Kolona = N'Duzina1' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10576 AND PripojenPoslu = 8868 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10576 nije pripojen 8868');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8868 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225 AND RB BETWEEN 1 AND 23), -1) <> 23 INSERT @Greske VALUES (N'provera – 7225: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225), -1) <> 23 INSERT @Greske VALUES (N'provera – 7225: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225), -1) <> 23 INSERT @Greske VALUES (N'provera – 7225: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225), -1) <> 0 INSERT @Greske VALUES (N'provera – 7225: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 7225), -1) <> 414 INSERT @Greske VALUES (N'provera – 7225: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8868 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736 AND RB BETWEEN 1 AND 23), -1) <> 23 INSERT @Greske VALUES (N'provera – 10736: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736), -1) <> 23 INSERT @Greske VALUES (N'provera – 10736: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736), -1) <> 23 INSERT @Greske VALUES (N'provera – 10736: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736), -1) <> 1027.25 INSERT @Greske VALUES (N'provera – 10736: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736), -1) <> 753.035 INSERT @Greske VALUES (N'provera – 10736: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10736), -1) <> 414 INSERT @Greske VALUES (N'provera – 10736: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND Bruto2 = 1780.285), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: Bruto2 nije 1780.285');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND OMBroj2 = N'4829/26'), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: OMBroj2 nije 4829/26');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND RIDBroj2 = N'23/1077'), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: RIDBroj2 nije 23/1077');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND Stanica2ID = 247), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: Stanica2ID nije 247');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND UputnaID = 405), -1) <> 1 INSERT @Greske VALUES (N'provera – 8868: UputnaID nije 405');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8868: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8868 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8868: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 10966 AND Grupa = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 10966: aktivnih teretnica');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @T AND RB BETWEEN 1 AND 22), -1) <> 22 INSERT @Greske VALUES (N'provera – 10966: kola');
IF ISNULL((SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @T), -1) <> 549.65 INSERT @Greske VALUES (N'provera – 10966: tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10966 AND BrojKola1 = 22), -1) <> 1 INSERT @Greske VALUES (N'provera – 10966: BrojKola1 nije 22');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10966 AND Bruto1 = 549.65), -1) <> 1 INSERT @Greske VALUES (N'provera – 10966: Bruto1 nije 549.65');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10966 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10966: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10966 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 10966: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (8868, 10576, 10966);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (8868, 10576, 10966) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
