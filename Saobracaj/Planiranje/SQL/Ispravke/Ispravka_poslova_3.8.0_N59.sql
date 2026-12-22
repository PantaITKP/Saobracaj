-- Ispravka_poslova_3.8.0_N59.sql – CimProvera 3.8.0 (PROMPT_v3.8.0 B6 N59, R-L645): odlazak 297F od 21.12. izdvaja se iz posla 3209 (dolazak 279E 01.12.)
-- u nov posao. Razlog: 11.12. je otišao 4836 (297F istog šatla Zrenjanin fabrika – Poggio Rusco) bez spiska kola – dokaz mogućeg međuobrta
-- (1.1.1, hronologija #11; odluka 20.12.: nejasno = dva posla + INTERNO). 313F (8862) i 288E (8053) nemaju zajednička kola – par se ne pravi.
-- Obrazac: Razdvajanje_OBRAZAC_3.3.6.sql + kolone dodate posle 3.3.6 (ETA2, UtovarnoMesto2ID/Tekst, PreuzimaOdID2); NapomenaKorisnika2 – STOP.
-- Pokreće se POSLE postavljanja 3.8.0 (stari kod bi noćnom proverom ponovo spojio). @Potvrdi = 0 (proba, ROLLBACK), pa 1 (COMMIT).
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ARITHABORT ON; SET ANSI_WARNINGS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET CONCAT_NULL_YIELDS_NULL ON;
-- PARAMETRI ------------------------------------------------------------------------------------------------------------------
DECLARE @Potvrdi bit = 0;
DECLARE @Stari int = 3209;
DECLARE @RefNovi nvarchar(50) = N'297F';
DECLARE @Razlog nvarchar(300) = N'N59 – 11.12. je otišao 4836 (297F istog šatla) bez spiska kola između dolaska 01.12. i odlaska 21.12. (dokaz mogućeg međuobrta, R-L645)';
DECLARE @Bkp sysname = N'380_N59';
DECLARE @UidDolaska TABLE (UID int); INSERT @UidDolaska VALUES (1771);
-- KRAJ PARAMETARA ------------------------------------------------------------------------------------------------------------
DECLARE @Ko nvarchar(50) = LEFT(N'Ispravka 3.8.0 N59 (' + CAST(@Stari AS nvarchar(10)) + N')', 50);

IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Stari AND Izvor = 'Agent')
BEGIN SELECT 'STOP: posao ne postoji ili nije agentov' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Stari AND (NajavaID1 IS NOT NULL OR NajavaID2 IS NOT NULL OR NapomenaKorisnika2 IS NOT NULL OR PripojenPoslu IS NOT NULL))
BEGIN SELECT 'STOP: posao ima NajavaID, napomenu korisnika grupe 2 ili je pripojen – ne dira se' AS Greska; RETURN; END
IF EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje WHERE JobID = @Stari AND RucnoIzmenjeno = 1)
BEGIN SELECT 'STOP: posao ima rucno menjana polja' AS Greska, Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @Stari AND RucnoIzmenjeno = 1; RETURN; END
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Stari AND StanjeGrupe2 = 'STIGLA' AND Referenca = N'279E')
BEGIN SELECT 'STOP: posao nema grupu 2 ili nije 279E' AS Greska; RETURN; END

