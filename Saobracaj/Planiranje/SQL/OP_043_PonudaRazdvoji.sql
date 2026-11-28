/* OP_043_PonudaRazdvoji.sql: pravilo cene od 28.11.2026 (korisnik). Idempotentna, nivo kompatibilnosti 80.
   - Jedan pravac prazno: 1/2 cene za 1600 t (masa iz parametra PONUDA_MASA_PRAZNO_T), a ne za unetu tonažu.
   - Dva pravca puno-prazno ili prazno-puno uz čekiranje „Razdvoji“: svaka masa daje dve stavke,
     pravac koji je pun 2/3 (PONUDA_KOEF_RAZDVOJENO_PUNO), prazan 1/3 (PONUDA_KOEF_RAZDVOJENO_PRAZNO); zbir je 1/1.
   - OP_PonudaStavka.RazdvojeniPravac: 1 ili 2 kod razdvojene stavke, NULL inače. */

IF COL_LENGTH(N'planiranje.OP_PonudaStavka', N'RazdvojeniPravac') IS NULL
    ALTER TABLE planiranje.OP_PonudaStavka ADD RazdvojeniPravac tinyint NULL;
GO
IF OBJECT_ID(N'planiranje.CK_OP_PonudaStavka_Razdvojeni', N'C') IS NULL
    ALTER TABLE planiranje.OP_PonudaStavka ADD CONSTRAINT CK_OP_PonudaStavka_Razdvojeni CHECK (RazdvojeniPravac IS NULL OR RazdvojeniPravac IN (1, 2));
GO

IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_MASA_PRAZNO_T')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_MASA_PRAZNO_T', 1600, N't', '20000101', N'RUCNO', N'Ponude: prazno u jednom pravcu se računa po ceni za ovu masu (1/2 cene za 1600 t)');
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOEF_RAZDVOJENO_PUNO')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_KOEF_RAZDVOJENO_PUNO', 0.6667, NULL, '20000101', N'RUCNO', N'Ponude: razdvojeno puno-prazno, deo za pun pravac (2/3)');
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_KOEF_RAZDVOJENO_PRAZNO')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_KOEF_RAZDVOJENO_PRAZNO', 0.3333, NULL, '20000101', N'RUCNO', N'Ponude: razdvojeno puno-prazno, deo za prazan pravac (1/3)');
GO

SELECT N'Parametri cene (OP_043)' AS Provera, Kljuc, Vrednost, VaziOd
FROM planiranje.OP_Parametri WHERE Kljuc IN (N'PONUDA_MASA_PRAZNO_T', N'PONUDA_KOEF_RAZDVOJENO_PUNO', N'PONUDA_KOEF_RAZDVOJENO_PRAZNO', N'PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC')
ORDER BY Kljuc;
GO
