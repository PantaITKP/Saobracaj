# Smene pa raspored osoblja (stanje 11.12. 07:15)

**Osnova:** test u bazi Perftech_Beograd (11 JOBS-ova, 27 taskova, 22 rezi vožnje). Pre računanja sam proverio da je u bazi i dalje isti test. Podaci su pročitani samo SELECT-om. **Aplikacija i baza nisu menjane.**

## Pravila

| Struka | Pravilo |
|---|---|
| Mašinovođa | Jedan voz u isto vreme; u smenu ulaze rezi vožnje; **smena do 13 h** |
| Pomoćnik mašinovođe | Jedan voz u isto vreme; smena do 12 h |
| Vozovođa | Više vozova istovremeno na istom čvoru (stanice do 10 km); smena do 12 h |
| Pregledač kola | Više vozova istovremeno na istom čvoru; **smena do 13 h** |
| Pregledač 427 (Prijepolje) | Stalno radi svaki voz u Prijepolju teretnoj |
| Pregledači iz Niša 140, 215, 231, 398 | **Samo pregled**, pokrivaju ceo jug: Niš, Niš ranž., Crveni Krst, Dimitrovgrad (+gr.), Stalać, Kraljevo |
| Manevrista | Jedan po tasku |
| Svi | Prelaz 50 km/h; od matične do početka smene najviše 3 h; jedna smena po čoveku; vremena mesta pomerena na stvarni ETD taska |

**Kako radi:**
1. Mesta se spajaju u blokove po čvoru: vozovođa i pregledač rade više vozova istovremeno.
2. Blokovi se ulančavaju u smene.
   - Jug za pregledače se ulančava tačnim rešenjem za 4 čoveka.
   - Stanična mesta do kojih niko ne stiže za 3 h izdvajaju se u posebne smene, da ne povuku za sobom mesta do kojih se stiže.
3. Ljudi se dodeljuju smenama odjednom (mađarski algoritam), tako da ukupni put od matične i nazad bude najmanji.

## Rezultat

| Struka | Mesta | Smena | Pokriveno | Nedostaje |
|---|---:|---:|---:|---:|
| Mašinovođa | 49 | 21 | 21 | 0 |
| Pomoćnik mašinovođe | 12 | 9 | 4 | 5 |
| Vozovođa | 27 | 17 | 13 | 4 |
| Pregledač kola | 54 | 15 | 14 | 1 |
| Manevrista | 27 | 12 | 6 | 6 |
| **Ukupno** | | **74** | **58** | **16** |

Kako se stiglo do ovoga (smena / nedostaje):
- Prvi proračun: 88 / 35.
- Nova pravila: 77 / 19.
- Pregledač 427 u Prijepolju: 18 nedostaje.
- Mašinovođa do 13 h: 74 / 17.
- **Jug za 4 pregledača iz Niša i pregledač do 13 h: 74 / 16.**

**Mašinovođe i pregledači su sada pokriveni.** Jedini izuzetak je jedan pregled u Brasini gr. (03:18–04:18), do koje niko ne stiže za 3 h.

## Šta fali (16 smena)

| Struka | Smena | Mesta |
|---|---|---|
| Pomoćnik mašinovođe | 11.12 04:18–11:38 | Brasina gr. 04:18-11:38 |
| Pomoćnik mašinovođe | 11.12 08:55–13:43 | Stalać 08:55-13:43 |
| Pomoćnik mašinovođe | 11.12 10:10–15:40 | Dimitrovgrad 10:10-15:40 |
| Pomoćnik mašinovođe | 11.12 18:48–00:14 | Niš 18:48-00:14 |
| Pomoćnik mašinovođe | 11.12 19:26–00:14 | Kraljevo 19:26-00:14 |
| Vozovođa | 11.12 04:18–11:38 | Brasina gr. 04:18-11:38 |
| Vozovođa | 11.12 07:00–15:40 | Dimitrovgrad g 07:00-15:40 (2 mesta) |
| Vozovođa | 11.12 12:00–19:26 | Prijepolje ter 12:00-19:26 |
| Vozovođa | 12.12 00:14–03:24 | Dimitrovgrad 00:14-03:24 |
| Pregledač kola | 11.12 03:18–04:18 | Brasina gr. 03:18-04:18 |
| Manevrista | 11.12 03:19–08:55 | Niš ranžirna 03:19-04:19 → Stalać 07:55-08:55 |
| Manevrista | 11.12 06:00–16:16 | Dimitrovgrad g 06:00-07:00 → Dimitrovgrad 09:10-10:10 → Kraljevo 15:16-16:16 |
| Manevrista | 11.12 17:48–00:14 | Niš 17:48-18:48 → Dimitrovgrad 23:14-00:14 |
| Manevrista | 11.12 18:26–00:14 | Kraljevo 18:26-19:26 → Stalać 23:14-00:14 |
| Manevrista | 11.12 03:18–04:18 | Brasina gr. 03:18-04:18 |
| Manevrista | 11.12 11:00–12:00 | Prijepolje ter 11:00-12:00 |

