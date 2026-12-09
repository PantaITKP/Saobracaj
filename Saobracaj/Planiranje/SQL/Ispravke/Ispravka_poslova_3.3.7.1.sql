-- Ispravka_poslova_3.3.7.1.sql – CimProvera 3.3.7.1 (PROMPT_v3.3.7.1 „Ispravka podataka“; COMMIT dozvoljen promptom i korisnikom 9.12.).
-- Noćna provera 9.12. u 07:01:04 spojila je dva para (stanje pre spajanja rekonstruisano iz tmpJobsIstorija PAR_GRUPA i tmpJobsPolje, poređeno sa
-- poslovi_agent.json 26.11. / 3.12. / 5.12. / 8.12.):
--  F1  3710 (HER-SAD91, dolazak 8.12., grupa 1) pripojen poslu 1794 (SAD-HER83, odlazak 26.11., grupa 2) – dolazak posle odlaska = sledeći obrt.
--      3710 ponovo aktivan (STIGLA/CEKA), 1794 kao pre 07:01 (grupa 1 prazna, OtpravnaID 231, CEKA/STIGLA, NEPOTPUN).
--      UID 2791 (Copy of Shipment HER-SAD 91, 07:57) prepisao je na 1794 Neto1 624,392 → 858,614 i Tara1 867,722 → 633,5 – po Q1 neto je masa robe:
--      dokument 27199 ide na 3710, mase 3710 ostaju 624,392 / 867,722 / 1.492,114 (teretnica 3628 nije menjana).
--  F2  3495 (SAD-HER 88, odlazak 5.12., grupa 2) pripojen poslu 2023 (HER-SAD87, dolazak 28.11.) – vraćeno na stanje pre 07:01 po nalogu korisnika.
--  Dokumenti, teretnice, redovi porekla (tmpJobsPolje) i događaji SAD-HER 88 (od 5.12. 15:47) vraćaju se poslu kome su pripadali; redovi porekla koje je
--  spajanje obrisalo na poslu koji ostaje (strana druge grupe i stanje grupe) upisuju se ponovo po istom obliku. Putanje priloga: folder posla (fajlovi se
--  premeštaju posle COMMIT-a, van SQL-a).
--  F3  provera: nijedna kola (≥ 2 ista) nisu aktivna u dva otvorena posla iste grupe.
-- Ispravke se NE označavaju kao ručne; istorija PAR_GRUPA, napomena „Ispravka 3.3.7.1 Fn“.
-- Rezervna kopija planiranje.bkp_3371_* PRE transakcije; @Potvrdi = 0 proba (ROLLBACK), 1 = COMMIT.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
DECLARE @Ko nvarchar(50) = N'Ispravka 3.3.7.1';
DECLARE @Sad datetime2(0) = SYSDATETIME();
DECLARE @Folder nvarchar(200) = N'\\192.168.1.6\ai\Agent CIM\';
DECLARE @Poslovi TABLE (ID int PRIMARY KEY);
INSERT @Poslovi VALUES (1794),(2023),(3495),(3710);
DECLARE @Teretnice TABLE (ID int PRIMARY KEY);
INSERT @Teretnice VALUES (1643),(1885),(3392),(3628);

-- zaštite
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE j.Izvor <> 'Agent' OR j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL)
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje f JOIN @Poslovi p ON p.ID = f.JobID WHERE f.RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska, f.JobID, f.Kolona FROM planiranje.tmpJobsPolje f JOIN @Poslovi p ON p.ID = f.JobID WHERE f.RucnoIzmenjeno = 1; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3710 AND PripojenPoslu = 1794 AND StanjeGrupe1 = 'PRIPOJEN')
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3495 AND PripojenPoslu = 2023 AND StanjeGrupe1 = 'PRIPOJEN')
BEGIN SELECT 'STOP: stanje nije kao posle noćne provere 9.12. (skripta je već izvršena?)' AS Greska; RETURN; END

