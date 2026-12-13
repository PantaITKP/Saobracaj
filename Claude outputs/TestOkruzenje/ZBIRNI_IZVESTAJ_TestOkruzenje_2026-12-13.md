# Zbirni izveštaj: test okruženje, lokomotive i osoblje

**Baza:** Perftech_Beograd, šema `planiranje`.
**Test:** 11 JOBS-ova (261756–261783), 27 taskova vožnje, 22 rezi vožnje, pokretanje 10.12.2026 u 23:48.
**Kako je rađeno:** posle izmena test okruženja (deo 1) aplikaciju nisam menjao. Sve analize su rađene van aplikacije, na podacima iz baze pročitanim samo SELECT-om, preko MCP servera `perftech2`.

---

## A. Pravila koja si postavio (tvoje reči) i šta su dala

| # | Tvoje pravilo | Kako sam ga primenio | Rezultat |
|---:|---|---|---|
| 1 | „brisi sta treba jer cemo testirati i uvek pocinjati ispocetka“ · „brisemo od Jobova nikako najave“ | Dugme i skripta brišu JOBS-ove i taskove sa vezama. Ne diraju najave (`dbo.Najava`) ni šifarnike. | Test može da se pokrene ispočetka koliko god puta treba |
| 2 | „Datume stavi danasnje“ · „dovoljno predlozen“ | Prenete najave dobijaju današnji ETD; radnici su u statusu PREDLOŽEN | Simulacija za tekući dan |
| 3 | „ponudis Najave aktuelne a da ja izaberem koje hocu i nije ogranicenje samo 5“ | Dijalog „Test: izbor najava“ | Biraš proizvoljan broj najava |
| 4 | „ne zelim da mi menjas aplikaciju dok ja to ne odlucim“ | Posle izmena test okruženja aplikacija nije menjana; sve je urađeno van nje, čitanjem baze | Nijedna izmena aplikacije bez tvoje odluke |
| 5 | „Lokomotiva kao i do sada ali se uzima prva najbliza“ | Pravila B i C | **Lošije od sadašnjeg:** +40 min kašnjenja, bez dobitka |
| 6 | „Vozovodja moze da radi vise vozova, kao i pregledac, Manevristi ako su potrebni dovoljan je jedan.“ | Vozovođa i pregledač rade više vozova istovremeno na istom čvoru; jedan manevrista po tasku | Potrebno je 77 smena umesto 88; fali 19 umesto 35 |
| 7 | „da probamo po tvom algoritmu da prvo vidimo smene pa da onda rasporedjujemo“ | Prvo smene, pa raspored svih ljudi odjednom | Nijedan čovek više nije na dva mesta u isto vreme |
| 8 | „Pregledac iz prijepolja radi stalno po svakom vozu.“ | Radnik 427 dobija sva mesta za pregled u Prijepolju teretnoj | Pregledača fali 5 umesto 6 |
| 9 | „Masinovodji cemo dozvoliti“ (smena do 13 h) | Mašinovođa vozi rezi vožnju do Prijepolja, pa nastavlja sa vozom do Kraljeva (06:46–19:26) | **Mašinovođe su sve pokrivene** |
| 10 | „Pregledaci po Maticnim stanicama“ | Put se računa od matične stanice iz planiranja osoblja; u Nišu su 4 pregledača | Kraljevo, Stalać i Dimitrovgrad nemaju svog pregledača |
| 11 | „4 Pregledaca sa Juga bi trebalo da pokriju sve sto je na jugu“ | 140, 215, 231 i 398 rade samo pregled; za jug je rešenje tačno za 4 čoveka | Sa smenom do 12 h treba 5 ljudi; sa smenom do 13 h dovoljna su 4 |
| 12 | „doyvoli“ (pregledač do 13 h) | Pregledač sme da radi do 13 h | **Jug je pokriven**; pregledača fali još samo 1 (Brasina) |
| 13 | „Masinovodja sme da radi kao pomocnik ako je to obelezeno“ | Bilo je već primenjeno: obe oznake imaju samo 298 i 352 | Bez promene. Sa oznakom za 366, 384, 385 i 408 falilo bi 12 smena umesto 16 |
| 14 | „Dodeljivanje lokomotiva ... pratiti i gde se zavrsava predhodni kako bi se smanjio broj rezi voznji“ | Pravilo F: lanac lokomotive za ceo dan | **−374 km rezi, −153 min kašnjenja, 3 mašinovođe manje** |
| 15 | „slobodne lokomotive dizel ... krace relacije dizel a posle toga preuzimale jace lokomotive“ | K20 i K70: dizel na EL relacijama do 20 km, odnosno 70 km | K20: −103 km, +9 min kašnjenja. K70: −283 km i nestaje kašnjenje kod Niša, ali fali još jedan vozovođa |

