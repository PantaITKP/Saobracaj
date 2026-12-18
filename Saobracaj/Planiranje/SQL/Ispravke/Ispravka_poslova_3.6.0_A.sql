-- Ispravka 3.6.0, odeljak A (PROMPT_v3.6.0 A16/A17; provera Claude Code 18.12.2026. na bazi, ANALIZA i originalima). Menja samo šemu planiranje.
-- N33 (UID 4105 „Najava voza Ortisoara - Busca“, 28 kola 2.157 t, predaja 21.12. 10:00): najava je posle lista otvorila posao 7386 (TRANZIT 1030 → 420),
--       a to je grupa 2 (povratak) posla 3697 (28 kola, Bruto2 2.155,87 t, ±0,1 %) – 7386 PRIPOJEN 3697, dokument na 3697, ETA2 3697 = 21.12.2026 10:00.
-- N34 (UID 4097 „RE: KP Rimski Šančevi - Portogruaro Caorle 16.00.xlsx“, nit posla 4052, „Najava kašnjenja“): najava u niti otvorila 7373 (296 → 1001;
--       1001 i 960 su isti „Portogruaro Caorle“), a red „planned handover 17.12.2026. 08:00“ (pre vremena maila 17:38) upisan je kao ETA2 4052 –
--       7373 PRIPOJEN 4052, dokument na 4052, ETA2 4052 = 19.12.2026 08:00 (nova predaja iz istog xlsx-a). 5817: ETA2 je već 18.12. 20:00 (poslednja najava) – bez izmene.
-- N35 (posao 2231, grupa 2: 67 stavki za 33 kola): teretnica 7224 („CIT 23.xls 33 vagona.xls“, UID 4042) ima ista 33 kola kao 3393 posla 3484 –
--       7224 Zamenjena (ZamenjenaTeretnicaID 3393), dokument 45873 na 3484 / 3393; Tara2 = Bruto2 2231 = 698,16 t (33 kola aktivne teretnice 5752 bez RB 1 – A4 3.4.0).
-- N43 (UID 4217 „ex Budamar Coal 21“, UID 4168 „ex Budamar Coal 22“): povratak praznih je vezan za dolazak drugog voza (3480 „Budamar Coal 15“, 4892 „Budamar Coal 19“) –
--       grupa 2 poslova 3480 i 4892 vraćena na stanje pre 4217 / 4168 (istorija 18.12.); teretnice 7926 i 7922 i dokumenti 4217 / 4168 ostaju bez posla (posla dolaska
--       Budamar Coal 21 / 22 u bazi nema – provereno 18.12.). Ručno menjana polja (3480 PlatilacID) se ne diraju.
-- N36 (posao 5812 Kragujevac, grupa 1: dve aktivne teretnice – 6189 sa 18 kola i 7223 sa 6 kola iz UID 4038 „CIM … Beograd Prokop (6 wagons)“):
--       6 kola su aktivna i u teretnici 6190 posla 6310 (Beograd) – 7223 Zamenjena (ZamenjenaTeretnicaID 6190). „Jedan ili dva posla“ čeka korisnika: dokumenti i mase se ne diraju.
-- A13 (M9 istog obrta): posao 5815 (14.12., „FW: Dokumentacija za predaju ID 1705“, ključ ref:KP04826) je ista pošiljka kao 1735 (Lukavac – Čierna nad Tisou,
--       TRANZIT 463 → 1413, 26 kola, 2.051,56 / 1.432,86 / 618,70 t, teretnice 1710 i 5751 sa istih 26 kola, stavke 5751 na dokumentu 11700 posla 1735) –
--       5815 PRIPOJEN 1735, teretnica 5751 Zamenjena (ZamenjenaTeretnicaID 1710). Bez NajavaID i ručnih polja (provereno 18.12.).
-- Izmenio = 'Ispravka 3.6.0', istorija razlog ISPRAVKA. Rezervne kopije: planiranje.bkp_360_A_tmpJobs, bkp_360_A_tmpTeretnica, bkp_360_A_tmpDokument, bkp_360_A_tmpJobsDogadjaj.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
DECLARE @V nvarchar(30) = N'Ispravka 3.6.0';

