-- Ispravka_poslova_3.3.0.sql (sadržaj v2 iz Claude outputs, 30.11. – PROMPT_v3.3.1 tačka B1) – CimProvera 3.3.0 (PROMPT_v3.3.0 tačka K2): ispravka poslova agenta posle prvog dana na pravom saobraćaju (30.11.2026).
-- v2 (Claude, 30.11. 19:45) – razlike u odnosu na Code-ovu verziju:
--   a) provera za 2299: posle pripajanja 141F uputna posla je uputna odlaska San Martino di Lupari (1044), ne Subotica (328) – stara provera bi uvek pala;
--   b) 2296: posle pripajanja 166F uputna posla = Portogruaro Caorle (1001, uputna odlaska); Stanica2 ostaje Prigrevica (CIT 7 / ručno).
-- Menja SAMO planiranje.tmp* redove sa Izvor = 'Agent' (dbo i Partnerji se ne diraju; poslovi sa NajavaID se ne diraju – provera na početku).
-- Pre izmene: rezervna kopija svih pogođenih redova u planiranje.bkp_330_<tabela> (ponovno pokretanje ne briše postojeću kopiju).
-- Jedna transakcija: stanje PRE → izmene → stanje POSLE → provera uslova → COMMIT (@Potvrdi = 1) ili ROLLBACK (@Potvrdi = 0 ili provera pala).
-- Prvo pokrenuti sa @Potvrdi = 0 (proba), pa sa 1.
-- SQL Server 2008 R2 (compat 80). Pokretanje:  sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i Ispravka_poslova_3.3.0.sql
--
-- Sadržaj (posao: staro → novo):
--  1. 2299 (CUV ex130 Poggio Rusco → Subotica) – vraćeno stanje pre UID 1647 (Gdynia → Surčin pogrešno proglašen overenom verzijom):
--     OtpravnaID 612 → 480, UputnaID 332 → 328, Stanica1ID 329 → 52, Stanica2ID 332 → 328, PreuzimaOdID 1641 → NULL, ImaGreske 0 → 1;
--     PredajePartneruID ostaje 2391 (nije bio menjan); poreklo tih polja iz dokumenta UID 1647 se briše; dokument UID 1647 se odvezuje od 2299.
--  2. 2157 (279F Zrenjanin → Poggio Rusco) – CIT 7 voza 144 vraćen: UputnaID 276 → 480, PredajePartneruID 1671 → NULL, Napomena bez redova CIT 7;
--     dokument CIT 7 (144.1.E-KP-08-26-CIT7.3.pdf) prelazi na posao 2296.
--  3. 2296 (144E → Prigrevica, ručno: UputnaID i Stanica2ID ostaju) – CIT 7 Box 4: PredajePartneruID 1626 → 1671 (Agroglobe), Napomena + redovi CIT 7.
--  4. 2293 (CUV Portogruaro → Beograd ranž.) – CIT 7 (UID 1608, doc..pdf str. 17, Box 10/12 Sombor 72 25550-5): UputnaID 45 → 311, Stanica2ID 45 → 311;
--     zatim par: 2293 (grupa 1) se pripaja poslu 2292 (CUV Sombor → Szolnok, grupa 2): 27 istih kola, ista prepiska „voy 2025“ → CUV-CUV.
--  5. 2294 (293F Vrbas → Poggio Rusco, grupa 2) se pripaja poslu 1851 (ex268 → Vrbas, CIT 7, Sunoko): ista Stanica2 Vrbas, primalac dolaska = pošiljalac odlaska.
--  6. 1851: 27 kola, tara = bruto 541,440, neto 0 (bilo 84 kola – sabrani spiskovi ex268, ex271 i ex275); teretnica 1705 (ex271) → posao 1852, 1706 (voz 269) → 1853.
--     1851/1852/1853 nisu duplikati jednog lista: to su tri voza iz istog maila (268, 271, 269) – jedan voz = jedan posao, ostaju tri posla.
--  7. 2297 (166F Prigrevica → Portogruaro, grupa 2) se pripaja poslu 2296 (ručno menjan, ostaje): ista Stanica2 Prigrevica, partner Agroglobe.
--     UputnaID posla 2296 (ručno Prigrevica = CIT 7) posle spajanja postaje uputna odlaska Portogruaro (1001); Stanica2ID ostaje Prigrevica (276).
--  8. 2300 (141F Subotica → San Martino, grupa 2) se pripaja poslu 2299 (ex130 → Subotica): 28/28 istih kola, GEBI.
--  9. 2298 (GG055 + GG057, Thriasio → Sajószentpéter): 30 kola, neto 0, tara = bruto 644,390 (bilo 29 / 644,420); teretnica 1580 (GG056 voza GG054, 22.11.)
--     vraćena poslu 1734 sa svojih 15 kola; za 2298 dve nove teretnice GG055 (15) i GG057 (15). (Posao 1734 nije Lukavac – to je GG054 istog šatla.)
-- 10. 2290 (EMU 02/03 Koper → Zemun): vozila na sopstvenim točkovima – Neto1 270,370 → 310,370, Tara1 NULL → 0, Bruto1 NULL → 310,370;
--     dokumenti UID 1566 (overeni sken) i 4632_001.pdf (UID 1556) vezani za 2290.
-- 11. 1856 g2 (8 listova po kolima): tara praznih kola 27,6 t iz neta u taru – Neto2 81,300 → 53,700, Tara2 185,575 → 213,175, Bruto2 239,275 → 266,875.
-- Novi poslovi (Gdynia → Surčin, K501 Radinac → Subotica, K501 Novi Sad ranž. → Vrbas) su u posebnoj skripti Novi_poslovi_3.3.0.sql (iz ponovne obrade).
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT
DECLARE @Ko nvarchar(50) = N'Ispravka 3.3.0';

