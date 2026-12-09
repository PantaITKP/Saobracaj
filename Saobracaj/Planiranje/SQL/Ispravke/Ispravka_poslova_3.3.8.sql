-- Ispravka_poslova_3.3.8.sql – CimProvera 3.3.8 (PROMPT_v3.3.8 F; COMMIT dozvoljen promptom 9.12.).
--  F3  3703 (Dimitrovgrad gr. → Šabac, dva CIM-a 11 + 10 kola): teretnica 3624 ima 11 kola; spisak drugog dela (UID 2789 „ZAHTEV ZA OM BROJ … drugi deo.xlsx“
--      = teretnica 3964, UID 2793 „OM 4600 KP 09.12.2026.xlsx“ = teretnica 3965, ista 10 kola) upisan je bez posla. Kola 3964 se dodaju u 3624 (RB 12–21),
--      3964 i 3965 se vezuju za 3703 kao zamenjene (ZamenjenaTeretnicaID = 3624), dokumenti 27198 / 27200 idu na 3703 / 3624. Mase posla ostaju (r25).
--  F6  2023 grupa 1: Bruto1 1.709,692 (19 kola, „bruto bez tare za 1 kola“) → neto + tara teretnice 1885 (20 kola) = 1.044,300 + 666,600 = 1.710,900.
--  F7  2023 + 3495: samo rezervna kopija; spajanje radi noćna provera 3.3.8 (10.12. u 07:00) istom funkcijom kao upis (A, --nocna-provera-suvo: spaja samo 2023 ← 3495).
--  F8  4053 (UID 2912, „CIM instrukci… Smederevo- Eperjeske KP.xlsx“): posao nastao iz instrukcije za CIM (W1) – zatvara se (ne briše): StanjeGrupe1/2 = NIJE_POTREBNA,
--      napomena „Nastao iz instrukcije za CIM – nije posao“.
--  F5  prazan pošiljalac (samo prazno, nije ručno): 4048 PosiljalacID1 = 3005 BIGE HOLDING (B2, najbliži naziv „Bige Holding Kft.“, UID 2802 ponovna obrada 3.3.8),
--      3495 PosiljalacID2 = 3366 DP WORLD (sinonim, PROMPT F5), 3698 PosiljalacID1 = 1670 BorsodChem Zrt. (sinonim, PROMPT F5).
-- Ispravke se NE označavaju kao ručne; istorija „Ispravka 3.3.8 Fn“. Rezervna kopija planiranje.bkp_338_* PRE transakcije; @Potvrdi = 0 proba (ROLLBACK), 1 = COMMIT.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
DECLARE @Ko nvarchar(50) = N'Ispravka 3.3.8';
DECLARE @Sad datetime2(0) = SYSDATETIME();
DECLARE @Poslovi TABLE (ID int PRIMARY KEY);
INSERT @Poslovi VALUES (2023),(3495),(3698),(3703),(4048),(4053);
DECLARE @Teretnice TABLE (ID int PRIMARY KEY);
INSERT @Teretnice VALUES (1885),(3392),(3624),(3964),(3965);

-- zaštite
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE j.Izvor <> 'Agent' OR j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL)
BEGIN SELECT 'STOP: posao nije agentov ili je u najavi' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje f JOIN @Poslovi p ON p.ID = f.JobID WHERE f.RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska, f.JobID, f.Kolona FROM planiranje.tmpJobsPolje f JOIN @Poslovi p ON p.ID = f.JobID WHERE f.RucnoIzmenjeno = 1; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3964 AND JobID IS NULL AND ISNULL(Zamenjena, 0) = 0)
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3965 AND JobID IS NULL AND ISNULL(Zamenjena, 0) = 0)
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3624) <> 11
BEGIN SELECT 'STOP: stanje 3703 nije kao 9.12. (skripta je već izvršena?)' AS Greska; RETURN; END

