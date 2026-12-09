-- Ispravka_poslova_3.3.7.sql – CimProvera 3.3.7 (PROMPT_v3.3.7 deo F i V; COMMIT dozvoljen promptom).
-- Vrednosti: IZVESTAJ_ispravka_08.12.md (deo A, provereno na originalima), IZVESTAJ_Agent_08.12_dan.md i stanje baze 9.12. u 00:20.
-- Ispravke se NE označavaju kao ručne (tmpJobsPolje.RucnoIzmenjeno ostaje 0); istorija: PAR_GRUPA / NOVA_VERZIJA_CIM, napomena „3.3.7 F…“.
-- Pripojen posao se NE briše (A3, OP_931): StanjeGrupe1/2 = 'PRIPOJEN', PripojenPoslu = posao koji ostaje.
-- Poslovi sa NajavaID (3481, 3701) se ispravljaju i označavaju (M: IzmenjenoPosleNajave1); NajavaID se ne dira.
--  F6  3490 → 3488 (CUV Vrbas – Slavonski Brod, 1 kolo 33840764338-0): BrojPonude NULL (2178 = UIC HŽ Cargo), PlatilacID 1857, BrojKola2 1, Neto2/Tara2/Bruto2 NULL
--      (teretnica 3389 nije spisak tog CUV-a). Teretnica 3389 („ID 1752 … ISPRAVNO + vagon 33840764338-0“, 26 istih kola kao 3387, umesto 37840764096-0 kolo 33840764338-0
--      koje je stiglo u 1851/1704) je nova verzija 3387 → grupa 2 posla 1851 (posle F21).
--  F21 3500 (293F) → 1851 (268E): grupa 2 iz 3500, teretnice 1704 (gr. 1), 3389 aktivna i 3387 zamenjena (gr. 2).
--  F13 3700 → 1852 (271E, 27 istih kola, nema evidencije izlaska – jedina druga teretnica sa tim kolima je 2159 sa 1 kolom): Stanica2 i uputna 1572,
--      teretnica 3619 nova verzija 1705.
--  F14 3696 → 3697 (RO39 Ferest, tranzit istih 28 kola: prazan Busca → Ortisoara 3697 = grupa 1, pun Ortisoara → Busca 3696 = grupa 2); BrojPonude 5856, PlatilacID 1584.
--  F9  3482: BrojKola2 22, 1.100 / 495 / 1.595; teretnica 1581 (ista 22 kola, prazna 25.11.) → grupa 1 (22 kola, tara 495).
--  F11 3481 (NajavaID1, M): lokomotiva 91566383220-1 (RB 20) uklonjena iz teretnice 3381; 35804956985-0 je već Otkacena; BrojKola1 18,
--      Q1: Neto1 801,784 (masa robe), Bruto1 1.668,393, Tara1 = bruto − neto = 866,609.
--  F12 3701 (NajavaID1, M): Tara1 345,70, Bruto1 1.195,72 (teretnica 3620).
--  F15 Stanica3 802 Vrbnica gr. za 3699 (umesto 277) i 3477; Stanica1 802 za 3496; Stanica3 274 Preševo gr. za 3698.
--  F17 3484: PlatilacID 1765 → 3148 (L Q A d.o.o. Mošorin).
--  F19 3698: RIDBroj1 85/2031, OMBroj1 prazno; uputna po teretnici: 3616 (12.06_Triassio.xls) → 1051 Thriasio, 3617 (12.06_SINDOS..xls) → 1048 SINDOS.
--  F22 1933 grupa 2 (CUV praznih Prahovo → Povelyanovo): BrojKola2 24, Neto2 0, Tara2 = Bruto2 829,85, VrstaPosla CIM-CUV,
--      PosiljalacID2 2935 LEMON → 1429 ELIXIR PRAHOVO D.O.O. PRAHOVO (jednoznačno u Partnerji); RIDBroj2 268/1005, OMBroj2 prazno.
--  F25 RID/OM: OMBroj koji je upisao agent se prazni; RIDBroj u oblik Kemler/UN (1737, 2298, 2603, 2610, 1933, 3698, 3703).
--  F26 3709: grupa 2 = CIT 23 voza 288 (30 kola, 1.391,35 / 595,9 / 1.987,25, 443,5 m); teretnica 2021 je na 2157 nepromenjena (od 28.11.);
--      događaj BROJ_VOZA 288 (8748, 8.12.) sa 1853 → 3709.
--  F27 3708: BrojKola2 28, Neto2 1.649,142, Tara2 574,7, Bruto2 2.223,842 (r25/r21 – spisak 3621 ima 26 od 28 kola, nije zatvoren).
--  F28 3703: RIDBroj1 268/1005, OMBroj1 prazno; teretnica 3625 (T1-1.pdf – tranzitna deklaracija, nije spisak kola) se briše.
--  F20 teretnice 3390 i 3391 bez posla se brišu (DELETE stavki i teretnica).
--  F23 DROP probnih tabela planiranje.bkp_336p_* (6) i bkp_336p4_* (2).
-- Rezervna kopija planiranje.bkp_337_* PRE transakcije; @Potvrdi = 0 proba (ROLLBACK), 1 = COMMIT.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
DECLARE @Ko nvarchar(50) = N'Ispravka 3.3.7';
DECLARE @Sad datetime2(0) = SYSDATETIME();
DECLARE @Ist TABLE (RB int IDENTITY, JobID int, Razlog varchar(30), Napomena nvarchar(max), Vreme datetime2(0));

