CREATE procedure [dbo].[SelectObracunMMVUkupno1]
 @DatumOd DateTime,
 @DatumDo DateTIme

as begin
  set nocount on

update ObracunZaposleni set Lokomotiva = 0 where Lokomotiva is null 
update ObracunZaposleni set VanLokomotive = 0 where VanLokomotive is null 
update ObracunZaposleni set Milsped = 0 where Milsped is null
update ObracunZaposleni set Smederevo = 0 where Smederevo is null
update ObracunZaposleni set Kragujevac = 0 where Kragujevac is null
update ObracunZaposleni set Remont = 0 where Remont is null 
update ObracunZaposleni set INO = 0 where INO is null 



DECLARE @IDZaposlenog int -- database name 
DECLARE @Ukupno decimal(18,2) -- path for backup files
declare @ImeZaposlenog nvarchar(50) 

DECLARE db_cursor CURSOR FOR 
SELECT DeSifra 
FROM Delavci


OPEN db_cursor  
FETCH NEXT FROM db_cursor INTO @IDZaposlenog 

WHILE @@FETCH_STATUS = 0  
BEGIN  
set @ImeZaposlenog = (Select (Rtrim(DeIme) + ' ' + Rtrim(DePriimek)) from Delavci where DeSifra = @IDZaposlenog)
      SET @Ukupno  = (SELECT   Sum(t1.ukupno2)  from 
      (select "ukupno2" = 
      CASE   
         WHEN VrstaAktivnosti.ObracunPoSatu =  1 THEN VrstaAktivnosti.cena * (AktivnostiStavke.Koeficijent / 100)  * AktivnostiStavke.Sati
         ELSE VrstaAktivnosti.FisnaCena + (BrojVagona * VrstaAktivnosti.Cena * (AktivnostiStavke.Koeficijent / 100))
      END  
		from Aktivnosti
		inner join Delavci on Aktivnosti.Zaposleni = Delavci.DeSifra 
	
		inner join AktivnostiStavke on Aktivnosti.ID = AktivnostiStavke.IDNadredjena
		inner join VrstaAktivnosti 		On VrstaAktivnostiID = VrstaAktivnosti.ID
		where Aktivnosti.Zaposleni = @IDZaposlenog and VremeOd>=@DatumOd and VremeOd<=@DatumDo )  as t1)
          
        Update ObracunZaposleni
        Set 
        Ukupno1 = @Ukupno
        where
        ID = @IDZaposlenog
           
      FETCH NEXT FROM db_cursor INTO @IDZaposlenog 
END

CLOSE db_cursor 
DEALLOCATE db_cursor 

		
end