-- rezervna kopija (van transakcije – ostaje i posle ROLLBACK-a)
IF OBJECT_ID('planiranje.bkp_3371_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_3371_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_3371_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_3371_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi) OR TeretnicaID IN (SELECT ID FROM @Teretnice);
IF OBJECT_ID('planiranje.bkp_3371_tmpJobsIstorija') IS NULL SELECT * INTO planiranje.bkp_3371_tmpJobsIstorija FROM planiranje.tmpJobsIstorija WHERE JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_3371_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_3371_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID IN (SELECT ID FROM @Teretnice) OR JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_3371_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_3371_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_3371_tmpJobsDogadjaj') IS NULL SELECT * INTO planiranje.bkp_3371_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (SELECT ID FROM @Poslovi);
SELECT 'rezervna kopija' AS Korak, (SELECT COUNT(*) FROM planiranje.bkp_3371_tmpJobs) Poslova, (SELECT COUNT(*) FROM planiranje.bkp_3371_tmpJobsPolje) Polja,
       (SELECT COUNT(*) FROM planiranje.bkp_3371_tmpJobsIstorija) Istorija, (SELECT COUNT(*) FROM planiranje.bkp_3371_tmpTeretnica) Teretnica,
       (SELECT COUNT(*) FROM planiranje.bkp_3371_tmpDokument) Dokumenata, (SELECT COUNT(*) FROM planiranje.bkp_3371_tmpJobsDogadjaj) Dogadjaja;

BEGIN TRANSACTION;

SELECT 'PRE' AS Stanje, ID, VrstaPosla, StanjeGrupe1 S1, StanjeGrupe2 S2, PripojenPoslu, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID,
       BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, KPTovarniList, PreuzimaOdID, PredajeOperateruID, PredajePartneruID, PosiljalacID1, PrimalacID1, PrimalacID2, KljucPosiljke
FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;

-- =========================================================================================== F1: 3710 ← 1794
-- redovi porekla koje je spajanje prebacilo sa 3710 na 1794 (kolone grupe 1, strana grupe 1, stanje grupe 1, zapis TL)
UPDATE planiranje.tmpJobsPolje SET JobID = 3710
WHERE JobID = 1794 AND TeretnicaID IS NULL AND ID IN (105245, 105247, 105249, 105250, 105257, 105258, 105261, 105262, 105263, 105264, 105265, 105269, 105271, 105273);
-- Q1: neto i tara 3710 ostaju masa robe (UID 2791 nije smeo da ih promeni) – poreklo kao bruto (isti spisak, 8.12. 20:03)
UPDATE f SET Vrednost = CASE f.Kolona WHEN 'Neto1' THEN '624.392' ELSE '867.722' END, TekstIzDokumenta = b.TekstIzDokumenta, DokumentID = b.DokumentID,
             Rubrika = b.Rubrika, Pouzdanost = b.Pouzdanost, Izmenjeno = b.Izmenjeno
FROM planiranje.tmpJobsPolje f CROSS JOIN (SELECT TekstIzDokumenta, DokumentID, Rubrika, Pouzdanost, Izmenjeno FROM planiranje.tmpJobsPolje WHERE ID = 105264) b
WHERE f.ID IN (105262, 105263);
-- redovi porekla 1794 koje je spajanje obrisalo (oblik kao 3495 – odlazak bez grupe 1)
INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, Kandidati, RucnoIzmenjeno, Izmenjeno, Izvor, Izmenio)
SELECT 1794, NULL, f.Kolona, CASE f.Kolona WHEN 'OtpravnaID' THEN '231' ELSE f.Vrednost END,
       CASE f.Kolona WHEN 'OtpravnaID' THEN N'Ispravka 3.3.7.1 F1 – vraćeno stanje pre noćne provere 9.12.' ELSE f.TekstIzDokumenta END,
       CASE f.Kolona WHEN 'OtpravnaID' THEN N'r16 / r62 (šifra stanice 72168716)' ELSE f.Rubrika END, 11245, f.Pouzdanost, f.Kandidati, 0, '2026-11-26T12:09:19', f.Izvor, f.Izmenio
FROM planiranje.tmpJobsPolje f WHERE f.ID IN (98677, 98682, 98679, 98681, 98701)
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje x WHERE x.JobID = 1794 AND x.TeretnicaID IS NULL AND x.Kolona = f.Kolona);
UPDATE planiranje.tmpJobs SET Bruto1 = NULL, BrojKola1 = NULL, Duzina1 = NULL, Neto1 = NULL, SerijaKola1 = NULL, Tara1 = NULL,
       OtpravnaID = 231, Stanica1ID = NULL, PreuzimaOdID = NULL, PosiljalacID1 = NULL, PrimalacID1 = NULL, PredajePartneruID = NULL,
       StanjeGrupe1 = 'CEKA', VrstaPosla = 'NEPOTPUN',
       Napomena = NULLIF(CASE WHEN Napomena LIKE N'Spojen sa poslom 3710%' THEN CASE WHEN CHARINDEX(NCHAR(10), Napomena) > 0 THEN SUBSTRING(Napomena, CHARINDEX(NCHAR(10), Napomena) + 1, 4000) ELSE N'' END ELSE Napomena END, N''),
       PoslednjiDokumentID = 11247, Izmenio = @Ko, Izmenjeno = @Sad