DECLARE @Poslovi TABLE (ID int PRIMARY KEY);
INSERT @Poslovi VALUES (1737),(1851),(1852),(1853),(1933),(2298),(2603),(2610),(3477),(3481),(3482),(3484),(3488),(3490),(3496),(3500),(3696),(3697),(3698),(3699),(3700),(3701),(3703),(3708),(3709);
DECLARE @Teretnice TABLE (ID int PRIMARY KEY);
INSERT @Teretnice VALUES (1581),(1704),(1705),(2021),(3381),(3382),(3387),(3389),(3390),(3391),(3614),(3616),(3617),(3619),(3621),(3624),(3625),(3627);

-- zaštite: samo agentovi poslovi; ručno menjana polja u kolonama koje skripta menja
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE j.Izvor <> 'Agent')
BEGIN SELECT 'STOP: posao koji nije agentov' AS Greska, j.ID FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE j.Izvor <> 'Agent'; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE (j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL) AND j.ID NOT IN (3481, 3701))
BEGIN SELECT 'STOP: neočekivan posao sa NajavaID' AS Greska, j.ID FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE (j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL) AND j.ID NOT IN (3481, 3701); RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje f JOIN @Poslovi p ON p.ID = f.JobID WHERE f.RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: ručno menjano polje' AS Greska, f.JobID, f.Kolona FROM planiranje.tmpJobsPolje f JOIN @Poslovi p ON p.ID = f.JobID WHERE f.RucnoIzmenjeno = 1; RETURN; END
IF COL_LENGTH('planiranje.tmpJobs', 'PripojenPoslu') IS NULL BEGIN SELECT 'STOP: nije pokrenut OP_931' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (3490, 3500, 3700, 3696) AND PripojenPoslu IS NOT NULL)
BEGIN SELECT 'STOP: skripta je već izvršena' AS Greska; RETURN; END

