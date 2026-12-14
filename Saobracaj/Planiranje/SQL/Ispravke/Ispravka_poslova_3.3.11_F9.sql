-- Ispravka_poslova_3.3.11_F9.sql – CimProvera 3.3.11 F9 (V2, V3, #137, #138 iz 3.3.9: RID, Dokument i VRNP na postojećim stavkama; PROMPT_v3.3.11 F9).
--  Izvori (originali iz arhive, pročitani 12.12.):
--   * 3698 – CIM-ovi UID 2614 (efuvarlevel …714048/714063/714071/714097/714105) i UID 2674 (0081270219/23/30/33/34), GG060/GG061.xlsx: kola po listu (r62),
--     RID iz r21 lista (80/1789 HCl, 80/1824 NaOH, 85/2031 HNO3), NHM po kolima (2806 / 2815 / 2808). VRNP 1274 na Thriasio stavkama je greška čitača
--     (šifra pošiljaoca 127407 pročitana kao NHM); 3617/Sindos stavke imaju 2808 na svih 15 (tačno samo za 33547841109-3).
--   * 1865 – CIM-ovi UID 1169 (0081266237/38/41/42/46/48/52 = r62 712968/712976/713024/713032/713008/712984/712992); RID je 27.11. obrisan spiskom 11.23_SINDOS (greška).
--   * 4540 – ista 30 kola kao 1865, povratak praznih neočišćenih cisterni (GG058_empty / GG059empty: „Letztes Ladegut 80, UN 1789 (NHM 2806)“ …, NHM 992200):
--     RID po kolima, VRNP 1274 → 9922. Dokument se NE upisuje (lista nema r62 u obliku broja otpravljanja – samo „Cim Nr 2773/2772“; oblik nije potvrđen).
--   * 4048 – četiri CIM-a UID 2802 (po jedna cisterna, broj kola u imenu fajla): Dokument i DokumentID po listu (091201–091204), RID X886/1831 (RIDBroj1 posla).
--   * 1933 grupa 2 (RID 268/1005, VRNP 9922) je u F2 – ovde se ne ponavlja.
--  Pravilo: upisuje se samo prazno polje ili vrednost koju je agent upisao (Dokument = broj otpravljanja posla iz r62, VRNP agenta); ručno menjane stavke se ne diraju (STOP).
--  Skripta radi i pre i posle F1: stavke se traže po JobID + BrojKola u aktivnim teretnicama posla (ne po ID teretnice).
-- Istorija „Ispravka 3.3.11 F9“ po stavci i koloni. Rezervna kopija planiranje.bkp_3311_f9_tmpTeretnicaStavke PRE transakcije.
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

-- JobID, BrojKola, Dokument (NULL = ne menja se), RID, VRNP (NULL = ne menja se), DokumentID (NULL = ne menja se), DokStari (agentova vrednost Dokument koja sme da se zameni)
DECLARE @M TABLE (JobID int NOT NULL, BrojKola nvarchar(40) NOT NULL, Dokument nvarchar(40) NULL, RID nvarchar(60) NOT NULL, VRNP nvarchar(40) NULL, DokumentID int NULL, DokStari nvarchar(40) NULL,
                  PRIMARY KEY (JobID, BrojKola));
INSERT @M (JobID, BrojKola, Dokument, RID, VRNP, DokumentID, DokStari) VALUES
(3698, N'37847840550-9', N'714048', N'80/1789', N'2806', NULL, '714063'),
(3698, N'33807865240-5', N'714048', N'80/1789', N'2806', NULL, '714063'),
(3698, N'37807846139-9', N'714048', N'80/1789', N'2806', NULL, '714063'),
(3698, N'37807931369-8', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37847931658-0', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807931733-5', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807931894-5', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'33807873586-1', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807834068-4', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807834076-7', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807834085-8', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807834089-0', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807834091-6', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807834094-0', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807834099-9', N'714063', N'80/1824', N'2815', NULL, '714063'),
(3698, N'33547841109-3', N'714071', N'85/2031', N'2808', NULL, '714063'),
(3698, N'33847846110-0', N'714105', N'80/1789', N'2806', NULL, '714063'),
(3698, N'33847846583-8', N'714105', N'80/1789', N'2806', NULL, '714063'),
(3698, N'33847846821-2', N'714105', N'80/1789', N'2806', NULL, '714063'),
(3698, N'33847846824-6', N'714105', N'80/1789', N'2806', NULL, '714063'),
(3698, N'37847933759-4', N'714105', N'80/1789', N'2806', NULL, '714063'),
(3698, N'37847933931-9', N'714105', N'80/1789', N'2806', NULL, '714063'),
(3698, N'37807834033-8', N'714097', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807931370-6', N'714097', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807931384-7', N'714097', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37847931668-9', N'714097', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807833233-5', N'714097', N'80/1824', N'2815', NULL, '714063'),
(3698, N'37807833238-4', N'714097', N'80/1824', N'2815', NULL, '714063'),
(3698, N'33807873583-8', N'714097', N'80/1824', N'2815', NULL, '714063'),
(3698, N'33807873590-3', N'714097', N'80/1824', N'2815', NULL, '714063'),
(1865, N'37847840530-1', N'712968', N'80/1789', NULL, NULL, '713032'),
(1865, N'37807840532-1', N'712968', N'80/1789', NULL, NULL, '713032'),
(1865, N'37847840572-3', N'712968', N'80/1789', NULL, NULL, '713032'),
(1865, N'37807840512-3', N'712968', N'80/1789', NULL, NULL, '713032'),
(1865, N'33547841094-7', N'713008', N'85/2031', NULL, NULL, '713032'),
(1865, N'37847931667-1', N'713024', N'80/1824', NULL, NULL, '713032'),
(1865, N'37847931688-7', N'713024', N'80/1824', NULL, NULL, '713032'),
(1865, N'37847931694-5', N'713024', N'80/1824', NULL, NULL, '713032'),
(1865, N'37807931734-3', N'713024', N'80/1824', NULL, NULL, '713032'),
(1865, N'33807873570-5', N'713024', N'80/1824', NULL, NULL, '713032'),
(1865, N'37807834003-1', N'713024', N'80/1824', NULL, NULL, '713032'),
(1865, N'37807834064-3', N'713024', N'80/1824', NULL, NULL, '713032'),
(1865, N'37847931604-4', N'713024', N'80/1824', NULL, NULL, '713032'),
(1865, N'37847931615-0', N'713024', N'80/1824', NULL, NULL, '713032'),
(1865, N'37847931635-8', N'713024', N'80/1824', NULL, NULL, '713032'),
(1865, N'37807840527-1', N'712976', N'80/1789', NULL, NULL, '713032'),
(1865, N'33847846589-5', N'712976', N'80/1789', NULL, NULL, '713032'),
(1865, N'33547841080-6', N'712984', N'85/2031', NULL, NULL, '713032'),
(1865, N'33877929013-3', N'712992', N'80/1791', NULL, NULL, '713032'),
(1865, N'37847931649-9', N'713032', N'80/1824', NULL, NULL, '713032'),
(1865, N'37847931653-1', N'713032', N'80/1824', NULL, NULL, '713032'),
(1865, N'37847931664-8', N'713032', N'80/1824', NULL, NULL, '713032'),
(1865, N'37847931618-4', N'713032', N'80/1824', NULL, NULL, '713032'),
(1865, N'37847931606-9', N'713032', N'80/1824', NULL, NULL, '713032'),
(1865, N'37807931401-9', N'713032', N'80/1824', NULL, NULL, '713032'),
(1865, N'33807873595-2', N'713032', N'80/1824', NULL, NULL, '713032'),
(1865, N'37807833229-3', N'713032', N'80/1824', NULL, NULL, '713032'),
(1865, N'33807873557-2', N'713032', N'80/1824', NULL, NULL, '713032'),
(1865, N'33877929319-4', N'713032', N'80/1824', NULL, NULL, '713032'),
(1865, N'33877879637-9', N'713032', N'80/1824', NULL, NULL, '713032'),
(4540, N'37847840530-1', NULL, N'80/1789', N'9922', NULL, NULL),
(4540, N'37807840532-1', NULL, N'80/1789', N'9922', NULL, NULL),
(4540, N'37847840572-3', NULL, N'80/1789', N'9922', NULL, NULL),
(4540, N'37807840512-3', NULL, N'80/1789', N'9922', NULL, NULL),
(4540, N'33547841094-7', NULL, N'85/2031', N'9922', NULL, NULL),
(4540, N'37847931667-1', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37847931688-7', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37847931694-5', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37807931734-3', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'33807873570-5', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37807834003-1', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37807834064-3', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37847931604-4', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37847931615-0', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37847931635-8', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37807840527-1', NULL, N'80/1789', N'9922', NULL, NULL),
(4540, N'33847846589-5', NULL, N'80/1789', N'9922', NULL, NULL),
(4540, N'33547841080-6', NULL, N'85/2031', N'9922', NULL, NULL),
(4540, N'33877929013-3', NULL, N'80/1791', N'9922', NULL, NULL),
(4540, N'37847931649-9', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37847931653-1', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37847931664-8', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37847931618-4', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37847931606-9', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37807931401-9', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'33807873595-2', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'37807833229-3', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'33807873557-2', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'33877929319-4', NULL, N'80/1824', N'9922', NULL, NULL),
(4540, N'33877879637-9', NULL, N'80/1824', N'9922', NULL, NULL),
(4048, N'37807868019-6', N'091201', N'X886/1831', NULL, 27211, '091204'),
(4048, N'37807867713-5', N'091202', N'X886/1831', NULL, 27212, '091204'),
(4048, N'37807867723-4', N'091203', N'X886/1831', NULL, 27213, '091204'),
(4048, N'37807867725-9', N'091204', N'X886/1831', NULL, 27210, '091204');

-- stavke aktivnih teretnica posla
DECLARE @S TABLE (StavkaID int PRIMARY KEY, TeretnicaID int, JobID int, BrojKola nvarchar(40));
INSERT @S SELECT s.ID, t.ID, t.JobID, s.BrojKola
FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice AND t.Zamenjena = 0 AND t.Izvor = 'Agent'
JOIN @M m ON m.JobID = t.JobID AND m.BrojKola = s.BrojKola;

-- zaštite
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (3698, 1865, 4540, 4048) AND (Izvor <> 'Agent' OR NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL))
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF (SELECT COUNT(*) FROM @M) <> 94 OR (SELECT COUNT(*) FROM @S) <> 94 OR (SELECT COUNT(DISTINCT JobID + 0) FROM @S) <> 4
   OR EXISTS (SELECT 1 FROM @S GROUP BY JobID, BrojKola HAVING COUNT(*) > 1)
BEGIN SELECT 'STOP: kola iz mape nisu tačno jednom u aktivnim teretnicama posla' AS Greska, (SELECT COUNT(*) FROM @S) Nadjeno; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p JOIN (SELECT DISTINCT TeretnicaID FROM @S) x ON x.TeretnicaID = p.TeretnicaID WHERE p.RucnoIzmenjeno = 1 OR ISNULL(p.Izmenio, N'') NOT IN (N'', N'CimProvera'))
BEGIN SELECT 'STOP: ručno menjano polje teretnice' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM @S x JOIN planiranje.tmpTeretnicaStavke s ON s.ID = x.StavkaID JOIN @M m ON m.JobID = x.JobID AND m.BrojKola = x.BrojKola
           WHERE (ISNULL(s.RID, N'') NOT IN (N'', m.RID))
              OR (m.Dokument IS NOT NULL AND ISNULL(s.Dokument, N'') NOT IN (N'', m.Dokument, ISNULL(m.DokStari, N''))))