WHERE ID = 1794;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'STIGLA', StanjeGrupe2 = 'CEKA', PripojenPoslu = NULL,
       KljucPosiljke = CASE WHEN KljucPosiljke LIKE N'PRIPOJEN 1794: %' THEN SUBSTRING(KljucPosiljke, LEN(N'PRIPOJEN 1794: ') + 2, 200) ELSE KljucPosiljke END,
       Napomena = NULLIF(CASE WHEN Napomena LIKE N'Pripojen poslu 1794%' THEN CASE WHEN CHARINDEX(NCHAR(10), Napomena) > 0 THEN SUBSTRING(Napomena, CHARINDEX(NCHAR(10), Napomena) + 1, 4000) ELSE N'' END ELSE Napomena END, N''),
       PoslednjiDokumentID = 27199, Izmenio = @Ko, Izmenjeno = @Sad
WHERE ID = 3710;
UPDATE planiranje.tmpTeretnica SET JobID = 3710 WHERE ID = 3628 AND JobID = 1794;
UPDATE planiranje.tmpJobsPolje SET JobID = 3710 WHERE TeretnicaID = 3628 AND JobID = 1794;
UPDATE planiranje.tmpDokument SET JobID = 3710, PutanjaFajla = @Folder + N'3710\' + ImeFajla WHERE ID IN (24879, 24880, 24881, 27199) AND JobID = 1794;
UPDATE planiranje.tmpJobsIstorija SET JobID = 3710 WHERE ID = 66859 AND JobID = 1794;   -- teretnica 3628 (UID 2791) pripada poslu 3710
INSERT planiranje.tmpJobsIstorija (JobID, Razlog, Napomena, Vreme) VALUES
 (1794, 'PAR_GRUPA', N'Ispravka 3.3.7.1 F1: spajanje noćne provere 9.12. 07:01 (3710 grupa 1 → 1794) vraćeno – dolazak HER-SAD91 (8.12.) je posle odlaska SAD-HER83 (26.11.) = sledeći obrt; grupa 1 prazna, OtpravnaID 231; izmena UID 2791 (Neto1/Tara1) preneta na 3710', @Sad),
 (3710, 'PAR_GRUPA', N'Ispravka 3.3.7.1 F1: posao ponovo aktivan (nije pripojen 1794); dokumenti 24879–24881, 27199 (UID 2791) i teretnica 3628 vraćeni; mase po Q1 ostaju 624,392 / 867,722 / 1.492,114 (spisak bez mase robe ih ne menja)', @Sad);

-- =========================================================================================== F2: 3495 ← 2023
UPDATE planiranje.tmpJobsPolje SET JobID = 3495
WHERE JobID = 2023 AND TeretnicaID IS NULL AND ID IN (98678, 98680, 98684, 98688, 98690, 98692, 98693, 98694, 98695, 98696, 98697, 98702, 98703, 98705);
-- redovi porekla 2023 koje je spajanje obrisalo (oblik kao 3710 – dolazak bez grupe 2)
INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, DokumentID, Pouzdanost, Kandidati, RucnoIzmenjeno, Izmenjeno, Izvor, Izmenio)
SELECT 2023, NULL, f.Kolona, f.Vrednost, f.TekstIzDokumenta, f.Rubrika, 12957, f.Pouzdanost, f.Kandidati, 0, '2026-11-28T12:05:09', f.Izvor, f.Izmenio
FROM planiranje.tmpJobsPolje f WHERE f.ID IN (105246, 105252, 105248, 105256, 105270)
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje x WHERE x.JobID = 2023 AND x.TeretnicaID IS NULL AND x.Kolona = f.Kolona);
UPDATE planiranje.tmpJobs SET NHM2 = NULL, Bruto2 = NULL, BrojKola2 = NULL, Duzina2 = NULL, Neto2 = NULL, SerijaKola2 = NULL, Tara2 = NULL,
       UputnaID = 231, Stanica3ID = NULL, PredajeOperateruID = NULL, PrimalacID2 = NULL, KPTovarniList = 0,
       StanjeGrupe2 = 'CEKA', VrstaPosla = 'NEPOTPUN',
       Napomena = NULLIF(CASE WHEN Napomena LIKE N'Spojen sa poslom 3495%' THEN CASE WHEN CHARINDEX(NCHAR(10), Napomena) > 0 THEN SUBSTRING(Napomena, CHARINDEX(NCHAR(10), Napomena) + 1, 4000) ELSE N'' END ELSE Napomena END, N''),
       PoslednjiDokumentID = 23074, Izmenio = @Ko, Izmenjeno = @Sad
