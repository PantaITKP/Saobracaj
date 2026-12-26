-- Ispravka 3.8.3, B (PROMPT_v3.8.3, odeljak S). Menja samo semu planiranje; generisano iz stanja od 26.12.2026.
-- 9741 + 9742 -> 9741: UID 4789 (GG061. _empty.xls, GG060_empty.xls) i UID 5133 (CIM CG060.pdf r21 Total 15 Tara 325.019 kg; CIM CG061.pdf r21 Total 15 Tara 322.040 kg; r24 9922).
-- Jedan voz praznih kola Sindos - Sajoszentpeter, 30 kola: GG 060 pa GG 061 (redom oznaka i listova); tara 647,059 t, neto 0, 432,44 m. NHM kola 9922 (r24), ne roba prethodnog tereta sa spiska.
-- Rezervne kopije: planiranje.bkp_383_B_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.3', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_383_B_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_383_B_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (9741, 9742);
IF OBJECT_ID('planiranje.bkp_383_B_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_383_B_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (9741, 9742);
IF OBJECT_ID('planiranje.bkp_383_B_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_383_B_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (9741, 9742));
IF OBJECT_ID('planiranje.bkp_383_B_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_383_B_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (9741, 9742);
IF OBJECT_ID('planiranje.bkp_383_B_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_383_B_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (9741, 9742);
IF OBJECT_ID('planiranje.bkp_383_B_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_383_B_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (9741, 9742) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (9741, 9742)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (9741, 9742);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (9741, 9742) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9741 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-25 09:00:12') INSERT @Greske VALUES (N'9741: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9742 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-25 09:00:11') INSERT @Greske VALUES (N'9742: stanje je promenjeno posle pripreme ili ima najavu');

DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9252;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT * FROM (VALUES
  (1, 9252, NULL, NULL, N'33547841109-3', N'Z', 4.00, 14.400, 21.080, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (2, 9252, NULL, NULL, N'33847846110-0', N'Z', 4.00, 14.400, 21.859, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (3, 9252, NULL, NULL, N'33847846583-8', N'Z', 4.00, 14.900, 22.180, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (4, 9252, NULL, NULL, N'33847846821-2', N'Z', 4.00, 15.000, 22.160, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (5, 9252, NULL, NULL, N'33847846824-6', N'Z', 4.00, 14.940, 22.200, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (6, 9252, NULL, NULL, N'37847933759-4', N'Z', 4.00, 14.900, 22.400, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (7, 9252, NULL, NULL, N'37847933931-9', N'Z', 4.00, 15.000, 22.460, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (8, 9252, NULL, NULL, N'37807834033-8', N'Z', 4.00, 14.400, 21.450, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (9, 9252, NULL, NULL, N'37807931370-6', N'Z', 4.00, 14.400, 21.700, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (10, 9252, NULL, NULL, N'37807931384-7', N'Z', 4.00, 14.000, 21.500, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (11, 9252, NULL, NULL, N'37847931668-9', N'Z', 4.00, 14.400, 21.520, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (12, 9252, NULL, NULL, N'37807833233-5', N'Z', 4.00, 14.400, 20.940, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (13, 9252, NULL, NULL, N'37807833238-4', N'Z', 4.00, 14.400, 20.960, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (14, 9252, NULL, NULL, N'33807873583-8', N'Z', 4.00, 14.000, 21.430, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (15, 9252, NULL, NULL, N'33807873590-3', N'Z', 4.00, 14.400, 21.180, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55677, 'Agent'),
  (16, 9252, NULL, NULL, N'37847840550-9', N'Z', 4.00, 14.900, 22.280, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (17, 9252, NULL, NULL, N'33807865240-5', N'Z', 4.00, 14.900, 21.200, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (18, 9252, NULL, NULL, N'37807846139-9', N'Z', 4.00, 14.400, 21.520, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (19, 9252, NULL, NULL, N'37807931369-8', N'Z', 4.00, 14.400, 21.520, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (20, 9252, NULL, NULL, N'37847931658-0', N'Z', 4.00, 14.400, 21.500, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (21, 9252, NULL, NULL, N'37807931733-5', N'Z', 4.00, 14.000, 21.010, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (22, 9252, NULL, NULL, N'37807931894-5', N'Z', 4.00, 12.500, 21.480, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (23, 9252, NULL, NULL, N'33807873586-1', N'Z', 4.00, 14.400, 21.440, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (24, 9252, NULL, NULL, N'37807834068-4', N'Z', 4.00, 14.400, 21.470, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (25, 9252, NULL, NULL, N'37807834076-7', N'Z', 4.00, 14.400, 21.440, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (26, 9252, NULL, NULL, N'37807834085-8', N'Z', 4.00, 14.400, 21.460, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (27, 9252, NULL, NULL, N'37807834089-0', N'Z', 4.00, 14.400, 21.440, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (28, 9252, NULL, NULL, N'37807834091-6', N'Z', 4.00, 14.400, 21.490, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (29, 9252, NULL, NULL, N'37807834094-0', N'Z', 4.00, 14.400, 21.370, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent'),
  (30, 9252, NULL, NULL, N'37807834099-9', N'Z', 4.00, 14.200, 21.420, 0.000, 0.00, 0.000, 0.00, 0.00, N'9922', 274, 412, NULL, NULL, 0.00, 412, 1048, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 55675, 'Agent')) x(RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor);
SET @n = @@ROWCOUNT; IF @n <> 30 INSERT @Greske VALUES (N'stavke 9252: ' + CONVERT(nvarchar(10), @n) + N' umesto 30');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9741, 9252, N'Stavke', N'15', N'30', 55677, 'ISPRAVKA', @V + N': 30 kola: GG 060/26 (15) + GG 061/26 (15); NHM 9922 po r24', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 9252, Izmenjeno = SYSDATETIME() WHERE ID = 9253;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 9253 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 9252 WHERE TeretnicaID = 9253;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9742, 9253, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': jedna teretnica voza (9252)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET BrojKola1 = 30, Tara1 = 647.059, Bruto1 = 647.059, Duzina1 = 432.44, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9741;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 9741: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9741, NULL, N'BrojKola1', N'15', N'30', 58243, 'ISPRAVKA', @V + N': zbir oba lista (UID 5133, CIM CG060 i CG061)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'30', DokumentID = 58243, Izmenjeno = SYSDATETIME() WHERE JobID = 9741 AND Kolona = N'BrojKola1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9741, NULL, N'Tara1', N'322.040', N'647.059', 58243, 'ISPRAVKA', @V + N': zbir oba lista (UID 5133, CIM CG060 i CG061)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'647.059', DokumentID = 58243, Izmenjeno = SYSDATETIME() WHERE JobID = 9741 AND Kolona = N'Tara1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9741, NULL, N'Bruto1', N'322.040', N'647.059', 58243, 'ISPRAVKA', @V + N': zbir oba lista (UID 5133, CIM CG060 i CG061)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'647.059', DokumentID = 58243, Izmenjeno = SYSDATETIME() WHERE JobID = 9741 AND Kolona = N'Bruto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9741, NULL, N'Duzina1', N'214.50', N'432.44', 58243, 'ISPRAVKA', @V + N': zbir oba lista (UID 5133, CIM CG060 i CG061)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'432.44', DokumentID = 58243, Izmenjeno = SYSDATETIME() WHERE JobID = 9741 AND Kolona = N'Duzina1' AND RucnoIzmenjeno = 0;
-- ---- 9742 PRIPOJEN 9741
UPDATE planiranje.tmpDokument SET JobID = 9741 WHERE JobID = 9742;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 9741 WHERE JobID = 9742;
UPDATE planiranje.tmpTeretnica SET JobID = 9741, Izmenjeno = SYSDATETIME() WHERE JobID = 9742;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 9741,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 9741: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 9741 (' + @V + N'): drugi list istog voza praznih kola (GG 060/26), UID 5133' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9742 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'9742 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9742, NULL, N'PripojenPoslu', NULL, N'9741', NULL, 'ISPRAVKA', @V + N': drugi list istog voza praznih kola (GG 060/26), UID 5133', SYSDATETIME(), 'Agent');

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9742 AND PripojenPoslu = 9741 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 9742 nije pripojen 9741');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 9741 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 9741: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9252 AND RB BETWEEN 1 AND 30), -1) <> 30 INSERT @Greske VALUES (N'provera – 9252: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9252), -1) <> 30 INSERT @Greske VALUES (N'provera – 9252: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9252), -1) <> 30 INSERT @Greske VALUES (N'provera – 9252: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9252), -1) <> 0 INSERT @Greske VALUES (N'provera – 9252: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9252), -1) <> 647.059 INSERT @Greske VALUES (N'provera – 9252: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9252), -1) <> 432.44 INSERT @Greske VALUES (N'provera – 9252: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9741 AND BrojKola1 = 30), -1) <> 1 INSERT @Greske VALUES (N'provera – 9741: BrojKola1 nije 30');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9741 AND Bruto1 = 647.059), -1) <> 1 INSERT @Greske VALUES (N'provera – 9741: Bruto1 nije 647.059');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9741 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 9741: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9741 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 9741: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (9741, 9742);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (9741, 9742) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