-- rezervna kopija (van transakcije – ostaje i posle ROLLBACK-a)
IF OBJECT_ID('planiranje.bkp_337_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_337_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_337_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_337_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi) OR TeretnicaID IN (SELECT ID FROM @Teretnice);
IF OBJECT_ID('planiranje.bkp_337_tmpJobsIstorija') IS NULL SELECT * INTO planiranje.bkp_337_tmpJobsIstorija FROM planiranje.tmpJobsIstorija WHERE JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_337_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_337_tmpTeretnica FROM planiranje.tmpTeretnica WHERE ID IN (SELECT ID FROM @Teretnice) OR JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_337_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_337_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (SELECT ID FROM @Teretnice);
IF OBJECT_ID('planiranje.bkp_337_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_337_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_337_tmpJobsDogadjaj') IS NULL SELECT * INTO planiranje.bkp_337_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (SELECT ID FROM @Poslovi);
SELECT 'rezervna kopija' AS Korak, (SELECT COUNT(*) FROM planiranje.bkp_337_tmpJobs) Poslova, (SELECT COUNT(*) FROM planiranje.bkp_337_tmpJobsPolje) Polja,
       (SELECT COUNT(*) FROM planiranje.bkp_337_tmpJobsIstorija) Istorija, (SELECT COUNT(*) FROM planiranje.bkp_337_tmpTeretnica) Teretnica,
       (SELECT COUNT(*) FROM planiranje.bkp_337_tmpTeretnicaStavke) Stavki, (SELECT COUNT(*) FROM planiranje.bkp_337_tmpDokument) Dokumenata,
       (SELECT COUNT(*) FROM planiranje.bkp_337_tmpJobsDogadjaj) Dogadjaja;

-- F23: probne tabele pre brisanja (izveštaj)
SELECT 'F23 pre DROP' AS Korak, t.name AS Tabela, SUM(p.rows) AS Redova FROM sys.tables t JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
WHERE SCHEMA_NAME(t.schema_id) = 'planiranje' AND (t.name LIKE 'bkp[_]336p[_]%' OR t.name LIKE 'bkp[_]336p4[_]%') GROUP BY t.name ORDER BY t.name;

BEGIN TRANSACTION;

SELECT 'PRE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1 S1, StanjeGrupe2 S2, PlatilacID, BrojPonude, PosiljalacID2,
       BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, PripojenPoslu
FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;
SELECT 'PRE teretnice' AS Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, t.StanicaDo, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki
FROM planiranje.tmpTeretnica t WHERE t.ID IN (SELECT ID FROM @Teretnice) ORDER BY t.ID;

-- =========================================================================================== vrednosti (bez spajanja)
-- F25 / F19 / F22 / F28: RID u obliku Kemler/UN, OMBroj samo ručno
UPDATE planiranje.tmpJobs SET RIDBroj2 = N'1005', OMBroj2 = NULL, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID IN (1737, 2610) AND OMBroj2 = N'1005';
UPDATE planiranje.tmpJobs SET RIDBroj1 = N'1824 (+1)', OMBroj1 = NULL, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 2298 AND OMBroj1 = N'1824, 1789';
UPDATE planiranje.tmpJobs SET RIDBroj1 = N'80/1830', Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 2603 AND RIDBroj1 = N'UN 1830 kl. 8 Kemler 80 PG II';
UPDATE planiranje.tmpJobs SET RIDBroj1 = N'85/2031', OMBroj1 = NULL, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3698 AND RIDBroj1 = N'UN 2031 Kemler 85';
UPDATE planiranje.tmpJobs SET RIDBroj1 = N'268/1005', OMBroj1 = NULL, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3703 AND RIDBroj1 = N'UN 1005 Kemler 268';
UPDATE planiranje.tmpJobs SET RIDBroj2 = N'268/1005', OMBroj2 = NULL, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 1933 AND RIDBroj2 = N'UN 1005 Kemler 268';
UPDATE f SET f.Vrednost = j.RIDBroj1, f.Izmenjeno = @Sad FROM planiranje.tmpJobsPolje f JOIN planiranje.tmpJobs j ON j.ID = f.JobID WHERE f.JobID IN (2298, 2603, 3698, 3703) AND f.Kolona = 'RIDBroj1' AND f.TeretnicaID IS NULL;
UPDATE f SET f.Vrednost = j.RIDBroj2, f.Izmenjeno = @Sad FROM planiranje.tmpJobsPolje f JOIN planiranje.tmpJobs j ON j.ID = f.JobID WHERE f.JobID IN (1737, 2610, 1933) AND f.Kolona = 'RIDBroj2' AND f.TeretnicaID IS NULL;
UPDATE planiranje.tmpJobsPolje SET Vrednost = NULL, Izmenjeno = @Sad WHERE JobID IN (1737, 2610, 1933, 2298, 3698, 3703) AND Kolona IN ('OMBroj1', 'OMBroj2') AND TeretnicaID IS NULL AND RucnoIzmenjeno = 0;
INSERT @Ist (JobID, Razlog, Napomena, Vreme)
SELECT ID, 'NOVA_VERZIJA_CIM', @Ko + N' F25 (1.1.6): RID u obliku Kemler/UN, OMBroj se upisuje samo ručno – ' + o.Opis, @Sad
FROM (VALUES (1737, N'OMBroj2 „1005“ → RIDBroj2 „1005“ (Kemler nije na dokumentu)'), (2610, N'OMBroj2 „1005“ → RIDBroj2 „1005“ (Kemler nije na dokumentu)'),
             (2298, N'OMBroj1 „1824, 1789“ → RIDBroj1 „1824 (+1)“ (UN 1824 i 1789 po kolima)'), (2603, N'RIDBroj1 „UN 1830 kl. 8 Kemler 80 PG II“ → „80/1830“ (kl. 8, PG II)'),
             (3698, N'RIDBroj1 „UN 2031 Kemler 85“ → „85/2031“, OMBroj1 „85/2031“ → prazno (F19)'), (3703, N'RIDBroj1 „UN 1005 Kemler 268“ → „268/1005“, OMBroj1 „268/1005“ → prazno (F28)'),
             (1933, N'RIDBroj2 „UN 1005 Kemler 268“ → „268/1005“, OMBroj2 „268/1005“ → prazno')) o(ID, Opis);

-- F12: 3701 (M)
UPDATE planiranje.tmpJobs SET Tara1 = 345.700, Bruto1 = 1195.720, IzmenjenoPosleNajave1 = @Sad, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3701 AND Neto1 = 850.020;
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'Tara1' THEN '345,700' ELSE '1195,720' END, Izmenjeno = @Sad WHERE JobID = 3701 AND Kolona IN ('Tara1', 'Bruto1') AND TeretnicaID IS NULL;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES (3701, 'NOVA_VERZIJA_CIM', @Ko + N' F12: Tara1 0 → 345,70, Bruto1 183,045 → 1.195,72 (teretnica 3620: 14 kola, tara 345,70, neto 850,02; red „Ukupno“ imao zamenjene kolone, K5) – posao je u najavi (M)', @Sad);

-- F11: 3481 (M)
DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3381 AND REPLACE(REPLACE(BrojKola, '-', ''), ' ', '') = '915663832201';
UPDATE planiranje.tmpJobs SET BrojKola1 = 18, Neto1 = 801.784, Tara1 = 866.609, Bruto1 = 1668.393, IzmenjenoPosleNajave1 = @Sad, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3481;
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'BrojKola1' THEN '18' WHEN 'Neto1' THEN '801,784' WHEN 'Tara1' THEN '866,609' ELSE '1668,393' END, Izmenjeno = @Sad
WHERE JobID = 3481 AND Kolona IN ('BrojKola1', 'Neto1', 'Tara1', 'Bruto1') AND TeretnicaID IS NULL;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES (3481, 'NOVA_VERZIJA_CIM', @Ko + N' F11: lokomotiva 91 56 6383 220-1 (RB 20) uklonjena iz teretnice 3381; 35804956985-0 otkačena (CIT 7, mail 2384); grupa 1 = 18 kola; mase po Trainlist-u (Q1): neto 801,784 (masa robe), bruto 1.668,393, tara 866,609 – posao je u najavi (M)', @Sad);

-- F9: 3482
UPDATE planiranje.tmpJobs SET BrojKola2 = 22, Neto2 = 1100.000, Tara2 = 495.000, Bruto2 = 1595.000,
       BrojKola1 = ISNULL(BrojKola1, 22), Neto1 = ISNULL(Neto1, 0), Tara1 = ISNULL(Tara1, 495.000), Bruto1 = ISNULL(Bruto1, 495.000), StanjeGrupe1 = 'STIGLA', Izmenio = @Ko, Izmenjeno = @Sad
WHERE ID = 3482 AND BrojKola2 = 23;
UPDATE planiranje.tmpTeretnica SET Grupa = 1, Izmenjeno = @Sad, Napomena = LEFT(ISNULL(Napomena + N'; ', N'') + @Ko + N' F9: prazna ista 22 kola (25.11.) – grupa 1', 512) WHERE ID = 1581 AND JobID = 3482;
UPDATE planiranje.tmpJobsPolje SET Vrednost = '22', Izmenjeno = @Sad WHERE JobID = 3482 AND Kolona = 'BrojKola2' AND TeretnicaID IS NULL;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES (3482, 'NOVA_VERZIJA_CIM', @Ko + N' F9: BrojKola2 23 → 22 („23“ pročitano iz r18 „CIT-23 wagon list“, K3a); mase grupe 2 1.100 / 495 / 1.595 (CIM, CIT 23, Kol65); teretnica 1581 (ista 22 kola, prazna 25.11.) → grupa 1: 22 kola, tara 495', @Sad);

-- F17: 3484
UPDATE planiranje.tmpJobs SET PlatilacID = 3148, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3484 AND PlatilacID = 1765;
UPDATE planiranje.tmpJobsPolje SET Vrednost = '3148', Izmenjeno = @Sad WHERE JobID = 3484 AND Kolona = 'PlatilacID' AND TeretnicaID IS NULL;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES (3484, 'NOVA_VERZIJA_CIM', @Ko + N' F17: PlatilacID 1765 → 3148 L Q A d.o.o. Mošorin (CUV UID 2554 „Payer for RS: LQA d.o.o.“, K9)', @Sad);

-- F22: 1933
UPDATE planiranje.tmpJobs SET BrojKola2 = 24, Neto2 = 0, Tara2 = 829.850, Bruto2 = 829.850, VrstaPosla = 'CIM-CUV', PosiljalacID2 = 1429, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 1933 AND VrstaPosla = 'CIM-CIM';
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'BrojKola2' THEN '24' WHEN 'Neto2' THEN '0,000' WHEN 'Tara2' THEN '829,850' WHEN 'Bruto2' THEN '829,850' ELSE '1429' END, Izmenjeno = @Sad
WHERE JobID = 1933 AND Kolona IN ('BrojKola2', 'Neto2', 'Tara2', 'Bruto2', 'PosiljalacID2') AND TeretnicaID IS NULL;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES (1933, 'NOVA_VERZIJA_CIM', @Ko + N' F22 (UID 2652, CUV praznih Prahovo → Povelyanovo): grupa 2 = 24 kola, neto 0, tara = bruto 829,85 (r18 „Tara: 829.850 kg“, r21 „24 / WAGON … TARA WEIGHT“); VrstaPosla CIM-CIM → CIM-CUV (r30 X „Kolski list CUV“, NHM 992200); PosiljalacID2 2935 LEMON DOO → 1429 ELIXIR PRAHOVO D.O.O. (r1). Ispravka napomene para: znak „primalac dolaska = pošiljalac odlaska (2935)“ nije važio (PrimalacID1 je NULL) – par stoji po istim kolima i Stanica2 Prahovo', @Sad);

-- F15: granični prelazi
UPDATE planiranje.tmpJobs SET Stanica3ID = 802, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3699 AND Stanica3ID = 277;
UPDATE planiranje.tmpJobs SET Stanica3ID = 802, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3477 AND Stanica3ID IS NULL;
UPDATE planiranje.tmpJobs SET Stanica1ID = 802, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3496 AND Stanica1ID IS NULL;
UPDATE planiranje.tmpJobs SET Stanica3ID = 274, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3698 AND Stanica3ID IS NULL;
INSERT @Ist (JobID, Razlog, Napomena, Vreme)
SELECT ID, 'NOVA_VERZIJA_CIM', @Ko + N' F15: ' + Opis, @Sad FROM (VALUES (3699, N'Stanica3 277 Prijepolje teretna → 802 Vrbnica gr. (Niš – Bar, K7)'), (3477, N'Stanica3 prazno → 802 Vrbnica gr.'),
       (3496, N'Stanica1 prazno → 802 Vrbnica gr.'), (3698, N'Stanica3 prazno → 274 Preševo gr.')) o(ID, Opis);

-- F19: 3698 – uputna po teretnici (K24)
UPDATE planiranje.tmpTeretnica SET StanicaDo = 1051, Izmenjeno = @Sad WHERE ID = 3616 AND JobID = 3698;
UPDATE planiranje.tmpTeretnica SET StanicaDo = 1048, Izmenjeno = @Sad WHERE ID = 3617 AND JobID = 3698;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES (3698, 'SPISAK_KOLA', @Ko + N' F19 (K24): dve teretnice po 15 kola – 3616 (12.06_Triassio.xls) uputna 1051 Thriasio, 3617 (12.06_SINDOS..xls) uputna 1048 SINDOS; uputna posla ostaje 1051', @Sad);

-- F26: 3709 = voz 288
UPDATE planiranje.tmpJobs SET BrojKola2 = 30, Neto2 = 1391.350, Tara2 = 595.900, Bruto2 = 1987.250, Duzina2 = 443.50, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3709 AND BrojKola2 = 27;
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'BrojKola2' THEN '30' WHEN 'Neto2' THEN '1391,350' WHEN 'Tara2' THEN '595,900' WHEN 'Bruto2' THEN '1987,250' ELSE '443,50' END, Izmenjeno = @Sad
WHERE JobID = 3709 AND Kolona IN ('BrojKola2', 'Neto2', 'Tara2', 'Bruto2', 'Duzina2') AND TeretnicaID IS NULL;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 3709, Grupa = 2 WHERE ID = 8748 AND JobID = 1853;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES (3709, 'SPISAK_KOLA', @Ko + N' F26 (V1): grupa 2 = CIT 23 voza 288 (teretnica 3627: 30 kola, 1.391,35 / 595,9 / 1.987,25 t, 443,5 m); vrednosti voza 279 (27 kola, 1.231,15 / 539,2 / 1.770,35, 410 m) su bile sa spiska ranijeg obrta; teretnica 2021 (voz 279) ostaje na 2157; događaj BROJ_VOZA 288 (8.12.) prebačen sa 1853', @Sad);
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES (1853, 'DOGADJAJ', @Ko + N' F26: događaj BROJ_VOZA 288 od 8.12. (CIT-23 voz 288) prebačen na posao 3709 – tekući obrt', @Sad);

-- F27: 3708
UPDATE planiranje.tmpJobs SET BrojKola2 = 28, Neto2 = 1649.142, Tara2 = 574.700, Bruto2 = 2223.842, Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3708 AND BrojKola2 = 26;
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'BrojKola2' THEN '28' WHEN 'Neto2' THEN '1649,142' WHEN 'Tara2' THEN '574,700' ELSE '2223,842' END, Izmenjeno = @Sad
WHERE JobID = 3708 AND Kolona IN ('BrojKola2', 'Neto2', 'Tara2', 'Bruto2') AND TeretnicaID IS NULL;
UPDATE planiranje.tmpTeretnica SET Napomena = LEFT(ISNULL(Napomena + N'; ', N'') + @Ko + N' F27: INTERNO – spisak nije zatvoren (26 od 28 kola iz r21); mase posla iz r25', 512), Izmenjeno = @Sad WHERE ID = 3621;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES (3708, 'NOVA_VERZIJA_CIM', @Ko + N' F27 (V2, 1.1.2): nezatvoren spisak (TABELA UTOVAR 26 od 28 kola) ne pobeđuje r25 – BrojKola2 28 (r21 „28 SZ RIV“), 1.649,142 / 574,7 / 2.223,842 t (r25); teretnica 3621 ostaje uz INTERNO: nedostaju 2 kola', @Sad);

-- F28: 3703 – teretnica sa T1 nije spisak kola
DELETE FROM planiranje.tmpJobsPolje WHERE TeretnicaID = 3625;
UPDATE planiranje.tmpDokument SET TeretnicaID = NULL WHERE TeretnicaID = 3625;
DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3625;
DELETE FROM planiranje.tmpTeretnica WHERE ID = 3625 AND JobID = 3703;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES (3703, 'SPISAK_KOLA', @Ko + N' F28 (V3): teretnica 3625 iz T1-1.pdf (tranzitna deklaracija, 2 stavke) obrisana – T1 nije spisak kola', @Sad);

-- F20: teretnice bez posla
SELECT 'F20 pre' AS Korak, t.ID, t.JobID, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki FROM planiranje.tmpTeretnica t WHERE t.ID IN (3390, 3391);
DELETE FROM planiranje.tmpJobsPolje WHERE TeretnicaID IN (3390, 3391);
UPDATE planiranje.tmpDokument SET TeretnicaID = NULL WHERE TeretnicaID IN (3390, 3391);
UPDATE planiranje.tmpTeretnica SET ZamenjenaTeretnicaID = NULL WHERE ZamenjenaTeretnicaID IN (3390, 3391);
DELETE FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3390, 3391);
DELETE FROM planiranje.tmpTeretnica WHERE ID IN (3390, 3391) AND JobID IS NULL;

