-- Ispravka_poslova_3.3.9_F8.sql – CimProvera 3.3.9 F8 (V5, #136, #141; PROMPT_v3.3.9 F8; COMMIT dozvoljen promptom 11.12.).
--  GG058 + GG059 (VTG Hellas, prazne cisterne Thriassio / Sindos → Kazincbarcika, voz 46960 na oba Excel spiska UID 2853) su jedan voz = jedan posao.
--  Agent je 10.12. (UID 2978) otvorio dva posla: 4540 (GG059, 15 kola, teretnica 3967) i 4541 (GG058, 15 kola, teretnica 3966).
--  Ispravka (isto što 3.3.9 radi pri upisu – BrojVozaSaSpiska + SpojiNaknadnoPovezan):
--   * 4541 pripojen poslu 4540 (PRIPOJEN, PripojenPoslu, ključ „PRIPOJEN 4540: …“, ne briše se); zapis TL GG058 → 4540 (dva lista istog voza);
--   * 4540: BrojKola1 30, Tara1 = Bruto1 = 649,440 t, Neto1 0 (zbir oba lista); OtpravnaID ostaje 1051 (GG059), otpravna GG058 je na stavkama i u napomeni;
--   * jedna aktivna teretnica 3966 (30 stavki: GG058 RB 1–15, GG059 RB 16–30, uputna po stavci ostaje), teretnica 3967 je zamenjena (Zamenjena, ZamenjenaTeretnicaID = 3966),
--     ne briše se; dokumenti UID 2853 i 2978 → posao 4540, teretnica 3966.
-- Ispravke se NE označavaju kao ručne; istorija „Ispravka 3.3.9 F8“. Rezervna kopija planiranje.bkp_339f8_* PRE transakcije. Pokretanje: Pokreni-OpSql.ps1 (proba), pa -Potvrdi.
SET NOCOUNT ON; SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
IF OBJECT_ID('tempdb..#Cfg') IS NOT NULL DROP TABLE #Cfg;
CREATE TABLE #Cfg (Potvrdi bit);
INSERT #Cfg VALUES (0); -- POTVRDI
GO
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @Potvrdi bit = (SELECT TOP 1 Potvrdi FROM #Cfg);
DECLARE @Sad datetime2(0) = SYSDATETIME();

-- zaštite
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (4540, 4541) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4541 AND StanjeGrupe1 = 'PRIPOJEN')
BEGIN SELECT 'STOP: 4541 je već pripojen (skripta je već izvršena?)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3966 AND JobID = 4541 AND ISNULL(Zamenjena, 0) = 0) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3967 AND JobID = 4540 AND ISNULL(Zamenjena, 0) = 0)
BEGIN SELECT 'STOP: teretnice 3966 / 3967 nisu u očekivanom stanju' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (4540, 4541) AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1 AND Kolona IN ('BrojKola1', 'Tara1', 'Bruto1', 'Neto1', 'StanjeGrupe1', 'KljucPosiljke', 'Napomena'))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON b.BrojTeretnice = 3967 AND REPLACE(REPLACE(b.BrojKola, ' ', ''), '-', '') = REPLACE(REPLACE(a.BrojKola, ' ', ''), '-', '') WHERE a.BrojTeretnice = 3966)
BEGIN SELECT 'STOP: teretnice 3966 i 3967 imaju ista kola' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, OtpravnaID, UputnaID, BrojKola1, Neto1, Tara1, Bruto1, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, LEFT(KljucPosiljke, 60) KljucPosiljke FROM planiranje.tmpJobs WHERE ID IN (4540, 4541);
SELECT 'PRE' AS Stanje, t.ID, t.JobID, t.Grupa, ISNULL(t.Zamenjena, 0) Zamenjena, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki FROM planiranje.tmpTeretnica t WHERE t.ID IN (3966, 3967);

