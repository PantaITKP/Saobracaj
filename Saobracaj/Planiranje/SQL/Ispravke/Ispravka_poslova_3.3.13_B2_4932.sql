-- Ispravka_poslova_3.3.13_B2_4932.sql – CimProvera 3.3.13 (PROMPT_v3.3.13 tačka B2; COMMIT dozvoljen promptom kada proba prođe).
--  Voz 300 Sremska Mitrovica → Polesella: posao 5814 (UID 3617, 14.12.) je duplikat posla 4932 – teretnice 5742 i 5750 imaju istih 32 kola (svih 32).
--  Uzrok duplikata: uputna lista 3617 uzeta rezervnim izvorom (grad primaoca r4 – Ferrara) oborila je vezu (DrugeStanice) – ispravljeno u kodu 3.3.13.
--  Pravi voz ima 31 kola (Excel CIT 23 UID 3539, red Total 625 765 / 1 848 840 / 2 474 605 kg); 32. kolo 16278316278-5 je kolona plombi „162783-162785“
--  (R-L438, ispravljeno u kodu): stavka RB 8 teretnice 5742 nosi mase reda RB 7. Mase 4932 (1.908,82 / 645,61) = zbir sa lažnim kolom; CIT 23 je merodavan.
--  Ispravka: 5814 → PRIPOJEN (PripojenPoslu 4932, red se ne briše), teretnica 5750 Zamenjena = 1, dokumenti 3617/3621 → 4932, stavka 16278316278-5 iz 5742
--  DELETE (uz bkp), RB 1…31, 4932: BrojKola2 31, Neto2 1848,84, Tara2 625,765, Bruto2 2474,605. Rezervne kopije planiranje.bkp_3313_b2_* PRE transakcije.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (4932, 5814) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4932 AND BrojKola2 = 32 AND Neto2 = 1908.82) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 5814 AND StanjeGrupe2 = 'STIGLA')
BEGIN SELECT 'STOP: 4932/5814 nisu u očekivanom stanju (već ispravljeno?)' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON b.BrojKola = a.BrojKola WHERE a.BrojTeretnice = 5742 AND b.BrojTeretnice = 5750) <> 32
BEGIN SELECT 'STOP: 5742 i 5750 nemaju istih 32 kola' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE ID = 134194 AND BrojTeretnice = 5742 AND BrojKola = N'16278316278-5')
BEGIN SELECT 'STOP: nema stavke lažnog kola 134194' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (4932, 5814) AND RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, BrojKola2, Neto2, Tara2, Bruto2 FROM planiranje.tmpJobs WHERE ID IN (4932, 5814);
SELECT 'PRE' AS Stanje, BrojTeretnice, COUNT(*) Stavki, SUM(Neto) Neto, SUM(Tara) Tara FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (5742, 5750) GROUP BY BrojTeretnice;

