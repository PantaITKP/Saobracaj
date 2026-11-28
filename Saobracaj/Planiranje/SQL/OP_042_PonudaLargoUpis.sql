/* OP_042_PonudaLargoUpis.sql: prekidač za upis ponude u Largo. Idempotentna.
   PONUDA_LARGO_UPIS = 0: dugme „Prenesi u Largo“ pravi samo PROBNI upis (transakcija se poništava, u Largu ostaje nula redova).
   PONUDA_LARGO_UPIS = 1: posle probnog upisa i potvrde korisnika upis se stvarno čuva.
   Prebaciti na 1 TEK posle analize brojača (OP_041_LargoAnaliza.sql) i pisanog odobrenja. */
IF NOT EXISTS (SELECT 1 FROM planiranje.OP_Parametri WHERE Kljuc = N'PONUDA_LARGO_UPIS')
    INSERT planiranje.OP_Parametri (Kljuc, Vrednost, Jedinica, VaziOd, Izvor, Opis)
    VALUES (N'PONUDA_LARGO_UPIS', 0, NULL, '20000101', N'RUCNO', N'Ponude: 1 = dozvoljen stvarni upis u Largo (dbo.Ponudba), 0 = samo probni upis sa poništavanjem');
GO
