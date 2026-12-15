-- Ispravka_poslova_3.3.13_C1_1932.sql – CimProvera 3.3.13 (PROMPT_v3.3.13 tačka C1, odluka korisnika 14.12. O1 = A; COMMIT dozvoljen promptom kada proba prođe).
--  C1 (R-L413): posao 1932 (Prahovo, grupa 2 – prazna kola). UID 1212 (27.11. 14:30) nacrt CUV bez r62 (21 kola, 475,2 t) + spisak „Zoznam vg_Prahovo - Svetec.xls“
--  (teretnica 1796, 11 kola); UID 1254 (27.11. 17:03) konačni CUV r62 72-141150-3212-171000 (12 kola, 271,2 t) + CIT 23 (teretnica 1795, 12 kola).
--  Agent je sabrao nacrt i konačni list: BrojKola2 32, Tara2 = Bruto2 721,4. Konačni list sa r62 iste relacije, istog dana i iste vrste (prazna) zamenjuje nacrt.
--  Ispravka: zapis nacrta TL:sadrzaj:ecfc68b7… se briše (DELETE uz bkp), teretnica nacrta 1796 Zamenjena = 1 (stavke nisu aktivne), grupa 2 = 12 kola / 271,2 t.
--  Zajednička kola nacrta i konačnog lista: teretnice 1795 i 1796 nemaju nijedno zajedničko kolo (0); nacrt CUV nema brojeve kola (samo „21“).
--  Rezervne kopije planiranje.bkp_3313_c1_* PRE transakcije. Ručno menjana polja se ne diraju.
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

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1932 AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1932 AND BrojKola2 = 32 AND Tara2 = 721.4)
BEGIN SELECT 'STOP: 1932 nije u očekivanom stanju (već ispravljen?)' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE ID = 50931 AND JobID = 1932 AND Kolona LIKE 'TL:sadrzaj:ecfc68b7%')
BEGIN SELECT 'STOP: nema zapisa nacrta 50931' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE ID = 52879 AND JobID = 1932 AND Kolona = 'TL:r62:72-141150-3212-171000')
BEGIN SELECT 'STOP: nema zapisa konačnog lista 52879' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 1932 AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1 AND Kolona IN ('BrojKola2', 'Neto2', 'Tara2', 'Bruto2'))
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1795) <> 12 OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1796) <> 11
BEGIN SELECT 'STOP: teretnice 1795/1796 nisu 12/11 stavki' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, ID, BrojKola2, Neto2, Tara2, Bruto2 FROM planiranje.tmpJobs WHERE ID = 1932;
SELECT 'PRE' AS Stanje, ID, Grupa, Zamenjena FROM planiranje.tmpTeretnica WHERE JobID = 1932;
SELECT 'ZAJEDNICKA KOLA 1795/1796' AS Stanje, COUNT(*) Kola FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON b.BrojKola = a.BrojKola WHERE a.BrojTeretnice = 1795 AND b.BrojTeretnice = 1796;

IF OBJECT_ID('planiranje.bkp_3313_c1_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3313_c1_tmpJobs FROM planiranje.tmpJobs WHERE ID = 1932;
IF OBJECT_ID('planiranje.bkp_3313_c1_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3313_c1_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 1932;
IF OBJECT_ID('planiranje.bkp_3313_c1_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3313_c1_tmpTeretnica FROM planiranje.tmpTeretnica WHERE JobID = 1932;

BEGIN TRANSACTION;

DELETE FROM planiranje.tmpJobsPolje WHERE ID = 50931 AND JobID = 1932;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1 WHERE ID = 1796 AND JobID = 1932;
UPDATE planiranje.tmpJobs SET BrojKola2 = 12, Neto2 = 0, Tara2 = 271.2, Bruto2 = 271.2, Izmenjeno = @Sad WHERE ID = 1932;
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'BrojKola2' THEN N'12' WHEN 'Neto2' THEN N'0' ELSE N'271.2' END,
       TekstIzDokumenta = N'konačni CUV r62 72-141150-3212-171000 (UID 1254): 12 kola, 271,2 t – nacrt (21 kola) zamenjen, ispravka 3.3.13 C1', Izmenjeno = @Sad
WHERE JobID = 1932 AND TeretnicaID IS NULL AND Kolona IN ('BrojKola2', 'Neto2', 'Tara2', 'Bruto2') AND RucnoIzmenjeno = 0;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (1932, 1796, NULL, NULL, NULL, 'IZRACUNATO', N'Ispravka 3.3.13 C1: nacrt zamenjen konačnim listom (21 → 12 kola) – teretnica nacrta 1796 (11 kola, „Zoznam vg_Prahovo - Svetec.xls“) nije aktivna', @Sad),
       (1932, NULL, 'BrojKola2', '32', '12', 'IZRACUNATO', N'Ispravka 3.3.13 C1: 32 = nacrt CUV (21) + spisak; konačni CUV r62 12 kola', @Sad),
       (1932, NULL, 'Tara2', '721.4', '271.2', 'IZRACUNATO', N'Ispravka 3.3.13 C1: konačni CUV 271,2 t', @Sad),
       (1932, NULL, 'Bruto2', '721.4', '271.2', 'IZRACUNATO', N'Ispravka 3.3.13 C1: konačni CUV 271,2 t', @Sad);

SELECT 'POSLE' AS Stanje, ID, BrojKola2, Neto2, Tara2, Bruto2 FROM planiranje.tmpJobs WHERE ID = 1932;
SELECT 'POSLE' AS Stanje, ID, Grupa, Zamenjena FROM planiranje.tmpTeretnica WHERE JobID = 1932;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1932 AND BrojKola2 = 12 AND Tara2 = 271.2 AND Bruto2 = 271.2 AND Neto2 = 0) INSERT @Greske VALUES (N'zaglavlje nije 12 / 271,2');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 1932 AND Kolona LIKE 'TL:sadrzaj:%') INSERT @Greske VALUES (N'zapis nacrta postoji');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 1932 AND t.Grupa = 2 AND ISNULL(t.Zamenjena, 0) = 0) <> 12 INSERT @Greske VALUES (N'aktivnih stavki grupe 2 nije 12');
IF (SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 1795) <> 271.2 INSERT @Greske VALUES (N'tara teretnice 1795 nije 271,2');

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