IF OBJECT_ID('planiranje.bkp_3313_b2_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3313_b2_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (4932, 5814);
IF OBJECT_ID('planiranje.bkp_3313_b2_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3313_b2_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (4932, 5814);
IF OBJECT_ID('planiranje.bkp_3313_b2_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3313_b2_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID IN (5742, 5750);
IF OBJECT_ID('planiranje.bkp_3313_b2_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_3313_b2_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (5742, 5750);
IF OBJECT_ID('planiranje.bkp_3313_b2_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_3313_b2_tmpDokument FROM planiranje.tmpDokument WHERE JobID = 5814;

BEGIN TRANSACTION;

UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'PRIPOJEN', StanjeGrupe2 = 'PRIPOJEN', PripojenPoslu = 4932, Izmenjeno = @Sad WHERE ID = 5814;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1 WHERE ID = 5750;
UPDATE planiranje.tmpDokument SET JobID = 4932 WHERE JobID = 5814 AND ID IN (36898, 36901);
DELETE FROM planiranje.tmpTeretnicaStavke WHERE ID = 134194 AND BrojTeretnice = 5742;
;WITH r AS (SELECT ID, ROW_NUMBER() OVER (ORDER BY RB, ID) n FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5742)
UPDATE s SET RB = r.n FROM planiranje.tmpTeretnicaStavke s JOIN r ON r.ID = s.ID;
UPDATE planiranje.tmpJobs SET BrojKola2 = 31, Neto2 = 1848.840, Tara2 = 625.765, Bruto2 = 2474.605, Izmenjeno = @Sad WHERE ID = 4932;
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'BrojKola2' THEN N'31' WHEN 'Neto2' THEN N'1848.840' WHEN 'Tara2' THEN N'625.765' ELSE N'2474.605' END,
       TekstIzDokumenta = N'CIT 23 (Excel UID 3539, red Total): 31 kola, 625 765 / 1 848 840 / 2 474 605 kg – ispravka 3.3.13 B2', Izmenjeno = @Sad
WHERE JobID = 4932 AND TeretnicaID IS NULL AND Kolona IN ('BrojKola2', 'Neto2', 'Tara2', 'Bruto2') AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (5814, NULL, 'StanjeGrupe2', 'STIGLA', 'PRIPOJEN', 'IZRACUNATO', N'Ispravka 3.3.13 B2: duplikat posla 4932 (voz 300, istih 32 kola) – pripojen poslu 4932, teretnica 5750 zamenjena', @Sad),
       (4932, 5742, NULL, NULL, NULL, 'IZRACUNATO', N'Ispravka 3.3.13 B2: obrisana lažna stavka 16278316278-5 (kolona plombi „162783-162785“), RB 1–31; pripojen posao 5814 (UID 3617, 3621)', @Sad),
       (4932, NULL, 'BrojKola2', '32', '31', 'IZRACUNATO', N'Ispravka 3.3.13 B2: CIT 23 31 kola', @Sad),
       (4932, NULL, 'Neto2', '1908.820', '1848.840', 'IZRACUNATO', N'Ispravka 3.3.13 B2: CIT 23 merodavan', @Sad),
       (4932, NULL, 'Tara2', '645.610', '625.765', 'IZRACUNATO', N'Ispravka 3.3.13 B2: CIT 23 merodavan', @Sad),
       (4932, NULL, 'Bruto2', '2554.430', '2474.605', 'IZRACUNATO', N'Ispravka 3.3.13 B2: CIT 23 merodavan', @Sad);

SELECT 'POSLE' AS Stanje, ID, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, BrojKola2, Neto2, Tara2, Bruto2 FROM planiranje.tmpJobs WHERE ID IN (4932, 5814);
SELECT 'POSLE' AS Stanje, BrojTeretnice, COUNT(*) Stavki, SUM(Neto) Neto, SUM(Tara) Tara FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (5742, 5750) GROUP BY BrojTeretnice;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5742) <> 31 OR (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5742) <> 31 INSERT @Greske VALUES (N'5742 nije 31 stavka / RB 1–31');
IF (SELECT SUM(Neto) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5742) <> 1848.84 OR (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 5742) <> 625.765 INSERT @Greske VALUES (N'zbir stavki 5742 nije CIT 23');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = 5814 AND ISNULL(Zamenjena, 0) = 0) INSERT @Greske VALUES (N'5814 ima aktivnu teretnicu');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = 5814) INSERT @Greske VALUES (N'dokument ostao u 5814');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4932 AND BrojKola2 = 31 AND Neto2 = 1848.84 AND Tara2 = 625.765 AND Bruto2 = 2474.605 AND StanjeGrupe2 = 'STIGLA') INSERT @Greske VALUES (N'4932 nije 31 / 1848,84');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 5814 AND PripojenPoslu = 4932 AND StanjeGrupe2 = 'PRIPOJEN') INSERT @Greske VALUES (N'5814 nije pripojen');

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