-- rezervna kopija (pre transakcije)
DECLARE @s nvarchar(max);
SET @s = N'IF OBJECT_ID(''planiranje.bkp_' + @Bkp + N'_tmpJobs'') IS NULL SELECT * INTO planiranje.bkp_' + @Bkp + N'_tmpJobs FROM planiranje.tmpJobs WHERE ID = ' + CAST(@Stari AS nvarchar(10)) + N';
IF OBJECT_ID(''planiranje.bkp_' + @Bkp + N'_tmpJobsPolje'') IS NULL SELECT * INTO planiranje.bkp_' + @Bkp + N'_tmpJobsPolje FROM planiranje.tmpJobsPolje WHERE JobID = ' + CAST(@Stari AS nvarchar(10)) + N';
IF OBJECT_ID(''planiranje.bkp_' + @Bkp + N'_tmpDokument'') IS NULL SELECT * INTO planiranje.bkp_' + @Bkp + N'_tmpDokument FROM planiranje.tmpDokument WHERE JobID = ' + CAST(@Stari AS nvarchar(10)) + N';
IF OBJECT_ID(''planiranje.bkp_' + @Bkp + N'_tmpJobsDogadjaj'') IS NULL SELECT * INTO planiranje.bkp_' + @Bkp + N'_tmpJobsDogadjaj FROM planiranje.tmpJobsDogadjaj WHERE JobID = ' + CAST(@Stari AS nvarchar(10)) + N';
IF OBJECT_ID(''planiranje.bkp_' + @Bkp + N'_tmpTeretnica'') IS NULL SELECT * INTO planiranje.bkp_' + @Bkp + N'_tmpTeretnica FROM planiranje.tmpTeretnica WHERE JobID = ' + CAST(@Stari AS nvarchar(10)) + N';';
EXEC (@s);

-- snimak pre
SELECT * INTO #Pre FROM planiranje.tmpJobs WHERE ID = @Stari;
SELECT ID INTO #DokOdl FROM planiranje.tmpDokument WHERE JobID = @Stari AND Izvor = 'Agent' AND UID NOT IN (SELECT UID FROM @UidDolaska);
SELECT ID INTO #TerOdl FROM planiranje.tmpTeretnica WHERE JobID = @Stari AND Grupa = 2;

BEGIN TRANSACTION;
SELECT 'PRE' AS Stanje, ID, VrstaPosla, Referenca, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2,
       BrojKola1, BrojKola2, Neto2, Tara2, Bruto2, NHM2, PrimalacID2, PlatilacID FROM planiranje.tmpJobs WHERE ID = @Stari;

DECLARE @Novi int;
INSERT planiranje.tmpJobs (VrstaPosla, StanjeGrupe1, StanjeGrupe2, OtpravnaID, UputnaID, Stanica2ID, Stanica3ID,
       NHM2, Bruto2, BrojKola2, Duzina2, Neto2, Tara2, RIDBroj2, OMBroj2, SerijaKola2, PosiljalacID2, PrimalacID2,
       ETA2, UtovarnoMesto2ID, UtovarnoMesto2Tekst, PreuzimaOdID2,
       PlatilacID, BrojPonude, PredajeOperateruID, KljucPosiljke, Referenca, ImaGreske, KPTovarniList, Napomena, Kreirao, Verzija, Izmenio, Izvor)
SELECT N'NEPOTPUN', N'CEKA', StanjeGrupe2, Stanica2ID, UputnaID, Stanica2ID, Stanica3ID,
       NHM2, Bruto2, BrojKola2, Duzina2, Neto2, Tara2, RIDBroj2, OMBroj2, SerijaKola2, PosiljalacID2, PrimalacID2,
       ETA2, UtovarnoMesto2ID, UtovarnoMesto2Tekst, PreuzimaOdID2,
       PlatilacID, BrojPonude, PredajeOperateruID,
       LEFT(N'ref:' + @RefNovi + N'|' + ISNULL(CAST(Stanica2ID AS nvarchar(10)), N'') + N'|' + ISNULL(CAST(UputnaID AS nvarchar(10)), N'') + N'|20261221', 200),   -- datum odlaska: ključ 4836 (297F 11.12.) je „ref:297F|143|480“
       @RefNovi, ImaGreske, KPTovarniList,
       LEFT(N'Izdvojeno iz posla ' + CAST(@Stari AS nvarchar(10)) + N' (3.8.0 N59): ' + @Razlog, 4000), 'CimProvera', 1, @Ko, 'Agent'
FROM planiranje.tmpJobs WHERE ID = @Stari;
SET @Novi = SCOPE_IDENTITY();