## B. Moji predlozi i šta su dali

| # | Predlog | Rezultat | Status |
|---:|---|---|---|
| P1 | **Pravilo D:** km i vreme dolaska lokomotive računati po stvarnoj ruti rezi vožnje (EL samo pod mrežom) | −208 km rezi, kašnjenje 217 min umesto 370 | Čeka tvoju odluku; F ga uključuje |
| P2 | **Pravilo F** (razvijeno iz tvog pravila 14) | Najbolje bez ustupaka: 1.807 km rezi, 18 mašinovođa | Čeka tvoju odluku |
| P3 | **F+:** dizel na EL voz kad to skraćuje rezi | Kašnjenje 78 min umesto 217, ali dizel vozi 4 EL taska i fali još 1 vozovođa | Čeka tvoju odluku |
| P4 | Stanično osoblje planirati **po čvoru** (stanice do 10 km), ne po stanici | Na prvom proračunu oslobađa 12 ljudi | Uključeno u smene |
| P5 | **Prvo smene, pa raspored:** svi ljudi odjednom, najmanji put od matične, ljudi sa više kvalifikacija za kraj | Manjak 35 → 16; nula sukoba | Usvojeno (tvoje pravilo 7) |
| P6 | Mesta do kojih niko ne stiže za 3 h (Brasina) izdvojiti u posebne smene | Beograd više ne ostaje bez pregledača zbog Brasine | Uključeno |
| P7 | **Vozovođa radi i pregled svog voza** (prijem i predaja) | U testu se to javlja 7 puta; rasterećuje pregledače u Nišu, Stalaću i Kraljevu | Čeka tvoju odluku |
| P8 | **Oznaka pomoćnika** za mašinovođe 366, 384, 385 i 408 (Niš) | Proračun bez izmene baze: manjak 16 → 12 | Upis radi kadrovska |
| P9 | Srediti pregledače **148, 158, 476, 477** u planiranju osoblja | Više pregledača na raspolaganju | Upis radi kadrovska |
| P10 | **Teren ili prenoćište** za Brasinu, Dimitrovgrad i Prijepolje | Tu je najveći deo preostalog manjka | Čeka tvoju odluku |
| P11 | Pomerati **vremena radnih mesta zajedno sa ETD** | Bez toga radnici i rezi ne mogu da se vežu, a javljaju se lažni sukobi | Za izmenu aplikacije |
| P12 | **Provera preklapanja** pri dodeli radnika | Bez nje 6 ljudi ima neizvodljiv raspored | Za izmenu aplikacije |
| P13 | **Čuvati GPS poziciju** lokomotive u bazi | Za 7 lokomotiva se ne zna gde su, pa ne ulaze u izbor | Za izmenu aplikacije |
| P14 | **Najveća bruto masa po seriji lokomotiva**, da teži vozovi idu jačim lokomotivama, a dizeli kraćim i lakšim relacijama | Nije računato, nedostaje podatak | Čeka podatak |

---

## 1. Šta je urađeno u aplikaciji (commit 8e68fec, ranije c451320)

- Dugme **„Test: obriši JOBS i taskove“** i skripta `OP_990_Test_Brisanje.sql`.
  - Brišu JOBS-ove, taskove i njihove veze sa lokomotivama, osobljem i radnim mestima.
  - Ne diraju šifarnike ni najave (`dbo.Najava`).
  - Mogu da se puste koliko god puta treba.