-- poslovi koje skripta menja (i čiji se redovi kopiraju)
DECLARE @Poslovi TABLE (ID int PRIMARY KEY);
INSERT @Poslovi VALUES (2299),(2157),(2296),(2293),(2292),(2294),(1851),(1852),(1853),(2297),(2300),(2298),(1734),(2290),(1856);

-- granica 5: posao sa NajavaID se ne dira
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL OR j.Izvor <> 'Agent')
BEGIN
    SELECT 'STOP: posao sa NajavaID ili koji nije agentov' AS Greska, j.ID, j.NajavaID1, j.NajavaID2, j.Izvor FROM planiranje.tmpJobs j JOIN @Poslovi p ON p.ID = j.ID WHERE j.NajavaID1 IS NOT NULL OR j.NajavaID2 IS NOT NULL OR j.Izvor <> 'Agent';
    RETURN;
END

-- ------------------------------------------------------------------------------------------- rezervna kopija (van transakcije – ostaje i posle ROLLBACK-a)
IF OBJECT_ID('planiranje.bkp_330_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_330_tmpJobs FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_330_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_330_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID IN (SELECT ID FROM @Poslovi);
IF OBJECT_ID('planiranje.bkp_330_tmpTeretnica') IS NULL SELECT * INTO planiranje.bkp_330_tmpTeretnica FROM planiranje.tmpTeretnica WHERE JobID IN (SELECT ID FROM @Poslovi) OR ID IN (1580, 1705, 1706, 2156, 2158, 2159, 2160, 2161);
IF OBJECT_ID('planiranje.bkp_330_tmpTeretnicaStavke') IS NULL SELECT * INTO planiranje.bkp_330_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (SELECT ID FROM planiranje.bkp_330_tmpTeretnica);
IF OBJECT_ID('planiranje.bkp_330_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_330_tmpDokument FROM planiranje.tmpDokument WHERE JobID IN (SELECT ID FROM @Poslovi) OR UID IN (1556, 1566, 1608, 1624, 1631, 1647, 947);
IF OBJECT_ID('planiranje.bkp_330_tmpJobsDogadjaj') IS NULL SELECT * INTO planiranje.bkp_330_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE JobID IN (SELECT ID FROM @Poslovi);
SELECT 'rezervna kopija' AS Korak, (SELECT COUNT(*) FROM planiranje.bkp_330_tmpJobs) Poslova, (SELECT COUNT(*) FROM planiranje.bkp_330_tmpJobsPolje) Polja,
       (SELECT COUNT(*) FROM planiranje.bkp_330_tmpTeretnica) Teretnica, (SELECT COUNT(*) FROM planiranje.bkp_330_tmpTeretnicaStavke) Stavki,
       (SELECT COUNT(*) FROM planiranje.bkp_330_tmpDokument) Dokumenata, (SELECT COUNT(*) FROM planiranje.bkp_330_tmpJobsDogadjaj) Dogadjaja;

BEGIN TRANSACTION;

SELECT 'PRE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2, BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2,
       PredajePartneruID, PreuzimaOdID, PredajeOperateruID, ImaGreske FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;

-- ------------------------------------------------------------------------------------------- pomoćno: pripajanje posla @Drop (grupa @G) poslu @Keep
-- (isto što radi agent 3.3.0 – UpisUBazu.SpojiPoslove): kolone grupe, strana grupe, zajedničke prazne kolone, zapisi TL i poreklo, teretnice, dokumenti,
-- događaji, istorija; posao @Drop se briše (DELETE). Ručno izmenjena polja posla @Keep se ne diraju.
DECLARE @Keep int, @Drop int, @G int, @Opis nvarchar(400), @Vrsta varchar(20);
DECLARE @Spajanja TABLE (RB int IDENTITY, Keep int, Drop_ int, G int, Opis nvarchar(400), Vrsta varchar(20));

-- 1. 2299 – vraćanje stanja pre UID 1647
DECLARE @Dok1647 TABLE (ID int);
INSERT @Dok1647 SELECT ID FROM planiranje.tmpDokument WHERE UID = 1647 AND Izvor = 'Agent';
UPDATE planiranje.tmpJobs SET OtpravnaID = 480, UputnaID = 328, Stanica1ID = 52, Stanica2ID = 328, PreuzimaOdID = NULL, ImaGreske = 1, Izmenio = @Ko, Izmenjeno = SYSDATETIME()
WHERE ID = 2299 AND Izvor = 'Agent' AND OtpravnaID = 612 AND UputnaID = 332;
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 2299 AND TeretnicaID IS NULL AND Kolona IN ('OtpravnaID','UputnaID','Stanica1ID','Stanica2ID','PreuzimaOdID','ImaGreske') AND DokumentID IN (SELECT ID FROM @Dok1647);
UPDATE planiranje.tmpDokument SET JobID = NULL WHERE ID IN (SELECT ID FROM @Dok1647) AND JobID = 2299;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT 2299, k, s, n, 'NOVA_VERZIJA_CIM', @Ko + N': vraćeno stanje pre UID 1647 (Gdynia → Surčin je drugi tovarni list – nov posao)', SYSDATETIME()
FROM (VALUES ('OtpravnaID','612','480'),('UputnaID','332','328'),('Stanica1ID','329','52'),('Stanica2ID','332','328'),('PreuzimaOdID','1641',NULL),('ImaGreske','0','1')) x(k, s, n);

-- 2. 2157 – CIT 7 voza 144 nije njegov
UPDATE planiranje.tmpJobs SET UputnaID = 480, PredajePartneruID = NULL,
       Napomena = NULLIF(LTRIM(RTRIM(REPLACE(REPLACE(Napomena, N'CIT 7: Box 10/12: PRIGREVICA 7225502, Ergänzende Angaben zu Codes 3 - 6', N''), N'CIT 7: Box 4: AGROGLOBE D.O.O., Bulevar Oslobodjenja 60, 21000 Novi Sad, Srbija', N''))), N''),
       Izmenio = @Ko, Izmenjeno = SYSDATETIME()
WHERE ID = 2157 AND Izvor = 'Agent' AND UputnaID = 276;
UPDATE planiranje.tmpJobs SET Napomena = NULLIF(LTRIM(RTRIM(REPLACE(REPLACE(Napomena, CHAR(13) + CHAR(10) + CHAR(13) + CHAR(10), CHAR(13) + CHAR(10)), CHAR(10) + CHAR(10), CHAR(10)))), N'') WHERE ID = 2157;
DELETE FROM planiranje.tmpJobsPolje WHERE JobID = 2157 AND TeretnicaID IS NULL AND Kolona IN ('UputnaID','PredajePartneruID') AND DokumentID IN (SELECT ID FROM planiranje.tmpDokument WHERE UID = 1624 AND TipDokumenta = 'CIT7');
UPDATE planiranje.tmpDokument SET JobID = 2296 WHERE UID = 1624 AND TipDokumenta = 'CIT7' AND JobID = 2157;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT 2157, k, s, n, 'CIT7', @Ko + N': CIT 7 voza 144 (144.1.E-KP-08-26-CIT7.3.pdf) pripada poslu 2296 – vraćeno', SYSDATETIME() FROM (VALUES ('UputnaID','276','480'),('PredajePartneruID','1671',NULL)) x(k, s, n);

-- 3. 2296 – CIT 7 Box 4 (primalac Agroglobe); UputnaID i Stanica2ID su ručno izmenjeni – ne diraju se
UPDATE planiranje.tmpJobs SET PredajePartneruID = 1671,
       Napomena = LEFT(ISNULL(Napomena + CHAR(13) + CHAR(10), N'') + N'CIT 7: Box 10/12: PRIGREVICA 7225502' + CHAR(13) + CHAR(10) + N'CIT 7: Box 4: AGROGLOBE D.O.O., Bulevar Oslobodjenja 60, 21000 Novi Sad, Srbija', 4000),
       Izmenio = Izmenio, Izmenjeno = SYSDATETIME()
WHERE ID = 2296 AND Izvor = 'Agent' AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 2296 AND Kolona = 'PredajePartneruID' AND RucnoIzmenjeno = 1);
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
VALUES (2296, 'PredajePartneruID', '1626', '1671', 'CIT7', @Ko + N': CIT 7 (144.1.E-KP-08-26-CIT7.3.pdf) Box 4 – primalac AGROGLOBE', SYSDATETIME());

-- 4. 2293 – CIT 7 (UID 1608) Box 10/12 Sombor → uputna i Stanica2 dolaska
UPDATE planiranje.tmpJobs SET UputnaID = 311, Stanica2ID = 311, Napomena = LEFT(ISNULL(Napomena + CHAR(13) + CHAR(10), N'') + N'CIT 7: Box 10/12: Sombor 72 25550-5', 4000), Izmenio = @Ko, Izmenjeno = SYSDATETIME()
WHERE ID = 2293 AND Izvor = 'Agent' AND UputnaID = 45;
UPDATE planiranje.tmpDokument SET JobID = 2293 WHERE UID = 1608 AND TipDokumenta = 'CIT7' AND JobID IS NULL;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT 2293, k, '45', '311', 'CIT7', @Ko + N': CIT 7 (doc..pdf str. 17, UID 1608) Box 10/12 Sombor', SYSDATETIME() FROM (VALUES ('UputnaID'),('Stanica2ID')) x(k);

-- 6. 1851 – kola i mase samo sa spiska ex268; teretnice drugih vozova vraćene njihovim poslovima
UPDATE planiranje.tmpTeretnica SET JobID = 1852 WHERE ID = 1705 AND JobID = 1851;
UPDATE planiranje.tmpTeretnica SET JobID = 1853 WHERE ID = 1706 AND JobID = 1851;
UPDATE planiranje.tmpDokument SET JobID = 1852 WHERE TeretnicaID = 1705 AND JobID = 1851;
UPDATE planiranje.tmpDokument SET JobID = 1853 WHERE TeretnicaID = 1706 AND JobID = 1851;
UPDATE planiranje.tmpJobs SET BrojKola1 = 27, Neto1 = 0, Tara1 = 541.440, Bruto1 = 541.440, Izmenio = @Ko, Izmenjeno = SYSDATETIME() WHERE ID = 1851 AND Izvor = 'Agent' AND BrojKola1 = 84;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT 1851, k, s, n, 'SPISAK_KOLA', @Ko + N': spiskovi ex271 i ex275 su drugi vozovi – nisu sabrani (teretnica 1705 → 1852, 1706 → 1853)', SYSDATETIME()
FROM (VALUES ('BrojKola1','84','27'),('Tara1','1089.520','541.440'),('Bruto1','1089.520','541.440')) x(k, s, n);

-- 9. 2298 / 1734 – teretnica 1580 (GG056) nazad poslu 1734; GG055 i GG057 su dve teretnice posla 2298
DECLARE @T55 int, @T57 int;
INSERT planiranje.tmpTeretnica (JobID, BrojTeretnice, Prijemna, Predajna, Prevozna, Carinska, Korisnik, Napomena, rb, DokumentID, Verzija, KljucSpiska, Referenca, Grupa)
VALUES (2298, NULL, 1, 0, 0, 0, 'CimProvera', N'GG055_empty.xls, str. 1', 0, (SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE UID = 1631 AND ImeFajla = 'GG055_empty.xls'), 1, 'voz:46960#20261130#GG055', 'voz 46960', 1);
SET @T55 = SCOPE_IDENTITY();
INSERT planiranje.tmpTeretnica (JobID, BrojTeretnice, Prijemna, Predajna, Prevozna, Carinska, Korisnik, Napomena, rb, DokumentID, Verzija, KljucSpiska, Referenca, Grupa)
VALUES (2298, NULL, 1, 0, 0, 0, 'CimProvera', N'GG057.empty.xls, str. 1', 0, (SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE UID = 1631 AND ImeFajla = 'GG057.empty.xls'), 1, 'voz:46960#20261130#GG057', 'voz 46960', 1);
SET @T57 = SCOPE_IDENTITY();
-- trenutne stavke 1580 su GG057 → nova teretnica; stavke GG055 i GG056 iz xls (tara u t; prazna kola NHM 9922)
UPDATE planiranje.tmpTeretnicaStavke SET BrojTeretnice = @T57 WHERE BrojTeretnice = 1580;
DECLARE @Sablon TABLE (Serija nvarchar(10), BrojOsovina decimal(18,2), VRNP nvarchar(20), Otpravna nvarchar(20), Uputna nvarchar(20), Reon nvarchar(20), Izvozna nvarchar(20));
INSERT @Sablon SELECT TOP 1 Serija, BrojOsovina, VRNP, Otpravna, Uputna, Reon, Izvozna FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @T57;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Serija, BrojOsovina, Tara, Neto, VRNP, Otpravna, Uputna, Reon, Izvozna, DokumentID)
SELECT x.rb, @T55, x.k, s.Serija, s.BrojOsovina, x.t, 0, s.VRNP, s.Otpravna, s.Uputna, s.Reon, s.Izvozna, (SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE UID = 1631 AND ImeFajla = 'GG055_empty.xls')
FROM (VALUES (1,'33807840170-4',22.500),(2,'37807846167-0',21.440),(3,'37807931723-6',21.590),(4,'37847931605-1',21.560),(5,'33807873581-2',21.420),(6,'37847931656-4',21.520),
             (7,'33807873013-6',21.000),(8,'37847931637-4',21.440),(9,'37847931632-5',21.480),(10,'37807931399-5',21.540),(11,'37807833230-1',20.730),(12,'37807931392-0',21.500),
             (13,'33807931351-0',22.000),(14,'37807931893-7',21.470),(15,'33547841091-3',20.760)) x(rb, k, t) CROSS JOIN @Sablon s;
INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Serija, BrojOsovina, Tara, Neto, VRNP, Otpravna, Uputna, Reon, Izvozna, DokumentID)
SELECT x.rb, 1580, x.k, s.Serija, s.BrojOsovina, x.t, 0, s.VRNP, s.Otpravna, s.Uputna, s.Reon, s.Izvozna, (SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE UID = 947 AND ImeFajla = 'GG056_empty.xls')
FROM (VALUES (1,'33877929147-9',22.330),(2,'37807846137-3',21.380),(3,'37807846195-1',21.390),(4,'37807840507-3',22.420),(5,'37807840515-6',22.660),(6,'37807840537-0',22.500),
             (7,'33807929025-4',22.560),(8,'37807834115-3',21.440),(9,'37807833236-8',20.860),(10,'37807833244-2',20.980),(11,'37807834028-8',21.470),(12,'37807834042-9',21.460),
             (13,'37807931402-7',21.480),(14,'37847931624-2',21.620),(15,'37847931689-5',21.500)) x(rb, k, t) CROSS JOIN @Sablon s;
UPDATE planiranje.tmpTeretnica SET JobID = 1734, DokumentID = (SELECT TOP 1 ID FROM planiranje.tmpDokument WHERE UID = 947 AND ImeFajla = 'GG056_empty.xls'), Izmenjeno = SYSDATETIME() WHERE ID = 1580;
UPDATE planiranje.tmpDokument SET JobID = 1734 WHERE UID = 947 AND TeretnicaID = 1580 AND JobID = 2298;
UPDATE planiranje.tmpDokument SET TeretnicaID = @T55 WHERE UID = 1631 AND ImeFajla = 'GG055_empty.xls';
UPDATE planiranje.tmpDokument SET TeretnicaID = @T57 WHERE UID = 1631 AND TeretnicaID = 1580;
UPDATE planiranje.tmpJobs SET BrojKola1 = 30, Neto1 = 0, Tara1 = 644.390, Bruto1 = 644.390, Napomena = NULLIF(LTRIM(RTRIM(REPLACE(REPLACE(Napomena, N'Prazna kola (grupa 1): neto sa lista 0.03 t nije upisan', N''), N'Prazna kola (grupa 1): neto sa lista 0.015 t nije upisan', N''))), N''),
       Izmenio = @Ko, Izmenjeno = SYSDATETIME() WHERE ID = 2298 AND Izvor = 'Agent';
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT 2298, NULL, k, s, n, 'SPISAK_KOLA', @Ko + N': GG055 + GG057 = 30 praznih kola; teretnica 1580 (GG056, voz GG054 22.11.) vraćena poslu 1734', SYSDATETIME()
FROM (VALUES ('BrojKola1','29','30'),('Neto1','0.000','0.000'),('Tara1','644.390','644.390'),('Bruto1','644.420','644.390')) x(k, s, n);
INSERT planiranje.tmpJobsIstorija (JobID, TeretnicaID, Razlog, Napomena, Vreme) VALUES (1734, 1580, 'SPISAK_KOLA', @Ko + N': teretnica 1580 (GG056_empty.xls, 15 kola) vraćena – UID 1631 ju je preuzeo zbog istog broja voza 46960', SYSDATETIME());