**Uzrok:** u bazi više **nema nijednog slobodnog vozovođe, pomoćnika ni manevriste**. Svi kvalifikovani su već u smenama. Slobodno je ostalo 27 ljudi, ali su to mašinovođe ili ljudi bez kvalifikacije za ove poslove. Manjak je skoro sav na jugu (Niš, Stalać, Kraljevo, Dimitrovgrad), u Brasini i u Prijepolju.

## Za tvoju odluku

1. **Mašinovođa kao pomoćnik:** slobodnih mašinovođa ima. Ako mašinovođa sme da radi kao pomoćnik, 5 smena pomoćnika može da se pokrije.
2. **Kvalifikacije u bazi:** proveriti da li neki vozovođe i manevristi iz kadrovske evidencije nemaju oznaku u planiranju osoblja (kao pregledači 148, 158, 476, 477).
3. **Brasina i Prijepolje:** teren ili ljudi sa tim matičnim stanicama.

## Ograničenja

- Odmor između smena, lekarski, ispiti i stvarni red vožnje za dolazak radnika nisu uzeti u obzir.
- Ulančavanje je pohlepno, osim za jug pregledača, gde je rešenje tačno.
- Jedan dan, jedan test.

## Prilog: sve smene i ko ih radi

### Mašinovođa: 21 smena, pokriveno 21, nedostaje 0

| Radnik (matična, put) | Smena | Mesta redom |
|---|---|---|
| 142 (Ruma, 62 min) | 10.12 23:48–11:38 | Šid 23:48-04:18 → Brasina gr. 04:18-11:38 |
| 388 (Beograd Centar, 10 min) | 10.12 23:48–08:55 | Resnik 23:48-04:19 → Niš ranžirna 04:19-08:55 |
| 22 (Beograd Centar, 0 min) | 11.12 00:09–10:10 | Beograd Centar 00:09-07:00 → Dimitrovgrad g 07:00-10:10 |
| 386 (Beograd Centar, 93 min) | 11.12 02:09–14:01 | Novi Sad 02:09-04:00 → Šabac 04:00-07:49 → Crepaja 10:08-10:56 → Novi Beograd 10:56-14:01 |
| 155 (Ruma, 0 min) | 11.12 03:51–10:56 | Ruma 03:51-05:00 → Šid gr. 05:00-10:56 |
| 483 (Novi Sad, 138 min) | 11.12 04:52–16:01 | Aleksa Šantić 04:52-06:00 → Bogojevo gr. 06:00-13:12 → Krnjača 15:46-16:01 |
| 157 (Beograd Centar, 93 min) | 11.12 05:46–17:32 | Novi Sad 05:46-08:00 → Šid 08:00-11:09 → Novi Beograd 13:42-14:01 → Beograd Centar 14:01-17:32 |
| 258 (Beograd Centar, 93 min) | 11.12 06:37–18:48 | Novi Sad 06:37-07:49 → Ruma 07:49-18:48 |
| 341 (Beograd Centar, 0 min) | 11.12 06:46–19:26 | Beograd Centar 06:46-12:00 → Prijepolje ter 12:00-19:26 |
| 339 (Novi Sad, 0 min) | 11.12 08:01–13:09 | Novi Sad 08:01-10:00 → Subotica gr. 10:00-13:09 |
| 479 (Subotica, 0 min) | 11.12 08:54–19:14 | Subotica 08:54-09:00 → Aleksandrovo p 09:00-12:09 → Beograd Centar 16:05-16:09 → Novi Beograd 16:09-19:14 |
| 23 (Velika Plana, 104 min) | 11.12 08:55–19:14 | Stalać 08:55-13:43 → Novi Beograd 18:55-19:14 |
| 326 (Niš, 82 min) | 11.12 08:55–16:16 | Stalać 08:55-16:16 |
| 416 (Beograd Centar, 77 min) | 11.12 10:06–22:45 | Alibunar 10:06-11:00 → Vršac gr. 11:00-16:01 → Pančevo varoš 16:01-20:43 → Beograd Centar 22:20-22:45 |
| 218 (Niš, 117 min) | 11.12 10:10–18:48 | Dimitrovgrad 10:10-15:40 → Crveni Krst 18:44-18:48 |
| 102 (Zrenjanin, 119 min) | 11.12 10:26–22:33 | Novi Sad 10:26-11:38 → Ruma 11:38-16:09 → Pančevo varoš 17:32-22:33 |
| 435 (Kragujevac, 71 min) | 11.12 16:16–23:42 | Kraljevo 16:16-23:42 |
| 338 (Niš, 0 min) | 11.12 18:48–03:24 | Niš 18:48-00:14 → Dimitrovgrad 00:14-03:24 |
| 450 (Beograd Centar, 10 min) | 11.12 19:14–03:46 | Beograd Centar 19:14-22:45 → Pančevo varoš 22:45-03:46 |
| 350 (Niš, 167 min) | 11.12 19:26–04:50 | Kraljevo 19:26-00:14 → Stalać 00:14-04:50 |
| 365 (Niš, 0 min) | 11.12 22:52–00:14 | Niš 22:52-00:14 |

