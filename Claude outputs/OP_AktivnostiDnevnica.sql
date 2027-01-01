-- Pamti kvacice "Pravo dnevnice" i "Pregledac" po smeni (frmEvidencijaRada).
-- Samo dodaje tabelu; moze da se pokrene vise puta.
USE Perftech_Beograd;
GO
IF OBJECT_ID('dbo.AktivnostiDnevnica', 'U') IS NULL
    CREATE TABLE dbo.AktivnostiDnevnica
    (
        IDAktivnosti  int NOT NULL CONSTRAINT PK_AktivnostiDnevnica PRIMARY KEY,
        PravoDnevnice bit NOT NULL,
        Pregledac     bit NOT NULL
    );
GO
