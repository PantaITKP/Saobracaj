# Provera: Ponude kupcima

Rezultati provere po fazama iz `SPECIFIKACIJA_PONUDE.md` (odeljak 10). Faza 1 je proverena na lokalnoj bazi `Planiranje_Proba`, a faze 2 i 3 na `Planiranje_RadnaKopija` (kopija planiranja sa radne baze), obe na `.\SQLEXPRESS2008R2`. Obe baze su pre testa sačuvane (`BACKUP COPY_ONLY`), a posle vraćene. Cenovnik je `cenovnik Branko 2027.xlsx`.

## Faza 1 (22.11.2026)

### Skripte

`OP_034_Ponude.sql` i `OP_035_FormePonude.sql` puštene su po dva puta. Drugi prolaz ne dodaje ništa:

| Prolaz | Tabela ponuda i cenovnika | Parametara `PONUDA_*` | Formi | Prava |
|---|---|---|---|---|
| 1 | 6 | 2 | 2 | 2 (koliko i `frmOPPosao`) |
| 2 | 6 | 2 | 2 | 2 |

Broj skripti je pomeren za jedan, jer je `OP_033_SerijePogon.sql` već zauzet: šema je `OP_034`, a prava `OP_035`.

### Uvoz cenovnika

Uvoz je urađen dva puta (isti fajl, važi od 01.01.2027). Drugi uvoz je zamenio stavke, a nije ih dodao:

| Uvoz | Jeftina roba 2027 | RID roba 2027 |
|---|---|---|
| 1 | 396 stavki, 0 rupa | 396 stavki, 23 rupe |
| 2 | 396 stavki, 0 rupa | 396 stavki, 23 rupe |

Spisak rupa, odstupanja i ispravki je u `PROVERA_UVOZ_CENOVNIKA.md`. Ukratko:

- **Ispravka pojasa:** u oba lista (i u listovima 2026) red 55 je „540-550“ umesto „541-550“, pa se preklapa sa „531-540“. Uvoz ga upisuje kao 541–550 i prijavljuje. Svaki drugi prekid pojasa zaustavlja uvoz.
- **Kolona 2026 u listu RID:** blok 1200 t ima dve kolone „2026“ (B i C), a „10%“ (E) je računat iz C. Uvoz zato uzima najbližu kolonu „2026“ levo od kolone „10%“.
- **Odstupanja:** nijedna ćelija ne odstupa od 2026 × 1,10. Provera rasta je našla dve ćelije koje su manje od cene za manju masu u istom pojasu:
  - RID, 161–170 km, 2400 t: 11.016,50 (2026: 10.015), a 2200 t u istom pojasu je 11.819,20 (ćelija iz specifikacije);
  - Jeftina, 161–170 km, 1600 t: 9.605,20 (2026: 8.732), a 1200 t u istom pojasu je 9.618,69.

### Probni slučajevi (odeljak 5.5)

Cenovnik `Jeftina roba 2027`, jedan pravac, puno (koeficijent 1). Svih 11 slučajeva daje očekivano.

| km | Masa (t) | Očekivano | Dobijeno | Pojas |
|---|---|---|---|---|
| 275 | 2000 | 14.933 | 14.933 | 271–280 |
| 275 | 1800 | 14.254 | 14.254 | 271–280 |
| 275 | 2200 | 15.611 | 15.611 | 271–280 |
| 275 | 2400 | 16.061 | 16.061 | 271–280 |
| 275 | 2100 | 15.272 | 15.272 | 271–280 |
| 275 | 1700 | 13.914 | 13.914 | 271–280 |
| 275 | 1000 | 13.178 | 13.178 | 271–280 |
| 275 | 2500 | proporcionalni nastavak 2200–2400 t (od 30.11.2026; ranije greška „iznad 2400 t“) | 15.611 + 450 × 300/200 = 16.286, uz upozorenje | 271–280 |
| 271 | 2000 | isti pojas kao 275 | 14.933 | 271–280 |
| 280,2 | 2000 | pojas 281–290 | 15.253 | 281–290 |
| 701 | 2000 | greška „nema pojasa“ | „Nema pojasa za 701 km (cenovnik ide do 700 km).“ | — |