-- =========================================================================================== spajanja (F6, F21, F13, F14)
-- F6: 3490 → 3488 (jedan CUV, 1 kolo)
UPDATE planiranje.tmpJobs SET BrojPonude = NULL, PlatilacID = 1857, BrojKola2 = 1, Neto2 = NULL, Tara2 = NULL, Bruto2 = NULL,
       Napomena = LEFT(ISNULL(Napomena + CHAR(13) + CHAR(10), N'') + N'Spojen sa poslom 3490 (3.3.7 F6): isti CUV Vrbas – Slavonski Brod, 1 kolo 33840764338-0', 2000), Izmenio = @Ko, Izmenjeno = @Sad
WHERE ID = 3488;
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'BrojPonude' THEN NULL WHEN 'PlatilacID' THEN '1857' WHEN 'BrojKola2' THEN '1' ELSE NULL END, Izmenjeno = @Sad
WHERE JobID = 3488 AND Kolona IN ('BrojPonude', 'PlatilacID', 'BrojKola2', 'Neto2', 'Tara2', 'Bruto2') AND TeretnicaID IS NULL;
-- teretnica 3389 (voz 293, ISPRAVNO) → posao 1851 posle F21 (ispod)
UPDATE planiranje.tmpDokument SET JobID = 3488 WHERE JobID = 3490;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 3488 WHERE JobID = 3490;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'PRIPOJEN', StanjeGrupe2 = 'PRIPOJEN', PripojenPoslu = 3488,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 3488: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(ISNULL(Napomena + CHAR(13) + CHAR(10), N'') + N'Pripojen poslu 3488 (3.3.7 F6)', 2000), Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3490;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES
    (3488, 'PAR_GRUPA', @Ko + N' F6 (odluka 8.12.): posao 3490 pripojen – isti CUV Vrbas – Slavonski Brod (1 kolo 33840764338-0); BrojPonude 2178 → prazno (2178 je UIC HŽ Cargo), PlatilacID 1493 → 1857 EurologSystem (r7), BrojKola2 1; teretnica 3389 (voz 293) → posao 1851', @Sad),
    (3490, 'PAR_GRUPA', @Ko + N' F6: pripojen poslu 3488 (stanje PRIPOJEN)', @Sad);