-- rezervna kopija (van transakcije – ostaje i posle ROLLBACK-a)
IF OBJECT_ID('planiranje.bkp_338_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_338_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_338_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_338_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi) OR TeretnicaID IN (SELECT ID FROM @Teretnice);
IF OBJECT_ID('planiranje.bkp_338_tmpJobsIstorija') IS NULL SELECT * INTO planiranje.bkp_338_tmpJobsIstorija FROM planiranje.tmpJobsIstorija WHERE JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_338_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_338_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID IN (SELECT ID FROM @Teretnice) OR JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_338_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_338_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (SELECT ID FROM @Teretnice);
IF OBJECT_ID('planiranje.bkp_338_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_338_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (SELECT ID FROM @Poslovi) OR TeretnicaID IN (SELECT ID FROM @Teretnice);
SELECT 'rezervna kopija' AS Korak, (SELECT COUNT(*) FROM planiranje.bkp_338_tmpJobs) Poslova, (SELECT COUNT(*) FROM planiranje.bkp_338_tmpJobsPolje) Polja,
       (SELECT COUNT(*) FROM planiranje.bkp_338_tmpJobsIstorija) Istorija, (SELECT COUNT(*) FROM planiranje.bkp_338_tmpTeretnica) Teretnica,
       (SELECT COUNT(*) FROM planiranje.bkp_338_tmpTeretnicaStavke) Stavki, (SELECT COUNT(*) FROM planiranje.bkp_338_tmpDokument) Dokumenata;

BEGIN TRANSACTION;

SELECT 'PRE' AS Stanje, ID, StanjeGrupe1 S1, StanjeGrupe2 S2, BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, RIDBroj1, OMBroj1, LEFT(Napomena, 120) Napomena
FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;
SELECT 'PRE' AS Stanje, ID, PosiljalacID1, PosiljalacID2 FROM planiranje.tmpJobs WHERE ID IN (3495, 3698, 4048) ORDER BY ID;
SELECT 'PRE' AS Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki
FROM planiranje.tmpTeretnica t WHERE t.ID IN (3624, 3964, 3965);

-- =========================================================================================== F3: 3703 – jedna teretnica sa 21 kola
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, Uvrstena, Otkacena, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Otpravna, Uputna, Reon, Primedba,
       RucKoc, Uvozna, Izvozna, RID, Dokument, SifraKvaraID, KontrolaBrojKola, KontrolaDuznina, KontrolaTara, KontrolaP, KontrolaRucKoc, IdPopisaneStavkeTeretnice, NamernaGreska,
       OpisNepravilnosti, Popisana, TrenutniRedniBroj, Obavezna, PrivremenoPopisana, LLPapuce, DokumentID, Izvor)
SELECT 11 + s.RB, 3624, s.Uvrstena, s.Otkacena, s.BrojKola, s.Serija, s.BrojOsovina, s.Duzina, s.Tara, s.Neto, s.G, s.P, s.R, s.RR, s.VRNP, 119, 378, s.Reon, s.Primedba,
       s.RucKoc, s.Uvozna, s.Izvozna, s.RID, s.Dokument, s.SifraKvaraID, s.KontrolaBrojKola, s.KontrolaDuznina, s.KontrolaTara, s.KontrolaP, s.KontrolaRucKoc, s.IdPopisaneStavkeTeretnice, s.NamernaGreska,
       s.OpisNepravilnosti, s.Popisana, s.TrenutniRedniBroj, s.Obavezna, s.PrivremenoPopisana, s.LLPapuce, s.DokumentID, s.Izvor
FROM planiranje.tmpTeretnicaStavke s
WHERE s.BrojTeretnice = 3964
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke x WHERE x.BrojTeretnice = 3624 AND x.BrojKola = s.BrojKola);
UPDATE planiranje.tmpTeretnica SET Verzija = Verzija + 1, Izmenjeno = @Sad,
       Napomena = LEFT(ISNULL(Napomena, N'') + N' + ZAHTEV ZA OM BROJ … drugi deo.xlsx (10 kola, Ispravka 3.3.8 F3)', 512)
WHERE ID = 3624;
UPDATE planiranje.tmpTeretnica SET JobID = 3703, Grupa = 1, Zamenjena = 1, ZamenjenaTeretnicaID = 3624, Izmenjeno = @Sad WHERE ID IN (3964, 3965);
UPDATE planiranje.tmpDokument SET JobID = 3703, TeretnicaID = 3624 WHERE ID IN (27198, 27200);
UPDATE planiranje.tmpJobs SET Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3703;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Razlog, Napomena, Vreme) VALUES
 (3703, 3624, 'SPISAK_KOLA', N'Ispravka 3.3.8 F3: teretnica 3624 dopunjena sa 10 kola drugog dela voza (UID 2789 / 2793, teretnice 3964 i 3965 bez posla → zamenjene) – 11 + 10 = 21 kola = BrojKola1', @Sad);

-- =========================================================================================== F6: 2023 grupa 1 – bruto = neto + tara
UPDATE planiranje.tmpJobs SET Bruto1 = Neto1 + Tara1, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 2023 AND Neto1 = 1044.300 AND Tara1 = 666.600 AND Bruto1 = 1709.692;
UPDATE planiranje.tmpJobsPolje SET Vrednost = '1710.9', TekstIzDokumenta = LEFT(N'Ispravka 3.3.8 F6: bruto = neto + tara teretnice 1885 (20 kola: 1.044,300 + 666,600); ranije 1.709,692 (19 kola, bruto bez tare za 1 kola)', 4000)
WHERE JobID = 2023 AND TeretnicaID IS NULL AND Kolona = 'Bruto1';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES
 (2023, 'Bruto1', '1709.692', '1710.9', 'IZRACUNATO', N'Ispravka 3.3.8 F6: bruto = neto + tara (invarijanta; razlika 1,208 t – tara jednih kola nije bila u zbiru bruta)', @Sad);

-- =========================================================================================== F8: 4053 – nastao iz instrukcije za CIM (ne briše se)
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'NIJE_POTREBNA', StanjeGrupe2 = 'NIJE_POTREBNA',
       Napomena = LEFT(N'Nastao iz instrukcije za CIM (UID 2912) – nije posao; zatvoren (Ispravka 3.3.8 F8, W1). ' + ISNULL(Napomena, N''), 4000), Izmenio = @Ko, Izmenjeno = @Sad
