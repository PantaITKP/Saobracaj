-- Provera_Posiljalac_Primalac_3.3.1.sql – CimProvera 3.3.1 (PROMPT_v3.3.1 tačka D2): SAMO ČITANJE (SELECT).
-- Koliko poslova agenta (Izvor = 'Agent') ima prazne kolone PosiljalacID1/2 i PrimalacID1/2 (OP_928), po grupi koja je stigla.
-- Stari poslovi nemaju tekst r1/r4 u zapisu TL – kolone se popunjavaju kada stigne sledeći dokument (ili ručno u formi tmpJobs).
SET NOCOUNT ON;
IF COL_LENGTH('planiranje.tmpJobs', 'PosiljalacID1') IS NULL
BEGIN
    SELECT 'Kolone iz OP_928 ne postoje – pokrenuti OP_928_tmp_Posiljalac_Primalac.sql' AS Napomena;
    RETURN;
END
EXEC sp_executesql N'
SELECT ''grupa 1 (dolazak / tranzit / domaći)'' AS Grupa,
       COUNT(*) AS Poslova,
       SUM(CASE WHEN PosiljalacID1 IS NULL THEN 1 ELSE 0 END) AS BezPosiljaoca,
       SUM(CASE WHEN PrimalacID1 IS NULL THEN 1 ELSE 0 END) AS BezPrimaoca,
       SUM(CASE WHEN PosiljalacID1 IS NULL AND PrimalacID1 IS NULL THEN 1 ELSE 0 END) AS BezOba
FROM planiranje.tmpJobs WHERE Izvor = ''Agent'' AND StanjeGrupe1 = ''STIGLA''
UNION ALL
SELECT ''grupa 2 (odlazak)'', COUNT(*),
       SUM(CASE WHEN PosiljalacID2 IS NULL THEN 1 ELSE 0 END),
       SUM(CASE WHEN PrimalacID2 IS NULL THEN 1 ELSE 0 END),
       SUM(CASE WHEN PosiljalacID2 IS NULL AND PrimalacID2 IS NULL THEN 1 ELSE 0 END)
FROM planiranje.tmpJobs WHERE Izvor = ''Agent'' AND StanjeGrupe2 = ''STIGLA'';

-- poslovi bez najave sa praznim pošiljaocem ili primaocem grupe koja je stigla (najnoviji prvi)
SELECT TOP 200 ID, VrstaPosla, StanjeGrupe1, StanjeGrupe2, PosiljalacID1, PrimalacID1, PosiljalacID2, PrimalacID2, Kreirano, Izmenjeno
FROM planiranje.tmpJobs
WHERE Izvor = ''Agent'' AND NajavaID1 IS NULL AND NajavaID2 IS NULL
  AND ((StanjeGrupe1 = ''STIGLA'' AND (PosiljalacID1 IS NULL OR PrimalacID1 IS NULL))
    OR (StanjeGrupe2 = ''STIGLA'' AND (PosiljalacID2 IS NULL OR PrimalacID2 IS NULL)))
ORDER BY ID DESC;';