- Dugme **„Test: izbor najava“** (`DijalogTestNajave`).
  - Nudi aktuelne najave, bez ograničenja na 5.
  - Izabrane najave prenosi u JOBS sa današnjim ETD.
  - Automatski pravi taskove: ruta, podela, lokomotive, radna mesta i radnici (zadatak PREDLOŽEN).
- Opis izmena je u `TEST_OKRUZENJE_izbor_i_brisanje.md`. Algoritam i scenario poboljšanja su u `TEST_OKRUZENJE_algoritam_i_scenario.md`.
- MCP server `perftech2` (`C:\Users\Panta\.mssql-mcp`) dozvoljava samo jedan SELECT, a svaki upit vraća (rollback). Preko njega sam čitao bazu bez skripti.

## 2. Lokomotive

### 2.1 Poređena pravila

| Pravilo | Opis |
|---|---|
| **A** | Kako aplikacija radi sada: task po task, prva slobodna lokomotiva odgovarajuće vuče koja stiže na vreme |
| B | Prva najbliža (najmanje km), kašnjenje se ne gleda |
| C | Najbliža koja kasni najviše 60 min |
| **D** | Kao A, ali se km i vreme dolaska računaju po stvarnoj ruti rezi vožnje (EL samo pod mrežom) |
| **F** | Ceo dan odjednom: lokomotiva nastavlja tamo gde je završila prethodni posao; dizel na EL task samo kad mora |
| F+ | Kao F, ali dizel sme na EL task kad to skraćuje rezi vožnju |
| K20 / K70 | Kao F, uz slobodne dizele na kratkim EL relacijama (do 20 km / do 70 km) |

Simulator sa pravilom A daje isti rezultat kao aplikacija na **27 od 27 taskova** (lokomotiva i ETD). Zato su poređenja pouzdana.

### 2.2 Rezultati

| | A | B | C | D | **F** | F+ | K20 | K70 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Rezi vožnji | 22 | 22 | 22 | 21 | **20** | 22 | 20 | 20 |
| Rezi km | 2.181 | 2.178 | 2.178 | 1.973 | **1.807** | 1.687 | 1.704 | 1.524 |
| Pomeranje ETD ukupno (min) | 370 | 410 | 410 | 217 | **217** | 78 | 226 | 87 |
| Najveće kašnjenje JOBS-a (min) | 292 | 292 | 292 | 139 | **139** | 78 | 139 | 87 |
| Dizel na EL tasku | 0 | 0 | 0 | 0 | 2 | 4 | 3 | 6 |
| Mašinovođa potrebno | 21 | – | – | – | **18** | 19 | 19 | 18 |
| Smena osoblja nedostaje | 16 | – | – | – | **16** | 17 | 16 | 17 |

### 2.3 Zaključci o lokomotivama

1. **„Prva najbliža“ (B, C) ne valja.** Daje 40 min više kašnjenja i nijedan dobitak.
2. **D ispravlja grešku u aplikaciji.** Ponuda lokomotiva računa km po svim prugama, a rezi vožnja EL lokomotive ide samo pod mrežom. Primer, task 4: ponuda vidi 71 km od Stalaća do Kraljeva, a stvarna rezi vožnja ima 367 km i polazak kasni 153 min.
3. **F je najbolji izbor bez novih ustupaka:**
   - 374 km manje praznih vožnji nego A;
   - isto kašnjenje kao D;
   - **3 mašinovođe manje**;
   - rezi vožnje traju 7,5 h manje;
   - nijedan novi manjak osoblja.
4. **F+ i K70 skidaju kašnjenje kod Niša (139 min), ali dizel vozi EL vozove.** Voz iz Kraljeva tada kreće ranije, pa u Kraljevu fali još jedan vozovođa. Bolja vožnja tako menja smene drugih ljudi.
5. **Slobodni dizeli na kratkim relacijama** (K20, K70) mogu da se uvedu, ali je dobitak na ovom testu mali:
   - sve EL lokomotive su već zauzete i nijedan dug voz ne čeka oslobođenu EL lokomotivu;
   - slobodna su samo 4 dizela kojima se zna pozicija.
