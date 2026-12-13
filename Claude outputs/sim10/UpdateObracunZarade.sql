
CREATE procedure [dbo].[UpdateObracunZarade]
   @Kurs numeric(18,2),
   @MesecnoSati numeric(18,2),
   @PoreskaOlaksica numeric(18,2), 
    @Minimalac numeric(18,2)   
             
         
as begin
  set nocount on
         
 --update ObracunZaposleni set Ukupno1 = (Lokomotiva + VanLokomotive + Milsped + Smederevo + Kragujevac + Remont + INO) 
 
 

 
 
 
 

 --update ObracunZaposleni set Ukupno1 = (Lokomotiva + VanLokomotive + Milsped) 
delete from ObracunZaposleni where Ukupno1 = 0 
delete from ObracunZaposleni where Ukupno1 is null
UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.Prevoz = t2.Prevoz
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni;

UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.Osnovna = t2.Minimalna - t2.Regres - t2.TopliObrok
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni;
     
 --Regres    
UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.Regres =t2.Regres 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni;
     
 --TopliObrok   
UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.TopliObrok =t2.TopliObrok
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni;
     
     UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.OsnovnaZarada1 = t2.Minimalna - t2.Regres - t2.TopliObrok
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni;

UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.Ciljna = t2.OSnovna 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni;
 
 
 ------------Izracunata Cena sata -------------- 
       
     update ObracunZaposleni set CenaSata = OsnovnaZarada1 / Isnull(MesecniFondSati ,1)     
     
      Update [ObracunZaposleni]
           set Praznik100Iznos = CenaSata * NaknadaPraznik 
           
       Update [ObracunZaposleni]
           set Praznik110Iznos = CenaSata * Milsped  * 1.1      
 
    
--UPDATE 
 --   ObracunZaposleni
--SET 
--  ObracunZaposleni.CenaSata =  OsnovnaZarada1 / MesecnoSati
     

-- ubacena prosecna cena ne racuna se vise
UPDATE 
     ObracunZaposleni
SET 
     ProsecnoSat =  CenaSata
     
     
     
 UPDATE 
     ObracunZaposleni
SET 
     ProsecnoSat100 =   CenaSata
      
 
--end
     


 ---Iynos rad praznikom    
 UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.IznosPraznik =  (Milsped * CenaSata * 1.1) 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
 
 -- Ovde prvo obracunati cenu sata prekovremeni 
-- Alter table ObracunZaposleni add PoreskaOlaksica numeric(18,2)
-- Alter table  ObracunZaposleni add BrutoZarada numeric(18,2)
-- Alter table  ObracunZaposleni add BrutoCenaSata numeric(18,2)
-- Alter table  ObracunZaposleni add PrekovremeniCenaSata numeric(18,2)
-- Alter table  ObracunZaposleni add PrekovremeniBrutoIznos numeric(18,2)

 UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.PoreskaOlaksica =  @PoreskaOlaksica 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
 ---Bruto Zarada    
 
    
--NetoCenaSAta
  UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.PrekovremeniCenaSata =  t1.CenaSata  * 1.26 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
     
  UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.PrekovremeniBrutoIznos =  (IsNull(Kragujevac,0) * t1.PrekovremeniCenaSata) 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
     
--PrekovremeniBrutoIznos
 
 ---Iznos prekovremeni vraCen u neto   
 UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.IznosPrekovremeno =   IsNull(Kragujevac,0) * t1.PrekovremeniCenaSata 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
     
     
     
declare @IDPOM int
declare @pomPC numeric(18,2)
declare @bol65 numeric(18,2)
declare @pomIZ1 numeric(18,2)
declare @pomIZ2 numeric(18,2)
declare @DatumUlaska DateTime
update ObracunZaposleni set GOSAti=0  where GOSAti is null
update ObracunZaposleni set Bol65Sati=0  where Bol65Sati is null


DECLARE db_cursor5 CURSOR FOR 
Select ObracunZaposleni.ID, isnull(ObracunZaposleni.MesecniFondSati,0),isnull(ObracunZaposleni.Remont,0) FROM ObracunZaposleni

OPEN db_cursor5  
FETCH NEXT FROM db_cursor5 INTO @IDPOM,  @pomPC, @bol65  

WHILE @@FETCH_STATUS = 0  
BEGIN  
set @pomIZ1 = ( select isnull(ObracunZaposleni.CenaSata,0)  * isnull(ObracunZaposleni.Remont,0)  * 0.65 from  ObracunZaposleni where ObracunZaposleni.ID = @IDPOM)
if @bol65 = 0
begin 
set @pomIZ2 = 0
end
if @bol65 > 0
begin 
set @pomIZ2 = @Minimalac / @pomPC * @bol65 
end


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
--update ObracunZaposleni set  ObracunZaposleni.GodinaStaza = ROUND(DATEDIFF(month, @DatumUlaska, @DatumDo)/12,0) + (select top 1 StazRanije from Zarada where Zarada.Zaposleni =  @IDPOM) where  ObracunZaposleni.ID = @IDPOM

FETCH NEXT FROM db_cursor5 INTO @IDPOM,  @pomPC, @bol65 
END

