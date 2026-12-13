CREATE procedure [dbo].[SelectPutniNalozi]

 @DatumOd DateTime,
 @DatumDo DateTIme


as begin
  set nocount on


DECLARE @IDZaposlenog int -- database name 
DECLARE @IznosPN decimal(18,4) -- path for backup files
declare @BrojPN decimal(18,4) 

DECLARE db_cursor CURSOR FOR 
Select PnDelavec, Sum(PNZnesOrg) as IznosPN, COUNT(*) as BrojPN   from PotNal 
where PnDatOdh>=@DatumOd and PnDatOdh<=@DatumDo and PNZnesOrg = 3471
group by PnDelavec



OPEN db_cursor  
FETCH NEXT FROM db_cursor INTO @IDZaposlenog, @IznosPN, @BrojPN 

WHILE @@FETCH_STATUS = 0  
BEGIN  
 
  Update ObracunZaposleni
        Set 
        PutniNalozi = @IznosPN,
        PutniNaloziBroj = @BrojPN
        where
        ID = @IDZaposlenog

      FETCH NEXT FROM db_cursor INTO @IDZaposlenog, @IznosPN, @BrojPN 
END

CLOSE db_cursor  
DEALLOCATE db_cursor 

		
end		