-- F21: 3500 → 1851 (268E dolazak + 293F odlazak, 26 od 27 istih kola, Stanica2 Vrbas)
UPDATE k SET k.BrojKola2 = 27, k.Neto2 = 1450.470, k.Tara2 = 542.000, k.Bruto2 = 1992.470,
             k.NHM2 = ISNULL(k.NHM2, d.NHM2), k.Duzina2 = ISNULL(k.Duzina2, d.Duzina2), k.SerijaKola2 = ISNULL(k.SerijaKola2, d.SerijaKola2), k.RIDBroj2 = ISNULL(k.RIDBroj2, d.RIDBroj2),
             k.PosiljalacID2 = ISNULL(k.PosiljalacID2, d.PosiljalacID2), k.PrimalacID2 = ISNULL(k.PrimalacID2, d.PrimalacID2), k.PredajeOperateruID = ISNULL(k.PredajeOperateruID, d.PredajeOperateruID),
             k.NapomenaKorisnika2 = ISNULL(k.NapomenaKorisnika2, d.NapomenaKorisnika2),
             k.UputnaID = d.UputnaID, k.Stanica3ID = ISNULL(k.Stanica3ID, d.Stanica3ID), k.StanjeGrupe2 = 'STIGLA', k.VrstaPosla = CASE WHEN k.VrstaPosla = 'NEPOTPUN' THEN 'CIM-CIM' ELSE k.VrstaPosla END,
             k.PlatilacID = ISNULL(k.PlatilacID, d.PlatilacID), k.BrojPonude = ISNULL(NULLIF(k.BrojPonude, ''), d.BrojPonude),
             k.KPTovarniList = CASE WHEN k.KPTovarniList = 1 OR d.KPTovarniList = 1 THEN 1 ELSE k.KPTovarniList END, k.ImaGreske = CASE WHEN k.ImaGreske = 1 OR d.ImaGreske = 1 THEN 1 ELSE 0 END,
             k.Napomena = LEFT(ISNULL(k.Napomena + CHAR(13) + CHAR(10), N'') + N'Spojen sa poslom 3500 (3.3.7 F21): 268E dolazak + 293F odlazak, 26 od 27 istih kola, Stanica2 Vrbas', 2000),
             k.Izmenio = @Ko, k.Izmenjeno = @Sad