IF OBJECT_ID('planiranje.bkp_360_A_tmpJobs') IS NULL
    SELECT j.* INTO planiranje.bkp_360_A_tmpJobs FROM planiranje.tmpJobs j WHERE j.ID IN (3697, 7386, 4052, 7373, 2231, 3484, 3480, 4892);
IF OBJECT_ID('planiranje.bkp_360_A_tmpTeretnica') IS NULL
    SELECT t.* INTO planiranje.bkp_360_A_tmpTeretnica FROM planiranje.tmpTeretnica t WHERE t.ID IN (7224, 3393, 5752, 7926, 7922);
IF OBJECT_ID('planiranje.bkp_360_A_tmpTeretnica_N36') IS NULL
    SELECT t.* INTO planiranje.bkp_360_A_tmpTeretnica_N36 FROM planiranje.tmpTeretnica t WHERE t.ID IN (7223, 6189, 6190);
IF OBJECT_ID('planiranje.bkp_360_A_tmpJobs_A13') IS NULL
    SELECT j.* INTO planiranje.bkp_360_A_tmpJobs_A13 FROM planiranje.tmpJobs j WHERE j.ID IN (1735, 5815);
IF OBJECT_ID('planiranje.bkp_360_A_tmpTeretnica_A13') IS NULL
    SELECT t.* INTO planiranje.bkp_360_A_tmpTeretnica_A13 FROM planiranje.tmpTeretnica t WHERE t.ID IN (1710, 5751);
IF OBJECT_ID('planiranje.bkp_360_A_tmpDokument') IS NULL
    SELECT d.* INTO planiranje.bkp_360_A_tmpDokument FROM planiranje.tmpDokument d WHERE d.JobID IN (7386, 7373) OR d.ID IN (45873, 49252, 49253, 49271, 49272, 49273, 49274);
IF OBJECT_ID('planiranje.bkp_360_A_tmpJobsDogadjaj') IS NULL
    SELECT e.* INTO planiranje.bkp_360_A_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj e WHERE e.JobID IN (7386, 7373);

SELECT N'PRE' Stanje, ID, VrstaPosla, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, UputnaID, Stanica3ID, BrojKola2, Bruto2, Tara2, Neto2, ETA2, KPTovarniList, Izmenio
FROM planiranje.tmpJobs WHERE ID IN (3697, 7386, 4052, 7373, 2231, 3484, 3480, 4892);

BEGIN TRANSACTION;
DECLARE @n1 int, @n2 int, @n3 int, @n4 int, @n5 int, @n6 int, @n7 int, @n8 int, @n9 int, @n10 int, @n11 int, @n12 int, @n13 int;
DECLARE @R TABLE (JobID int, Kolona nvarchar(50));
INSERT @R SELECT JobID, Kolona FROM planiranje.tmpJobsPolje WHERE JobID IN (3697, 4052, 2231, 3480, 4892) AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1;