-- rezervna kopija (van transakcije)
IF OBJECT_ID('planiranje.bkp_339f8_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_339f8_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (4540, 4541);
IF OBJECT_ID('planiranje.bkp_339f8_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_339f8_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID IN (3966, 3967);
IF OBJECT_ID('planiranje.bkp_339f8_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_339f8_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3966, 3967);
IF OBJECT_ID('planiranje.bkp_339f8_tmpDokument') IS NULL SELECT ID, UID, ImeFajla, JobID, TeretnicaID, Grupa INTO planiranje.bkp_339f8_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (4540, 4541) OR TeretnicaID IN (3966, 3967);
IF OBJECT_ID('planiranje.bkp_339f8_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_339f8_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (4540, 4541);

BEGIN TRANSACTION;

-- 1. jedna teretnica: stavke GG059 (3967) dopisane u 3966 posle stavki GG058; 3967 zamenjena
DECLARE @rb int = (SELECT ISNULL(MAX(RB), 0) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3966);
UPDATE planiranje.tmpTeretnicaStavke SET BrojTeretnice = 3966, RB = RB + @rb WHERE BrojTeretnice = 3967;
UPDATE planiranje.tmpTeretnica SET JobID = 4540, Verzija = Verzija + 1, Izmenjeno = @Sad WHERE ID = 3966;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 3966, Izmenjeno = @Sad WHERE ID = 3967;
UPDATE planiranje.tmpDokument SET JobID = 4540, TeretnicaID = 3966 WHERE ID IN (27231, 27232, 30275, 30276) AND Izvor = 'Agent';
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4540, 3966, 'BrojKola', '15', '30', 'IZRACUNATO', N'Ispravka 3.3.9 F8 (V5, #136): spiskovi GG058 i GG059 istog voza 46960 – jedna teretnica 3966 (GG058 RB 1–15, GG059 RB 16–30); teretnica 3967 zamenjena', @Sad),
       (4540, 3967, 'Zamenjena', '0', '1', 'IZRACUNATO', N'Ispravka 3.3.9 F8 (V5): stavke teretnice 3967 (GG059) dopisane u teretnicu 3966', @Sad);

-- 2. zapis TL GG058 → 4540; zaglavlje 4540 = zbir oba lista
UPDATE planiranje.tmpJobsPolje SET JobID = 4540 WHERE JobID = 4541 AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%';
DECLARE @tara decimal(18,3) = (SELECT SUM(Tara1) FROM planiranje.tmpJobs WHERE ID IN (4540, 4541));
DECLARE @bk1 int = (SELECT BrojKola1 FROM planiranje.tmpJobs WHERE ID = 4540), @t1 decimal(18,3) = (SELECT Tara1 FROM planiranje.tmpJobs WHERE ID = 4540);
UPDATE planiranje.tmpJobs SET BrojKola1 = 30, Neto1 = 0, Tara1 = @tara, Bruto1 = @tara,
       Napomena = LEFT(ISNULL(Napomena + NCHAR(10), N'') + N'Voz 46960 = GG058 (otpravna Sindos, posao 4541) + GG059 (otpravna Thriassio) – jedan posao (ispravka 3.3.9 F8); otpravna po kolima na teretnici', 2000),
       Izmenjeno = @Sad
WHERE ID = 4540;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4540, 'BrojKola1', CAST(@bk1 AS nvarchar(10)), '30', 'IZRACUNATO', N'Ispravka 3.3.9 F8 (V5, #141): GG058 + GG059 voz 46960 – jedan posao, zbir oba lista', @Sad),
       (4540, 'Tara1', CAST(@t1 AS nvarchar(30)), CAST(@tara AS nvarchar(30)), 'IZRACUNATO', N'Ispravka 3.3.9 F8 (V5): tara = bruto zbir oba lista (prazna kola, neto 0)', @Sad);

-- 3. 4541 pripojen poslu 4540 (ne briše se)
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'PRIPOJEN', StanjeGrupe2 = 'PRIPOJEN', PripojenPoslu = 4540,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 4540: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 4540, ' + CONVERT(nvarchar(16), @Sad, 104) + N' (ispravka 3.3.9 F8): GG058 i GG059 su jedan voz 46960' + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenjeno = @Sad
WHERE ID = 4541;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (4541, 'StanjeGrupe1', 'STIGLA', 'PRIPOJEN', 'IZRACUNATO', N'Ispravka 3.3.9 F8 (V5): pripojen poslu 4540 – GG058 i GG059 voz 46960; teretnica 3966 i dokumenti premešteni; posao je zatvoren, nije obrisan', @Sad);

-- POSLE + provera
SELECT 'POSLE' AS Stanje, ID, OtpravnaID, UputnaID, BrojKola1, Neto1, Tara1, Bruto1, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, LEFT(KljucPosiljke, 60) KljucPosiljke FROM planiranje.tmpJobs WHERE ID IN (4540, 4541);
SELECT 'POSLE' AS Stanje, t.ID, t.JobID, t.Grupa, ISNULL(t.Zamenjena, 0) Zamenjena, t.ZamenjenaTeretnicaID, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki,
       (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) RazlicitihRB FROM planiranje.tmpTeretnica t WHERE t.ID IN (3966, 3967);
SELECT 'POSLE' AS Stanje, JobID, TeretnicaID, COUNT(*) Dokumenata FROM planiranje.tmpDokument WHERE JobID IN (4540, 4541) GROUP BY JobID, TeretnicaID;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 4540 AND ISNULL(Zamenjena, 0) = 0) <> 1 INSERT @Greske VALUES (N'4540 nema tačno jednu aktivnu teretnicu');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3966) <> 30 INSERT @Greske VALUES (N'teretnica 3966 nema 30 stavki');
IF (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3966) <> 30 OR (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3966) <> 30 INSERT @Greske VALUES (N'RB teretnice 3966 nisu 1…30');
IF (SELECT BrojKola1 FROM planiranje.tmpJobs WHERE ID = 4540) <> 30 INSERT @Greske VALUES (N'4540 BrojKola1 ≠ 30');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 4541) INSERT @Greske VALUES (N'4541 još ima dokumente');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 4541 AND ISNULL(Zamenjena, 0) = 0) INSERT @Greske VALUES (N'4541 još ima aktivnu teretnicu');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4541 AND StanjeGrupe1 = 'PRIPOJEN' AND PripojenPoslu = 4540) INSERT @Greske VALUES (N'4541 nije pripojen');
IF ABS((SELECT Bruto1 FROM planiranje.tmpJobs WHERE ID = 4540) - (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3966)) > 0.01 * (SELECT Bruto1 FROM planiranje.tmpJobs WHERE ID = 4540)
    INSERT @Greske VALUES (N'Bruto1 4540 se ne slaže sa zbirom tare stavki (±1 %)');

IF EXISTS (SELECT 1 FROM @Greske)
BEGIN
    SELECT 'PROVERA PALA' AS Rezultat, Opis FROM @Greske;
    ROLLBACK TRANSACTION;
    PRINT 'ROLLBACK (provera pala)';
END
ELSE IF @Potvrdi = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT 'COMMIT';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT 'PROBA – ROLLBACK (provera prošla)';
END