BEGIN SELECT 'STOP: RID ili Dokument stavke nije prazan niti agentova vrednost' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM @S x JOIN planiranje.tmpTeretnicaStavke s ON s.ID = x.StavkaID JOIN @M m ON m.JobID = x.JobID AND m.BrojKola = x.BrojKola
           WHERE m.DokumentID IS NOT NULL AND ISNULL(s.DokumentID, 0) NOT IN (0, 27213, m.DokumentID))
BEGIN SELECT 'STOP: DokumentID 4048 nije agentov' AS Greska; RETURN; END

SELECT 'PRE' AS Stanje, x.JobID, x.TeretnicaID, COUNT(*) Stavki,
       SUM(CASE WHEN ISNULL(s.RID, N'') = N'' THEN 1 ELSE 0 END) BezRID,
       SUM(CASE WHEN m.Dokument IS NOT NULL AND ISNULL(s.Dokument, N'') <> m.Dokument THEN 1 ELSE 0 END) DokumentDrugi,
       SUM(CASE WHEN m.VRNP IS NOT NULL AND ISNULL(s.VRNP, N'') <> m.VRNP THEN 1 ELSE 0 END) VrnpDrugi,
       SUM(CASE WHEN m.DokumentID IS NOT NULL AND ISNULL(s.DokumentID, 0) <> m.DokumentID THEN 1 ELSE 0 END) DokIdDrugi
