-- Ispravka 3.8.3, H (PROMPT_v3.8.3, odeljak S). Menja samo semu planiranje; generisano iz stanja od 26.12.2026.
-- 9226 -> 2407: isti K501-14_Shimns_HBIS_Radinac_TVB_SU-08.12.2026 (UID 1592 .rtf 30.11, UID 4824 .pdf 23.12.): istih 14 kola istim redom i tarama (302,620 t), Radinac - Subotica; kola izmedju nisu ni u jednom drugom poslu.
-- Aktivna ostaje potpunija teretnica 9254 (duzine, stanice).
-- Rezervne kopije: planiranje.bkp_383_H_* (tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsDogadjaj, tmpJobsPolje). @Potvrdi = 0 je proba (ROLLBACK).
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.8.3', @n int;
DECLARE @Greske TABLE (Opis nvarchar(400));

IF OBJECT_ID('planiranje.bkp_383_H_tmpJobs') IS NULL SELECT x.* INTO planiranje.bkp_383_H_tmpJobs FROM planiranje.tmpJobs x WHERE x.ID IN (2407, 9226);
IF OBJECT_ID('planiranje.bkp_383_H_tmpTeretnica') IS NULL SELECT x.* INTO planiranje.bkp_383_H_tmpTeretnica FROM planiranje.tmpTeretnica x WHERE x.JobID IN (2407, 9226);
IF OBJECT_ID('planiranje.bkp_383_H_tmpTeretnicaStavke') IS NULL SELECT x.* INTO planiranje.bkp_383_H_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (2407, 9226));
IF OBJECT_ID('planiranje.bkp_383_H_tmpDokument') IS NULL SELECT x.* INTO planiranje.bkp_383_H_tmpDokument FROM planiranje.tmpDokument x WHERE x.JobID IN (2407, 9226);
IF OBJECT_ID('planiranje.bkp_383_H_tmpJobsDogadjaj') IS NULL SELECT x.* INTO planiranje.bkp_383_H_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj x WHERE x.JobID IN (2407, 9226);
IF OBJECT_ID('planiranje.bkp_383_H_tmpJobsPolje') IS NULL SELECT x.* INTO planiranje.bkp_383_H_tmpJobsPolje FROM planiranje.tmpJobsPolje x WHERE (x.JobID IN (2407, 9226) OR x.TeretnicaID IN (SELECT ID FROM planiranje.tmpTeretnica WHERE JobID IN (2407, 9226)));

SELECT N'PRE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (2407, 9226);
SELECT N'PRE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (2407, 9226) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

