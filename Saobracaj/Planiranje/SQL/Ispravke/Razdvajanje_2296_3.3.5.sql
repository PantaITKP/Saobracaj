-- Razdvajanje_2296_3.3.5.sql – CimProvera 3.3.5 (PROMPT_v3.3.5 H4) – SAMO PRIPREMLJENO, NE POKREĆE SE BEZ POTVRDE KORISNIKA.
-- Posao 2296 = dolazak 144E (CUV Poggio Rusco → Prigrevica, 29 praznih kola, UID 1624) + odlazak 166F (CIM Prigrevica → Portogruaro Caorle, UID 1628),
-- spojeni SQL-om 3.3.0 (30.11. 19:51, „Spojen sa poslom 2297“) po Agroglobe i ručnoj Stanici2 Prigrevica.
-- Po odluci korisnika 2.12. (B12): r15 CIM-a 166F glasi „Maršrutni voz br. 166 … Vlak br. 218 / 27 vagona“ – natovaren 166F je nastao od praznog voza 218,
-- a ne od 144E (29 kola). Broj voza X presuđuje → 166F ne pripada poslu 2296.
-- Skripta: odlazak 166F se izdvaja u nov posao (NEPOTPUN, samo grupa 2); 2296 ostaje sa grupom 1 (144E) i ručnom uputnom = Stanica2 Prigrevica (276),
-- kako ju je korisnik upisao 30.11. u 13:30 (posle spajanja ju je pravilo 3.3.1 zamenilo uputnom odlaska 1001 – to se vraća).
-- Ako postoji posao dolaska 218E (ista Stanica2 Prigrevica), novi posao 166F se ručno pripaja njemu na formi (skripta to ne radi).
-- Ručno menjana polja (Stanica2ID, UputnaID) se ne menjaju osim vraćanja UputnaID na korisnikovu vrednost 276. Rezervna kopija planiranje.bkp_335b_*.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
GO
DECLARE @Potvrdi bit = 0;   -- 0 = proba (ROLLBACK), 1 = COMMIT – SAMO POSLE POTVRDE KORISNIKA
DECLARE @Ko nvarchar(50) = N'Ispravka 3.3.5 (2296)';

IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2296 AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL OR Izvor <> 'Agent'))
BEGIN SELECT 'STOP: 2296 ima NajavaID ili nije agentov' AS Greska; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2296 AND Referenca = N'144E' AND UputnaID = 1001 AND Stanica2ID = 276 AND StanjeGrupe2 = 'STIGLA')
BEGIN SELECT 'STOP: 2296 nije u očekivanom stanju (144E + 166F, uputna 1001)' AS Greska; SELECT * FROM planiranje.tmpJobs WHERE ID = 2296; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = 2296 AND RucnoIzmenjeno = 1 AND Kolona NOT IN ('Stanica2ID', 'UputnaID'))
BEGIN SELECT 'STOP: 2296 ima i druga ručno menjana polja' AS Greska, Kolona FROM planiranje.tmpJobsPolje WHERE JobID = 2296 AND RucnoIzmenjeno = 1; RETURN; END

IF OBJECT_ID('planiranje.bkp_335b_tmpJobs') IS NULL SELECT * INTO planiranje.bkp_335b_tmpJobs FROM planiranje.tmpJobs WHERE ID = 2296;
IF OBJECT_ID('planiranje.bkp_335b_tmpJobsPolje') IS NULL SELECT * INTO planiranje.bkp_335b_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = 2296;
IF OBJECT_ID('planiranje.bkp_335b_tmpDokument') IS NULL SELECT * INTO planiranje.bkp_335b_tmpDokument FROM planiranje.tmpDokument WHERE JobID = 2296;
IF OBJECT_ID('planiranje.bkp_335b_tmpJobsDogadjaj') IS NULL SELECT * INTO planiranje.bkp_335b_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE JobID = 2296;

BEGIN TRANSACTION;
SELECT 'PRE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2, BrojKola1, Tara1, NHM2, PredajeOperateruID, Referenca FROM planiranje.tmpJobs WHERE ID = 2296;