FROM planiranje.tmpJobs k CROSS JOIN planiranje.tmpJobs d WHERE k.ID = 1851 AND d.ID = 3500 AND d.StanjeGrupe1 = 'CEKA';
UPDATE planiranje.tmpTeretnica SET JobID = 1851, Grupa = 2, Izmenjeno = @Sad WHERE ID IN (3387, 3389);
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 3389, Izmenjeno = @Sad,
       Napomena = LEFT(ISNULL(Napomena + N'; ', N'') + @Ko + N' F6/F21: zamenjena spiskom 3389 („ID 1752 … ISPRAVNO + vagon 33840764338-0“)', 512) WHERE ID = 3387;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 0, Napomena = LEFT(ISNULL(Napomena + N'; ', N'') + @Ko + N' F6/F21: ispravan spisak voza 293 (nova verzija 3387) – grupa 2 posla 1851', 512) WHERE ID = 3389;
UPDATE planiranje.tmpJobsPolje SET JobID = 1851 WHERE TeretnicaID IN (3387, 3389);
UPDATE planiranje.tmpJobsPolje SET JobID = 1851 WHERE JobID = 3500 AND TeretnicaID IS NULL AND Kolona NOT IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = 1851 AND TeretnicaID IS NULL);
UPDATE planiranje.tmpJobsPolje SET Vrednost = CASE Kolona WHEN 'BrojKola2' THEN '27' WHEN 'Neto2' THEN '1450,470' WHEN 'Tara2' THEN '542,000' ELSE '1992,470' END, Izmenjeno = @Sad
WHERE JobID = 1851 AND Kolona IN ('BrojKola2', 'Neto2', 'Tara2', 'Bruto2') AND TeretnicaID IS NULL;
UPDATE planiranje.tmpDokument SET JobID = 1851 WHERE JobID = 3500;
UPDATE planiranje.tmpDokument SET JobID = 1851 WHERE TeretnicaID = 3389;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 1851 WHERE JobID = 3500;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'PRIPOJEN', StanjeGrupe2 = 'PRIPOJEN', PripojenPoslu = 1851,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 1851: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(ISNULL(Napomena + CHAR(13) + CHAR(10), N'') + N'Pripojen poslu 1851 (3.3.7 F21)', 2000), Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3500;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES
    (1851, 'PAR_GRUPA', @Ko + N' F21 (J13, 1.1.1): posao 3500 (293F) pripojen – grupa 1 iz 1851 (268E, teretnica 1704), grupa 2 iz 3500; 26 od 27 istih kola, ista Stanica2 Vrbas, 3500 nije imao svoj dolazak; aktivna teretnica grupe 2 je 3389 (ISPRAVNO, 27 kola, 1.450,47 / 542,0 / 1.992,47), 3387 zamenjena', @Sad),
    (3500, 'PAR_GRUPA', @Ko + N' F21: pripojen poslu 1851 (stanje PRIPOJEN)', @Sad);

-- F13: 3700 → 1852 (271E, isti dolazak 27 kola)
UPDATE k SET k.Stanica2ID = 1572, k.UputnaID = 1572, k.PlatilacID = ISNULL(k.PlatilacID, d.PlatilacID),
             k.Napomena = LEFT(ISNULL(k.Napomena + CHAR(13) + CHAR(10), N'') + N'Spojen sa poslom 3700 (3.3.7 F13): isti dolazak 271E, istih 27 kola; Stanica2 i uputna Kukujevci-Erdevik', 2000),
             k.Izmenio = @Ko, k.Izmenjeno = @Sad
FROM planiranje.tmpJobs k CROSS JOIN planiranje.tmpJobs d WHERE k.ID = 1852 AND d.ID = 3700;
UPDATE planiranje.tmpJobsPolje SET Vrednost = '1572', Izmenjeno = @Sad WHERE JobID = 1852 AND Kolona IN ('Stanica2ID', 'UputnaID') AND TeretnicaID IS NULL;
UPDATE planiranje.tmpTeretnica SET JobID = 1852, Grupa = 1, Izmenjeno = @Sad WHERE ID = 3619;
UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = 3619, Izmenjeno = @Sad,
       Napomena = LEFT(ISNULL(Napomena + N'; ', N'') + @Ko + N' F13: zamenjena teretnicom 3619 (CUV vlaka 48895, ista 27 kola)', 512) WHERE ID = 1705;