FROM @S x JOIN planiranje.tmpTeretnicaStavke s ON s.ID = x.StavkaID JOIN @M m ON m.JobID = x.JobID AND m.BrojKola = x.BrojKola
GROUP BY x.JobID, x.TeretnicaID ORDER BY x.JobID, x.TeretnicaID;

-- rezervna kopija (van transakcije)
IF OBJECT_ID('planiranje.bkp_3311_f9_tmpTeretnicaStavke') IS NULL SELECT s.* INTO planiranje.bkp_3311_f9_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke s WHERE s.ID IN (SELECT StavkaID FROM @S);

DECLARE @nRid int, @nDok int, @nVrnp int, @nDokId int;
SELECT @nRid = SUM(CASE WHEN ISNULL(s.RID, N'') <> m.RID THEN 1 ELSE 0 END),
       @nDok = SUM(CASE WHEN m.Dokument IS NOT NULL AND ISNULL(s.Dokument, N'') <> m.Dokument THEN 1 ELSE 0 END),
       @nVrnp = SUM(CASE WHEN m.VRNP IS NOT NULL AND ISNULL(s.VRNP, N'') <> m.VRNP THEN 1 ELSE 0 END),
       @nDokId = SUM(CASE WHEN m.DokumentID IS NOT NULL AND ISNULL(s.DokumentID, 0) <> m.DokumentID THEN 1 ELSE 0 END)