6. **Podaci o lokomotivama koji fale ili su pogrešni:**
   - 7 lokomotiva nema poznatu poziciju (16, 18, 26, 27, 32, 33, 35), jer se GPS ne čuva u bazi;
   - aplikacija je poslala EL lokomotivu rezi vožnjom od 342 km do Dimitrovgrada gr., do koga nema elektrificirane pruge.

## 3. Osoblje

### 3.1 Šta sam našao u predlogu aplikacije

- 174 radna mesta: popunjeno 133 (76%), 46 različitih ljudi.
- **Sukob u rasporedu ima 10 ljudi:**
  - kod 6 ljudi je pravi sukob: čovek je istovremeno na dva voza ili ne stiže (364, 439, 336, 239, 298, 376);
  - kod 7 ljudi isti čovek je pregledač na predaji i vozovođa sledećeg dela istog voza (3 čoveka su u obe grupe).
- **Vremena radnih mesta se ne pomeraju kad se pomeri ETD taska.** Pogođeni su taskovi 2–4 i 6–10. Zato radnici i rezi vožnje ne mogu da se vežu.
- **Susedne stanice:** 5 čvorova (Novi Beograd + Beograd Centar, Niš + ranžirna + Crveni Krst, Dimitrovgrad + gr., Šid + gr., Subotica gr. + Aleks. predgrađe). Tim po čvoru, a ne po stanici, oslobađa 12 ljudi.

### 3.2 Novi način: prvo smene, pa raspored

1. **Smene:** mesta iste struke spajaju se u blokove po čvoru, pa se blokovi nižu u smene.
2. **Raspored:** ljudi se dodeljuju smenama svi odjednom (mađarski algoritam), uz najmanji ukupni put od matične stanice i nazad. Ljudi sa više kvalifikacija čuvaju se za rupe.
3. **Smene bez čoveka** postaju spisak potrebe.

### 3.3 Pravila koja si odlučio

1. Vozovođa i pregledač rade više vozova istovremeno na istom čvoru.
2. Manevrista je jedan po tasku.
3. Mašinovođa i pregledač smeju da rade smenu do 13 h. Ostali rade do 12 h.
4. Pregledač 427 stalno radi svaki voz u Prijepolju.
5. Četiri pregledača iz Niša (140, 215, 231, 398) rade samo pregled i pokrivaju ceo jug.
6. Mašinovođa radi kao pomoćnik samo ako ima i oznaku pomoćnika.

**Moje pretpostavke:**
- najviše 3 h od matične stanice do početka smene;
- radnik putuje između stanica 50 km/h;
- jedna smena po čoveku u danu;
- odmori, lekarski i ispiti nisu uzeti u obzir.

### 3.4 Kako se manjak smanjivao

| Korak | Smena | Nedostaje |
|---|---:|---:|
| Prvi proračun (stara pravila) | 88 | 35 |
| Vozovođa i pregledač više vozova, 1 manevrista | 77 | 19 |
| Pregledač 427 u Prijepolju | 77 | 18 |
| Mašinovođa do 13 h | 74 | 17 |
| Jug za 4 pregledača iz Niša, pregledač do 13 h | 74 | **16** |
| Isto, uz lokomotive po pravilu F | 71 | **16** |

### 3.5 Šta i dalje fali (16 smena)

| Struka | Fali | Gde |
|---|---:|---|
| Mašinovođa | 0 | – |
| Pregledač kola | 1 | Brasina gr. 03:18 |
| Vozovođa | 4 | Brasina, Dimitrovgrad (2), Prijepolje |
| Pomoćnik mašinovođe | 5 | Brasina, Stalać, Dimitrovgrad, Niš, Kraljevo |
| Manevrista | 6 | Brasina, Niš/Stalać, Dimitrovgrad/Kraljevo, Kraljevo/Stalać, Prijepolje |

**Uzrok:** u bazi nema više nijednog slobodnog vozovođe, pomoćnika ni manevriste. Slobodni su samo mašinovođe. Brasina, Dimitrovgrad i Prijepolje su van domašaja od 3 h za sve osim 427.

### 3.6 Neslaganja planiranja osoblja i kadrovske evidencije

