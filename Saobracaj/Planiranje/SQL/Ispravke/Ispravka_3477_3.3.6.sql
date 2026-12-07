-- Ispravka_3477_3.3.6.sql – CimProvera 3.3.6 (PROMPT_v3.3.6 tačka F4): posao 3477 (UID 2105, 007NISBAR26 Niš → Bar), posle ispravke K1.
--  BrojKola2 23 → 18; teretnica 3377: 17 → 18 stavki – kola 33 85 4850 350-1 (ispravna UIC kontrolna cifra) na svom mestu (red 15 CIT 23), redom kao na CIT 23.
--  Mase posla ostaju (1.312,58 / 462,94 / 1.775,52 – tačne). Stavke se prepisuju iz ponovne obrade UID 2105 verzijom 3.3.6 (Izvor = 'Alat', --zadrzi):
--  @AlatTeretnica = teretnica te ponovne obrade (18 stavki); DokumentID se preslikava na dokument agenta posla 3477 istog imena fajla.
-- Posao sa NajavaID ili ručno menjanim poljima se ne dira (granica 5). Rezervna kopija planiranje.bkp_336f4_* PRE transakcije; @Potvrdi = 0 proba (ROLLBACK), 1 = COMMIT.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
DECLARE @AlatTeretnica int = 0;   -- ID teretnice iz ponovne obrade (Izvor = 'Alat')
DECLARE @Ko nvarchar(50) = N'Ispravka 3.3.6';

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3477 AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL OR Izvor <> 'Agent'))
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 3477 AND RucnoIzmenjeno = 1)
BEGIN
    SELECT 'STOP: 3477 ima NajavaID ili ručno menjana polja – ne dira se' AS Greska;
    RETURN;
END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = @AlatTeretnica AND Izvor = 'Alat')
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @AlatTeretnica) <> 18
BEGIN
    SELECT 'STOP: teretnica ponovne obrade ne postoji ili nema 18 stavki' AS Greska, @AlatTeretnica AS AlatTeretnica;
    RETURN;
END

IF OBJECT_ID('planiranje.bkp_336f4_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_336f4_tmpJobs FROM planiranje.tmpJobs WHERE ID = 3477;
IF OBJECT_ID('planiranje.bkp_336f4_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_336f4_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377;
SELECT 'rezervna kopija' AS Korak, (SELECT COUNT(*) FROM planiranje.bkp_336f4_tmpJobs) Poslova, (SELECT COUNT(*) FROM planiranje.bkp_336f4_tmpTeretnicaStavke) Stavki;

BEGIN TRANSACTION;

SELECT 'PRE' AS Stanje, ID, BrojKola2, Neto2, Tara2, Bruto2, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377) Stavki,
       (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377) TaraStavki FROM planiranje.tmpJobs WHERE ID = 3477;

DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc,
                                      Uvozna, Izvozna, RID, Dokument, NamernaGreska, Popisana, DokumentID, Izvor)
SELECT s.RB, 3377, s.Uvrstena, s.Otkacena, s.BrojKola, s.Serija, s.BrojOsovina, s.Duzina, s.Tara, s.Neto, s.G, s.P, s.R, s.RR, s.VRNP, s.Otpravna, s.Uputna, s.Reon, s.Primedba, s.RucKoc,
       s.Uvozna, s.Izvozna, s.RID, s.Dokument, s.NamernaGreska, s.Popisana,
       (SELECT TOP 1 a.ID FROM planiranje.tmpDokument a JOIN planiranje.tmpDokument p ON p.ID = s.DokumentID
        WHERE a.Izvor = 'Agent' AND a.JobID = 3477 AND a.ImeFajla = p.ImeFajla ORDER BY a.ID),   -- UID ponovne obrade je redni broj, ne UID sandučeta
       'Agent'
FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = @AlatTeretnica ORDER BY s.RB;

UPDATE planiranje.tmpJobs SET BrojKola2 = 18, Izmenio = @Ko, Izmenjeno = SYSDATETIME() WHERE ID = 3477 AND Izvor = 'Agent';
UPDATE planiranje.tmpTeretnica SET Izmenjeno = SYSDATETIME() WHERE ID = 3377;
INSERT planiranje.tmpJobsIstorija (JobID, Razlog, Napomena, Vreme)
VALUES (3477, 'SPISAK_KOLA', @Ko + N': BrojKola2 23 → 18; teretnica 3377 17 → 18 stavki – kola 33 85 4850 350-1 (druga serija/zemlja, ispravna kontrolna cifra) vraćena na mesto sa CIT 23 (v3.3.6 K1)', SYSDATETIME());

SELECT 'POSLE' AS Stanje, ID, BrojKola2, Neto2, Tara2, Bruto2, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377) Stavki,
       (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377) TaraStavki FROM planiranje.tmpJobs WHERE ID = 3477;
SELECT RB, BrojKola, Tara, Neto, DokumentID FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377 ORDER BY RB;

DECLARE @Greske TABLE (Opis nvarchar(400));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377) <> 18 INSERT @Greske VALUES (N'nije 18 stavki');
IF (SELECT COUNT(DISTINCT RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377 AND RB BETWEEN 1 AND 18) <> 18 INSERT @Greske VALUES (N'RB nije 1…18');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377 AND REPLACE(REPLACE(BrojKola, ' ', ''), '-', '') = '338548503501') INSERT @Greske VALUES (N'nema kola 33 85 4850 350-1');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377 AND DokumentID IS NULL) INSERT @Greske VALUES (N'stavka bez dokumenta agenta');
IF ABS((SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3377) - 462.940) > 0.01 INSERT @Greske VALUES (N'zbir tare stavki ≠ Tara2 462,940');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3477 AND BrojKola2 = 18 AND Neto2 = 1312.580 AND Tara2 = 462.940 AND Bruto2 = 1775.520) INSERT @Greske VALUES (N'polja posla');
-- kola koja su već bila u teretnici ostaju ista (broj i tara)
IF EXISTS (SELECT 1 FROM planiranje.bkp_336f4_tmpTeretnicaStavke b WHERE NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = 3377 AND s.BrojKola = b.BrojKola AND s.Tara = b.Tara))
    INSERT @Greske VALUES (N'kola stare teretnice nisu sva prepisana');

IF EXISTS (SELECT 1 FROM @Greske)
BEGIN
    SELECT 'PROVERA PALA' AS Ishod, Opis FROM @Greske;
    ROLLBACK;
    RAISERROR(N'Ispravka 3477: provera pala – ROLLBACK', 16, 1);
    RETURN;
END
IF @Potvrdi = 1 BEGIN COMMIT; SELECT 'COMMIT (provere prošle)' AS Ishod; END
ELSE BEGIN ROLLBACK; SELECT 'PROBA – ROLLBACK (provera prošla)' AS Ishod; END