FROM @S x JOIN planiranje.tmpTeretnicaStavke s ON s.ID = x.StavkaID JOIN @M m ON m.JobID = x.JobID AND m.BrojKola = x.BrojKola;

BEGIN TRANSACTION;

-- istorija pre izmene (stara → nova vrednost po stavci i koloni)
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT x.JobID, x.TeretnicaID, 'RID', NULLIF(s.RID, N''), m.RID, 'IZRACUNATO', N'Ispravka 3.3.11 F9 (V3): RID iz r21 lista – ' + s.BrojKola, @Sad
FROM @S x JOIN planiranje.tmpTeretnicaStavke s ON s.ID = x.StavkaID JOIN @M m ON m.JobID = x.JobID AND m.BrojKola = x.BrojKola WHERE ISNULL(s.RID, N'') <> m.RID
UNION ALL
SELECT x.JobID, x.TeretnicaID, 'Dokument', NULLIF(s.Dokument, N''), m.Dokument, 'IZRACUNATO', N'Ispravka 3.3.11 F9 (V2): broj otpravljanja (r62) lista ovih kola – ' + s.BrojKola, @Sad
FROM @S x JOIN planiranje.tmpTeretnicaStavke s ON s.ID = x.StavkaID JOIN @M m ON m.JobID = x.JobID AND m.BrojKola = x.BrojKola WHERE m.Dokument IS NOT NULL AND ISNULL(s.Dokument, N'') <> m.Dokument
UNION ALL
SELECT x.JobID, x.TeretnicaID, 'VRNP', NULLIF(s.VRNP, N''), m.VRNP, 'IZRACUNATO', N'Ispravka 3.3.11 F9: NHM kola sa lista / spiska (VRNP 1274 = šifra pošiljaoca, greška čitača) – ' + s.BrojKola, @Sad
FROM @S x JOIN planiranje.tmpTeretnicaStavke s ON s.ID = x.StavkaID JOIN @M m ON m.JobID = x.JobID AND m.BrojKola = x.BrojKola WHERE m.VRNP IS NOT NULL AND ISNULL(s.VRNP, N'') <> m.VRNP
UNION ALL
SELECT x.JobID, x.TeretnicaID, 'DokumentID', CAST(s.DokumentID AS nvarchar(20)), CAST(m.DokumentID AS nvarchar(20)), 'IZRACUNATO', N'Ispravka 3.3.11 F9 (D1): dokument (CIM) ovih kola – ' + s.BrojKola, @Sad
FROM @S x JOIN planiranje.tmpTeretnicaStavke s ON s.ID = x.StavkaID JOIN @M m ON m.JobID = x.JobID AND m.BrojKola = x.BrojKola WHERE m.DokumentID IS NOT NULL AND ISNULL(s.DokumentID, 0) <> m.DokumentID;

