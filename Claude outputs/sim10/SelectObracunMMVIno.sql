CREATE procedure [dbo].[SelectObracunMMVIno]
 @DatumOd DateTime,
 @DatumDo DateTIme

as begin
  set nocount on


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
         WHEN VrstaAktivnosti.ObracunPoSatu =  1 THEN VrstaAktivnosti.cena * AktivnostiStavke.Sati
         ELSE VrstaAktivnosti.FisnaCena + (BrojVagona * VrstaAktivnosti.Cena)
      END  
		from Aktivnosti
		inner join Delavci on Aktivnosti.Zaposleni = Delavci.DeSifra 
		--inner join EvidencijaCenaRadnik on EvidencijaCenaRadnik.Zaposleni = Aktivnosti.Zaposleni
		inner join AktivnostiStavke on Aktivnosti.ID = AktivnostiStavke.IDNadredjena
		inner join VrstaAktivnosti 		On VrstaAktivnostiID = VrstaAktivnosti.ID
		where VrstaAktivnosti.CG = 1 and Aktivnosti.Zaposleni = @IDZaposlenog and VremeOd>=@DatumOd and VremeOd<=@DatumDo )  as t1)
          
        Update ObracunZaposleni
        Set 
        [INO] = @Ukupno
        where
        ID = @IDZaposlenog
           
      FETCH NEXT FROM db_cursor INTO @IDZaposlenog 
END

CLOSE db_cursor 
DEALLOCATE db_cursor 

		
end