### Pomoćnik mašinovođe: 9 smena, pokriveno 4, nedostaje 5

| Radnik (matična, put) | Smena | Mesta redom |
|---|---|---|
| 347 (Ruma, 39 min) | 11.12 04:00–14:01 | Šabac 04:00-07:49 → Novi Beograd 10:56-14:01 |
| **NEDOSTAJE** | 11.12 04:18–11:38 | Brasina gr. 04:18-11:38 |
| 141 (Novi Sad, 95 min) | 11.12 06:00–14:47 | Bogojevo gr. 06:00-14:47 |
| **NEDOSTAJE** | 11.12 08:55–13:43 | Stalać 08:55-13:43 |
| **NEDOSTAJE** | 11.12 10:10–15:40 | Dimitrovgrad 10:10-15:40 |
| 352 (Beograd Centar, 130 min) | 11.12 11:00–22:33 | Vršac gr. 11:00-16:01 → Pančevo varoš 17:32-22:33 |
| 45 (Beograd Centar, 6 min) | 11.12 16:09–03:46 | Novi Beograd 16:09-19:14 → Pančevo varoš 22:45-03:46 |
| **NEDOSTAJE** | 11.12 18:48–00:14 | Niš 18:48-00:14 |
| **NEDOSTAJE** | 11.12 19:26–00:14 | Kraljevo 19:26-00:14 |

### Vozovođa: 17 smena, pokriveno 13, nedostaje 4

| Radnik (matična, put) | Smena | Mesta redom |
|---|---|---|
| 364 (Ruma, 39 min) | 11.12 04:00–07:49 | Šabac 04:00-07:49 |
| **NEDOSTAJE** | 11.12 04:18–11:38 | Brasina gr. 04:18-11:38 |
| 255 (Niš, 5 min) | 11.12 04:19–08:55 | Niš ranžirna 04:19-08:55 |
| 438 (Šid, 7 min) | 11.12 05:00–11:09 | Šid gr. 05:00-11:09 (2 mesta) |
| 288 (Karavukovo, 17 min) | 11.12 06:00–13:12 | Bogojevo gr. 06:00-13:12 |
| **NEDOSTAJE** | 11.12 07:00–15:40 | Dimitrovgrad g 07:00-15:40 (2 mesta) |
| 312 (Ruma, 0 min) | 11.12 07:49–18:48 | Ruma 07:49-18:48 (2 mesta) |
| 336 (Velika Plana, 104 min) | 11.12 08:55–13:43 | Stalać 08:55-13:43 |
| 272 (Subotica, 6 min) | 11.12 09:00–13:09 | Aleksandrovo p 09:00-13:09 (2 mesta) |
| 287 (Beograd Centar, 6 min) | 11.12 10:56–22:45 | Novi Beograd 10:56-22:45 (4 mesta) |
| 439 (Vršac, 19 min) | 11.12 11:00–16:01 | Vršac gr. 11:00-16:01 |
| **NEDOSTAJE** | 11.12 12:00–19:26 | Prijepolje ter 12:00-19:26 |
| 454 (Ruma, 101 min) | 11.12 16:01–03:46 | Pančevo varoš 16:01-22:33 (2 mesta) → Pančevo varoš 22:45-03:46 |
| 71 (Valjevo, 153 min) | 11.12 16:16–00:14 | Kraljevo 16:16-00:14 (2 mesta) |
| 332 (Niš, 0 min) | 11.12 18:48–00:14 | Niš 18:48-00:14 |
| **NEDOSTAJE** | 12.12 00:14–03:24 | Dimitrovgrad 00:14-03:24 |
| 273 (Smederevo, 155 min) | 12.12 00:14–04:50 | Stalać 00:14-04:50 |

### Pregledač kola: 15 smena, pokriveno 14, nedostaje 1