CLOSE db_cursor5  
DEALLOCATE db_cursor5 
     
   ----Iznos bolovanje 65  
 /* UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.IznosBolovanje65 =  (IsNull(Remont,0) * 1 * t1.ProsecnoSat * 0.65) 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
  */   
     
  UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.IznosBolovanje100 =  (IsNull(Smederevo,0) * t1.CenaSata) 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
     
     
--GOdisnji odmor
UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.GoIznos =  (IsNull(GOSati,0) * CenaSata) 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
 --ObracunZaposleni.OsnovnaZarada2 =  OsnovnaZarada1 + t1.TopliObrok + t1.Regres  + (Milsped * CenaSata * 1.1) + (Kragujevac * 1.26 * CenaSata) + (Remont * 1 * CenaSata) + (Smederevo * 0.65 * CenaSata)     
 UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.OsnovnaZarada2 =  OsnovnaZarada1 + t1.TopliObrok + t1.Regres  + Praznik100Iznos +(Praznik110Iznos) + IznosPrekovremeno + (Remont * 1 * CenaSata * 0.65 ) + (Smederevo * CenaSata) 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni;  
  --+ IsNull(t1.Prevoz,0)   
  UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.RedovnoSati =  @MesecnoSati - IsNull(GOSati,0) - IsNull(Smederevo,0) - IsNull(Remont,0) 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
     
UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.RedovnoSatiIznos =  ((@MesecnoSati - IsNull(GOSati,0) - IsNull(Smederevo,0) - IsNull(Remont,0))  * CenaSata) 
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
     
     
     UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.PocetnaZarada =  isnull(t1.Regres,0) + isnull(t1.TopliObrok,0) + isnull(t1.GoIznos,0) + isnull(t1.IznosBolovanje100 ,0) + isnull(t1.IznosBolovanje65 ,0)+ (isnull(t1.RadPoUcinku,0) * cenaSata) + isnull(t1.Milsped * 1.1 * CenaSata,0) + IsNull(t1.Kragujevac * 0.26  * CenaSata,0)  + isnull(Praznik100Iznos,0)
FROM 
     ObracunZaposleni t1 
     INNER JOIN Zarada t2 
     ON t1.ID = t2.Zaposleni; 
     
    -- *REGRES+TOPLI OBROK+GO+BOLOVANJE65%+BOLOVANJE 100%+PRAZNIK 110%+IZNOS PO UČINKU+PREKOVREMENO (sati*1,26*cena sata)+PREVOZ    
     

UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.Osnovna = OsnovnaZarada2
FROM 
     ObracunZaposleni
     

UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.Osnovna = PocetnaZarada
FROM 
     ObracunZaposleni
     
UPDATE 
     ObracunZaposleni
SET 
     ObracunZaposleni.UkupnoDIN =ObracunZaposleni.UkupnoDIN + 7104
FROM 
     ObracunZaposleni

declare @ukupnoRsd numeric(18,2)
declare @osnovnapom numeric(18,2)
declare @IDZaposlenog int
Update ObracunZaposleni set UkupnoDIN = Ukupno1 * @Kurs + 7104

DECLARE db_cursor CURSOR FOR 
Select ObracunZaposleni.ID, ObracunZaposleni.UkupnoDIN,ObracunZaposleni.Osnovna from ObracunZaposleni 
inner join Zarada on ObracunZaposleni.ID = Zarada.Zaposleni  where Zarada.Fiksna = 0  

OPEN db_cursor  
FETCH NEXT FROM db_cursor INTO @IDZaposlenog,@ukupnoRsd, @osnovnapom

WHILE @@FETCH_STATUS = 0  
BEGIN  

if (@osnovnapom>=@ukupnoRsd)
begin
update ObracunZaposleni set UkupnoDIN = @osnovnapom where ObracunZaposleni.ID = @IDZaposlenog
end

 --select * from ObracunZaposleni


FETCH NEXT FROM db_cursor INTO @IDZaposlenog,@ukupnoRsd, @osnovnapom
END

CLOSE db_cursor  
DEALLOCATE db_cursor 


     
update ObracunZaposleni set IznosPraznik = 0 where IznosPraznik is null
update ObracunZaposleni set IznosPrekovremeno =0 where IznosPrekovremeno is null
update ObracunZaposleni set IznosBolovanje65=0  where IznosBolovanje65 is null
update ObracunZaposleni set IznosBolovanje100 =0 where IznosBolovanje100 is null

update ObracunZaposleni set Regres=0  where Regres is null
update ObracunZaposleni set TopliObrok=0  where TopliObrok is null
update ObracunZaposleni set GOSAti=0  where GOSAti is null
update ObracunZaposleni set GOiznos =0 where GOiznos is null


--Update ObracunZaposleni set UkupnoDIN = Ukupno1 * @Kurs + 7104
Update ObracunZaposleni set  MinusPutni = UkupnoDIN -  PutniNalozi
Update ObracunZaposleni set MinusPutniOsnovna  = UkupnoDIN -  PutniNalozi - Osnovna

 --update ObracunZaposleni set ObracunZaposleni.Osnovna = (Select Osnovna from OsnovnaZarada where OsnovnaZarada.Id = ObracunZaposleni.ID)
end


