-- Ispravka 3.3.14.1 (nalaz 16.12. 09:40): 6 stavki teretnice agenta 6193 (posao 6311, Izvor Agent) pokazuje na probni dokument 40173 (Izvor Provera, zlatni skup 16.12. 00:17,
-- isti fajl „CIT 23 Koper-Zemun train EMU 04 05.xlsx“ kao pravi dokument 40100, UID 3735). Brisanje probnih redova (--proveri-folder) zato pada na FK_tmpTeretnicaStavke_Dokument.
-- Menja SAMO planiranje.tmpTeretnicaStavke.DokumentID 40173 → 40100 za stavke sa Izvor = 'Agent' (kola i mase se ne diraju). Rezervna kopija planiranje.bkp_33141_tmpTeretnicaStavke.
-- Uzrok (Agent teretnica preuzela stavke probne teretnice 6198 u 00:20, BrojKola1 6311: 6 → 7) – registar R-L497, 3.3.15.
DECLARE @Potvrdi bit = 0;
SET NOCOUNT ON; SET XACT_ABORT ON;
IF OBJECT_ID('planiranje.bkp_33141_tmpTeretnicaStavke') IS NULL
    SELECT s.* INTO planiranje.bkp_33141_tmpTeretnicaStavke FROM planiranje.tmpTeretnicaStavke s WHERE s.Izvor = 'Agent' AND s.DokumentID = 40173;
SELECT N'PRE' Stanje, ID, BrojTeretnice, RB, BrojKola, DokumentID, Izvor FROM planiranje.tmpTeretnicaStavke WHERE Izvor = 'Agent' AND DokumentID = 40173;
BEGIN TRANSACTION;
UPDATE planiranje.tmpTeretnicaStavke SET DokumentID = 40100 WHERE Izvor = 'Agent' AND DokumentID = 40173 AND BrojTeretnice = 6193
  AND EXISTS (SELECT 1 FROM planiranje.tmpDokument d WHERE d.ID = 40100 AND d.Izvor = 'Agent' AND d.ImeFajla = N'CIT 23 Koper-Zemun train EMU 04 05.xlsx');
DECLARE @n int = @@ROWCOUNT;
DECLARE @ostalo int = (SELECT COUNT(*) FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpDokument d ON d.ID = s.DokumentID WHERE s.Izvor = 'Agent' AND d.Izvor <> 'Agent');
SELECT N'POSLE' Stanje, @n Promenjeno, @ostalo AgentNaProbni;
IF @n <> 6 OR @ostalo <> 0 BEGIN ROLLBACK; RAISERROR('Provera pala – ROLLBACK.', 16, 1); RETURN; END;
IF @Potvrdi = 1 BEGIN COMMIT; SELECT N'COMMIT' Ishod; END ELSE BEGIN ROLLBACK; SELECT N'PROBA – ROLLBACK (provera prošla)' Ishod; END