-- 10. 2290 – vozila na sopstvenim točkovima (NHM 8603/8605): neto = masa vozila, tara 0, bruto = neto; overeni sken i kopija lista vezani
UPDATE planiranje.tmpJobs SET Neto1 = 310.370, Tara1 = 0, Bruto1 = 310.370, Izmenio = @Ko, Izmenjeno = SYSDATETIME() WHERE ID = 2290 AND Izvor = 'Agent' AND Neto1 = 270.370;
UPDATE planiranje.tmpDokument SET JobID = 2290 WHERE ((UID = 1566 AND ImeFajla LIKE '11302026Scan103031%') OR (UID = 1556 AND ImeFajla = '4632_001.pdf')) AND JobID IS NULL;
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT 2290, k, s, n, 'NOVA_VERZIJA_CIM', @Ko + N': vozila na sopstvenim točkovima – r25 270,370 / 40,000 / 310,370 (EMU 02/03 + putnička kola); overena verzija (UID 1566) i kopija 4632_001.pdf', SYSDATETIME()
FROM (VALUES ('Neto1','270.370','310.370'),('Tara1',NULL,'0.000'),('Bruto1',NULL,'310.370')) x(k, s, n);

-- 11. 1856 g2 – tara praznih kola nije neto
UPDATE planiranje.tmpJobs SET Neto2 = 53.700, Tara2 = 213.175, Bruto2 = 266.875, Izmenio = @Ko, Izmenjeno = SYSDATETIME() WHERE ID = 1856 AND Izvor = 'Agent' AND Neto2 = 81.300 AND Tara2 = 185.575;
UPDATE planiranje.tmpJobsPolje SET TekstIzDokumenta = REPLACE(TekstIzDokumenta, '"ne":27600.0,"ta":null,"br":null', '"ne":0.0,"ta":27600.0,"br":27600.0')
WHERE JobID = 1856 AND Kolona = 'TL:sadrzaj:8c65d803ad6801fd4942f079|kola:317535475410';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT 1856, k, s, n, 'NOVA_VERZIJA_CIM', @Ko + N': „WAGON 21 CUV“ (prazna kola) – 27,6 t je tara, ne neto', SYSDATETIME()
FROM (VALUES ('Neto2','81.300','53.700'),('Tara2','185.575','213.175'),('Bruto2','239.275','266.875')) x(k, s, n);