Primer objašnjenja cene (2100 t): „Jeftina roba 2027 (važi od 01.01.2027); 275,0 km → pojas 271–280; 2100 t između 2000 t (14.932,61) i 2200 t (15.611,37) = 15.271,99; × 1 (jedan pravac, puno); = 15.272 EUR“.

### Koeficijenti

| Slučaj | Parametar | Cena za 275 km, 2000 t |
|---|---|---|
| Jedan pravac, prazno | `PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC` = 0,5 | 7.466 |
| Dva pravca, puno-prazno | `PONUDA_KOEF_PUNO_PRAZNO` nije upisan | 14.933 uz upozorenje „Koeficijent nije definisan“ |
| Dva pravca, puno-puno | `PONUDA_KOEF_PUNO_PUNO` nije upisan | 14.933 uz upozorenje „Koeficijent nije definisan“ |

**Dopuna 26.11.2026 (odluka korisnika, parametri u `OP_037`), proba na `Planiranje_Proba`, 277 km (DIUM), 2000 t, `Jeftina roba 2027` (14.932,61):**

| Slučaj | Parametar | Cena | Objašnjenje u oblačiću |
|---|---|---|---|
| Jedan pravac, puno | `PONUDA_KOEF_PUNO_JEDAN_PRAVAC` = 0,6667 | 9.955 | „× 2/3 (jedan pravac, puno)“ |
| Jedan pravac, prazno | `PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC` = 0,5 | 7.466 | „× 0,5“ |
| Dva pravca, puno-prazno | `PONUDA_KOEF_PUNO_PRAZNO` = 1 | 14.933 (kao ponude 9467 i 9480) | „× 1“ |
| Dva pravca, puno-puno | `PONUDA_KOEF_PUNO_PUNO` = 1,3333 | 19.910 | „× 4/3“ |
| Dva pravca, prazno-prazno | nije dogovoren | 14.933 uz upozorenje | |

Isti koeficijent dobijaju i ekran Ponude i kalkulator na ekranu Cenovnik (oba čitaju parametar preko `CenovnikObracun.KljucKoeficijenta`). Trećine se računaju tačno (0,6667 bi dalo 9.956).

### Km po mreži (Proba, kopija mreže radne baze)

| Relacija | Km |
|---|---|
| Subotica gr. – Radinac | 258,9 (jedan pravac) |
| Subotica gr. – Radinac – Subotica gr. | 258,9 + 258,9 (dva pravca) |
| Beograd ranžirna B – Novi Sad | 83,9 |

**Za pitanje 5.3:** po registru pruga Subotica gr. – Radinac je 258,9 km, tj. pojas 251–260 (14.291 EUR za 2000 t). Ponude 9467 i 9480 imaju 14.933 EUR, a to je pojas 271–280. Razlika je 12–21 km, pa je moguće da su te ponude računate po drugoj kilometraži (npr. tarifnoj), a ne samo bez koeficijenta.

### Ostalo

- Grep iz pravila 3.4 nad kodom `Planiranje/` nalazi samo dozvoljeni red u `OsobljeRepo` (uloge u `dbo.Delavci`).
- Forma Cenovnik je otvorena kroz test sa korisnikom koji ima pravo: tabovi Uvoz, Pregled, Istorija i Kalkulator rade nad probnom bazom.
- Meni: grupa „Ponude“ (dugmad Ponude i Cenovnik) dodaje se posle grupe Planiranje; u pokrenutom glavnom meniju nije proverena, jer glavni meni čita radnu bazu.

## Faza 2 (22.11.2026)

### Probne Largo tabele

`Planiranje_RadnaKopija` nema Largo tabele, pa su za probu napravljene sa samo onim kolonama koje pogledi čitaju:

- `dbo.MaticniPodatki`: artikli 1845 „SUBOTICA GR-RADINAC-SUBOTICA GR“, 1401 „SUBOTICA GR-BRASINA GR-SUBOTICA GR“, 1641 „MANEVRISANJE“, 2964 „RCH VUCA“;
- `dbo.Ponudba` / `dbo.PonudbaPostav`: ponude 9467 i 9480 (Subotica gr. – Radinac – Subotica gr., 2000 t, 14.933 EUR) i manevrisanje;
- `dbo.Partnerji` (dva probna kupca), `dbo.NHM` (33 reda iz stare lokalne kopije), `dbo.TipSaobPrevoza`, i prave stanice (`dbo.stanice`, 498 redova iz stare lokalne kopije).

`OP_034` i `OP_035` su puštene dva puta; drugi prolaz ne dodaje ništa. Pogled `OP_vPonudaLargo` iz napomene „NHM: 2710 19 41 dizel“ daje NHM 27101941.

### Prihvatanje

| Uslov | Rezultat |
|---|---|
| Predponuda sa tri mase upisuje jednu ponudu i tri stavke | Subotica gr. – Radinac – Subotica gr., puno-prazno, 1800, 2000 i 2100 t: ponuda P-0001 sa tri stavke. Km 251,8 + 251,8 (mreža radne kopije), cene 13.642, 14.291 i 14.616 EUR, uz upozorenje da koeficijent nije definisan. Artikal 1845 je nađen po relaciji, a status je SPREMNA. |
| „Primeni cenu“ radi | Slične ponude (km 236–267, relacija iz predponude) nalaze naše tri stavke i Largo ponude 9467 i 9480. „Uporedi“ za 9467 daje +4,5 % (+642 EUR). „Primeni cenu“ upisuje 14.933 EUR kao ručnu cenu stavke 2000 t, sa razlogom „po ponudi 9467 (Largo)“; događaj RUCNA_CENA. |
| Bez prava se forma ne otvara | Korisnik bez prava dobija poruku „Nemate prava za pristup ovoj formi“, a `Pravo` je `false`. |
| Stavka bez artikla daje CEKA_ARTIKAL | Beograd ranžirna B – Novi Sad, 1500 t (5.713 EUR) nema artikal: ponuda P-0002 je CEKA_ARTIKAL. „Obavesti komercijalistu“ upisuje događaj KOMERCIJALISTA_OBAVESTEN. |

Ostalo:

- Usluga (manevrisanje, artikal 1641 ručno, 350 EUR) se čuva kao posebna stavka; događaji RUCNA_CENA i ARTIKAL_DODELJEN.
- Otkazana ponuda (P-0002) ima status OTKAZANA i događaj PONUDA_OTKAZANA.
- Filter NHM iz predponude (992200) isključuje Largo ponude sa drugim NHM-om. Kad se NHM obriše, iste ponude se nalaze.
- Mapa: dok se stranica mape učitava, `KontrolaMape` baca `InvalidCastException` pri crtanju rute. Forma Ponude to hvata, a ruta se iscrtava kad se stranica učita. Sama kontrola nije menjana.

## Faza 3 (22.11.2026)

| Uslov | Rezultat |
|---|---|
| Job se čuva sa vezom i događajem | „Napravi Job iz stavke“ (P-0001, 2000 t) otvara JOBS sa platiocem, stanicama 1–3 iz `dbo.stanice` (328, 284, 328), NHM-om i brutom 2000 t u pravcu 1; prazan pravac 2 ostaje bez robe. Čuvanje upisuje `OP_PonudaJob`, red „PONUDA“ u LOG-u („Vezan za stavku ponude P-0001 / 2“) i događaj JOB_VEZAN u istoj transakciji, i pravi taskove za oba pravca. |
| Upozorenje o masi | Bruto 2100 t na stavci od 2000 t daje upozorenje „Bruto je veći od mase u stavci ponude“, koje ne zabranjuje čuvanje. |
| Drugi Job na istu stavku | Dozvoljen (do odluke korisnika); lista stavki prikazuje broj Job-ova. |

Ostalo:

- Uklanjanje stavke sa Job-a briše vezu i upisuje „Uklonjena veza sa stavkom ponude P-0001 / 2“ u LOG.
- Brisanje Job-a briše i njegovu vezu (`ON DELETE CASCADE`, provereno u transakciji koja je vraćena). Job sa taskovima se ne briše, kao i do sada.
- JOBS radi i na bazi bez `OP_034`: polje „Stavka ponude“ je tada prazno, a veza se ne upisuje.

## Dopuna: Slične ponude (22.11.2026, na zahtev korisnika)

Izmene posle prve probe na radnoj bazi, gde Largo ponude nisu bile u rezultatu:

- **Partneri:** lista sa čekiranjem, sa „Svi partneri“ i brojem stavki uz svakog partnera, i pretragom po nazivu. Na listi su partneri koji imaju ponude, naše ili iz Larga.
- **Uslovi po izboru:** „Traži po daljini“, „Traži po NHM“ i „Traži po relaciji“. Upisana vrednost uključuje svoj uslov, a čekiranje se može i ručno skinuti, uz zadržan tekst.
- **NHM:** poredi se po zajedničkom početku (2810 nalazi 28100000 i obrnuto). Iz napomene Largo stavke čita se i zapis bez dvotačke („NHM 2810 00 00“, „nhm:2810“, „NHM-28100000“).
- **Largo pogled:** pravi se i kad su `dbo.Ponudba`, `dbo.PonudbaPostav` ili `dbo.Partnerji` pogled ili sinonim, a ne samo tabela. Ranije bi pogled tada ostao prazan.
- **Statusna linija:** pokazuje koliko je nađeno (naših i iz Larga) i koliko Largo stavki pogled uopšte vidi, pa se odmah vidi da li Largo ponude stižu do programa.

Provera na `Planiranje_RadnaKopija` (probne Largo tabele, `dbo.Ponudba` kao pogled, 7 Largo stavki, posle vraćeno iz rezervne kopije):

| Uslov | Rezultat |
|---|---|
| Bez uslova | 7 Largo stavki; „U Largu je ukupno 7 stavki ponuda, od toga 5 sa NHM-om“ |
| NHM 2810 | 3 stavke (28100000, 28100000, 2810) |
| NHM upisan, uslov isključen | 7 stavki |
| Samo partner KUPAC PROBA B | 4 stavke; čekiranje partnera skida „Svi partneri“ i obrnuto |
| Relacija „Subotica gr.-Brasina“ | 1 stavka |
| Daljina 350–400, sa ponudama bez km | 7 stavki (Largo nema km) |
| Daljina 350–400, bez ponuda bez km | 0 stavki |

Tabela je proverena i u pravoj petlji poruka, bez grešaka u crtanju. Precrtana tabela (crveni X) se javljala samo u test skriptu: PowerShell `Start-Sleep` u STA niti iscrtava prozore, pa to nije greška programa.

## Dorada: komercijalni km (26.11.2026)

Detalji su u `PROVERA_KOMERCIJALNO.md`. Probni slučaj iz DIUM (odeljak 12 specifikacije ponuda), na `Planiranje_Proba`:

| Relacija | Km | Masa | Očekivano | Dobijeno |
|---|---|---|---|---|
| Subotica gr. – Radinac, komercijalni km | 277 (DIUM; mreža 258,9) | 2000 t | **14.933** (kao ponude 9467 i 9480) | 14.933, pojas 271–280 |
| Subotica gr. – Radinac, mrežni km | 258,9 | 2000 t | cena pojasa 251–260 | 14.291 |
| Subotica gr. – Novi Sad ranžirna | 110 (DIUM) | 2000 t | 110 km | 110 km, 7.473 |
| Dimitrovgrad gr. – Niš ranžirna | 113 (DIUM Crveni Krst, odluka korisnika 26.11.; dorada je navela 118) | 2000 t | 113 km | pre odluke: nema; posle odluke nije još provereno |
| Radinac – Smederevo, komercijalni km | nema | 2000 t | upozorenje, bez cene | upozorenje, bez cene |
