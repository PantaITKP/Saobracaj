# Lokomotive: dodela za ceo dan, uz praćenje gde se završava prethodni posao

**Osnova:** isti test (11 JOBS-ova, 27 taskova). Podaci su pročitani samo SELECT-om. **Aplikacija i baza nisu menjane.**

## Pravilo F: lanac lokomotive

Aplikacija sada lokomotivu bira task po task, redom po polasku. Svaki task uzima prvu slobodnu lokomotivu koja stiže na vreme i ne gleda šta će ta lokomotiva raditi posle.

Pravilo F gleda ceo dan odjednom.
1. Za svaki task traži se „prethodnik“: ili početna pozicija lokomotive, ili prethodni task posle kog ista lokomotiva može da stigne.
2. Svaka veza ima cenu. Cena je zbir km rezi vožnje od mesta gde se prethodni posao završio do mesta gde sledeći počinje i kazne od 1 km po minutu kašnjenja polaska. EL lokomotiva se računa samo po elektrificiranim prugama.
3. Sve veze se biraju zajedno, tako da ukupna cena bude najmanja (mađarski algoritam).

Kad posao počinje tamo gde se prethodni završio, rezi vožnje nema: lokomotiva samo nastavlja.

**Vuča:**
- EL lokomotiva vozi samo EL taskove i do njih ide samo pod mrežom.
- Dizel sme da vozi i EL task, ali samo kad nema drugog izbora, jer za to dobija veliku kaznu.
- U ovom testu to važi samo za Dimitrovgrad gr. ↔ Dimitrovgrad. Do tog dela nema elektrificirane pruge, pa EL lokomotiva tamo ne može sama da stigne. Aplikacija je ipak poslala EL lokomotivu rezi vožnjom od 342 km.

Plan je pušten kroz isti simulator kao pravila A i D (pomeranje ETD i lanac do sledećih delova voza).

## Rezultat

| Pokazatelj | A (aplikacija sada) | D (km po stvarnoj ruti) | **F (lanac, dizel na EL samo kad mora)** | F+ (dizel na EL do 4 taska) |
|---|---:|---:|---:|---:|
| Rezi vožnji | 22 | 21 | **20** | 22 |
| Rezi km | 2.181 | 1.973 | **1.807** (−374) | 1.687 (−494) |
| Taskova sa pomerenim ETD | 3 | 2 | **2** | 1 |
| Pomeranje ETD ukupno (min) | 370 | 217 | **217** | 78 |
| Najveće kašnjenje JOBS-a (min) | 292 | 139 | **139** | 78 |
| Lokomotiva korišćeno | 17 | 18 | 19 | 20 |
| Dizel na EL tasku | 0 | 0 | 2 (moraju) | 4 |

## Šta se menja u F u odnosu na aplikaciju

| Task | Aplikacija (A) | Lanac (F) | Dobitak |
|---|---|---|---|
| 4 Kraljevo → Prijepolje | 185 681 iz Stalaća, rezi 367 km, kasni 153 min | 185.717 iz Beograda, rezi 213 km, na vreme | −154 km, −153 min |
| 13 Ruma → Niš | 383216 iz Novog Sada, rezi 60 km | 185.691 već stoji u Rumi | −60 km |
| 34 Stalać → Niš ranž. | 383216 iz Niša, rezi 68 km | 185 681 već stoji u Stalaću | −68 km |
| 27 Subotica gr. → Aleks. predgr. | 383218 iz Novog Sada, rezi 99 km | 383220 iz Subotice | −98 km |
| 26 Aleks. predgr. → Subotica gr. | 383220 iz Subotice, rezi 4 km | 383218 iz Novog Sada, rezi 93 km | +89 km |
| 23 Dimitrovgrad gr. → Dimitrovgrad | 185.717 (EL) iz Beograda, 342 km van mreže | 6470050 (dizel) iz Merdara, rezi 203 km | −139 km |
| 15 Dimitrovgrad → Dimitrovgrad gr. | 185.717 (EL) | 6470050 (dizel) nastavlja | – |
| 17, 19 | 185.691 | 383216 (zamena, jer 185.691 ide na task 13) | +60 km |
| 9 Beograd C. → Pančevo | 383219 iz N. Beograda, rezi 15 km | 193.099 iz Beograda, rezi 10 km | −5 km |

## F+ (za tvoju odluku)

Ako dizel sme da vozi i EL task kad to skraćuje rezi vožnju, nestaje i kašnjenje taska 2 (Niš ranž. → Stalać, sada +139 min).
- Task 2 vozi dizel 647101 iz Stalaća (rezi 63 km umesto 226 km iz Resnika).
- Task 34 vozi isti dizel 647101, koji već stoji u Stalaću.
- Ukupno kašnjenje pada na 78 min. To je samo task 6, za Brasinu, gde je najbliži dizel na Šidu.
- Cena je 4 EL taska koja vozi dizel.