- Po kadrovskoj evidenciji (`Delavci`) radno mesto „PREGLEDAČ KOLA“ ima 18 ljudi. Planiranje ne koristi četvoricu od njih:
  - **148** nije upisan u planiranje;
  - **158, 476 i 477** su upisani, ali nisu aktivni, nemaju oznaku i nemaju matičnu stanicu.
- Samo **298 i 352** imaju oznaku i mašinovođe i pomoćnika.
- Mašinovođe **366, 384, 385 i 408** iz Niša su slobodni. Sa oznakom pomoćnika pokrili bi 4 od 5 smena pomoćnika koje fale, pa bi ukupno falilo 12 smena umesto 16.

## 4. Greške u aplikaciji (za popravku, po tvojoj odluci)

| # | Greška | Posledica | Predlog |
|---|---|---|---|
| 1 | Ponuda lokomotiva računa km po svim prugama, a rezi vožnja EL po mreži | Lokomotiva izgleda blizu, a ispadne daleko (task 4: 71 km naspram 367 km) | Pravilo D, a još bolje F |
| 2 | EL lokomotiva se šalje rezi vožnjom van mreže (Dimitrovgrad, 342 km) | Fizički neizvodljivo | Bez EL puta pod mrežom nema ponude; dizel |
| 3 | Vremena radnih mesta se ne pomeraju sa ETD | Radnici i rezi ne mogu da se vežu; lažni sukobi | Pomerati radna mesta zajedno sa ETD |
| 4 | Isti čovek dobija mesta na dva voza u isto vreme | 6 ljudi u neizvodljivom rasporedu | Provera preklapanja pri dodeli |
| 5 | Mesta se popunjavaju jedno po jedno | 41 prazno mesto pored slobodnih ljudi | Prvo smene, pa raspored (poglavlje 3.2) |
| 6 | GPS pozicija se ne čuva u bazi | 7 lokomotiva nema poznatu poziciju | Čuvati poslednju GPS poziciju |

## 5. Otvorena pitanja (tvoja odluka)

1. Usvojiti **F** za lokomotive? Šta je sa F+, odnosno dizelom na EL vozu da bi se skinulo kašnjenje kod Niša?
2. Sme li **vozovođa da radi pregled svog voza**? To rasterećuje pregledače.
3. Upisati **oznaku pomoćnika** mašinovođama iz Niša (366, 384, 385, 408)?
4. Srediti **pregledače 148, 158, 476 i 477** u planiranju osoblja?
5. **Teren ili prenoćište** za Brasinu, Dimitrovgrad i Prijepolje?
6. Postoji li **najveća bruto masa po seriji lokomotiva**? Sa njom bi model mogao da daje teže vozove jačim lokomotivama.
7. **Lozinke** (sa, administratorska i ReadU) bile su upisane u razgovoru. Preporučujem da se promene.

## 6. Spisak izveštaja (`Claude outputs`)

| Fajl | Sadržaj |
|---|---|
| `TEST_OKRUZENJE_izbor_i_brisanje.md` | Izmene aplikacije za test okruženje |
| `TEST_OKRUZENJE_algoritam_i_scenario.md` | Kako radi „Test: izbor najava“ i scenario poboljšanja |
| `TestOkruzenje\Poredjenje_lokomotive_2026-12-11.md` | Pravila A, B, C, D |
| `TestOkruzenje\Osoblje_susreti_i_potreba_2026-12-11.md` | Susreti na susednim stanicama, sukobi, prva procena potrebe |
| `TestOkruzenje\Smene_i_raspored_2026-12-11.md` | Smene pa raspored, sa svim smenama i radnicima |
| `TestOkruzenje\Lokomotive_i_osoblje_po_tasku_2026-12-11.md` | Po tasku: lokomotiva i ljudi |
| `TestOkruzenje\Lokomotive_lanci_2026-12-11.md` | Pravila F, F+, K20, K70 i uticaj na ljudstvo |
| `TestOkruzenje\ZBIRNI_IZVESTAJ_TestOkruzenje_2026-12-13.md` | Ovaj dokument |

**Ograničenja svih analiza:** jedan test od jednog dana; prazna vožnja 50 km/h; trase i zauzetost pruge nisu uzete u obzir. Za čvrste zaključke treba ponoviti na još 2–3 različita izbora najava.
