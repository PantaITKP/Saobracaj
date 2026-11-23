/* =====================================================================
   OP_921_tmp_Prava_v31.sql
   CimProvera 3.1 (DOPUNA_v3.1_OP_Stanice): nalog agenta čita stanice iz planiranje.OP_Stanice (samo čitanje).
   - Daje SAMO pravo čitanja planiranje.OP_Stanice nalogu svc_cimprovera. Ništa drugo se ne menja.
   - Pokreće korisnik (sysadmin), posle OP_913 i OP_920, na bazi Perftech_Beograd:
       sqlcmd -S 192.168.1.6\SQLEXPRESS2008K -d Perftech_Beograd -f 65001 -i OP_921_tmp_Prava_v31.sql
   - Bez ovog prava agent 3.1 ne može da prevede stanice: OtpravnaID / UputnaID / Stanica1–3 ostaju NULL, uz grešku u logu.
   ===================================================================== */
SET NOCOUNT ON;
GO
IF DATABASE_PRINCIPAL_ID(N'svc_cimprovera') IS NULL
BEGIN
    RAISERROR(N'Korisnik baze svc_cimprovera ne postoji – prvo OP_913_tmp_Prava.sql. Ništa nije urađeno.', 16, 1);
    SET NOEXEC ON;
END
GO
GRANT SELECT ON planiranje.OP_Stanice TO [svc_cimprovera];
GO
SELECT pr.name AS korisnik, pe.permission_name AS pravo, OBJECT_SCHEMA_NAME(pe.major_id) + '.' + OBJECT_NAME(pe.major_id) AS objekat
FROM sys.database_permissions pe JOIN sys.database_principals pr ON pr.principal_id = pe.grantee_principal_id
WHERE pr.name = N'svc_cimprovera' AND pe.major_id = OBJECT_ID(N'planiranje.OP_Stanice');
GO
SET NOEXEC OFF;
GO