## Ograničenja

- Lokomotive bez poznate pozicije (16, 18, 26, 27, 32, 33, 35) ne ulaze u izbor, isto kao u aplikaciji.
- Brzina prazne vožnje je 50 km/h. Trase i zauzetost pruge nisu uzete u obzir.
- Raspored osoblja (`Smene_i_raspored_2026-12-11.md`) je rađen za lokomotive iz aplikacije (A). Ako usvojiš F, pustiću ponovo smene mašinovođa, jer se rezi vožnje menjaju.
- Jedan dan, jedan test.

## Uticaj na ljudstvo (smene i raspored po istim pravilima kao `Smene_i_raspored`)

| | A (aplikacija) | **F** | F+ |
|---|---:|---:|---:|
| Rezi vožnji (mašinovođa) | 22 | 20 | 22 |
| Sati rezi vožnje | 43,8 | **36,3** | 33,9 |
| Smena mašinovođa = mašinovođa potrebno | 21 | **18** | 19 |
| Sati u smenama mašinovođa | 199,6 | 196,8 | 190,5 |
| Vozovođa nedostaje | 4 | 4 | 5 |
| Pomoćnik / pregledač / manevrista nedostaje | 5 / 1 / 6 | 5 / 1 / 6 | 5 / 1 / 6 |
| **Ukupno smena / pokriveno / nedostaje** | 74 / 58 / 16 | **71 / 55 / 16** | 73 / 56 / 17 |

**F:** za iste vozove trebaju **3 mašinovođe manje** (18 umesto 21), a rezi vožnje traju 7,5 h manje. Ostalo osoblje se ne menja. Polasci su isti kao kod A, osim taska 4, koji kreće 153 min ranije (13:43 umesto 16:16).

**F+:** trebaju 2 mašinovođe manje i ima još 2,4 h manje rezi vožnje. Ali task 2 više ne kasni, pa task 4 iz Kraljeva kreće ranije (11:24). Vozovođa u Kraljevu tada više ne može da spoji taj voz sa večernjim (18:26), pa **fali još jedan vozovođa** u Kraljevu (11:24–18:50).

## Dopuna: slobodni dizeli na kraćim EL relacijama (11.12. 07:55)

**Ideja:** slobodni dizeli voze kratke relacije, a EL lokomotive ostaju za duge vožnje i ne putuju prazne daleko zbog kratkog posla.

**Stanje u F:**
- Sve EL lokomotive su zauzete.
- Slobodne su 4 dizel lokomotive sa poznatom pozicijom: 647008 i 648111 (Bagrdan), 648100 (Novi Sad), 6670014 (Lapovo).
- Još 7 dizela je slobodno, ali im se ne zna pozicija: 6460010, 6470019, 647102, 647103, 648200, 648201, 6670028.

| | F | K20: dizel na EL relaciji do 20 km | K70: dizel na EL relaciji do 70 km |
|---|---:|---:|---:|
| Rezi km | 1.807 | 1.704 (−103) | **1.524 (−283)** |
| Pomeranje ETD ukupno (min) | 217 | 226 | **87** |
| Najveće kašnjenje JOBS-a (min) | 139 | 139 | **87** |
| EL taskova koje vozi dizel | 2 | 3 | 6 |
| Mašinovođa potrebno | 18 | 19 | 18 |
| Ukupno nedostaje smena osoblja | 16 | 16 | 17 (+1 vozovođa u Kraljevu) |

**K20:** Šid → Šid gr. (5 km) vozi dizel 647104, koji već stoji na Šidu. EL 383217 zato ne mora da ide prazna 111 km iz Novog Sada. Ali tada Brasinu vozi 648100 iz Novog Sada, pa task 6 kasni 9 min više.

**K70:** dizel 647101, koji stoji u Stalaću, vozi Niš ranž. → Stalać i Stalać → Niš ranž. (po 63 km). Dizel 648100 vozi Ruma → N. Beograd (60 km). Kašnjenje taska 2 (139 min) nestaje. Ali voz iz Kraljeva tada kreće ranije, pa fali jedan vozovođa u Kraljevu, kao u F+.

**Zaključak za ovaj test:** to je moguće i štedi rezi km. Dobitak je ipak mali, iz dva razloga:
1. Nema dugog voza koji čeka na oslobođenu EL lokomotivu.
2. Slobodnih dizela sa poznatom pozicijom ima samo 4.

Više bi se dobilo kad bi se upisala pozicija za još 7 dizela.

**„Jače lokomotive“:** model sada gleda samo vuču (EL/dizel), a ne snagu. Ako u šifarniku serija postoji najveća bruto masa koju serija vuče, a u tasku bruto masa (BrutoT), mogu da dodam pravilo da teži vozovi idu jačim serijama, a dizeli samo na lakše i kraće relacije.