-- N33 / N34: najave pripojene poslu lista
UPDATE planiranje.tmpDokument SET JobID = 3697 WHERE JobID = 7386;
UPDATE planiranje.tmpDokument SET JobID = 4052 WHERE JobID = 7373;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 3697 WHERE JobID = 7386;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 4052 WHERE JobID = 7373;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = N'PRIPOJEN', PripojenPoslu = CASE ID WHEN 7386 THEN 3697 ELSE 4052 END,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN ' + CASE ID WHEN 7386 THEN N'3697' ELSE N'4052' END + N': ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu ' + CASE ID WHEN 7386 THEN N'3697 (' + @V + N', N33): najava posle lista – isti tranzit (povratak), 28 kola, 2.157 t ≈ 2.155,87 t'
                                                       ELSE N'4052 (' + @V + N', N34): najava kašnjenja u niti posla 4052 – nov posao se ne otvara' END
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenjeno = SYSDATETIME()
WHERE ID IN (7386, 7373) AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND PripojenPoslu IS NULL AND (StanjeGrupe1 = N'NAJAVLJENO' OR StanjeGrupe2 = N'NAJAVLJENO');
SET @n1 = @@ROWCOUNT;
UPDATE planiranje.tmpJobs SET ETA2 = '2026-12-21T10:00:00', Izmenjeno = SYSDATETIME() WHERE ID = 3697 AND ETA2 IS NULL AND NOT EXISTS (SELECT 1 FROM @R WHERE JobID = 3697 AND Kolona = 'ETA2');
SET @n2 = @@ROWCOUNT;
UPDATE planiranje.tmpJobs SET ETA2 = '2026-12-19T08:00:00', Izmenjeno = SYSDATETIME() WHERE ID = 4052 AND ETA2 = '2026-12-17T08:00:00' AND NOT EXISTS (SELECT 1 FROM @R WHERE JobID = 4052 AND Kolona = 'ETA2');
SET @n3 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (7386, NULL, N'PripojenPoslu', NULL, N'3697', 46381, 'ISPRAVKA', @V + N' (N33): najava Ortisoara – Busca (UID 4105) je grupa 2 tranzita 3697 – pripojena', SYSDATETIME(), 'Agent'),
       (3697, NULL, N'ETA2', NULL, N'21.12.2026 10:00', 46381, 'ISPRAVKA', @V + N' (N33): predaja iz najave UID 4105 (Šid)', SYSDATETIME(), 'Agent'),
       (7373, NULL, N'PripojenPoslu', NULL, N'4052', 46337, 'ISPRAVKA', @V + N' (N34): najava kašnjenja u niti posla 4052 (UID 4097) – pripojena', SYSDATETIME(), 'Agent'),
       (4052, NULL, N'ETA2', N'17.12.2026 08:00', N'19.12.2026 08:00', 46337, 'ISPRAVKA', @V + N' (N34): 17.12. 08:00 je stari red obrasca (pre vremena maila 17:38); nova predaja 19.12. 08:00 (UID 4097)', SYSDATETIME(), 'Agent');

-- N35
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 3393, Izmenjeno = SYSDATETIME() WHERE ID = 7224 AND JobID = 2231 AND ISNULL(Zamenjena, 0) = 0;
SET @n4 = @@ROWCOUNT;
UPDATE planiranje.tmpDokument SET JobID = 3484, TeretnicaID = 3393 WHERE ID = 45873 AND JobID = 2231 AND TeretnicaID = 7224;
SET @n5 = @@ROWCOUNT;
UPDATE planiranje.tmpJobs SET Tara2 = CASE WHEN EXISTS (SELECT 1 FROM @R WHERE JobID = 2231 AND Kolona = 'Tara2') THEN Tara2 ELSE 698.16 END,
       Bruto2 = CASE WHEN EXISTS (SELECT 1 FROM @R WHERE JobID = 2231 AND Kolona = 'Bruto2') THEN Bruto2 ELSE 698.16 END, Izmenjeno = SYSDATETIME()
WHERE ID = 2231 AND Tara2 = 700.17 AND Bruto2 = 700.17;
SET @n6 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (2231, 7224, N'Zamenjena', N'0', N'1', 45873, 'ISPRAVKA', @V + N' (N35): teretnica 7224 ima ista 33 kola kao 3393 posla 3484 – zamenjena; dokument 45873 na 3484', SYSDATETIME(), 'Agent'),
       (2231, NULL, N'Tara2', N'700,17', N'698,16', NULL, 'ISPRAVKA', @V + N' (N35): tara grupe 2 iz aktivne teretnice 5752 (33 kola, bez RB 1)', SYSDATETIME(), 'Agent'),
       (2231, NULL, N'Bruto2', N'700,17', N'698,16', NULL, 'ISPRAVKA', @V + N' (N35): prazna kola – bruto = tara', SYSDATETIME(), 'Agent');

-- N36: druga aktivna teretnica grupe 1 posla 5812 (kola aktivna u 6310)
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 6190, Izmenjeno = SYSDATETIME() WHERE ID = 7223 AND JobID = 5812 AND ISNULL(Zamenjena, 0) = 0
   AND EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 6190 AND JobID = 6310 AND ISNULL(Zamenjena, 0) = 0);