BEGIN TRANSACTION;
-- stanje posla mora biti isto kao pri pripremi skripte; posao sa najavom se ne menja
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 2407 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '') INSERT @Greske VALUES (N'2407: stanje je promenjeno posle pripreme ili ima najavu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WITH (UPDLOCK, HOLDLOCK) WHERE ID = 9226 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND ISNULL(CONVERT(varchar(19), Izmenjeno, 120), '') = '2026-12-23 11:29:13') INSERT @Greske VALUES (N'9226: stanje je promenjeno posle pripreme ili ima najavu');

UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 9254, Izmenjeno = SYSDATETIME() WHERE ID = 2157;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'teretnica 2157 zamenjena: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
UPDATE planiranje.tmpDokument SET TeretnicaID = 9254 WHERE TeretnicaID = 2157;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (2407, 2157, N'Zamenjena', N'0', N'1', NULL, 'ISPRAVKA', @V + N': isti spisak, potpunija teretnica 9254', SYSDATETIME(), 'Agent');
-- ---- 9226 PRIPOJEN 2407
UPDATE planiranje.tmpDokument SET JobID = 2407 WHERE JobID = 9226;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 2407 WHERE JobID = 9226;
UPDATE planiranje.tmpTeretnica SET JobID = 2407, Izmenjeno = SYSDATETIME() WHERE JobID = 9226;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = CASE WHEN StanjeGrupe2 IS NULL THEN NULL ELSE N'PRIPOJEN' END, PripojenPoslu = 2407,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 2407: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 2407 (' + @V + N'): isti K501 u drugom formatu, istih 14 kola (UID 1592 i 4824)' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 9226 AND PripojenPoslu IS NULL;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'9226 pripojen: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (9226, NULL, N'PripojenPoslu', NULL, N'2407', NULL, 'ISPRAVKA', @V + N': isti K501 u drugom formatu, istih 14 kola (UID 1592 i 4824)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobs SET Duzina1 = 168.00, PosiljalacID1 = 1416, PrimalacID1 = 1176, UtovarnoMesto1Tekst = N'Industrijski kolosek TVB', PoslednjiDokumentID = 55704, Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 2407;
SET @n = @@ROWCOUNT; IF @n <> 1 INSERT @Greske VALUES (N'posao 2407: ' + CONVERT(nvarchar(10), @n) + N' umesto 1');
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (2407, NULL, N'Duzina1', NULL, N'168.00', 55704, 'ISPRAVKA', @V + N': iz potpunijeg primerka (UID 4824)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'168.00', DokumentID = 55704, Izmenjeno = SYSDATETIME() WHERE JobID = 2407 AND Kolona = N'Duzina1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (2407, NULL, N'PosiljalacID1', NULL, N'1416', 55704, 'ISPRAVKA', @V + N': iz potpunijeg primerka (UID 4824)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1416', DokumentID = 55704, Izmenjeno = SYSDATETIME() WHERE JobID = 2407 AND Kolona = N'PosiljalacID1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (2407, NULL, N'PrimalacID1', NULL, N'1176', 55704, 'ISPRAVKA', @V + N': iz potpunijeg primerka (UID 4824)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'1176', DokumentID = 55704, Izmenjeno = SYSDATETIME() WHERE JobID = 2407 AND Kolona = N'PrimalacID1' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (2407, NULL, N'UtovarnoMesto1Tekst', NULL, N'Industrijski kolosek TVB', 55704, 'ISPRAVKA', @V + N': iz potpunijeg primerka (UID 4824)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'Industrijski kolosek TVB', DokumentID = 55704, Izmenjeno = SYSDATETIME() WHERE JobID = 2407 AND Kolona = N'UtovarnoMesto1Tekst' AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor) VALUES (2407, NULL, N'PoslednjiDokumentID', NULL, N'55704', 55704, 'ISPRAVKA', @V + N': iz potpunijeg primerka (UID 4824)', SYSDATETIME(), 'Agent');
UPDATE planiranje.tmpJobsPolje SET Vrednost = N'55704', DokumentID = 55704, Izmenjeno = SYSDATETIME() WHERE JobID = 2407 AND Kolona = N'PoslednjiDokumentID' AND RucnoIzmenjeno = 0;

-- ---- provera
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 9226 AND PripojenPoslu = 2407 AND StanjeGrupe1 = 'PRIPOJEN'), -1) <> 1 INSERT @Greske VALUES (N'provera – 9226 nije pripojen 2407');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 2407 AND ISNULL(Grupa, 1) = 1 AND Zamenjena = 0), -1) <> 1 INSERT @Greske VALUES (N'provera – 2407: aktivnih teretnica grupe 1');
IF ISNULL((SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9254 AND RB BETWEEN 1 AND 14), -1) <> 14 INSERT @Greske VALUES (N'provera – 9254: kola / RB');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9254), -1) <> 14 INSERT @Greske VALUES (N'provera – 9254: broj stavki');
IF ISNULL((SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9254), -1) <> 14 INSERT @Greske VALUES (N'provera – 9254: poslednji RB');
IF ISNULL((SELECT ISNULL(SUM(Neto), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9254), -1) <> 0 INSERT @Greske VALUES (N'provera – 9254: zbir Neto');
IF ISNULL((SELECT ISNULL(SUM(Tara), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9254), -1) <> 302.62 INSERT @Greske VALUES (N'provera – 9254: zbir Tara');
IF ISNULL((SELECT ISNULL(SUM(Duzina), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 9254), -1) <> 168 INSERT @Greske VALUES (N'provera – 9254: zbir Duzina');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 2407 AND BrojKola1 = 14), -1) <> 1 INSERT @Greske VALUES (N'provera – 2407: BrojKola1 nije 14');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 2407 AND Bruto1 = 302.62), -1) <> 1 INSERT @Greske VALUES (N'provera – 2407: Bruto1 nije 302.62');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 2407 AND Bruto1 IS NOT NULL AND ABS(ISNULL(Neto1, 0) + ISNULL(Tara1, 0) - Bruto1) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 2407: bruto1 nije neto + tara');
IF ISNULL((SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = 2407 AND Bruto2 IS NOT NULL AND ABS(ISNULL(Neto2, 0) + ISNULL(Tara2, 0) - Bruto2) > 0.001), -1) <> 0 INSERT @Greske VALUES (N'provera – 2407: bruto2 nije neto + tara');
SELECT N'POSLE' Stanje, ID, StanjeGrupe1 G1, StanjeGrupe2 G2, PripojenPoslu, BrojKola1, Neto1, Tara1, Bruto1, Duzina1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, RIDBroj2, ETA1, Referenca, PredajeOperateruID FROM planiranje.tmpJobs WHERE ID IN (2407, 9226);
SELECT N'POSLE' Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, COUNT(s.ID) Stavki, SUM(s.Neto) Neto, SUM(s.Tara) Tara, SUM(s.Duzina) Duzina FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID WHERE t.JobID IN (2407, 9226) GROUP BY t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID;

IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT * FROM @Greske; ROLLBACK; SELECT N'GREŠKA – ROLLBACK' Rezultat; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Rezultat; END
ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Rezultat; END
