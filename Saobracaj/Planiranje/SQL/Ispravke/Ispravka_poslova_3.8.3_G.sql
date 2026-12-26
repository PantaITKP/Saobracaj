-- Ispravka 3.8.3, G (PROMPT_v3.8.3, odeljak S). Menja samo semu planiranje; generisano iz stanja od 26.12.2026.
-- 7951: CIT 7 (UID 4908) - na granici predaje GP Rail, UIC 7853 = Partnerji 3440 (jedini partner sa tim UIC).
-- 8754 (UID 4538, doc00427920261219012736.pdf, CIM 51/074401/3129/011296): Ilosc wagonow: 21, r25 776.410,8 kg - posao je imao 1 kola. Tara nije na listu.
-- 8649 (UID 4299, CIM 21 kola, 1.013.482,8 kg): kola 37804564821-9 (RB 21) rucno dodala teodora 21.12. 10:11, agent ih uklonio 14:29 - vracaju se (neto 48,262, tara 21,753 = razlika rucnih zbirova posla).
-- Rezervne kopije: planiranje.bkp_383_G_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.3', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_383_G_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_383_G_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (7951, 8754, 8649);
IF OBJECT_ID('planiranje.bkp_383_G_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_383_G_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (7951, 8754, 8649);
IF OBJECT_ID('planiranje.bkp_383_G_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_383_G_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (7951, 8754, 8649));
IF OBJECT_ID('planiranje.bkp_383_G_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_383_G_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (7951, 8754, 8649);
IF OBJECT_ID('planiranje.bkp_383_G_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_383_G_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (7951, 8754, 8649);
IF OBJECT_ID('planiranje.bkp_383_G_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_383_G_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (7951, 8754, 8649) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (7951, 8754, 8649)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (7951, 8754, 8649);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (7951, 8754, 8649) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 7951 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-24 09:41:28') INSERT @Greske VALUES (N'7951: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 8754 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'8754: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 8649 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-21 17:33:05') INSERT @Greske VALUES (N'8649: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpJobs SET PredajeOperateruID = 3440, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 7951;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 7951: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (7951, NULL, N'PredajeOperateruID', N'2167', N'3440', 56760, 'ISPRAVKA', @V + N': CIT 7: predaje GP Rail (UIC 7853), UID 4908', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'3440', DokumentID = 56760, Izmenjeno = SYSDATETIME() WHERE JobID = 7951 AND Kolona = N'PredajeOperateruID' AND RucnoIzmenjeno = 0;
UPDATE planiranje.tmpJobs SET BrojKola1 = 21, Neto1 = 776.411, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 8754;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 8754: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8754, NULL, N'BrojKola1', N'1', N'21', 53449, 'ISPRAVKA', @V + N': CIM: Ilosc wagonow 21, r25 776.410,8 kg (UID 4538)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'21', DokumentID = 53449, Izmenjeno = SYSDATETIME() WHERE JobID = 8754 AND Kolona = N'BrojKola1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8754, NULL, N'Neto1', NULL, N'776.411', 53449, 'ISPRAVKA', @V + N': CIM: Ilosc wagonow 21, r25 776.410,8 kg (UID 4538)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'776.411', DokumentID = 53449, Izmenjeno = SYSDATETIME() WHERE JobID = 8754 AND Kolona = N'Neto1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT 21, 8682, Uvrstena, Otkacena, N'37804564821-9', Serija, BrojOsovina, Duzina, 21.753, 48.262, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8682 AND RB = 20;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'8649 RB 21: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (8649, 8682, N'BrojKola', NULL, N'37804564821-9', 52870, 'ISPRAVKA', @V + N': rucno dodata kola (teodora 21.12.) vracena kao RB 21', SYSDATETIME(), 'Agent');

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 8649 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 8649: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8682 AND RB BETWEEN 1 AND 21), -1) <> 21 INSERT @Greske VALUES (N'provera – 8682: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8682), -1) <> 21 INSERT @Greske VALUES (N'provera – 8682: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8682), -1) <> 21 INSERT @Greske VALUES (N'provera – 8682: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8682), -1) <> 1013.482 INSERT @Greske VALUES (N'provera – 8682: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 8682), -1) <> 461.078 INSERT @Greske VALUES (N'provera – 8682: zbir Tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND BrojKola1 = 21), -1) <> 1 INSERT @Greske VALUES (N'provera – 8754: BrojKola1 nije 21');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8754: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 8754 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 8754: bruto2 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7951 AND PredajeOperateruID = 3440), -1) <> 1 INSERT @Greske VALUES (N'provera – 7951: PredajeOperateruID nije 3440');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7951 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 7951: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 7951 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 7951: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (7951, 8754, 8649);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (7951, 8754, 8649) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