SET @n11 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (5812, 7223, N'Zamenjena', N'0', N'1', 45870, 'ISPRAVKA', @V + N' (N36): 6 kola teretnice 7223 (Beograd Prokop) su aktivna u teretnici 6190 posla 6310 – druga teretnica grupe 1 zamenjena; jedan ili dva posla – odluka korisnika', SYSDATETIME(), 'Agent');

-- A13: 5815 je ista pošiljka kao 1735
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = N'PRIPOJEN', StanjeGrupe2 = N'PRIPOJEN', PripojenPoslu = 1735,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 1735: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(N'Pripojen poslu 1735 (' + @V + N', A13): ista pošiljka – relacija 463 → 1413, 26 istih kola, sve tri mase iste'
                  + CASE WHEN ISNULL(Napomena, N'') = N'' THEN N'' ELSE NCHAR(10) + Napomena END, 2000),
       Izmenio = @V, Izmenjeno = SYSDATETIME()
WHERE ID = 5815 AND NajavaID1 IS NULL AND NajavaID2 IS NULL AND PripojenPoslu IS NULL AND BrojKola1 = 26 AND Bruto1 = 2051.56 AND Neto1 = 1432.86 AND Tara1 = 618.70
  AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 5815 AND RucnoIzmenjeno = 1)
  AND EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1735 AND PripojenPoslu IS NULL AND BrojKola1 = 26 AND Bruto1 = 2051.56);
SET @n12 = @@ROWCOUNT;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 1710, Izmenjeno = SYSDATETIME() WHERE ID = 5751 AND JobID = 5815 AND ISNULL(Zamenjena, 0) = 0 AND @n12 = 1
   AND EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 1710 AND JobID = 1735 AND ISNULL(Zamenjena, 0) = 0);
SET @n13 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (5815, NULL, N'PripojenPoslu', NULL, N'1735', NULL, 'ISPRAVKA', @V + N' (A13): ista pošiljka kao 1735 (Lukavac – Čierna nad Tisou, 26 kola, iste mase) – pripojen', SYSDATETIME(), 'Agent'),
       (5815, 5751, N'Zamenjena', N'0', N'1', 11700, 'ISPRAVKA', @V + N' (A13): teretnica 5751 ima ista 26 kola kao 1710 posla 1735 – zamenjena', SYSDATETIME(), 'Agent');

-- N43: grupa 2 poslova 3480 i 4892 na stanje pre 4217 / 4168
UPDATE j SET UputnaID = CASE WHEN EXISTS (SELECT 1 FROM @R r WHERE r.JobID = j.ID AND r.Kolona = 'UputnaID') THEN UputnaID ELSE 91 END,
       PredajeOperateruID = CASE WHEN EXISTS (SELECT 1 FROM @R r WHERE r.JobID = j.ID AND r.Kolona = 'PredajeOperateruID') THEN PredajeOperateruID ELSE NULL END,
       Stanica3ID = CASE WHEN EXISTS (SELECT 1 FROM @R r WHERE r.JobID = j.ID AND r.Kolona = 'Stanica3ID') THEN Stanica3ID ELSE NULL END,
       NHM2 = NULL, Bruto2 = NULL, Neto2 = NULL, Tara2 = NULL, BrojKola2 = NULL, Duzina2 = NULL, SerijaKola2 = NULL,
       KPTovarniList = 0, VrstaPosla = N'NEPOTPUN', StanjeGrupe2 = N'CEKA', ImaGreske = CASE WHEN j.ID = 4892 THEN 0 ELSE ImaGreske END, Izmenjeno = SYSDATETIME()
FROM planiranje.tmpJobs j
WHERE j.ID IN (3480, 4892) AND j.StanjeGrupe2 = N'STIGLA' AND j.VrstaPosla = N'CIM-CUV' AND j.NajavaID1 IS NULL AND j.NajavaID2 IS NULL
  AND ((j.ID = 3480 AND j.UputnaID = 1188) OR (j.ID = 4892 AND j.UputnaID = 1470));
