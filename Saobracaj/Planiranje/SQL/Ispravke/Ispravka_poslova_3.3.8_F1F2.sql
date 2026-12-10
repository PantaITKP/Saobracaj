-- Ispravka_poslova_3.3.8_F1F2.sql – CimProvera 3.3.8 B1 (PROMPT_v3.3.8 F1, F2; COMMIT dozvoljen promptom 9.12.).
--  Početna teretnica iz r18/r21 za poslove bez teretnice: 4048 (UID 2802, 4 CIM-a VTG, grupa 1), 3488 (UID 2205/2279, CUV 1 kola, grupa 2), 4051 (UID 2875, CUV 1 kola, grupa 2).
--  Izvor: ponovna obrada istih mailova programom 3.3.8 (--proveri-folder --zadrzi, Izvor = 'Provera', 10.12. 00:04) – teretnica i stavke se kopiraju iz posla
--  Provera iste relacije na pravi posao (Izvor Agent); dokumenti se preslikavaju po imenu fajla (UID ponovne obrade je redni broj).
-- Ispravke se NE označavaju kao ručne; istorija „Ispravka 3.3.8 F1/F2“. Rezervna kopija planiranje.bkp_338f12_* PRE transakcije; @Potvrdi = 0 proba (ROLLBACK), 1 = COMMIT.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
DECLARE @Sad datetime2(0) = SYSDATETIME();

DECLARE @Map TABLE (JobID int PRIMARY KEY, Grupa int, Otp int, Upu int, ProvJob int NULL, ProvTer int NULL, NovaTer int NULL);
INSERT @Map (JobID, Grupa, Otp, Upu) VALUES (4048, 1, 624, 269), (3488, 2, 88, 979), (4051, 2, 276, 979);
UPDATE m SET ProvJob = (SELECT MAX(j.ID) FROM planiranje.tmpJobs j WHERE j.Izvor = 'Provera' AND j.OtpravnaID = m.Otp AND j.UputnaID = m.Upu) FROM @Map m;
UPDATE m SET ProvTer = (SELECT MAX(t.ID) FROM planiranje.tmpTeretnica t WHERE t.JobID = m.ProvJob AND t.Grupa = m.Grupa AND ISNULL(t.Zamenjena, 0) = 0 AND t.Napomena LIKE N'%teretnica iz r18/r21%') FROM @Map m;
SELECT 'MAPA' AS Korak, * FROM @Map;

-- zaštite
IF EXISTS (SELECT 1 FROM @Map WHERE ProvTer IS NULL)
BEGIN SELECT 'STOP: nema teretnice ponovne obrade (Provera, --zadrzi)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN @Map m ON m.JobID = j.ID WHERE j.Izvor <> 'Agent' OR j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL)
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica t JOIN @Map m ON m.JobID = t.JobID)
BEGIN SELECT 'STOP: posao već ima teretnicu (skripta je već izvršena?)' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN @Map m ON m.JobID = j.ID
           WHERE (m.Grupa = 1 AND ISNULL(j.BrojKola1, -1) <> (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = m.ProvTer))
              OR (m.Grupa = 2 AND ISNULL(j.BrojKola2, -1) <> (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = m.ProvTer)))
BEGIN SELECT 'STOP: broj kola posla ≠ stavki teretnice ponovne obrade' AS Greska; RETURN; END

-- preslikavanje dokumenata (Provera → Agent) po imenu fajla
DECLARE @Dok TABLE (ProvDok int PRIMARY KEY, Dok int, JobID int);
INSERT @Dok (ProvDok, Dok, JobID)
SELECT p.ID, (SELECT MIN(a.ID) FROM planiranje.tmpDokument a WHERE a.JobID = m.JobID AND a.Izvor = 'Agent' AND a.ImeFajla = p.ImeFajla), m.JobID
FROM planiranje.tmpDokument p JOIN @Map m ON m.ProvJob = p.JobID WHERE p.Izvor = 'Provera';
SELECT 'DOKUMENTI' AS Korak, * FROM @Dok;