DECLARE @N166 int;
INSERT planiranje.tmpJobs (VrstaPosla, StanjeGrupe1, StanjeGrupe2, OtpravnaID, UputnaID, Stanica2ID, Stanica3ID, NHM2, PlatilacID, PredajeOperateruID, KljucPosiljke, Referenca, ImaGreske, KPTovarniList, Napomena, Kreirao, Verzija, Izmenio)
VALUES (N'NEPOTPUN', N'CEKA', N'STIGLA', 276, 1001, 276, 52, 14022, 1857, 1647, N'ref:166F|276|1001', N'166F', 0, 0,
        N'Izdvojeno iz posla 2296 (3.3.5 H4): r15 „Vlak br. 218 / 27 vagona“ – 166F je nastao od praznog voza 218, ne od 144E.', 'CimProvera', 1, @Ko);
SET @N166 = SCOPE_IDENTITY();
UPDATE planiranje.tmpDokument SET JobID = @N166 WHERE JobID = 2296 AND Izvor = 'Agent' AND UID = 1628;
UPDATE planiranje.tmpJobsDogadjaj SET JobID = @N166 WHERE JobID = 2296 AND DokumentID IN (SELECT ID FROM planiranje.tmpDokument WHERE Izvor = 'Agent' AND UID = 1628);
UPDATE planiranje.tmpJobsPolje SET JobID = @N166 WHERE JobID = 2296 AND TeretnicaID IS NULL AND RucnoIzmenjeno = 0
   AND (Kolona IN ('NHM2','Bruto2','BrojKola2','Duzina2','Neto2','RIDBroj2','OMBroj2','SerijaKola2','Tara2','Stanica3ID','PredajeOperateruID','StanjeGrupe2') OR Kolona = 'TL:ref:166F|276|1001');
UPDATE planiranje.tmpJobs SET UputnaID = 276, Stanica3ID = NULL, NHM2 = NULL, PredajeOperateruID = NULL, StanjeGrupe2 = N'CEKA', VrstaPosla = N'NEPOTPUN',
       Napomena = LEFT(ISNULL(Napomena + CHAR(13) + CHAR(10), N'') + N'Odlazak 166F izdvojen u posao ' + CAST(@N166 AS nvarchar(10)) + N' (3.3.5 H4, r15 „Vlak br. 218“).', 4000),
       Izmenio = @Ko, Izmenjeno = SYSDATETIME()
WHERE ID = 2296 AND Izvor = 'Agent';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme) VALUES
    (2296, 'UputnaID', N'1001', N'276', 'PAR_GRUPA', @Ko + N': odlazak 166F izdvojen – uputna vraćena na ručnu vrednost korisnika (Prigrevica = Stanica2, 30.11. 13:30)', SYSDATETIME()),
    (@N166, NULL, NULL, N'166F', 'NOVI_POSAO', @Ko + N': izdvojen iz posla 2296 – r15 „Vlak br. 218 / 27 vagona“ (broj voza presuđuje, B12)', SYSDATETIME());

SELECT 'POSLE' AS Stanje, ID, VrstaPosla, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2, BrojKola1, Tara1, NHM2, PredajeOperateruID, Referenca FROM planiranje.tmpJobs WHERE ID IN (2296, @N166);
DECLARE @Greske TABLE (Uslov nvarchar(200));
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = 2296 AND UputnaID = 276 AND StanjeGrupe1 = 'STIGLA' AND StanjeGrupe2 = 'CEKA' AND BrojKola1 = 29) INSERT @Greske VALUES (N'2296: samo grupa 1 (144E)');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @N166 AND Referenca = N'166F' AND StanjeGrupe2 = 'STIGLA' AND OtpravnaID = 276 AND UputnaID = 1001) INSERT @Greske VALUES (N'166F: nov posao, grupa 2');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpDokument WHERE JobID = @N166 AND UID = 1628) INSERT @Greske VALUES (N'166F: dokument UID 1628');
IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT 'PROVERA PALA – ROLLBACK' AS Ishod, Uslov FROM @Greske; ROLLBACK TRANSACTION; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT TRANSACTION; SELECT 'COMMIT' AS Ishod; END
ELSE BEGIN ROLLBACK TRANSACTION; SELECT 'PROBA – ROLLBACK (provera prošla; za upis @Potvrdi = 1 – samo posle potvrde korisnika)' AS Ishod; END