SET @n7 = @@ROWCOUNT;
UPDATE planiranje.tmpTeretnica SET JobID = NULL, Izmenjeno = SYSDATETIME() WHERE (ID = 7926 AND JobID = 3480) OR (ID = 7922 AND JobID = 4892);
SET @n8 = @@ROWCOUNT;
UPDATE planiranje.tmpDokument SET JobID = NULL WHERE (ID IN (49271, 49272, 49273, 49274) AND JobID = 3480) OR (ID IN (49252, 49253) AND JobID = 4892);
SET @n9 = @@ROWCOUNT;
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, DokumentID, Razlog, Napomena, Vreme, Izvor)
VALUES (3480, 7926, N'StanjeGrupe2', N'STIGLA', N'CEKA', 49272, 'ISPRAVKA', @V + N' (N43): UID 4217 „ex Budamar Coal 21“ nije povratak dolaska „Budamar Coal 15“ (razmak 13 dana) – grupa 2 vraćena na stanje pre 18.12. 16:23; teretnica 7926 i dokumenti bez posla (dolazak Coal 21 nije u bazi) – ručno', SYSDATETIME(), 'Agent'),
       (4892, 7922, N'StanjeGrupe2', N'STIGLA', N'CEKA', 49253, 'ISPRAVKA', @V + N' (N43): UID 4168 „ex Budamar Coal 22“ nije povratak dolaska „Budamar Coal 19“ – grupa 2 vraćena na stanje pre 18.12. 11:43; teretnica 7922 i dokumenti bez posla (dolazak Coal 22 nije u bazi) – ručno', SYSDATETIME(), 'Agent');

UPDATE planiranje.tmpJobs SET Izmenio = @V, Izmenjeno = SYSDATETIME() WHERE ID IN (3697, 7386, 4052, 7373, 2231, 3480, 4892);
SET @n10 = @@ROWCOUNT;

-- provere
DECLARE @e1 int = (SELECT COUNT(*) FROM planiranje.tmpDokument WHERE JobID IN (7386, 7373));
DECLARE @e2 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = 2231 AND t.Grupa = 2 AND ISNULL(t.Zamenjena, 0) = 0);
DECLARE @e3 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID IN (3480, 4892) AND Grupa = 2);
DECLARE @e4 int = (SELECT COUNT(*) FROM planiranje.tmpJobs j JOIN planiranje.tmpJobs k ON k.ID = j.PripojenPoslu WHERE j.ID IN (7386, 7373) AND k.PripojenPoslu IS NOT NULL);
DECLARE @e5 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5812 AND Grupa = 1 AND ISNULL(Zamenjena, 0) = 0);
DECLARE @e6 int = (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 5815 AND ISNULL(Zamenjena, 0) = 0);
SELECT N'POSLE' Stanje, @n1 N33N34pripojeno, @n2 ETA3697, @n3 ETA4052, @n4 N35ter, @n5 N35dok, @n6 N35mase, @n7 N43poslovi, @n8 N43ter, @n9 N43dok, @n10 Izmenio, @n11 N36ter,
       @n12 A13posao, @n13 A13ter, @e1 DokNajava, @e2 Stavki2231G2, @e3 Ter3480_4892G2, @e4 Lanaca, @e5 AktivnihTer5812G1, @e6 AktivnihTer5815;
SELECT N'POSLE' Stanje, ID, VrstaPosla, StanjeGrupe1, StanjeGrupe2, PripojenPoslu, UputnaID, Stanica3ID, BrojKola2, Bruto2, Tara2, Neto2, ETA2, KPTovarniList, Izmenio
FROM planiranje.tmpJobs WHERE ID IN (3697, 7386, 4052, 7373, 2231, 3484, 3480, 4892);
IF @n1 <> 2 OR @n2 <> 1 OR @n3 <> 1 OR @n4 <> 1 OR @n5 <> 1 OR @n6 <> 1 OR @n7 <> 2 OR @n8 <> 2 OR @n9 <> 6 OR @n11 <> 1 OR @n12 <> 1 OR @n13 <> 1 OR @e6 <> 0 OR @e1 <> 0 OR @e2 <> 34 OR @e3 <> 0 OR @e4 <> 0 OR @e5 <> 1
BEGIN ROLLBACK; RAISERROR('Provera pala – ROLLBACK.', 16, 1); RETURN; END;
IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Ishod; END ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Ishod; END