WHERE ID = 2023;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'CEKA', StanjeGrupe2 = 'STIGLA', PripojenPoslu = NULL,
       KljucPosiljke = CASE WHEN KljucPosiljke LIKE N'PRIPOJEN 2023: %' THEN SUBSTRING(KljucPosiljke, LEN(N'PRIPOJEN 2023: ') + 2, 200) ELSE KljucPosiljke END,
       Napomena = NULLIF(CASE WHEN Napomena LIKE N'Pripojen poslu 2023%' THEN CASE WHEN CHARINDEX(NCHAR(10), Napomena) > 0 THEN SUBSTRING(Napomena, CHARINDEX(NCHAR(10), Napomena) + 1, 4000) ELSE N'' END ELSE Napomena END, N''),
       PoslednjiDokumentID = 23190, Izmenio = @Ko, Izmenjeno = @Sad
WHERE ID = 3495;
UPDATE planiranje.tmpTeretnica SET JobID = 3495 WHERE ID = 3392 AND JobID = 2023;
UPDATE planiranje.tmpJobsPolje SET JobID = 3495 WHERE TeretnicaID = 3392 AND JobID = 2023;
UPDATE planiranje.tmpDokument SET JobID = 3495, PutanjaFajla = @Folder + N'3495\' + RIGHT(PutanjaFajla, CHARINDEX(N'\', REVERSE(PutanjaFajla)) - 1) WHERE ID IN (23179, 23189, 23190) AND JobID = 2023;
-- događaji SAD-HER 88 (vezani za 3495 od 5.12. 15:47 – log „događaji vezani za posao 3495 (referenca = SAD-HER 88)“)
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 3495 WHERE JobID = 2023 AND ID IN (8073, 8092, 8093, 8690, 8691, 8692);
INSERT planiranje.tmpJobsIstorija (JobID, Razlog, Napomena, Vreme) VALUES
 (2023, 'PAR_GRUPA', N'Ispravka 3.3.7.1 F2: spajanje noćne provere 9.12. 07:01 (3495 grupa 2 → 2023) vraćeno po nalogu korisnika – grupa 2 prazna, UputnaID 231; spajanje se odlučuje ručno', @Sad),
 (3495, 'PAR_GRUPA', N'Ispravka 3.3.7.1 F2: posao ponovo aktivan (nije pripojen 2023); dokumenti 23179, 23189, 23190, teretnica 3392 i događaji SAD-HER 88 vraćeni', @Sad);

-- =========================================================================================== posle
SELECT 'POSLE' AS Stanje, ID, VrstaPosla, StanjeGrupe1 S1, StanjeGrupe2 S2, PripojenPoslu, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID,
       BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, KPTovarniList, PreuzimaOdID, PredajeOperateruID, PredajePartneruID, PosiljalacID1, PrimalacID1, PrimalacID2, KljucPosiljke
FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;
SELECT 'POSLE teretnice' AS Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki
FROM planiranje.tmpTeretnica t WHERE t.ID IN (SELECT ID FROM @Teretnice) ORDER BY t.ID;
SELECT 'POSLE dokumenti' AS Stanje, JobID, COUNT(*) Dokumenata FROM planiranje.tmpDokument WHERE JobID IN (SELECT ID FROM @Poslovi) GROUP BY JobID;

