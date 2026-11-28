-- OP_924 – planiranje.tmpJobs: Tara1 i Tara2 dozvoljavaju NULL (CimProvera 3.2.1, odluka korisnika 24.11.2026: nepoznata masa je NULL, nikad 0)
-- Menja samo tmp tabelu agenta. Postojeće vrednosti ostaju; podrazumevana vrednost 0 se uklanja (nov red bez tare = NULL).
-- planiranje.OP_Jobs se ne menja (nema kolone Tara).
-- Pokretanje:  sqlcmd -S <server> -d Perftech_Beograd -f 65001 -i OP_924_tmp_Tara_NULL.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

DECLARE @df sysname, @sql nvarchar(400);

SELECT @df = dc.name FROM sys.default_constraints dc JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
WHERE dc.parent_object_id = OBJECT_ID(N'planiranje.tmpJobs') AND c.name = N'Tara1';
IF @df IS NOT NULL BEGIN SET @sql = N'ALTER TABLE planiranje.tmpJobs DROP CONSTRAINT ' + QUOTENAME(@df); EXEC (@sql); END
SET @df = NULL;
SELECT @df = dc.name FROM sys.default_constraints dc JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
WHERE dc.parent_object_id = OBJECT_ID(N'planiranje.tmpJobs') AND c.name = N'Tara2';
IF @df IS NOT NULL BEGIN SET @sql = N'ALTER TABLE planiranje.tmpJobs DROP CONSTRAINT ' + QUOTENAME(@df); EXEC (@sql); END

DECLARE @tip1 nvarchar(60), @tip2 nvarchar(60);
SELECT @tip1 = t.name + N'(' + CAST(c.precision AS nvarchar(5)) + N',' + CAST(c.scale AS nvarchar(5)) + N')' FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
WHERE c.object_id = OBJECT_ID(N'planiranje.tmpJobs') AND c.name = N'Tara1';
SELECT @tip2 = t.name + N'(' + CAST(c.precision AS nvarchar(5)) + N',' + CAST(c.scale AS nvarchar(5)) + N')' FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
WHERE c.object_id = OBJECT_ID(N'planiranje.tmpJobs') AND c.name = N'Tara2';
SET @sql = N'ALTER TABLE planiranje.tmpJobs ALTER COLUMN Tara1 ' + @tip1 + N' NULL'; EXEC (@sql);
SET @sql = N'ALTER TABLE planiranje.tmpJobs ALTER COLUMN Tara2 ' + @tip2 + N' NULL'; EXEC (@sql);

COMMIT TRANSACTION;

SELECT c.name, CAST(c.is_nullable AS int) AS is_nullable FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'planiranje.tmpJobs') AND c.name IN (N'Tara1', N'Tara2');