-- ------------------------------------------------------------------------------------------- 4, 5, 7, 8 – spajanje parova (grupa @G posla @Drop → posao @Keep)
INSERT @Spajanja (Keep, Drop_, G, Opis, Vrsta) VALUES
    (2292, 2293, 1, N'27 istih kola, ista prepiska „voy 2025“, Stanica2 Sombor (posle CIT 7)', 'CUV-CUV'),
    (1851, 2294, 2, N'Stanica2 Vrbas (posle CIT 7), primalac dolaska = pošiljalac odlaska (Sunoko)', 'CUV-CIM'),
    (2296, 2297, 2, N'Stanica2 Prigrevica (ručno, CIT 7), primalac dolaska = pošiljalac odlaska (Agroglobe)', 'CUV-CIM'),
    (2299, 2300, 2, N'28/28 istih kola, Stanica2 Subotica, GEBI', 'CUV-CIM');
DECLARE @i int = 1, @n int = (SELECT COUNT(*) FROM @Spajanja);
WHILE @i <= @n
BEGIN
    SELECT @Keep = Keep, @Drop = Drop_, @G = G, @Opis = Opis, @Vrsta = Vrsta FROM @Spajanja WHERE RB = @i;
    IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Drop AND Izvor = 'Agent') AND EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Keep AND Izvor = 'Agent')
    BEGIN
        IF @G = 1
            UPDATE k SET k.NHM1 = d.NHM1, k.Bruto1 = d.Bruto1, k.BrojKola1 = d.BrojKola1, k.Duzina1 = d.Duzina1, k.Neto1 = d.Neto1, k.RIDBroj1 = d.RIDBroj1, k.OMBroj1 = d.OMBroj1,
                         k.SerijaKola1 = d.SerijaKola1, k.Tara1 = d.Tara1, k.StanjeGrupe1 = 'STIGLA',
                         k.OtpravnaID = CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje r WHERE r.JobID = @Keep AND r.Kolona = 'OtpravnaID' AND r.RucnoIzmenjeno = 1) THEN k.OtpravnaID ELSE d.OtpravnaID END,
                         k.Stanica1ID = CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje r WHERE r.JobID = @Keep AND r.Kolona = 'Stanica1ID' AND r.RucnoIzmenjeno = 1) THEN k.Stanica1ID ELSE d.Stanica1ID END,
                         k.PreuzimaOdID = CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje r WHERE r.JobID = @Keep AND r.Kolona = 'PreuzimaOdID' AND r.RucnoIzmenjeno = 1) THEN k.PreuzimaOdID ELSE d.PreuzimaOdID END
            FROM planiranje.tmpJobs k CROSS JOIN planiranje.tmpJobs d WHERE k.ID = @Keep AND d.ID = @Drop;
        ELSE
            UPDATE k SET k.NHM2 = d.NHM2, k.Bruto2 = d.Bruto2, k.BrojKola2 = d.BrojKola2, k.Duzina2 = d.Duzina2, k.Neto2 = d.Neto2, k.RIDBroj2 = d.RIDBroj2, k.OMBroj2 = d.OMBroj2,
                         k.SerijaKola2 = d.SerijaKola2, k.Tara2 = d.Tara2, k.StanjeGrupe2 = 'STIGLA',
                         k.UputnaID = CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje r WHERE r.JobID = @Keep AND r.Kolona = 'UputnaID' AND r.RucnoIzmenjeno = 1) THEN k.UputnaID ELSE d.UputnaID END,
                         k.Stanica3ID = CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje r WHERE r.JobID = @Keep AND r.Kolona = 'Stanica3ID' AND r.RucnoIzmenjeno = 1) THEN k.Stanica3ID ELSE d.Stanica3ID END,
                         k.PredajeOperateruID = CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje r WHERE r.JobID = @Keep AND r.Kolona = 'PredajeOperateruID' AND r.RucnoIzmenjeno = 1) THEN k.PredajeOperateruID ELSE d.PredajeOperateruID END
            FROM planiranje.tmpJobs k CROSS JOIN planiranje.tmpJobs d WHERE k.ID = @Keep AND d.ID = @Drop;
        UPDATE k SET k.PlatilacID = ISNULL(k.PlatilacID, d.PlatilacID), k.BrojPonude = ISNULL(NULLIF(k.BrojPonude, ''), d.BrojPonude), k.Referenca = ISNULL(NULLIF(k.Referenca, ''), d.Referenca),
                     k.KPTovarniList = CASE WHEN k.KPTovarniList = 1 OR d.KPTovarniList = 1 THEN 1 ELSE k.KPTovarniList END,
                     k.ImaGreske = CASE WHEN k.ImaGreske = 1 OR d.ImaGreske = 1 THEN 1 ELSE 0 END, k.VrstaPosla = @Vrsta,
                     k.Napomena = LEFT(ISNULL(k.Napomena + CHAR(13) + CHAR(10), N'') + N'Spojen sa poslom ' + CAST(@Drop AS nvarchar(12)) + N' (grupa ' + CAST(@G AS nvarchar(2)) + N'): ' + @Opis, 4000),
                     k.Izmenio = CASE WHEN k.Izmenio = 'admin' THEN k.Izmenio ELSE @Ko END, k.Izmenjeno = SYSDATETIME()
        FROM planiranje.tmpJobs k CROSS JOIN planiranje.tmpJobs d WHERE k.ID = @Keep AND d.ID = @Drop;
        -- zapisi TL i poreklo kolona grupe prelaze na posao koji ostaje (ručno izmenjena polja posla @Keep ostaju)
        DELETE kp FROM planiranje.tmpJobsPolje kp WHERE kp.JobID = @Keep AND kp.TeretnicaID IS NULL AND ISNULL(kp.RucnoIzmenjeno, 0) = 0
            AND kp.Kolona IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @Drop AND TeretnicaID IS NULL AND (Kolona LIKE '%' + CAST(@G AS varchar(1)) OR Kolona IN ('OtpravnaID','Stanica1ID','PreuzimaOdID','UputnaID','Stanica3ID','PredajeOperateruID')))
            AND (kp.Kolona LIKE '%' + CAST(@G AS varchar(1)) OR (@G = 1 AND kp.Kolona IN ('OtpravnaID','Stanica1ID','PreuzimaOdID')) OR (@G = 2 AND kp.Kolona IN ('UputnaID','Stanica3ID','PredajeOperateruID')));
        UPDATE planiranje.tmpJobsPolje SET JobID = @Keep WHERE JobID = @Drop AND TeretnicaID IS NULL
            AND (Kolona LIKE 'TL:%' OR Kolona LIKE '%' + CAST(@G AS varchar(1)) OR (@G = 1 AND Kolona IN ('OtpravnaID','Stanica1ID','PreuzimaOdID')) OR (@G = 2 AND Kolona IN ('UputnaID','Stanica3ID','PredajeOperateruID')))
            AND Kolona NOT IN (SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @Keep AND TeretnicaID IS NULL);
        UPDATE planiranje.tmpTeretnica SET JobID = @Keep WHERE JobID = @Drop;
        UPDATE planiranje.tmpDokument SET JobID = @Keep WHERE JobID = @Drop;
        UPDATE planiranje.tmpJobsDogadjaj SET JobID = @Keep WHERE JobID = @Drop;
        UPDATE planiranje.tmpJobsIstorija SET JobID = @Keep WHERE JobID = @Drop;
        INSERT planiranje.tmpJobsIstorija (JobID, Razlog, Napomena, Vreme)
        VALUES (@Keep, 'PAR_GRUPA', LEFT(@Ko + N': posao ' + CAST(@Drop AS nvarchar(12)) + N' (grupa ' + CAST(@G AS nvarchar(2)) + N') pripojen poslu ' + CAST(@Keep AS nvarchar(12)) + N' – ' + @Opis + N'; posao ' + CAST(@Drop AS nvarchar(12)) + N' je obrisan', 400), SYSDATETIME());
        DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @Drop;
        DELETE FROM planiranje.tmpJobs WHERE ID = @Drop AND Izvor = 'Agent';
    END
    SET @i = @i + 1;