UPDATE planiranje.tmpJobsPolje SET JobID = 1852 WHERE TeretnicaID = 3619;
UPDATE planiranje.tmpDokument SET JobID = 1852 WHERE JobID = 3700;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 1852 WHERE JobID = 3700;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'PRIPOJEN', StanjeGrupe2 = 'PRIPOJEN', PripojenPoslu = 1852,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 1852: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(ISNULL(Napomena + CHAR(13) + CHAR(10), N'') + N'Pripojen poslu 1852 (3.3.7 F13)', 2000), Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3700;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES
    (1852, 'PAR_GRUPA', @Ko + N' F13 (J14): posao 3700 pripojen – isti dolazak 271E (Rovigo → Šid), istih 27 kola; nema evidencije izlaska kola između 26.11. i 8.12. (jedina druga teretnica sa tim kolima je 2159 sa 1 kolom); Stanica2 i uputna 381 → 1572 Kukujevci-Erdevik; teretnica 3619 nova verzija 1705', @Sad),
    (3700, 'PAR_GRUPA', @Ko + N' F13: pripojen poslu 1852 (stanje PRIPOJEN)', @Sad);

-- F14: 3696 → 3697 (tranzit RO39, ista 28 kola u oba smera)
UPDATE k SET k.BrojKola2 = d.BrojKola1, k.Neto2 = d.Neto1, k.Tara2 = d.Tara1, k.Bruto2 = d.Bruto1, k.NHM2 = d.NHM1, k.Duzina2 = d.Duzina1, k.SerijaKola2 = d.SerijaKola1, k.RIDBroj2 = d.RIDBroj1,
             k.PosiljalacID2 = d.PosiljalacID1, k.PrimalacID2 = d.PrimalacID1, k.StanjeGrupe2 = 'STIGLA', k.BrojPonude = N'5856', k.PlatilacID = 1584,
             k.Napomena = LEFT(ISNULL(k.Napomena + CHAR(13) + CHAR(10), N'') + N'Spojen sa poslom 3696 (3.3.7 F14): RO39 – grupa 1 prazan Busca → Ortisoara (Šid gr. → Vršac gr.), grupa 2 pun Ortisoara → Busca (Vršac gr. → Šid gr.)', 2000),
             k.Izmenio = @Ko, k.Izmenjeno = @Sad
FROM planiranje.tmpJobs k CROSS JOIN planiranje.tmpJobs d WHERE k.ID = 3697 AND d.ID = 3696;
UPDATE planiranje.tmpDokument SET JobID = 3697 WHERE JobID = 3696;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = 3697 WHERE JobID = 3696;
UPDATE planiranje.tmpTeretnica SET JobID = 3697, Grupa = 2 WHERE JobID = 3696;
UPDATE planiranje.tmpJobs SET StanjeGrupe1 = 'PRIPOJEN', StanjeGrupe2 = 'PRIPOJEN', PripojenPoslu = 3697,
       KljucPosiljke = CASE WHEN KljucPosiljke IS NULL THEN NULL ELSE LEFT(N'PRIPOJEN 3697: ' + KljucPosiljke, 200) END,
       Napomena = LEFT(ISNULL(Napomena + CHAR(13) + CHAR(10), N'') + N'Pripojen poslu 3697 (3.3.7 F14)', 2000), Izmenio = @Ko, Izmenjeno = @Sad WHERE ID = 3696;
INSERT @Ist (JobID, Razlog, Napomena, Vreme) VALUES
    (3697, 'PAR_GRUPA', @Ko + N' F14 (1.1.1, tranzit): posao 3696 pripojen – RO39 Ferest, ista 28 kola (dokumentacija + instrukcije za povratak); BrojPonude 5856, PlatilacID 1584 FEREST RAIL', @Sad),
    (3696, 'PAR_GRUPA', @Ko + N' F14: pripojen poslu 3697 (stanje PRIPOJEN)', @Sad);

-- =========================================================================================== F23
DROP TABLE planiranje.bkp_336p_tmpDokument;
DROP TABLE planiranje.bkp_336p_tmpJobs;
DROP TABLE planiranje.bkp_336p_tmpJobsDogadjaj;
DROP TABLE planiranje.bkp_336p_tmpJobsIstorija;
DROP TABLE planiranje.bkp_336p_tmpJobsPolje;
DROP TABLE planiranje.bkp_336p_tmpTeretnica;
DROP TABLE planiranje.bkp_336p4_tmpJobs;
DROP TABLE planiranje.bkp_336p4_tmpTeretnicaStavke;

INSERT planiranje.tmpJobsIstorija (JobID, Razlog, Napomena, Vreme) SELECT JobID, Razlog, LEFT(Napomena, 400), Vreme FROM @Ist ORDER BY RB;
SELECT 'istorija' AS Korak, JobID, Razlog, LEN(Napomena) Duzina FROM @Ist WHERE LEN(Napomena) > 400;

-- =========================================================================================== posle
SELECT 'POSLE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1 S1, StanjeGrupe2 S2, PlatilacID, BrojPonude, PosiljalacID2,
       BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2, Duzina2, RIDBroj1, OMBroj1, RIDBroj2, OMBroj2, PripojenPoslu
FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;
SELECT 'POSLE teretnice' AS Stanje, t.ID, t.JobID, t.Grupa, t.Zamenjena, t.ZamenjenaTeretnicaID, t.StanicaDo, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki
FROM planiranje.tmpTeretnica t WHERE t.ID IN (SELECT ID FROM @Teretnice) ORDER BY t.ID;
SELECT 'POSLE dokumenti' AS Stanje, JobID, COUNT(*) Dokumenata FROM planiranje.tmpDokument WHERE ID IN (SELECT ID FROM planiranje.bkp_337_tmpDokument) GROUP BY JobID ORDER BY JobID;