WHERE ID = 4053;
INSERT planiranje.tmpJobsIstorija (JobID, Razlog, Napomena, Vreme) VALUES
 (4053, 'IZRACUNATO', N'Ispravka 3.3.8 F8: posao otvoren iz instrukcije za CIM (CIM instrukci… Smederevo- Eperjeske KP.xlsx, UID 2885 / 2912) – instrukcija nije tovarni list (W1); posao zatvoren, ne briše se', @Sad);

-- =========================================================================================== F5: prazni pošiljaoci
DECLARE @F5 TABLE (JobID int, Kolona sysname, PartnerID int, Opis nvarchar(200));
INSERT @F5 VALUES (4048, 'PosiljalacID1', 3005, N'B2 najbliži naziv „Bige Holding Kft.“ → 3005 BIGE HOLDING Kft (UID 2802)'),
                  (3495, 'PosiljalacID2', 3366, N'sinonim DP World → 3366 DP WORLD'),
                  (3698, 'PosiljalacID1', 1670, N'sinonim Borsodchem → 1670 BorsodChem Zrt.');
UPDATE planiranje.tmpJobs SET PosiljalacID1 = 3005, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 4048 AND PosiljalacID1 IS NULL;
UPDATE planiranje.tmpJobs SET PosiljalacID2 = 3366, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3495 AND PosiljalacID2 IS NULL;
UPDATE planiranje.tmpJobs SET PosiljalacID1 = 1670, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3698 AND PosiljalacID1 IS NULL;
UPDATE f SET Vrednost = CAST(x.PartnerID AS nvarchar(20)), TekstIzDokumenta = LEFT(N'Ispravka 3.3.8 F5: ' + x.Opis, 4000)
FROM planiranje.tmpJobsPolje f JOIN @F5 x ON x.JobID = f.JobID AND x.Kolona = f.Kolona
WHERE f.TeretnicaID IS NULL AND ISNULL(f.RucnoIzmenjeno, 0) = 0 AND ISNULL(f.Vrednost, N'') = N'';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT JobID, Kolona, NULL, CAST(PartnerID AS nvarchar(20)), 'IZRACUNATO', N'Ispravka 3.3.8 F5: ' + Opis, @Sad FROM @F5;

-- =========================================================================================== POSLE + provera
SELECT 'POSLE' AS Stanje, ID, PosiljalacID1, PosiljalacID2 FROM planiranje.tmpJobs WHERE ID IN (3495, 3698, 4048) ORDER BY ID;
SELECT 'POSLE' AS Stanje, ID, StanjeGrupe1 S1, StanjeGrupe2 S2, BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, RIDBroj1, OMBroj1, LEFT(Napomena, 120) Napomena
FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;
SELECT 'POSLE' AS Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki
FROM planiranje.tmpTeretnica t WHERE t.ID IN (3624, 3964, 3965);

DECLARE @Greske TABLE (Opis nvarchar(200));
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3624) <> 21
   OR (SELECT COUNT(DISTINCT BrojKola) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3624) <> 21
   OR (SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3624) <> 21 INSERT @Greske VALUES (N'F3 3624 nema 21 kola RB 1–21');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3703 AND ISNULL(Zamenjena, 0) = 0) <> 1 INSERT @Greske VALUES (N'F3 3703 ima više aktivnih teretnica');
IF (SELECT BrojKola1 FROM planiranje.tmpJobs WHERE ID = 3703) <> 21 INSERT @Greske VALUES (N'F3 BrojKola1 ≠ 21');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID IN (3964, 3965) AND (JobID IS NULL OR ISNULL(Zamenjena, 0) = 0)) INSERT @Greske VALUES (N'F3 3964/3965');
IF ISNULL((SELECT OMBroj1 FROM planiranje.tmpJobs WHERE ID = 3703), N'') <> N'' INSERT @Greske VALUES (N'F3 OMBroj1 nije prazan');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2023 AND ABS(Bruto1 - Neto1 - Tara1) > 0.001) INSERT @Greske VALUES (N'F6 bruto ≠ neto + tara');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 4053 AND StanjeGrupe1 = 'NIJE_POTREBNA' AND StanjeGrupe2 = 'NIJE_POTREBNA') INSERT @Greske VALUES (N'F8 4053');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3495 AND StanjeGrupe1 = 'CEKA' AND StanjeGrupe2 = 'STIGLA' AND PripojenPoslu IS NULL) INSERT @Greske VALUES (N'F7 3495 nije netaknut');
IF ISNULL((SELECT PosiljalacID1 FROM planiranje.tmpJobs WHERE ID = 4048), 0) <> 3005
   OR ISNULL((SELECT PosiljalacID2 FROM planiranje.tmpJobs WHERE ID = 3495), 0) <> 3366
   OR ISNULL((SELECT PosiljalacID1 FROM planiranje.tmpJobs WHERE ID = 3698), 0) <> 1670 INSERT @Greske VALUES (N'F5 pošiljalac');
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