-- rezervna kopija (van transakcije)
IF OBJECT_ID('planiranje.bkp_338f12_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_338f12_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (4048, 3488, 4051);
IF OBJECT_ID('planiranje.bkp_338f12_tmpDokument') IS NULL SELECT ID, UID, ImeFajla, JobID, TeretnicaID, Grupa INTO planiranje.bkp_338f12_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (4048, 3488, 4051);

BEGIN TRANSACTION;

DECLARE @j int, @g int, @pt int, @nt int;
DECLARE k CURSOR LOCAL FAST_FORWARD FOR SELECT JobID, Grupa, ProvTer FROM @Map;
OPEN k; FETCH NEXT FROM k INTO @j, @g, @pt;
WHILE @@FETCH_STATUS = 0
BEGIN
    INSERT planiranje.tmpTeretnica (JobID, BrojTeretnice, StanicaOd, StanicaDo, StanicaPopisa, VremeOd, VremeDo, BrojLista, Prijemna, Predajna, Korisnik, Prevozna, RN, Napomena, Carinska, rb,
           DokumentID, Verzija, KljucSpiska, KljucPosiljke, Referenca, Kreirano, Izmenjeno, Grupa, Izvor, Zamenjena, ZamenjenaTeretnicaID)
    SELECT @j, t.BrojTeretnice, t.StanicaOd, t.StanicaDo, t.StanicaPopisa, t.VremeOd, t.VremeDo, t.BrojLista, t.Prijemna, t.Predajna, t.Korisnik, t.Prevozna, t.RN,
           LEFT(ISNULL(t.Napomena, N'') + N' – Ispravka 3.3.8 F1/F2', 4000), t.Carinska, t.rb,
           (SELECT d.Dok FROM @Dok d WHERE d.ProvDok = t.DokumentID), 1, t.KljucSpiska, t.KljucPosiljke, t.Referenca, @Sad, @Sad, @g, 'Agent', 0, NULL
    FROM planiranje.tmpTeretnica t WHERE t.ID = @pt;
    SET @nt = SCOPE_IDENTITY();
    UPDATE @Map SET NovaTer = @nt WHERE JobID = @j;

    INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba, RucKoc,
           Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska, OpisNepravilnosti,
           Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
    SELECT s.RB, @nt, s.Uvrstena, s.Otkacena, s.BrojKola, s.Serija, s.BrojOsovina, s.Duzina, s.Tara, s.Neto, s.G, s.P, s.R, s.RR, s.VRNP, s.Otpravna, s.Uputna, s.Reon, s.Primedba, s.RucKoc,
           s.Uvozna, s.Izvozna, s.RID, s.Dokument, s.SifraKvaraID, s.KontrolaBrojKola, s.KontrolaDuznina, s.KontrolaTara, s.KontrolaP, s.KontrolaRucKoc, NULL, s.NamernaGreska, s.OpisNepravilnosti,
           s.Popisana, s.TrenutniRedniBroj, s.Obavezna, s.PrivremenoPopisana, s.LLPapuce, (SELECT d.Dok FROM @Dok d WHERE d.ProvDok = s.DokumentID), 'Agent'
    FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = @pt ORDER BY s.RB;

    INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, Kandidati, RucnoIzmenjeno, Izmenjeno, Izvor, Izmenio)
    SELECT NULL, @nt, f.Kolona, f.Vrednost, f.TekstIzDokumenta, f.Rubrika, (SELECT d.Dok FROM @Dok d WHERE d.ProvDok = f.DokumentID), f.Pouzdanost, f.Kandidati, 0, @Sad, 'Agent', NULL
    FROM planiranje.tmpJobsPolje f WHERE f.TeretnicaID = @pt;

    UPDATE a SET TeretnicaID = @nt FROM planiranje.tmpDokument a WHERE a.JobID = @j AND a.Izvor = 'Agent' AND a.TeretnicaID IS NULL
        AND a.ID IN (SELECT d.Dok FROM @Dok d JOIN planiranje.tmpDokument p ON p.ID = d.ProvDok WHERE d.JobID = @j AND p.TeretnicaID = @pt);

    INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Razlog, Napomena, Vreme)
    VALUES (@j, @nt, 'SPISAK_KOLA', N'Ispravka 3.3.8 F1/F2 (B1): početna teretnica iz r18/r21 – ' + CAST((SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @nt) AS nvarchar(10))
            + N' kola (ponovna obrada 3.3.8); CIT 23 je zamenjuje kada stigne', @Sad);
    FETCH NEXT FROM k INTO @j, @g, @pt;
END
CLOSE k; DEALLOCATE k;

-- POSLE + provera
SELECT 'POSLE' AS Stanje, m.JobID, t.ID TeretnicaID, t.Grupa, t.DokumentID, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki,
       (SELECT SUM(Tara) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Tara, (SELECT SUM(Neto) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Neto
FROM @Map m JOIN planiranje.tmpTeretnica t ON t.ID = m.NovaTer;
SELECT 'POSLE' AS Stanje, s.BrojTeretnice, s.RB, s.BrojKola, s.Tara, s.Neto, s.VRNP, s.DokumentID FROM planiranje.tmpTeretnicaStavke s JOIN @Map m ON m.NovaTer = s.BrojTeretnice ORDER BY 2, 3;

DECLARE @Greske TABLE (Opis nvarchar(200));
IF EXISTS (SELECT 1 FROM @Map WHERE NovaTer IS NULL) INSERT @Greske VALUES (N'teretnica nije napravljena');
IF EXISTS (SELECT 1 FROM @Map m JOIN planiranje.tmpJobs j ON j.ID = m.JobID
           WHERE (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = m.NovaTer) <> CASE m.Grupa WHEN 1 THEN j.BrojKola1 ELSE j.BrojKola2 END)
    INSERT @Greske VALUES (N'broj kola ≠ stavki');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN @Map m ON m.NovaTer = s.BrojTeretnice WHERE s.DokumentID IS NULL) INSERT @Greske VALUES (N'stavka bez dokumenta posla');
IF ABS(ISNULL((SELECT SUM(s.Neto) FROM planiranje.tmpTeretnicaStavke s JOIN @Map m ON m.NovaTer = s.BrojTeretnice WHERE m.JobID = 4048), 0) - 206.6) > 0.001
   OR ABS(ISNULL((SELECT SUM(s.Tara) FROM planiranje.tmpTeretnicaStavke s JOIN @Map m ON m.NovaTer = s.BrojTeretnice WHERE m.JobID = 4048), 0) - 85.1) > 0.001 INSERT @Greske VALUES (N'4048 mase ≠ 206,6 / 85,1');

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
