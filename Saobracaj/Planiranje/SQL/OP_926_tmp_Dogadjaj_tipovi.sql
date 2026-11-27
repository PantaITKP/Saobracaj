-- =============================================================================================
-- OP_926 – CimProvera 3.2.5: novi tipovi događaja iz teksta maila (PROMPT_v3.2.5 tačke A1 i A2)
-- Menja SAMO ograničenje CK_tmpJobsDogadjaj_Tip na planiranje.tmpJobsDogadjaj – lista tipova se samo PROŠIRUJE (podaci se ne diraju).
-- Može više puta. Kompatibilno unazad: program 3.2.4 i dalje upisuje sve svoje tipove.
--   KOLA_ISKLJUCENA  kola odbijena / isključiti iz voza (broj kola u Vrednost, npr. „33877929332-7“) – UID 1131 FORTRACK
--   POZICIJA         trenutna stanica voza iz KP obrasca „Status najave“ (MestoID/MestoTekst; relacija u Vrednost) – UID 1139
--   BROJ_AVIZE       broj avize („Aviso: 45695/14“ → „45695/14“) – posebna vrednost, nije broj voza; služi za vezivanje (odluka 27.11.)
-- Bez ovog skripta agent 3.2.5 ne pada: KOLA_ISKLJUCENA upisuje kao OTKACENA_KOLA („isključiti: <broj kola>“), POZICIJA kao OSTALO_VAZNO („pozicija: …“),
-- BROJ_AVIZE kao OSTALO_VAZNO („aviza: 45695/14“) – vezivanje po avizi radi u oba oblika.
-- SQL Server 2008 R2, compat 80 (filtrirani indeksi → ARITHABORT ON pre izmene).
-- =============================================================================================
SET NOCOUNT ON;
SET ARITHABORT ON;
SET ANSI_WARNINGS ON;
SET QUOTED_IDENTIFIER ON;
GO
IF OBJECT_ID(N'planiranje.tmpJobsDogadjaj', N'U') IS NULL
BEGIN
    RAISERROR('planiranje.tmpJobsDogadjaj ne postoji (OP_918 nije izvršen) – OP_926 se preskače.', 10, 1);
    RETURN;
END
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsDogadjaj_Tip' AND (definition NOT LIKE N'%KOLA[_]ISKLJUCENA%' OR definition NOT LIKE N'%POZICIJA%' OR definition NOT LIKE N'%BROJ[_]AVIZE%'))
    ALTER TABLE planiranje.tmpJobsDogadjaj DROP CONSTRAINT CK_tmpJobsDogadjaj_Tip;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_tmpJobsDogadjaj_Tip')
    ALTER TABLE planiranje.tmpJobsDogadjaj ADD CONSTRAINT CK_tmpJobsDogadjaj_Tip
        CHECK (Tip IN ('ETA','ETD','DOLAZAK','POLAZAK','KASNJENJE','OTKACENA_KOLA','KOLA_ISKLJUCENA','BROJ_KOLA','ID_NAJAVE','BROJ_VOZA','BROJ_AVIZE','MRN','POZICIJA','OSTALO_VAZNO'));
GO
SELECT name, definition FROM sys.check_constraints WHERE name = N'CK_tmpJobsDogadjaj_Tip';