END

-- v2: 2296 – uputna posla posle pripajanja 166F je uputna odlaska (Portogruaro Caorle 1001); Stanica2 Prigrevica (CIT 7) ostaje
UPDATE planiranje.tmpJobs SET UputnaID = 1001, Izmenjeno = SYSDATETIME() WHERE ID = 2296 AND Izvor = 'Agent' AND Stanica2ID = 276 AND StanjeGrupe2 = 'STIGLA' AND UputnaID <> 1001;
IF @@ROWCOUNT > 0
    INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
    VALUES (2296, 'UputnaID', '276', '1001', 'PAR_GRUPA', @Ko + N': posle pripajanja 166F uputna posla je uputna odlaska (Portogruaro Caorle); Prigrevica (CIT 7) ostaje kao Stanica2', SYSDATETIME());

-- ------------------------------------------------------------------------------------------- POSLE i provera uslova
SELECT 'POSLE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2, BrojKola1, Neto1, Tara1, Bruto1, BrojKola2, Neto2, Tara2, Bruto2,
       PredajePartneruID, PreuzimaOdID, PredajeOperateruID, ImaGreske FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) ORDER BY ID;
SELECT 'teretnice' AS Stanje, t.ID, t.JobID, t.Referenca, (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = t.ID) Stavki
FROM planiranje.tmpTeretnica t WHERE t.ID IN (1580, 1705, 1706, @T55, @T57) ORDER BY t.ID;