| Radnik (matična, put) | Smena | Mesta redom |
|---|---|---|
| 427 (Prijepolje, 0 min) | 11.12 11:00–12:00 | Prijepolje ter 11:00-12:00 |
| 427 (Prijepolje, 0 min) | 11.12 23:42–00:42 | Prijepolje ter 23:42-00:42 |
| 231 (Niš, 5 min) | 11.12 03:19–16:16 | Niš ranžirna 03:19-04:19 → Stalać 07:55-09:55 (2 mesta) → Kraljevo 13:43-14:43 → Kraljevo 15:16-16:16 |
| 398 (Niš, 125 min) | 11.12 06:00–16:40 | Dimitrovgrad g 06:00-07:00 → Dimitrovgrad 09:10-11:10 (2 mesta) → Crveni Krst 15:40-16:40 |
| 140 (Niš, 0 min) | 11.12 17:48–04:24 | Niš 17:48-19:48 (2 mesta) → Dimitrovgrad 23:14-01:14 (2 mesta) → Dimitrovgrad g 03:24-04:24 |
| 215 (Niš, 167 min) | 11.12 18:26–05:50 | Kraljevo 18:26-20:26 (2 mesta) → Stalać 23:14-01:14 (2 mesta) → Niš ranžirna 04:50-05:50 |
| 239 (Ruma, 39 min) | 11.12 03:00–12:38 | Šabac 03:00-04:00 → Šid 07:00-08:00 → Šid gr. 08:08-09:08 → Ruma 10:38-12:38 (2 mesta) |
| 343 (Inđija, 99 min) | 11.12 04:00–08:49 | Šid gr. 04:00-05:00 → Ruma 06:49-08:49 (2 mesta) |
| 425 (Subotica, 113 min) | 11.12 05:00–11:08 | Bogojevo gr. 05:00-06:00 → Aleksandrovo p 08:00-11:08 (4 mesta) |
| 298 (Beograd Centar, 6 min) | 11.12 09:56–20:14 | Novi Beograd 09:56-11:56 (2 mesta) → Beograd Centar 13:01-15:01 (2 mesta) → Novi Beograd 15:09-17:09 (2 mesta) → Beograd Centar 18:14-20:14 (2 mesta) |
| 481 (Vršac, 19 min) | 11.12 10:00–11:00 | Vršac gr. 10:00-11:00 |
| 139 (Subotica, 166 min) | 11.12 10:11–21:43 | Zrenjanin fabr 10:11-11:11 → Pančevo varoš 15:01-18:32 (4 mesta) → Vreoci 20:43-21:43 |
| 376 (Zrenjanin, 87 min) | 11.12 21:45–04:46 | Pančevo varoš 21:45-23:45 (2 mesta) → Vršac gr. 03:46-04:46 |
| 480 (Vršac, 19 min) | 11.12 22:33–23:33 | Vršac gr. 22:33-23:33 |
| **NEDOSTAJE** | 11.12 03:18–04:18 | Brasina gr. 03:18-04:18 |

### Manevrista: 12 smena, pokriveno 6, nedostaje 6

| Radnik (matična, put) | Smena | Mesta redom |
|---|---|---|
| 282 (Ruma, 39 min) | 11.12 03:00–14:01 | Šabac 03:00-04:00 → Šid 07:00-08:00 → Ruma 10:38-11:38 → Beograd Centar 13:01-14:01 |
| **NEDOSTAJE** | 11.12 03:19–08:55 | Niš ranžirna 03:19-04:19 → Stalać 07:55-08:55 |
| 296 (Šid, 7 min) | 11.12 04:00–10:56 | Šid gr. 04:00-05:00 → Ruma 06:49-07:49 → Novi Beograd 09:56-10:56 |
| 315 (Karavukovo, 17 min) | 11.12 05:00–09:00 | Bogojevo gr. 05:00-06:00 → Aleksandrovo p 08:00-09:00 |
| **NEDOSTAJE** | 11.12 06:00–16:16 | Dimitrovgrad g 06:00-07:00 → Dimitrovgrad 09:10-10:10 → Kraljevo 15:16-16:16 |
| 292 (Subotica, 2 min) | 11.12 09:00–16:09 | Subotica gr. 09:00-10:00 → Novi Beograd 15:09-16:09 |
| 26 (Zrenjanin, 123 min) | 11.12 10:00–19:14 | Vršac gr. 10:00-11:00 → Pančevo varoš 15:01-16:01 → Pančevo varoš 16:32-17:32 → Beograd Centar 18:14-19:14 |
| **NEDOSTAJE** | 11.12 17:48–00:14 | Niš 17:48-18:48 → Dimitrovgrad 23:14-00:14 |
| **NEDOSTAJE** | 11.12 18:26–00:14 | Kraljevo 18:26-19:26 → Stalać 23:14-00:14 |
| 28 (Zrenjanin, 87 min) | 11.12 21:45–22:45 | Pančevo varoš 21:45-22:45 |
| **NEDOSTAJE** | 11.12 03:18–04:18 | Brasina gr. 03:18-04:18 |
| **NEDOSTAJE** | 11.12 11:00–12:00 | Prijepolje ter 11:00-12:00 |
