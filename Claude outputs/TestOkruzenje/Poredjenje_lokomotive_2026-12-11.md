# Poređenje pravila izbora lokomotive

**Osnova:** test u bazi Perftech_Beograd, 11 JOBS-ova (261756–261783), 27 taskova vožnje, pokretanje 10.12.2026 u 23:48.
**Način:** podaci su pročitani iz baze samo SELECT-om (taskovi, lokomotive, pozicije, rezi vožnje i 860 deonica mreže). Izbor je zatim ponovljen van aplikacije, u simulatoru. **Aplikacija i baza nisu menjane.**

## 1. Provera simulatora

Pravilo A ponavlja izbor koji sada radi aplikacija (`PonudaLokomotivaTaska` i `TestOkruzenje`). Sa njim simulator daje **isti rezultat kao aplikacija na 27 od 27 taskova**: istu lokomotivu i isti ETD posle pomeranja. Zato poređenje ostalih pravila ima osnovu.

## 2. Pravila koja su poređena

| | Pravilo |
|---|---|
| **A** | Kao do sada: prva slobodna lokomotiva odgovarajuće vuče koja stiže na vreme, sortirano po kašnjenju, vremenu dolaska i km |
| **B** | Uzima se prva najbliža (najmanje km), kašnjenje se ne gleda |
| **C** | Najbliža koja kasni najviše 60 min; ako takve nema, vraća se na A |
| **D** | Kao A, ali se km i vreme dolaska računaju po stvarnoj ruti rezi vožnje: EL lokomotiva samo po elektrificiranim deonicama |

## 3. Rezultat

| Pokazatelj | A (sada) | B (najbliža) | C (≤60 min) | **D (stvarna ruta)** |
|---|---:|---:|---:|---:|
| Rezi vožnji | 22 | 22 | 22 | **21** |
| Rezi km ukupno | 2.181 | 2.178 | 2.178 | **1.973** (−208) |
| Taskova sa pomerenim ETD | 3 | 4 | 4 | **2** |
| Pomeranje ETD ukupno (min) | 370 | 410 | 410 | **217** (−41%) |
| Najveće pomeranje (min) | 153 | 153 | 153 | **139** |
| JOBS-ova koji kasne na kraju | 2 | 2 | 2 | 2 |
| Kašnjenje JOBS-ova ukupno (min) | 370 | 410 | 410 | **217** |
| Najveće kašnjenje jednog JOBS-a (min) | 292 | 292 | 292 | **139** |
| Korišćeno lokomotiva | 17 | 16 | 16 | 18 |
| Pogrešna vuča / bez lokomotive | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |

Kašnjenje po JOBS-u u minutima (ostalih 9 JOBS-ova je 0 kod svih pravila):

| JOBS | A | B | C | D |
|---|---:|---:|---:|---:|
| 261756 Niš ranž. → Stalać → Kraljevo → Prijepolje | 292 | 292 | 292 | **139** |
| 261757 Brasina → Ruma → N. Beograd → … → Vršac | 78 | 118 | 118 | 78 |

## 4. Gde se pravila razlikuju

**B i C (najbliža lokomotiva), task 7 Ruma → Novi Beograd.** Biraju 383217 sa Šida gr. (57 km), jer je 3 km bliža od 383219 iz Novog Sada (60 km). Lokomotiva 383217 je tada slobodna tek posle taska 25, pa stiže 40 min kasnije. To kašnjenje se prenosi na taskove 8, 9 i 10 istog JOBS-a. B i C su ovde isti, jer 40 min spada u granicu od 60 min. **Zaključak:** pravilo „prva najbliža“ ne donosi ništa, a jednom kvari raspored.

**D (stvarna ruta), task 4 Kraljevo → Prijepolje (EL).** Ovo je najveći dobitak.
- Sada (A) aplikacija računa da je 185 681 u Stalaću 71 km od Kraljeva, jer gleda sve deonice. EL lokomotiva taj put ne može da pređe pod mrežom. Prava rezi vožnja ide okolo i ima **367 km**, pa task kreće 153 min kasnije.
- D vidi pravih 367 km i bira 193.089 iz Beograda (213 km pod mrežom). Ona stiže na vreme: **pomak je 0 i JOBS 261756 kasni 139 min umesto 292.**

**D, sitne promene koje sve smanjuju rezi km:**
- Task 19: 4415130 iz Krnjače, 8 km umesto 15.
- Task 34: 185 681, koja je već u Stalaću, 0 km umesto 68.
- Task 30: 185.691, jer je 4415130 već uzeta za task 19.

## 5. Šta ostaje i kod D

Task 2 (Niš ranž. → Stalać) kod svih pravila kreće 139 min kasnije. Najbliža slobodna EL lokomotiva je 185 681 u Resniku, 226 km daleko. Rezi kreće u 23:48, a polazak je u 02:00. Ovo nije stvar pravila izbora, već nedostaje EL lokomotiva bliže Nišu. To se rešava ranijim pokretanjem planiranja ili ručnom pozicijom (Trenutna stanica).

Task 6 (Brasina gr. → Ruma) kasni 78 min kod svih pravila iz istog razloga: najbliža dizel lokomotiva je 647104 na Šidu, 224 km daleko.

## 6. Ograničenja simulacije

- Lokomotive bez poznate pozicije (16, 18, 26, 27, 32, 33, 35) ne ulaze u izbor ni u aplikaciji ni u simulatoru. GPS se ne čuva u bazi, pa za njih ne znam gde su bile u 23:48.
- Brzina prazne vožnje je 50 km/h, kao u aplikaciji. Ne računaju se trase, zauzetost pruge ni pauze.
- Poređeni su samo izbor lokomotive i njegov uticaj na ETD. Osoblje i radna mesta nisu simulirani. To je sledeći korak (pravila izbora osoblja).
- Rezultat važi za ovaj jedan test od 11 JOBS-ova. Za čvrst zaključak treba ponoviti na još 2–3 različita izbora najava.

## 7. Predlog (odluka je tvoja)

1. **Usvojiti D:** u `PonudaLokomotivaTaska.Izracunaj` računati km i vreme dolaska za EL lokomotivu samo po elektrificiranim deonicama, isto kako `PripremiReziVoznju` već pravi rutu. Sada ponuda i rezi koriste različite km, pa ponuda vidi lokomotivu kao blisku, a rezi vožnja posle ispadne duga.
2. **Ne usvajati B/C** („prva najbliža“): na ovom testu daju 40 min više kašnjenja i nijedan dobitak.
3. Kandidat za sledeće poređenje je pravilo E: „ista lokomotiva nastavlja voz ako je vuča ista“. U ovom testu se to dešava samo kod taska 34 pod D.