UPDATE planiranje.tmpDokument SET JobID = @Novi, Grupa = 2 WHERE ID IN (SELECT ID FROM #DokOdl);
UPDATE planiranje.tmpJobsDogadjaj SET JobID = @Novi WHERE JobID = @Stari AND DokumentID IN (SELECT ID FROM #DokOdl);
UPDATE planiranje.tmpTeretnica SET JobID = @Novi WHERE ID IN (SELECT ID FROM #TerOdl);
UPDATE planiranje.tmpJobsPolje SET JobID = @Novi WHERE JobID = @Stari AND RucnoIzmenjeno = 0
   AND (Kolona IN ('NHM2','Bruto2','BrojKola2','Duzina2','Neto2','RIDBroj2','OMBroj2','SerijaKola2','Tara2','PosiljalacID2','PrimalacID2',
                   'Stanica3ID','PredajeOperateruID','StanjeGrupe2','ETA2','UtovarnoMesto2ID','UtovarnoMesto2Tekst','PreuzimaOdID2')
        OR TeretnicaID IN (SELECT ID FROM #TerOdl) OR Kolona LIKE N'TL:ref:%' + @RefNovi + N'|%');   -- zapis lista „TL:ref:NO297F|143|480“
UPDATE planiranje.tmpJobs SET UputnaID = Stanica2ID, Stanica3ID = NULL,
       NHM2 = NULL, Bruto2 = NULL, BrojKola2 = NULL, Duzina2 = NULL, Neto2 = NULL, Tara2 = NULL, RIDBroj2 = NULL, OMBroj2 = NULL,
       SerijaKola2 = NULL, PosiljalacID2 = NULL, PrimalacID2 = NULL, PredajeOperateruID = NULL,
       ETA2 = NULL, UtovarnoMesto2ID = NULL, UtovarnoMesto2Tekst = NULL, PreuzimaOdID2 = NULL,
       StanjeGrupe2 = N'CEKA', VrstaPosla = N'NEPOTPUN',
       Napomena = LEFT(ISNULL(Napomena + CHAR(13) + CHAR(10), N'') + N'Odlazak ' + @RefNovi + N' izdvojen u posao ' + CAST(@Novi AS nvarchar(10)) + N' (3.8.0 N59): ' + @Razlog, 4000),
       Izmenio = @Ko, Izmenjeno = SYSDATETIME()
WHERE ID = @Stari AND Izvor = 'Agent';
INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Vreme)
SELECT @Stari, 'UputnaID', CAST(p.UputnaID AS nvarchar(20)), CAST(p.Stanica2ID AS nvarchar(20)), 'PAR_GRUPA',
       LEFT(@Ko + N': odlazak ' + @RefNovi + N' izdvojen u posao ' + CAST(@Novi AS nvarchar(10)) + N' – ' + @Razlog, 4000), SYSDATETIME() FROM #Pre p
UNION ALL
SELECT @Novi, NULL, NULL, @RefNovi, 'NOVI_POSAO', LEFT(@Ko + N': izdvojen iz posla ' + CAST(@Stari AS nvarchar(10)) + N' – ' + @Razlog, 4000), SYSDATETIME();

SELECT 'POSLE' AS Stanje, ID, VrstaPosla, Referenca, OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID, StanjeGrupe1, StanjeGrupe2,
       BrojKola1, BrojKola2, Neto2, Tara2, Bruto2, NHM2, PrimalacID2, PlatilacID FROM planiranje.tmpJobs WHERE ID IN (@Stari, @Novi);
SELECT 'DOKUMENTI' AS Stanje, ID, UID, JobID, TipDokumenta, LEFT(ImeFajla, 50) AS Fajl FROM planiranje.tmpDokument WHERE JobID IN (@Stari, @Novi) AND Izvor = 'Agent';
SELECT 'TERETNICE' AS Stanje, ID, JobID, Grupa FROM planiranje.tmpTeretnica WHERE JobID IN (@Stari, @Novi);

DECLARE @Greske TABLE (Uslov nvarchar(200));
IF EXISTS (SELECT 1 FROM planiranje.tmpJobs WHERE ID = @Stari AND (NHM2 IS NOT NULL OR Bruto2 IS NOT NULL OR BrojKola2 IS NOT NULL OR Duzina2 IS NOT NULL
           OR Neto2 IS NOT NULL OR Tara2 IS NOT NULL OR RIDBroj2 IS NOT NULL OR OMBroj2 IS NOT NULL OR SerijaKola2 IS NOT NULL OR PosiljalacID2 IS NOT NULL
           OR PrimalacID2 IS NOT NULL OR Stanica3ID IS NOT NULL OR ETA2 IS NOT NULL OR StanjeGrupe2 <> 'CEKA'))
    INSERT @Greske VALUES (N'stari: polja grupe 2 nisu prazna');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = @Stari AND Grupa = 2) INSERT @Greske VALUES (N'stari: ima teretnicu grupe 2');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = @Stari AND Grupa = 1) INSERT @Greske VALUES (N'stari: nema teretnicu grupe 1');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs j JOIN #Pre p ON 1 = 1 WHERE j.ID = @Stari AND ISNULL(j.BrojKola1, -1) = ISNULL(p.BrojKola1, -1)
               AND j.StanjeGrupe1 = p.StanjeGrupe1 AND ISNULL(j.Stanica1ID, -1) = ISNULL(p.Stanica1ID, -1) AND j.UputnaID = p.Stanica2ID)
    INSERT @Greske VALUES (N'stari: grupa 1 promenjena');
IF NOT EXISTS (SELECT 1 FROM planiranje.tmpJobs n JOIN #Pre p ON 1 = 1 WHERE n.ID = @Novi
       AND ISNULL(n.NHM2, -1) = ISNULL(p.NHM2, -1) AND ISNULL(n.Bruto2, -1) = ISNULL(p.Bruto2, -1) AND ISNULL(n.BrojKola2, -1) = ISNULL(p.BrojKola2, -1)
       AND ISNULL(n.Duzina2, -1) = ISNULL(p.Duzina2, -1) AND ISNULL(n.Neto2, -1) = ISNULL(p.Neto2, -1) AND ISNULL(n.Tara2, -1) = ISNULL(p.Tara2, -1)
       AND ISNULL(n.PosiljalacID2, -1) = ISNULL(p.PosiljalacID2, -1) AND ISNULL(n.PrimalacID2, -1) = ISNULL(p.PrimalacID2, -1)
       AND ISNULL(n.Stanica3ID, -1) = ISNULL(p.Stanica3ID, -1) AND ISNULL(n.PlatilacID, -1) = ISNULL(p.PlatilacID, -1)
       AND n.UputnaID = p.UputnaID AND n.OtpravnaID = p.Stanica2ID AND n.Stanica2ID = p.Stanica2ID AND n.StanjeGrupe2 = p.StanjeGrupe2)
    INSERT @Greske VALUES (N'nov: vrednosti grupe 2 nisu iste kao na starom pre');
IF EXISTS (SELECT 1 FROM #DokOdl d JOIN planiranje.tmpDokument t ON t.ID = d.ID WHERE ISNULL(t.JobID, -1) <> @Novi) INSERT @Greske VALUES (N'nov: dokumenti odlaska nisu na novom');
IF NOT EXISTS (SELECT 1 FROM #DokOdl) INSERT @Greske VALUES (N'nema dokumenata odlaska');
IF EXISTS (SELECT 1 FROM #TerOdl d JOIN planiranje.tmpTeretnica t ON t.ID = d.ID WHERE t.JobID <> @Novi) INSERT @Greske VALUES (N'nov: teretnica grupe 2 nije na novom');
IF EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice JOIN planiranje.tmpDokument d ON d.ID = s.DokumentID
           WHERE t.JobID = @Novi AND ISNULL(d.JobID, -1) <> @Novi) INSERT @Greske VALUES (N'nov: stavka teretnice pokazuje na dokument drugog posla');
IF EXISTS (SELECT 1 FROM @Greske) BEGIN SELECT 'PROVERA PALA – ROLLBACK' AS Ishod, Uslov FROM @Greske; ROLLBACK TRANSACTION; END
ELSE IF @Potvrdi = 1 BEGIN COMMIT TRANSACTION; SELECT 'COMMIT' AS Ishod, @Stari AS Stari, @Novi AS Novi; END
ELSE BEGIN ROLLBACK TRANSACTION; SELECT 'PROBA – ROLLBACK (provera prošla)' AS Ishod; END