DECLARE @Greske TABLE (Uslov nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2299 AND OtpravnaID = 480 AND UputnaID = 1044 AND Stanica1ID = 52 AND Stanica2ID = 328 AND StanjeGrupe2 = 'STIGLA' AND BrojKola2 = 30) INSERT @Greske VALUES (N'2299: otpravna Poggio Rusco, Stanica2 Subotica, uputna San Martino, grupa 2 (141F, 30 kola)');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (2293, 2294, 2297, 2300)) INSERT @Greske VALUES (N'pripojeni poslovi i dalje postoje');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2292 AND StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'STIGLA' AND Stanica2ID = 311) INSERT @Greske VALUES (N'2292: obe grupe, Stanica2 Sombor');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1851 AND BrojKola1 = 27 AND Tara1 = 541.440 AND Bruto1 = 541.440 AND StanjeGrupe2 = 'STIGLA') INSERT @Greske VALUES (N'1851: 27 kola, 541,44, grupa 2');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2296 AND StanjeGrupe2 = 'STIGLA' AND Stanica3ID IS NOT NULL) INSERT @Greske VALUES (N'2296: grupa 2 (166F Portogruaro)');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2157 AND UputnaID = 480 AND PredajePartneruID IS NULL) INSERT @Greske VALUES (N'2157: uputna 480, bez primaoca');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2298 AND BrojKola1 = 30 AND Tara1 = 644.390 AND Bruto1 = 644.390) INSERT @Greske VALUES (N'2298: 30 kola, 644,39');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = 1580) <> 15 OR (SELECT JobID FROM planiranje.tmpTeretnica WHERE ID = 1580) <> 1734 INSERT @Greske VALUES (N'teretnica 1580: 15 kola, posao 1734');
IF (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice IN (@T55, @T57)) <> 30 INSERT @Greske VALUES (N'2298: GG055 + GG057 = 30 stavki');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2290 AND Neto1 = 310.370 AND Tara1 = 0 AND Bruto1 = 310.370) INSERT @Greske VALUES (N'2290: 310,370 / 0 / 310,370');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 1856 AND Neto2 = 53.700 AND Tara2 = 213.175 AND Bruto2 = 266.875) INSERT @Greske VALUES (N'1856: g2 53,700 / 213,175 / 266,875');
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID IN (SELECT ID FROM @Poslovi) AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL)) INSERT @Greske VALUES (N'posao sa NajavaID je menjan');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2296 AND UputnaID = 1001 AND Stanica2ID = 276) INSERT @Greske VALUES (N'2296: uputna Portogruaro (1001), Stanica2 Prigrevica (276)');

IF EXISTS (SELECT 1 FROM @Greske)
BEGIN
    SELECT 'PROVERA PALA – ROLLBACK' AS Ishod, Uslov FROM @Greske;
    ROLLBACK TRANSACTION;
END
ELSE IF @Potvrdi = 1 BEGIN COMMIT TRANSACTION; SELECT 'COMMIT' AS Ishod; END
ELSE BEGIN ROLLBACK TRANSACTION; SELECT 'PROBA – ROLLBACK (provera prošla; za upis @Potvrdi = 1)' AS Ishod; END