UPDATE s SET RID = m.RID,
             Dokument = CASE WHEN m.Dokument IS NOT NULL THEN m.Dokument ELSE s.Dokument END,
             VRNP = CASE WHEN m.VRNP IS NOT NULL THEN m.VRNP ELSE s.VRNP END,
             DokumentID = CASE WHEN m.DokumentID IS NOT NULL THEN m.DokumentID ELSE s.DokumentID END
FROM planiranje.tmpTeretnicaStavke s JOIN @S x ON x.StavkaID = s.ID JOIN @M m ON m.JobID = x.JobID AND m.BrojKola = x.BrojKola;

-- POSLE
SELECT 'POSLE' AS Stanje, x.JobID, x.TeretnicaID, s.Dokument, s.RID, s.VRNP, COUNT(*) Stavki
FROM @S x JOIN planiranje.tmpTeretnicaStavke s ON s.ID = x.StavkaID GROUP BY x.JobID, x.TeretnicaID, s.Dokument, s.RID, s.VRNP ORDER BY x.JobID, x.TeretnicaID, s.Dokument;
SELECT 'POSLE' AS Stanje, @nRid PromenaRID, @nDok PromenaDokument, @nVrnp PromenaVRNP, @nDokId PromenaDokumentID;

-- provera
DECLARE @Greske TABLE (Opis nvarchar(200));
IF EXISTS (SELECT 1 FROM @S x JOIN planiranje.tmpTeretnicaStavke s ON s.ID = x.StavkaID JOIN @M m ON m.JobID = x.JobID AND m.BrojKola = x.BrojKola
           WHERE ISNULL(s.RID, N'') <> m.RID OR (m.Dokument IS NOT NULL AND ISNULL(s.Dokument, N'') <> m.Dokument) OR (m.VRNP IS NOT NULL AND ISNULL(s.VRNP, N'') <> m.VRNP)
              OR (m.DokumentID IS NOT NULL AND ISNULL(s.DokumentID, 0) <> m.DokumentID))
   INSERT @Greske VALUES (N'neka stavka nema vrednost iz mape');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice AND t.Zamenjena = 0 WHERE t.JobID IN (3698, 1865, 4540, 4048) AND s.VRNP = N'1274')
   INSERT @Greske VALUES (N'ostao VRNP 1274');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.bkp_3311_f9_tmpTeretnicaStavke b ON b.ID = s.ID
           WHERE s.BrojKola <> b.BrojKola OR ISNULL(s.Tara, -1) <> ISNULL(b.Tara, -1) OR ISNULL(s.Neto, -1) <> ISNULL(b.Neto, -1) OR ISNULL(s.Otpravna, -1) <> ISNULL(b.Otpravna, -1))
   INSERT @Greske VALUES (N'promenjena je kolona van RID / Dokument / VRNP / DokumentID');   -- BrojTeretnice / RB / Uputna menja F1 – ne porede se (rezervna kopija iz probe može biti pre F1)
IF (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID IN (3698, 1865, 4540, 4048) AND Napomena LIKE N'Ispravka 3.3.11 F9%' AND Vreme = @Sad) <> @nRid + @nDok + @nVrnp + @nDokId
   INSERT @Greske VALUES (N'broj redova istorije F9 ≠ broj izmena');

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
