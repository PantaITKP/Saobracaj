# 004: Stavka ponude na JOBS-u iz ponuda (ERP)

Datum: 31.12.2026. Zahtev korisnika.

## Šta treba

Polje „Stavka ponude“ na `frmOPJobs` puni se stavkama svih ponuda čiji je `PonPart` = platilac posla. Na poslu se pamti `PonPPonZap`.

- Zaglavlje: `dbo.Ponudba` (u bazi se zove **Ponudba**, ne Ponuda). Stavke: `dbo.PonudbaPostav`. Veza: `PonStPon = PonPStPon`.
- `PonPPonZap` je jedinstven (ima unique indeks).
- `dbo` tabele se samo čitaju.

## 1. Skripta (pušta je korisnik)

`Planiranje\SQL\OP_089_JobsStavkaPonude.sql`: dodati `planiranje.OP_Jobs.PonPPonZap int NULL`, tako da skripta može da se pusti više puta. Bez stranog ključa na `dbo`. Dok skripta nije puštena, ekran mora da radi (polje prazno).

## 2. Upit (proveren na bazi, SQL 2008 R2, compat 80)

`@pl` = platilac, `@zap` = već sačuvana vrednost na poslu (ili NULL).

```sql
SELECT s.PonPPonZap, s.PonPStPon, RTRIM(s.PonPNaziv) AS PonPNaziv, s.PonPEM, s.PonPKol, s.PonPEM2, s.PonPKol2
FROM dbo.PonudbaPostav s
JOIN (SELECT MAX(x.PonPPonZap) AS Zap
      FROM dbo.PonudbaPostav x
      JOIN dbo.Ponudba p ON p.PonStPon = x.PonPStPon
      WHERE p.PonPart = @pl
      GROUP BY x.PonPNaziv, x.PonPEM, x.PonPKol, x.PonPEM2, x.PonPKol2) g ON g.Zap = s.PonPPonZap
UNION
SELECT s.PonPPonZap, s.PonPStPon, RTRIM(s.PonPNaziv), s.PonPEM, s.PonPKol, s.PonPEM2, s.PonPKol2
FROM dbo.PonudbaPostav s
WHERE s.PonPPonZap = @zap
ORDER BY PonPPonZap DESC
```

- Od istih stavki (naziv, EM, količina, EM2, količina 2) ostaje samo najnovija.
- Drugi deo upita čuva već izabranu stavku i kad se kasnije pojavi novija ista.

## 3. Ekran

- Lista se puni kad se izabere ili učita platilac. Bez platioca je prazna. Promena platioca briše izbor.
- Tekst u listi: `naziv | količina EM | količina2 EM2 | ponuda PonPStPon`. Pretraga kucanjem kao sada.
- Učitavanje i čuvanje: `JobsRepo.Jedan` / `Sacuvaj`, novo polje u `JobOP`.
- Izbor stavke ne popunjava druga polja (stanice, NHM, bruto), jer stavka iz ERP-a nema te podatke odvojeno.

## 4. Stara veza sa ekranom „Ponude“

Polje sada koristi `PonudaStavkaID` (`planiranje.OP_PonudaStavka`, tabela `OP_PonudaJob`).

- Vezu ne brisati. Pri čuvanju posla postojeći `PonudaStavkaID` mora da ostane isti (`VeziPonudu` ga briše ako stigne prazan).
- „Napravi Job“ sa ekrana Ponude (`frmOPJobs(ponudaStavkaId)`) i dalje radi i popunjava polja, samo se stara stavka više ne bira iz liste.

## Gotovo kada

- Za platioca sa ponudama vidi se lista, najnovije gore, bez duplikata.
- Posle čuvanja i ponovnog otvaranja ista stavka je izabrana.
- U bazi je upisan `PonPPonZap`.
- Posao koji ima staru vezu i posle čuvanja je ima.