-- =========================================================================================== provere
DECLARE @Greske TABLE (Opis nvarchar(400));
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (3490, 3500, 3700, 3696) AND (StanjeGrupe1 <> 'PRIPOJEN' OR StanjeGrupe2 <> 'PRIPOJEN' OR PripojenPoslu IS NULL)) INSERT @Greske VALUES (N'pripojeni posao nije zatvoren');
IF EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID IN (3490, 3500, 3700, 3696)) OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID IN (3490, 3500, 3700, 3696))
   OR EXISTS (SELECT 1 FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (3490, 3500, 3700, 3696)) INSERT @Greske VALUES (N'ostali su dokumenti/teretnice/događaji pripojenog posla');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3488 AND BrojPonude IS NULL AND PlatilacID = 1857 AND BrojKola2 = 1) INSERT @Greske VALUES (N'F6 3488');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1851 AND StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'STIGLA' AND BrojKola2 = 27 AND UputnaID = 480 AND Stanica2ID = 88) INSERT @Greske VALUES (N'F21 1851');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 1851 AND Grupa = 2 AND ISNULL(Zamenjena, 0) = 0) <> 1 OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3389 AND JobID = 1851 AND ISNULL(Zamenjena, 0) = 0)
   INSERT @Greske VALUES (N'F21 jedna aktivna teretnica grupe 2 (3389)');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 1851 AND Grupa = 1 AND ISNULL(Zamenjena, 0) = 0) <> 1 INSERT @Greske VALUES (N'F21 jedna aktivna teretnica grupe 1');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1852 AND Stanica2ID = 1572 AND UputnaID = 1572) OR (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 1852 AND Grupa = 1 AND ISNULL(Zamenjena, 0) = 0) <> 1
   INSERT @Greske VALUES (N'F13 1852');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3697 AND BrojPonude = N'5856' AND PlatilacID = 1584 AND BrojKola2 = 28 AND StanjeGrupe2 = 'STIGLA') INSERT @Greske VALUES (N'F14 3697');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3482 AND BrojKola2 = 22 AND Neto2 = 1100 AND Tara2 = 495 AND Bruto2 = 1595) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 1581 AND Grupa = 1) INSERT @Greske VALUES (N'F9 3482');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3481 AND BrojKola1 = 18 AND NajavaID1 = 261779 AND IzmenjenoPosleNajave1 IS NOT NULL) OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 3381 AND BrojKola LIKE '91566383220%')
   INSERT @Greske VALUES (N'F11 3481');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3701 AND Tara1 = 345.70 AND Bruto1 = 1195.72 AND NajavaID1 = 261798) INSERT @Greske VALUES (N'F12 3701');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3484 AND PlatilacID = 3148) INSERT @Greske VALUES (N'F17 3484');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1933 AND BrojKola2 = 24 AND Neto2 = 0 AND Tara2 = 829.85 AND Bruto2 = 829.85 AND VrstaPosla = 'CIM-CUV' AND PosiljalacID2 = 1429 AND RIDBroj2 = N'268/1005' AND OMBroj2 IS NULL)
   INSERT @Greske VALUES (N'F22 1933');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3699 AND Stanica3ID = 802) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3477 AND Stanica3ID = 802)
   OR NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3496 AND Stanica1ID = 802) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3698 AND Stanica3ID = 274) INSERT @Greske VALUES (N'F15 stanice');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3616 AND StanicaDo = 1051) OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 3617 AND StanicaDo = 1048) INSERT @Greske VALUES (N'F19 uputne teretnica');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) AND (ISNULL(OMBroj1, '') <> '' OR ISNULL(OMBroj2, '') <> '' OR RIDBroj1 LIKE '%UN %' OR RIDBroj2 LIKE '%UN %')) INSERT @Greske VALUES (N'F25 RID/OM');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3709 AND BrojKola2 = 30 AND Neto2 = 1391.35 AND Tara2 = 595.9 AND Bruto2 = 1987.25 AND Duzina2 = 443.5)
   OR (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = 3709 AND ISNULL(Zamenjena, 0) = 0) <> 1 OR NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID = 2021 AND JobID = 2157) INSERT @Greske VALUES (N'F26 3709');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 3708 AND BrojKola2 = 28 AND Neto2 = 1649.142 AND Tara2 = 574.7 AND Bruto2 = 2223.842) INSERT @Greske VALUES (N'F27 3708');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE ID IN (3625, 3390, 3391)) OR EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (3625, 3390, 3391)) INSERT @Greske VALUES (N'F20/F28 obrisane teretnice');
IF OBJECT_ID('planiranje.bkp_336p_tmpJobs') IS NOT NULL OR OBJECT_ID('planiranje.bkp_336p4_tmpJobs') IS NOT NULL INSERT @Greske VALUES (N'F23');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) AND ISNULL(StanjeGrupe1, '') <> 'PRIPOJEN'
           AND ((Neto1 IS NOT NULL AND Tara1 IS NOT NULL AND Bruto1 IS NOT NULL AND ABS(Bruto1 - Neto1 - Tara1) > 0.01) OR (Neto2 IS NOT NULL AND Tara2 IS NOT NULL AND Bruto2 IS NOT NULL AND ABS(Bruto2 - Neto2 - Tara2) > 0.01)))
   INSERT @Greske VALUES (N'bruto ≠ neto + tara');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN planiranje.bkp_337_tmpJobs b ON b.ID = j.ID WHERE ISNULL(j.NajavaID1, 0) <> ISNULL(b.NajavaID1, 0) OR ISNULL(j.NajavaID2, 0) <> ISNULL(b.NajavaID2, 0))
   INSERT @Greske VALUES (N'NajavaID promenjen');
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
