-- Ispravka 3.8.4, D (PROMPT_v3.8.4, odeljak S). Menja samo semu planiranje; generisano iz stanja od 28.12.2026.
-- 6311 (UID 5569, 28.12., "kompletirana dokumentacija EMU vlakova 04-05"): CIT 23 Koper-Zemun train EMU 04 05.xlsx ima 7 kola 94724411507-9 ... 51792070078-1 i zamenjuje spisak od 15.12. (UID 3735).
-- CUV_Zemun_Ljubljana_povrat putnickog vagona: povratak samih putnickih kola 51792070078-1 (NHM 9920, 40 t) = grupa 2.
-- 10205: CIT 13 (pratnja) nije tovarni list -> PRIPOJEN 6311. Rucna polja posla (teodora) se ne menjaju.
-- Rezervne kopije: planiranje.bkp_384_D_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.4', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_384_D_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_384_D_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (6311, 10205);
IF OBJECT_ID('planiranje.bkp_384_D_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_384_D_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (6311, 10205);
IF OBJECT_ID('planiranje.bkp_384_D_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_384_D_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (6311, 10205));
IF OBJECT_ID('planiranje.bkp_384_D_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_384_D_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (6311, 10205);
IF OBJECT_ID('planiranje.bkp_384_D_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_384_D_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (6311, 10205);
IF OBJECT_ID('planiranje.bkp_384_D_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_384_D_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (6311, 10205) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (6311, 10205)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (6311, 10205);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (6311, 10205) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 6311 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-28 14:34:02') INSERT @Greske VALUES (N'6311: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 10205 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'10205: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpTeretnica SET Grupa = 1, Izmenjeno = SYSDATETIME() WHERE ID = 10335;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 10335: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpTeretnicaStavke SET VRNP = CASE WHEN BrojKola = N'51792070078-1' THEN N'8605' ELSE N'8603' END WHERE BrojTeretnice = 10335;
-- ---- 10205 PRIPOJEN 6311
UPDATE planiranje.tmpDokument SET JobID = 6311 WHERE JobID = 10205;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 6311 WHERE JobID = 10205;
UPDATE planiranje.tmpTeretnica SET JobID = 6311, Izmenjeno = SYSDATETIME() WHERE JobID = 10205;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 6311,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 6311: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 6311 (' + @V + N'): CIT 13 (pratnja) istog maila UID 5569' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 10205 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'10205 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10205, NULL, N'PripojenPoslu', NULL, N'6311', NULL, 'ISPRAVKA', @V + N': CIT 13 (pratnja) istog maila UID 5569', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 10335, Izmenjeno = SYSDATETIME() WHERE ID = 6193;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 6193 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 10335 WHERE TeretnicaID = 6193;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (6311, 6193, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': spisak od 28.12. (UID 5569)', SYSDATETIME(), 'Agent');
DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10336;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT * FROM (VALUES
  (1, 10336, NULL, NULL, N'51792070078-1', NULL, 0.00, NULL, 40.000, 0.000, 0.00, 0.000, 0.00, 0.00, N'9920', 139, 1013, NULL, NULL, 0.00, 1013, 989, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, NULL, 0, NULL, NULL, NULL, NULL, 61150, 'Agent')) x(RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor);
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'stavke 10336: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (10205, 10336, N'Stavke', N'1', N'1', 61150, 'ISPRAVKA', @V + N': povratak putnickih kola 51792070078-1 (CUV, UID 5569)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpTeretnica SET Grupa = 2, DokumentID = 61150, Izmenjeno = SYSDATETIME() WHERE ID = 10336;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 10336: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 10336, Grupa = 2 WHERE ID = 61150;
UPDATE planiranje.tmpJobs SET Neto2 = 0.000, Tara2 = 40.000, Bruto2 = 40.000, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 6311;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 6311: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (6311, NULL, N'Neto2', N'40.000', N'0.000', 61150, 'ISPRAVKA', @V + N': prazna putnicka kola u povratku (CUV, NHM 9920)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'0.000', DokumentID = 61150, Izmenjeno = SYSDATETIME() WHERE JobID = 6311 AND Kolona = N'Neto2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (6311, NULL, N'Tara2', NULL, N'40.000', 61150, 'ISPRAVKA', @V + N': prazna putnicka kola u povratku (CUV, NHM 9920)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'40.000', DokumentID = 61150, Izmenjeno = SYSDATETIME() WHERE JobID = 6311 AND Kolona = N'Tara2' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (6311, NULL, N'Bruto2', NULL, N'40.000', 61150, 'ISPRAVKA', @V + N': prazna putnicka kola u povratku (CUV, NHM 9920)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'40.000', DokumentID = 61150, Izmenjeno = SYSDATETIME() WHERE JobID = 6311 AND Kolona = N'Bruto2' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 10205 AND PripojenPoslu = 6311 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 10205 nije pripojen 6311');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 6311 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 6311: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10335 AND RB BETWEEN 1 AND 7), -1) <> 7 INSERT @Greske VALUES (N'provera – 10335: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10335), -1) <> 7 INSERT @Greske VALUES (N'provera – 10335: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10335), -1) <> 7 INSERT @Greske VALUES (N'provera – 10335: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10335), -1) <> 0 INSERT @Greske VALUES (N'provera – 10335: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10335), -1) <> 40 INSERT @Greske VALUES (N'provera – 10335: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 6311 AND ISNULL(Grupa, 1) = 2 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 6311: aktivnih teretnica grupe 2');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10336 AND RB BETWEEN 1 AND 1), -1) <> 1 INSERT @Greske VALUES (N'provera – 10336: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10336), -1) <> 1 INSERT @Greske VALUES (N'provera – 10336: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10336), -1) <> 1 INSERT @Greske VALUES (N'provera – 10336: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10336), -1) <> 0 INSERT @Greske VALUES (N'provera – 10336: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 10336), -1) <> 40 INSERT @Greske VALUES (N'provera – 10336: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 6311 AND BrojKola1 = 7), -1) <> 1 INSERT @Greske VALUES (N'provera – 6311: BrojKola1 nije 7');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 6311 AND Bruto2 = 40), -1) <> 1 INSERT @Greske VALUES (N'provera – 6311: Bruto2 nije 40');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 6311 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 6311: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 6311 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 6311: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (6311, 10205);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (6311, 10205) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
