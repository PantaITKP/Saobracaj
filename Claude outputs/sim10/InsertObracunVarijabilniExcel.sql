CREATE procedure [dbo].[InsertObracunVarijabilniExcel]

 @DatumOd DateTime,
 @DatumDo DateTIme,
 @FondSati numeric(18,2),
 @Minimalac numeric(18,2)


as begin
  set nocount on


DECLARE @IDZaposlenog int -- database name 
DECLARE @Ukupno decimal(18,2) -- path for backup files
declare @ImeZaposlenog nvarchar(50) 
declare @CenaSata numeric(18,2)

declare @Godisnji numeric(18,2)
declare @GodisnjiIZ numeric(18,2)

declare @Bolovanje100 numeric(18,2)
declare @Bolovanje65 numeric(18,2)

declare @Bolovanje100IZ numeric(18,2)
declare @Bolovanje65IZ numeric(18,2)

declare @Prekovremeni numeric(18,2)


declare @PrekovremeniIZ numeric(18,2)




declare @RedovnoSati numeric(18,2)
declare @RedovnoSatiUcinak numeric(18,2)
declare @RedovnoSatiIZ numeric(18,2)

update ObracunZaposleni set BrutoCSata = CenaSata
update ObracunZaposleni set MesecniFondSati= @FondSati

declare @prosecnoSat numeric(18,2)
declare @prosecnosat100 numeric(18,2)

DECLARE db_cursor1 CURSOR FOR 
SELECT ID, CenaSata, ProsecnoSat, ProsecnoSat100
FROM ObracunZaposleni


OPEN db_cursor1  
FETCH NEXT FROM db_cursor1 INTO @IDZaposlenog, @CenaSata,@prosecnoSat,@prosecnosat100

WHILE @@FETCH_STATUS = 0  
BEGIN  
set @ImeZaposlenog = (Select (Rtrim(DeIme) + ' ' + Rtrim(DePriimek)) from Delavci where DeSifra = @IDZaposlenog)
     set @ImeZaposlenog = (Select (Rtrim(DeIme) + ' ' + Rtrim(DePriimek)) from Delavci where DeSifra = @IDZaposlenog)
  
  
   set @Prekovremeni = (Select Cast((isnull(Sum(Ukupno),0) ) as integer) as UK from PrekovremeniRad where ZaposleniID = @IDZaposlenog and DatumOd>= @DatumOd and DatumDo<= @DatumDo and RadPraznikom = 0)
   
--IzvukaoPrekovremeneSate   
if @Prekovremeni is null
   begin 
  set @Prekovremeni = 0
   end
  -- IzvukaoGodisnjeOdmore 
set @Godisnji = (select Sum(Ukupno) from Dopust
inner join DopustStavke on Dopust.DoStZapisa = DopustStavke.IDNadredjena
Where VremeOd>= @DatumOd and VremeDo<= @DatumDo  and Dopust.DoSifDe = @IDZaposlenog)

if @Godisnji is null
   begin 
  set @Godisnji = 0
   end
   
   set @GodisnjiIZ = @Godisnji * @CenaSata
  
set @Bolovanje100 = (Select Cast((isnull(Sum(Ukupno),0) ) as integer) as UK from Bolovanje where ZaposleniID = @IDZaposlenog and DatumOd>= @DatumOd and DatumDo<= @DatumDo and TipBolovanja = '100')

if @Bolovanje100 is null
   begin 
  set @Bolovanje100 = 0
   end



 set @Bolovanje100IZ =  @Bolovanje100 * @CenaSata
  
   set @Bolovanje65 = (Select Cast((isnull(Sum(Ukupno),0) ) as integer) as UK from Bolovanje where ZaposleniID = @IDZaposlenog and DatumOd>= @DatumOd and DatumDo<= @DatumDo and TipBolovanja = '65')
   
   if @Bolovanje65 is null
   begin 
  set @Bolovanje65 = 0
   end
   
   
 
   
   
   
  
      
		--set @Bruto = (@Osnovna - (@PoreskoOslobodjenje * 0.1)) / 0.701
		--set @BrutoCena = @Bruto / @FondSati
		--set @koef = @Bruto / @BrutoCena
	
 
 

 



     
     set @RedovnoSati = @FondSati - @Godisnji - @Bolovanje100 - @Bolovanje65 
     set @RedovnoSatiUcinak = @FondSati + @Prekovremeni
     set @RedovnoSatiIZ = @RedovnoSati * @CenaSata
     
     update ObracunZaposleni set 
PrekovremeneoSati = @Prekovremeni,
RedovanRadSati = @RedovnoSati,
UcinakSati = @RedovnoSatiUcinak,
 RedovanRadIZ = @RedovnoSatiIZ,
GodOSati = @Godisnji,
GodIZNOS = @GodisnjiIZ ,
BOL100Sati = Smederevo,
 BOL100IZNOS = @Bolovanje100IZ,
BOL65Sati = Remont,
BOL65IZNOS  = @Bolovanje65IZ
where ID = @IDZaposlenog

       

      FETCH NEXT FROM db_cursor1 INTO @IDZaposlenog, @CenaSata,@prosecnoSat,@prosecnosat100
END

CLOSE db_cursor1  
DEALLOCATE db_cursor1 

  declare @IDPOM int
declare @pomPC numeric(18,2)
declare @bol65 numeric(18,2)
declare @pomIZ1 numeric(18,2)
declare @pomIZ2 numeric(18,2)
declare @DatumUlaska DateTime
DECLARE db_cursor5 CURSOR FOR 
Select ObracunZaposleni.ID, isnull(ObracunZaposleni.MesecniFondSati,0),isnull(ObracunZaposleni.Remont,0) FROM ObracunZaposleni

OPEN db_cursor5  
FETCH NEXT FROM db_cursor5 INTO @IDPOM,  @pomPC, @bol65  

WHILE @@FETCH_STATUS = 0  
BEGIN  
set @pomIZ1 = ( select IsNull(ObracunZaposleni.CenaSata,0)  * isnull(ObracunZaposleni.Remont,0) * 0.65 from  ObracunZaposleni where ObracunZaposleni.ID = @IDPOM)
set @pomIZ2 = @Minimalac / @pomPC * @bol65 

if (@pomIZ1 >= @pomIZ2)
begin
update ObracunZaposleni set  ObracunZaposleni.Bol65Iznos = @pomIZ1 where  ObracunZaposleni.ID = @IDPOM
end

if (@pomIZ1 < @pomIZ2)
begin
update ObracunZaposleni set  ObracunZaposleni.Bol65Iznos = @pomIZ2 where  ObracunZaposleni.ID = @IDPOM
end


set @DatumUlaska = (select IsNull(DeDatVStopa, GetDate()) from Delavci where DeSifra = @IDPOM)
 --select * from ObracunZaposleni
update ObracunZaposleni set  ObracunZaposleni.GodinaStaza = ROUND(DATEDIFF(month, @DatumUlaska, @DatumDo)/12,0) + (select top 1 StazRanije from Zarada where Zarada.Zaposleni =  @IDPOM) where  ObracunZaposleni.ID = @IDPOM

FETCH NEXT FROM db_cursor5 INTO @IDPOM,  @pomPC, @bol65 
END

CLOSE db_cursor5  
DEALLOCATE db_cursor5 




		
end		