-- =========================================================================================== provera (F3)
DECLARE @Greske TABLE (Opis nvarchar(400));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3710 AND StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'CEKA' AND PripojenPoslu IS NULL AND BrojKola1 = 18
               AND Neto1 = 624.392 AND Tara1 = 867.722 AND Bruto1 = 1492.114 AND Stanica1ID = 329 AND Stanica2ID = 231 AND OtpravnaID = 1442 AND UputnaID = 231
               AND KljucPosiljke = N'r62:80-101287-3127-hersad91' AND VrstaPosla = 'NEPOTPUN' AND Napomena IS NULL) INSERT @Greske VALUES (N'F1 3710');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1794 AND StanjeGrupe1 = 'CEKA' AND StanjeGrupe2 = 'STIGLA' AND BrojKola1 IS NULL AND Neto1 IS NULL AND Tara1 IS NULL
               AND OtpravnaID = 231 AND UputnaID = 1442 AND Stanica1ID IS NULL AND Stanica3ID = 329 AND BrojKola2 = 18 AND Neto2 = 646.108 AND Tara2 = 632.8 AND Bruto2 = 1278.908
               AND VrstaPosla = 'NEPOTPUN' AND ISNULL(Napomena, N'') NOT LIKE N'%Spojen sa poslom 3710%') INSERT @Greske VALUES (N'F1 1794');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2023 AND StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'CEKA' AND BrojKola2 IS NULL AND Neto2 IS NULL AND UputnaID = 231
               AND Stanica3ID IS NULL AND BrojKola1 = 20 AND Neto1 = 1044.3 AND Tara1 = 666.6 AND Bruto1 = 1709.692 AND KPTovarniList = 0 AND VrstaPosla = 'NEPOTPUN' AND Napomena IS NULL)
   INSERT @Greske VALUES (N'F2 2023');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3495 AND StanjeGrupe1 = 'CEKA' AND StanjeGrupe2 = 'STIGLA' AND PripojenPoslu IS NULL AND BrojKola2 = 18
               AND Neto2 = 995.332 AND Tara2 = 631.1 AND Bruto2 = 1626.432 AND UputnaID = 1442 AND Stanica3ID = 329 AND KljucPosiljke = N'r62:72-168716-3212-178000'
               AND ISNULL(Napomena, N'') NOT LIKE N'Pripojen%') INSERT @Greske VALUES (N'F2 3495');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3628 AND JobID = 3710) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3392 AND JobID = 3495)
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 1643 AND JobID = 1794) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 1885 AND JobID = 2023)
   INSERT @Greske VALUES (N'teretnice');
IF (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = 3710) <> 4 OR (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = 3495) <> 3
   OR (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = 1794) <> 3 OR (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID = 2023) <> 9
   INSERT @Greske VALUES (N'dokumenti');
-- svaka grupa ima tačno jedan red porekla stanja grupe i jedan zapis TL po svom poslu
IF EXISTS (SELECT JobID, Kolona FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi) AND TeretnicaID IS NULL GROUP BY JobID, Kolona HAVING COUNT(*) > 1)
   INSERT @Greske VALUES (N'dupli red porekla');
-- grupe koje skripta menja (2023 grupa 1 nije menjana – 1.044,3 + 666,6 ≠ 1.709,692 od 3.12., „bruto bez tare za 1 kola“; zatečeno stanje, navedeno u izveštaju)
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (3710) AND ABS(Bruto1 - Neto1 - Tara1) > 0.01)
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (1794, 3495) AND ABS(Bruto2 - Neto2 - Tara2) > 0.01)
   INSERT @Greske VALUES (N'bruto ≠ neto + tara');
-- F3: ista kola (≥ 2) aktivna u dva otvorena posla iste grupe (otvoren = ta grupa STIGLA, druga CEKA; aktivna teretnica te grupe)
DECLARE @F3 TABLE (A int, B int, Grupa tinyint, Istih int);
;WITH K AS (
    SELECT DISTINCT t.JobID, t.Grupa, REPLACE(REPLACE(REPLACE(s.BrojKola, ' ', ''), '-', ''), '.', '') Kolo
    FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice JOIN planiranje.tmpJobs j ON j.ID = t.JobID
    WHERE ISNULL(t.Zamenjena, 0) = 0 AND j.Izvor = 'Agent' AND ISNULL(s.Otkacena, 0) = 0
      AND ((t.Grupa = 1 AND j.StanjeGrupe1 = 'STIGLA' AND j.StanjeGrupe2 = 'CEKA') OR (t.Grupa = 2 AND j.StanjeGrupe2 = 'STIGLA' AND j.StanjeGrupe1 = 'CEKA')))
INSERT @F3 (A, B, Grupa, Istih) SELECT a.JobID, b.JobID, a.Grupa, COUNT(*) FROM K a JOIN K b ON a.Kolo = b.Kolo AND a.Grupa = b.Grupa AND a.JobID < b.JobID
WHERE a.JobID IN (SELECT ID FROM @Poslovi) OR b.JobID IN (SELECT ID FROM @Poslovi) GROUP BY a.JobID, b.JobID, a.Grupa HAVING COUNT(*) >= 2;
SELECT 'F3 ista kola u dva otvorena posla' AS Provera, * FROM @F3;
IF EXISTS (SELECT 1 FROM @F3) INSERT @Greske VALUES (N'F3 ista kola u dva otvorena posla');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi) AND RucnoIzmenjeno = 1) INSERT @Greske VALUES (N'ručno polje');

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
