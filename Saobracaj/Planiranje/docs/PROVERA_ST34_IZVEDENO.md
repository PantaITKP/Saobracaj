# ST 34 uz DIUM: izvedena rastojanja (proba)

Spisak sa probne baze `Planiranje_Proba` (26.11.2026), kako ga program izvodi iz `OP_KomST34` i DIUM (`Pravila/KomercijalnoST34.cs`). Pravilo je u `PROVERA_KOMERCIJALNO.md`, odeljak 5. Na radnoj bazi spisak može da se razlikuje (veze stanica, stanice na KiM).

Kolona Odakle: pruga ST 34, km stanice i dve DIUM tačke između kojih se ST 34 slaže sa DIUM.

### Nalazi izvođenja ST 34

- Izvedeno: Beograd ranžirna – Niš (246 km), 46 rastojanja stanica–granica.
- Izvedeno: Niš – Preševo gr. (161 km), 57 rastojanja stanica–granica.
- Izvedeno: Velika Plana – Smederevo (46 km), 12 rastojanja stanica–granica.
- Izvedeno: Beograd ranžirna – Vražogrnac (300 km), 69 rastojanja stanica–granica.
- Izvedeno: Niš – Dimitrovgrad gr. (110 km), 11 rastojanja stanica–granica.
- Izvedeno: Stalać – Požega (156 km), 32 rastojanja stanica–granica.
- Odbačeno po mreži: Lapovo – Đeneral Janković gr. (372 km), Rudnica (km 166) između Raška i Lešak: nema puta po mreži.
- Odbačeno po mreži: Lapovo – Đeneral Janković gr. (372 km), Kosovska Mitrovica (km 236) između Zvečan i Đeneral Janković gr.: granična tačka nije povezana sa stanicom, pa nema provere po mreži.
- Odbačeno po mreži: Lapovo – Đeneral Janković gr. (372 km), Kačanik (km 354) između Zvečan i Đeneral Janković gr.: granična tačka nije povezana sa stanicom, pa nema provere po mreži.
- Odbačeno po mreži: Lapovo – Đeneral Janković gr. (372 km), Đeneral Janković (km 370) između Zvečan i Đeneral Janković gr.: granična tačka nije povezana sa stanicom, pa nema provere po mreži.
- Izvedeno: Lapovo – Đeneral Janković gr. (372 km), 102 rastojanja stanica–granica.
- Izvedeno: Niš – Prahovo pristanište (196 km), 40 rastojanja stanica–granica.
- Izvedeno: Beograd ranžirna – Subotica gr. (200 km), 48 rastojanja stanica–granica.
- Izvedeno: Novi Sad ranžirna – Bečej (72 km), 18 rastojanja stanica–granica.
- Izvedeno: (pruga od 100 km, strana 34) (100 km), 16 rastojanja stanica–granica.
- Izvedeno: (pruga od 210 km, strana 37) (210 km), 24 rastojanja stanica–granica.
- Izvedeno: Beograd ranžirna – Vršac gr. (130 km), 4 rastojanja stanica–granica.

### Izvedena rastojanja (ST 34 uz DIUM)

| Stanica | Granica | Km | Odakle |
|---|---|---|---|
| Adrani | 620 Dimitrovgrad granica | 263 | Stalać – Požega (156 km): Adrani na km 84, između Kraljevo (km 76) i Dragačevo (km 143) |
| Adrani | 671 Prijepolje teretna granica | 234 | Stalać – Požega (156 km): Adrani na km 84, između Kraljevo (km 76) i Dragačevo (km 143) |
| Adrani | 676 Preševo granica | 314 | Stalać – Požega (156 km): Adrani na km 84, između Kraljevo (km 76) i Dragačevo (km 143) |
| Adrani | 678 Đeneral Janković granica | 293 | Stalać – Požega (156 km): Adrani na km 84, između Kraljevo (km 76) i Dragačevo (km 143) |
| Adrovac | 501 Šid granica | 357 | Beograd ranžirna – Niš (246 km): Adrovac na km 212, između Ćićevac (km 172) i Aleksinac (km 216) |
| Adrovac | 502 Bogojevo granica | 408 | Beograd ranžirna – Niš (246 km): Adrovac na km 212, između Ćićevac (km 172) i Aleksinac (km 216) |
| Adrovac | 591 Brasina granica | 411 | Beograd ranžirna – Niš (246 km): Adrovac na km 212, između Ćićevac (km 172) i Aleksinac (km 216) |
| Adrovac | 620 Dimitrovgrad granica | 144 | Beograd ranžirna – Niš (246 km): Adrovac na km 212, između Ćićevac (km 172) i Aleksinac (km 216) |
| Adrovac | 660 Kikinda granica | 438 | Beograd ranžirna – Niš (246 km): Adrovac na km 212, između Ćićevac (km 172) i Aleksinac (km 216) |
| Adrovac | 661 Vršac granica | 358 | Beograd ranžirna – Niš (246 km): Adrovac na km 212, između Ćićevac (km 172) i Aleksinac (km 216) |
| Adrovac | 676 Preševo granica | 195 | Beograd ranžirna – Niš (246 km): Adrovac na km 212, između Ćićevac (km 172) i Aleksinac (km 216) |
| Adrovac | 678 Đeneral Janković granica | 293 | Beograd ranžirna – Niš (246 km): Adrovac na km 212, između Ćićevac (km 172) i Aleksinac (km 216) |
| Adrovac | 711 Subotica granica | 428 | Beograd ranžirna – Niš (246 km): Adrovac na km 212, između Ćićevac (km 172) i Aleksinac (km 216) |
| Adrovac | 712 Horgoš granica | 452 | Beograd ranžirna – Niš (246 km): Adrovac na km 212, između Ćićevac (km 172) i Aleksinac (km 216) |
| Alibunar | 661 Vršac granica | 48 | Beograd ranžirna – Vršac gr. (130 km): Alibunar na km 82, između Pančevo varoš (km 45) i Vršac gr. (km 130) |
| Bački Jarak | 501 Šid granica | 141 | Novi Sad ranžirna – Bečej (72 km): Bački Jarak na km 20, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Bački Jarak | 502 Bogojevo granica | 110 | Novi Sad ranžirna – Bečej (72 km): Bački Jarak na km 20, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Bački Jarak | 591 Brasina granica | 195 | Novi Sad ranžirna – Bečej (72 km): Bački Jarak na km 20, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Bački Jarak | 620 Dimitrovgrad granica | 482 | Novi Sad ranžirna – Bečej (72 km): Bački Jarak na km 20, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Bački Jarak | 671 Prijepolje teretna granica | 436 | Novi Sad ranžirna – Bečej (72 km): Bački Jarak na km 20, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Bački Jarak | 676 Preševo granica | 533 | Novi Sad ranžirna – Bečej (72 km): Bački Jarak na km 20, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Bački Jarak | 678 Đeneral Janković granica | 606 | Novi Sad ranžirna – Bečej (72 km): Bački Jarak na km 20, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Bački Jarak | 711 Subotica granica | 130 | Novi Sad ranžirna – Bečej (72 km): Bački Jarak na km 20, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Bački Jarak | 712 Horgoš granica | 154 | Novi Sad ranžirna – Bečej (72 km): Bački Jarak na km 20, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Badnjevac | 501 Šid granica | 266 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Badnjevac | 502 Bogojevo granica | 317 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Badnjevac | 591 Brasina granica | 320 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Badnjevac | 620 Dimitrovgrad granica | 261 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Badnjevac | 660 Kikinda granica | 347 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Badnjevac | 661 Vršac granica | 267 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Badnjevac | 671 Prijepolje teretna granica | 316 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Badnjevac | 676 Preševo granica | 312 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Badnjevac | 678 Đeneral Janković granica | 359 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Badnjevac | 711 Subotica granica | 337 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Badnjevac | 712 Horgoš granica | 361 | Lapovo – Đeneral Janković gr. (372 km): Badnjevac na km 13, između Batočina (km 3) i Kragujevac (km 30) |
| Banatski Karlovac | 661 Vršac granica | 42 | Beograd ranžirna – Vršac gr. (130 km): Banatski Karlovac na km 88, između Pančevo varoš (km 45) i Vršac gr. (km 130) |
| Banatsko Miloševo polje | 660 Kikinda granica | 39 | (pruga od 210 km, strana 37) (210 km): Banatsko Miloševo polje na km 171, između Elemir (km 128) i Banatsko Veliko Selo gr. (km 210) |
| Banatsko Novo Selo | 661 Vršac granica | 69 | Beograd ranžirna – Vršac gr. (130 km): Banatsko Novo Selo na km 61, između Pančevo varoš (km 45) i Vršac gr. (km 130) |
| Beli Potok | 501 Šid granica | 147 | Beograd ranžirna – Vražogrnac (300 km): Beli Potok na km 18, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Beli Potok | 502 Bogojevo granica | 198 | Beograd ranžirna – Vražogrnac (300 km): Beli Potok na km 18, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Beli Potok | 591 Brasina granica | 201 | Beograd ranžirna – Vražogrnac (300 km): Beli Potok na km 18, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Beli Potok | 660 Kikinda granica | 228 | Beograd ranžirna – Vražogrnac (300 km): Beli Potok na km 18, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Beli Potok | 661 Vršac granica | 148 | Beograd ranžirna – Vražogrnac (300 km): Beli Potok na km 18, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Beli Potok | 711 Subotica granica | 218 | Beograd ranžirna – Vražogrnac (300 km): Beli Potok na km 18, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Beli Potok | 712 Horgoš granica | 242 | Beograd ranžirna – Vražogrnac (300 km): Beli Potok na km 18, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Beška | 502 Bogojevo granica | 120 | Beograd ranžirna – Subotica gr. (200 km): Beška na km 60, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Beška | 620 Dimitrovgrad granica | 432 | Beograd ranžirna – Subotica gr. (200 km): Beška na km 60, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Beška | 671 Prijepolje teretna granica | 386 | Beograd ranžirna – Subotica gr. (200 km): Beška na km 60, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Beška | 676 Preševo granica | 483 | Beograd ranžirna – Subotica gr. (200 km): Beška na km 60, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Beška | 678 Đeneral Janković granica | 556 | Beograd ranžirna – Subotica gr. (200 km): Beška na km 60, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Beška | 711 Subotica granica | 140 | Beograd ranžirna – Subotica gr. (200 km): Beška na km 60, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Beška | 712 Horgoš granica | 164 | Beograd ranžirna – Subotica gr. (200 km): Beška na km 60, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Bogutovačka Banja | 501 Šid granica | 357 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Bogutovačka Banja | 502 Bogojevo granica | 408 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Bogutovačka Banja | 591 Brasina granica | 411 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Bogutovačka Banja | 620 Dimitrovgrad granica | 272 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Bogutovačka Banja | 660 Kikinda granica | 438 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Bogutovačka Banja | 661 Vršac granica | 358 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Bogutovačka Banja | 671 Prijepolje teretna granica | 259 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Bogutovačka Banja | 676 Preševo granica | 323 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Bogutovačka Banja | 678 Đeneral Janković granica | 268 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Bogutovačka Banja | 711 Subotica granica | 428 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Bogutovačka Banja | 712 Horgoš granica | 452 | Lapovo – Đeneral Janković gr. (372 km): Bogutovačka Banja na km 104, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Brodica | 501 Šid granica | 299 | Beograd ranžirna – Vražogrnac (300 km): Brodica na km 170, između Kaona (km 149) i Majdanpek (km 186) |
| Brodica | 502 Bogojevo granica | 350 | Beograd ranžirna – Vražogrnac (300 km): Brodica na km 170, između Kaona (km 149) i Majdanpek (km 186) |
| Brodica | 591 Brasina granica | 353 | Beograd ranžirna – Vražogrnac (300 km): Brodica na km 170, između Kaona (km 149) i Majdanpek (km 186) |
| Brodica | 620 Dimitrovgrad granica | 366 | Beograd ranžirna – Vražogrnac (300 km): Brodica na km 170, između Kaona (km 149) i Majdanpek (km 186) |
| Brodica | 660 Kikinda granica | 380 | Beograd ranžirna – Vražogrnac (300 km): Brodica na km 170, između Kaona (km 149) i Majdanpek (km 186) |
| Brodica | 661 Vršac granica | 300 | Beograd ranžirna – Vražogrnac (300 km): Brodica na km 170, između Kaona (km 149) i Majdanpek (km 186) |
| Brodica | 671 Prijepolje teretna granica | 481 | Beograd ranžirna – Vražogrnac (300 km): Brodica na km 170, između Kaona (km 149) i Majdanpek (km 186) |
| Brodica | 676 Preševo granica | 417 | Beograd ranžirna – Vražogrnac (300 km): Brodica na km 170, između Kaona (km 149) i Majdanpek (km 186) |
| Brodica | 711 Subotica granica | 370 | Beograd ranžirna – Vražogrnac (300 km): Brodica na km 170, između Kaona (km 149) i Majdanpek (km 186) |
| Brodica | 712 Horgoš granica | 394 | Beograd ranžirna – Vražogrnac (300 km): Brodica na km 170, između Kaona (km 149) i Majdanpek (km 186) |
| Brusnik | 620 Dimitrovgrad granica | 265 | Niš – Prahovo pristanište (196 km): Brusnik na km 155, između Svrljig (km 42) i Prahovo (km 194) |
| Brusnik | 671 Prijepolje teretna granica | 542 | Niš – Prahovo pristanište (196 km): Brusnik na km 155, između Svrljig (km 42) i Prahovo (km 194) |
| Brusnik | 676 Preševo granica | 316 | Niš – Prahovo pristanište (196 km): Brusnik na km 155, između Svrljig (km 42) i Prahovo (km 194) |
| Brusnik | 678 Đeneral Janković granica | 414 | Niš – Prahovo pristanište (196 km): Brusnik na km 155, između Svrljig (km 42) i Prahovo (km 194) |
| Brvenik | 501 Šid granica | 401 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Brvenik | 502 Bogojevo granica | 452 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Brvenik | 591 Brasina granica | 455 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Brvenik | 620 Dimitrovgrad granica | 316 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Brvenik | 660 Kikinda granica | 482 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Brvenik | 661 Vršac granica | 402 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Brvenik | 671 Prijepolje teretna granica | 303 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Brvenik | 676 Preševo granica | 367 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Brvenik | 678 Đeneral Janković granica | 224 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Brvenik | 711 Subotica granica | 472 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Brvenik | 712 Horgoš granica | 496 | Lapovo – Đeneral Janković gr. (372 km): Brvenik na km 148, između Jošanička Banja (km 140) i Raška (km 157) |
| Bujanovac | 676 Preševo granica | 27 | Niš – Preševo gr. (161 km): Bujanovac na km 134, između Ristovac (km 125) i Preševo gr. (km 161) |
| Češljeva Bara | 501 Šid granica | 255 | Beograd ranžirna – Vražogrnac (300 km): Češljeva Bara na km 126, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Češljeva Bara | 502 Bogojevo granica | 306 | Beograd ranžirna – Vražogrnac (300 km): Češljeva Bara na km 126, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Češljeva Bara | 591 Brasina granica | 309 | Beograd ranžirna – Vražogrnac (300 km): Češljeva Bara na km 126, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Češljeva Bara | 660 Kikinda granica | 336 | Beograd ranžirna – Vražogrnac (300 km): Češljeva Bara na km 126, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Češljeva Bara | 661 Vršac granica | 256 | Beograd ranžirna – Vražogrnac (300 km): Češljeva Bara na km 126, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Češljeva Bara | 711 Subotica granica | 326 | Beograd ranžirna – Vražogrnac (300 km): Češljeva Bara na km 126, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Češljeva Bara | 712 Horgoš granica | 350 | Beograd ranžirna – Vražogrnac (300 km): Češljeva Bara na km 126, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Čonoplja | 501 Šid granica | 207 | (pruga od 100 km, strana 34) (100 km): Čonoplja na km 88, između Crvenka (km 61) i Sombor (km 100) |
| Čonoplja | 502 Bogojevo granica | 50 | (pruga od 100 km, strana 34) (100 km): Čonoplja na km 88, između Crvenka (km 61) i Sombor (km 100) |
| Čonoplja | 591 Brasina granica | 261 | (pruga od 100 km, strana 34) (100 km): Čonoplja na km 88, između Crvenka (km 61) i Sombor (km 100) |
| Čonoplja | 620 Dimitrovgrad granica | 548 | (pruga od 100 km, strana 34) (100 km): Čonoplja na km 88, između Crvenka (km 61) i Sombor (km 100) |
| Čonoplja | 661 Vršac granica | 308 | (pruga od 100 km, strana 34) (100 km): Čonoplja na km 88, između Crvenka (km 61) i Sombor (km 100) |
| Čonoplja | 671 Prijepolje teretna granica | 502 | (pruga od 100 km, strana 34) (100 km): Čonoplja na km 88, između Crvenka (km 61) i Sombor (km 100) |
| Čonoplja | 676 Preševo granica | 599 | (pruga od 100 km, strana 34) (100 km): Čonoplja na km 88, između Crvenka (km 61) i Sombor (km 100) |
| Čonoplja | 678 Đeneral Janković granica | 672 | (pruga od 100 km, strana 34) (100 km): Čonoplja na km 88, između Crvenka (km 61) i Sombor (km 100) |
| Čortanovci | 502 Bogojevo granica | 115 | Beograd ranžirna – Subotica gr. (200 km): Čortanovci na km 65, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Čortanovci | 620 Dimitrovgrad granica | 437 | Beograd ranžirna – Subotica gr. (200 km): Čortanovci na km 65, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Čortanovci | 671 Prijepolje teretna granica | 391 | Beograd ranžirna – Subotica gr. (200 km): Čortanovci na km 65, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Čortanovci | 676 Preševo granica | 488 | Beograd ranžirna – Subotica gr. (200 km): Čortanovci na km 65, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Čortanovci | 678 Đeneral Janković granica | 561 | Beograd ranžirna – Subotica gr. (200 km): Čortanovci na km 65, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Čortanovci | 711 Subotica granica | 135 | Beograd ranžirna – Subotica gr. (200 km): Čortanovci na km 65, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Čortanovci | 712 Horgoš granica | 159 | Beograd ranžirna – Subotica gr. (200 km): Čortanovci na km 65, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Debeljača | 620 Dimitrovgrad granica | 441 | (pruga od 210 km, strana 37) (210 km): Debeljača na km 69, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Debeljača | 660 Kikinda granica | 141 | (pruga od 210 km, strana 37) (210 km): Debeljača na km 69, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Debeljača | 671 Prijepolje teretna granica | 395 | (pruga od 210 km, strana 37) (210 km): Debeljača na km 69, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Debeljača | 676 Preševo granica | 492 | (pruga od 210 km, strana 37) (210 km): Debeljača na km 69, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Debeljača | 678 Đeneral Janković granica | 565 | (pruga od 210 km, strana 37) (210 km): Debeljača na km 69, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Grdelica | 501 Šid granica | 450 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grdelica | 502 Bogojevo granica | 501 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grdelica | 591 Brasina granica | 504 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grdelica | 620 Dimitrovgrad granica | 169 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grdelica | 660 Kikinda granica | 531 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grdelica | 661 Vršac granica | 451 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grdelica | 671 Prijepolje teretna granica | 446 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grdelica | 676 Preševo granica | 102 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grdelica | 678 Đeneral Janković granica | 282 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grdelica | 711 Subotica granica | 521 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grdelica | 712 Horgoš granica | 545 | Niš – Preševo gr. (161 km): Grdelica na km 59, između Leskovac (km 46) i Vranje (km 114) |
| Grljan | 620 Dimitrovgrad granica | 220 | Niš – Prahovo pristanište (196 km): Grljan na km 110, između Svrljig (km 42) i Prahovo (km 194) |
| Grljan | 671 Prijepolje teretna granica | 497 | Niš – Prahovo pristanište (196 km): Grljan na km 110, između Svrljig (km 42) i Prahovo (km 194) |
| Grljan | 676 Preševo granica | 271 | Niš – Prahovo pristanište (196 km): Grljan na km 110, između Svrljig (km 42) i Prahovo (km 194) |
| Grljan | 678 Đeneral Janković granica | 369 | Niš – Prahovo pristanište (196 km): Grljan na km 110, između Svrljig (km 42) i Prahovo (km 194) |
| Guberevac | 501 Šid granica | 316 | Lapovo – Đeneral Janković gr. (372 km): Guberevac na km 63, između Kragujevac (km 30) i Kraljevo (km 87) |
| Guberevac | 502 Bogojevo granica | 367 | Lapovo – Đeneral Janković gr. (372 km): Guberevac na km 63, između Kragujevac (km 30) i Kraljevo (km 87) |
| Guberevac | 591 Brasina granica | 370 | Lapovo – Đeneral Janković gr. (372 km): Guberevac na km 63, između Kragujevac (km 30) i Kraljevo (km 87) |
| Guberevac | 660 Kikinda granica | 397 | Lapovo – Đeneral Janković gr. (372 km): Guberevac na km 63, između Kragujevac (km 30) i Kraljevo (km 87) |
| Guberevac | 661 Vršac granica | 317 | Lapovo – Đeneral Janković gr. (372 km): Guberevac na km 63, između Kragujevac (km 30) i Kraljevo (km 87) |
| Guberevac | 671 Prijepolje teretna granica | 266 | Lapovo – Đeneral Janković gr. (372 km): Guberevac na km 63, između Kragujevac (km 30) i Kraljevo (km 87) |
| Guberevac | 678 Đeneral Janković granica | 309 | Lapovo – Đeneral Janković gr. (372 km): Guberevac na km 63, između Kragujevac (km 30) i Kraljevo (km 87) |
| Guberevac | 711 Subotica granica | 387 | Lapovo – Đeneral Janković gr. (372 km): Guberevac na km 63, između Kragujevac (km 30) i Kraljevo (km 87) |
| Guberevac | 712 Horgoš granica | 411 | Lapovo – Đeneral Janković gr. (372 km): Guberevac na km 63, između Kragujevac (km 30) i Kraljevo (km 87) |
| Jabuka | 620 Dimitrovgrad granica | 422 | (pruga od 210 km, strana 37) (210 km): Jabuka na km 50, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Jabuka | 660 Kikinda granica | 160 | (pruga od 210 km, strana 37) (210 km): Jabuka na km 50, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Jabuka | 671 Prijepolje teretna granica | 376 | (pruga od 210 km, strana 37) (210 km): Jabuka na km 50, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Jabuka | 676 Preševo granica | 473 | (pruga od 210 km, strana 37) (210 km): Jabuka na km 50, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Jabuka | 678 Đeneral Janković granica | 546 | (pruga od 210 km, strana 37) (210 km): Jabuka na km 50, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kačarevo | 620 Dimitrovgrad granica | 426 | (pruga od 210 km, strana 37) (210 km): Kačarevo na km 54, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kačarevo | 660 Kikinda granica | 156 | (pruga od 210 km, strana 37) (210 km): Kačarevo na km 54, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kačarevo | 671 Prijepolje teretna granica | 380 | (pruga od 210 km, strana 37) (210 km): Kačarevo na km 54, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kačarevo | 676 Preševo granica | 477 | (pruga od 210 km, strana 37) (210 km): Kačarevo na km 54, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kačarevo | 678 Đeneral Janković granica | 550 | (pruga od 210 km, strana 37) (210 km): Kačarevo na km 54, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kisač | 501 Šid granica | 136 | Beograd ranžirna – Subotica gr. (200 km): Kisač na km 105, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Kisač | 591 Brasina granica | 190 | Beograd ranžirna – Subotica gr. (200 km): Kisač na km 105, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Kisač | 620 Dimitrovgrad granica | 477 | Beograd ranžirna – Subotica gr. (200 km): Kisač na km 105, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Kisač | 661 Vršac granica | 237 | Beograd ranžirna – Subotica gr. (200 km): Kisač na km 105, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Kisač | 671 Prijepolje teretna granica | 431 | Beograd ranžirna – Subotica gr. (200 km): Kisač na km 105, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Kisač | 676 Preševo granica | 528 | Beograd ranžirna – Subotica gr. (200 km): Kisač na km 105, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Kisač | 678 Đeneral Janković granica | 601 | Beograd ranžirna – Subotica gr. (200 km): Kisač na km 105, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Kisač | 711 Subotica granica | 95 | Beograd ranžirna – Subotica gr. (200 km): Kisač na km 105, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Kisač | 712 Horgoš granica | 119 | Beograd ranžirna – Subotica gr. (200 km): Kisač na km 105, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Kljajićevo | 501 Šid granica | 203 | (pruga od 100 km, strana 34) (100 km): Kljajićevo na km 84, između Crvenka (km 61) i Sombor (km 100) |
| Kljajićevo | 502 Bogojevo granica | 54 | (pruga od 100 km, strana 34) (100 km): Kljajićevo na km 84, između Crvenka (km 61) i Sombor (km 100) |
| Kljajićevo | 591 Brasina granica | 257 | (pruga od 100 km, strana 34) (100 km): Kljajićevo na km 84, između Crvenka (km 61) i Sombor (km 100) |
| Kljajićevo | 620 Dimitrovgrad granica | 544 | (pruga od 100 km, strana 34) (100 km): Kljajićevo na km 84, između Crvenka (km 61) i Sombor (km 100) |
| Kljajićevo | 661 Vršac granica | 304 | (pruga od 100 km, strana 34) (100 km): Kljajićevo na km 84, između Crvenka (km 61) i Sombor (km 100) |
| Kljajićevo | 671 Prijepolje teretna granica | 498 | (pruga od 100 km, strana 34) (100 km): Kljajićevo na km 84, između Crvenka (km 61) i Sombor (km 100) |
| Kljajićevo | 676 Preševo granica | 595 | (pruga od 100 km, strana 34) (100 km): Kljajićevo na km 84, između Crvenka (km 61) i Sombor (km 100) |
| Kljajićevo | 678 Đeneral Janković granica | 668 | (pruga od 100 km, strana 34) (100 km): Kljajićevo na km 84, između Crvenka (km 61) i Sombor (km 100) |
| Knić | 501 Šid granica | 302 | Lapovo – Đeneral Janković gr. (372 km): Knić na km 49, između Kragujevac (km 30) i Kraljevo (km 87) |
| Knić | 502 Bogojevo granica | 353 | Lapovo – Đeneral Janković gr. (372 km): Knić na km 49, između Kragujevac (km 30) i Kraljevo (km 87) |
| Knić | 591 Brasina granica | 356 | Lapovo – Đeneral Janković gr. (372 km): Knić na km 49, između Kragujevac (km 30) i Kraljevo (km 87) |
| Knić | 660 Kikinda granica | 383 | Lapovo – Đeneral Janković gr. (372 km): Knić na km 49, između Kragujevac (km 30) i Kraljevo (km 87) |
| Knić | 661 Vršac granica | 303 | Lapovo – Đeneral Janković gr. (372 km): Knić na km 49, između Kragujevac (km 30) i Kraljevo (km 87) |
| Knić | 671 Prijepolje teretna granica | 280 | Lapovo – Đeneral Janković gr. (372 km): Knić na km 49, između Kragujevac (km 30) i Kraljevo (km 87) |
| Knić | 678 Đeneral Janković granica | 323 | Lapovo – Đeneral Janković gr. (372 km): Knić na km 49, između Kragujevac (km 30) i Kraljevo (km 87) |
| Knić | 711 Subotica granica | 373 | Lapovo – Đeneral Janković gr. (372 km): Knić na km 49, između Kragujevac (km 30) i Kraljevo (km 87) |
| Knić | 712 Horgoš granica | 397 | Lapovo – Đeneral Janković gr. (372 km): Knić na km 49, između Kragujevac (km 30) i Kraljevo (km 87) |
| Knjaževac | 620 Dimitrovgrad granica | 183 | Niš – Prahovo pristanište (196 km): Knjaževac na km 73, između Svrljig (km 42) i Prahovo (km 194) |
| Knjaževac | 671 Prijepolje teretna granica | 460 | Niš – Prahovo pristanište (196 km): Knjaževac na km 73, između Svrljig (km 42) i Prahovo (km 194) |
| Knjaževac | 676 Preševo granica | 234 | Niš – Prahovo pristanište (196 km): Knjaževac na km 73, između Svrljig (km 42) i Prahovo (km 194) |
| Knjaževac | 678 Đeneral Janković granica | 332 | Niš – Prahovo pristanište (196 km): Knjaževac na km 73, između Svrljig (km 42) i Prahovo (km 194) |
| Kobišnica | 620 Dimitrovgrad granica | 288 | Niš – Prahovo pristanište (196 km): Kobišnica na km 178, između Svrljig (km 42) i Prahovo (km 194) |
| Kobišnica | 671 Prijepolje teretna granica | 565 | Niš – Prahovo pristanište (196 km): Kobišnica na km 178, između Svrljig (km 42) i Prahovo (km 194) |
| Kobišnica | 676 Preševo granica | 339 | Niš – Prahovo pristanište (196 km): Kobišnica na km 178, između Svrljig (km 42) i Prahovo (km 194) |
| Kobišnica | 678 Đeneral Janković granica | 437 | Niš – Prahovo pristanište (196 km): Kobišnica na km 178, između Svrljig (km 42) i Prahovo (km 194) |
| Kolari | 501 Šid granica | 193 | Beograd ranžirna – Vražogrnac (300 km): Kolari na km 64, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Kolari | 502 Bogojevo granica | 244 | Beograd ranžirna – Vražogrnac (300 km): Kolari na km 64, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Kolari | 591 Brasina granica | 247 | Beograd ranžirna – Vražogrnac (300 km): Kolari na km 64, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Kolari | 660 Kikinda granica | 274 | Beograd ranžirna – Vražogrnac (300 km): Kolari na km 64, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Kolari | 661 Vršac granica | 194 | Beograd ranžirna – Vražogrnac (300 km): Kolari na km 64, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Kolari | 711 Subotica granica | 264 | Beograd ranžirna – Vražogrnac (300 km): Kolari na km 64, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Kolari | 712 Horgoš granica | 288 | Beograd ranžirna – Vražogrnac (300 km): Kolari na km 64, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Korman | 501 Šid granica | 352 | Beograd ranžirna – Niš (246 km): Korman na km 207, između Ćićevac (km 172) i Aleksinac (km 216) |
| Korman | 502 Bogojevo granica | 403 | Beograd ranžirna – Niš (246 km): Korman na km 207, između Ćićevac (km 172) i Aleksinac (km 216) |
| Korman | 591 Brasina granica | 406 | Beograd ranžirna – Niš (246 km): Korman na km 207, između Ćićevac (km 172) i Aleksinac (km 216) |
| Korman | 620 Dimitrovgrad granica | 149 | Beograd ranžirna – Niš (246 km): Korman na km 207, između Ćićevac (km 172) i Aleksinac (km 216) |
| Korman | 660 Kikinda granica | 433 | Beograd ranžirna – Niš (246 km): Korman na km 207, između Ćićevac (km 172) i Aleksinac (km 216) |
| Korman | 661 Vršac granica | 353 | Beograd ranžirna – Niš (246 km): Korman na km 207, između Ćićevac (km 172) i Aleksinac (km 216) |
| Korman | 676 Preševo granica | 200 | Beograd ranžirna – Niš (246 km): Korman na km 207, između Ćićevac (km 172) i Aleksinac (km 216) |
| Korman | 678 Đeneral Janković granica | 298 | Beograd ranžirna – Niš (246 km): Korman na km 207, između Ćićevac (km 172) i Aleksinac (km 216) |
| Korman | 711 Subotica granica | 423 | Beograd ranžirna – Niš (246 km): Korman na km 207, između Ćićevac (km 172) i Aleksinac (km 216) |
| Korman | 712 Horgoš granica | 447 | Beograd ranžirna – Niš (246 km): Korman na km 207, između Ćićevac (km 172) i Aleksinac (km 216) |
| Koševi | 620 Dimitrovgrad granica | 202 | Stalać – Požega (156 km): Koševi na km 23, između Kruševac (km 16) i Kraljevo (km 76) |
| Koševi | 671 Prijepolje teretna granica | 295 | Stalać – Požega (156 km): Koševi na km 23, između Kruševac (km 16) i Kraljevo (km 76) |
| Koševi | 676 Preševo granica | 253 | Stalać – Požega (156 km): Koševi na km 23, između Kruševac (km 16) i Kraljevo (km 76) |
| Koševi | 678 Đeneral Janković granica | 338 | Stalać – Požega (156 km): Koševi na km 23, između Kruševac (km 16) i Kraljevo (km 76) |
| Kovačica | 620 Dimitrovgrad granica | 446 | (pruga od 210 km, strana 37) (210 km): Kovačica na km 74, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kovačica | 660 Kikinda granica | 136 | (pruga od 210 km, strana 37) (210 km): Kovačica na km 74, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kovačica | 671 Prijepolje teretna granica | 400 | (pruga od 210 km, strana 37) (210 km): Kovačica na km 74, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kovačica | 676 Preševo granica | 497 | (pruga od 210 km, strana 37) (210 km): Kovačica na km 74, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kovačica | 678 Đeneral Janković granica | 570 | (pruga od 210 km, strana 37) (210 km): Kovačica na km 74, između Beograd ranžirna A (km 0) i Zrenjanin fabrika (km 116) |
| Kučevo | 501 Šid granica | 283 | Beograd ranžirna – Vražogrnac (300 km): Kučevo na km 154, između Kaona (km 149) i Majdanpek (km 186) |
| Kučevo | 502 Bogojevo granica | 334 | Beograd ranžirna – Vražogrnac (300 km): Kučevo na km 154, između Kaona (km 149) i Majdanpek (km 186) |
| Kučevo | 591 Brasina granica | 337 | Beograd ranžirna – Vražogrnac (300 km): Kučevo na km 154, između Kaona (km 149) i Majdanpek (km 186) |
| Kučevo | 620 Dimitrovgrad granica | 382 | Beograd ranžirna – Vražogrnac (300 km): Kučevo na km 154, između Kaona (km 149) i Majdanpek (km 186) |
| Kučevo | 660 Kikinda granica | 364 | Beograd ranžirna – Vražogrnac (300 km): Kučevo na km 154, između Kaona (km 149) i Majdanpek (km 186) |
| Kučevo | 661 Vršac granica | 284 | Beograd ranžirna – Vražogrnac (300 km): Kučevo na km 154, između Kaona (km 149) i Majdanpek (km 186) |
| Kučevo | 671 Prijepolje teretna granica | 465 | Beograd ranžirna – Vražogrnac (300 km): Kučevo na km 154, između Kaona (km 149) i Majdanpek (km 186) |
| Kučevo | 676 Preševo granica | 433 | Beograd ranžirna – Vražogrnac (300 km): Kučevo na km 154, između Kaona (km 149) i Majdanpek (km 186) |
| Kučevo | 711 Subotica granica | 354 | Beograd ranžirna – Vražogrnac (300 km): Kučevo na km 154, između Kaona (km 149) i Majdanpek (km 186) |
| Kučevo | 712 Horgoš granica | 378 | Beograd ranžirna – Vražogrnac (300 km): Kučevo na km 154, između Kaona (km 149) i Majdanpek (km 186) |
| Kumane | 660 Kikinda granica | 66 | (pruga od 210 km, strana 37) (210 km): Kumane na km 144, između Elemir (km 128) i Banatsko Veliko Selo gr. (km 210) |
| Kusadak | 620 Dimitrovgrad granica | 290 | Beograd ranžirna – Niš (246 km): Kusadak na km 66, između Mladenovac (km 51) i Ćićevac (km 172) |
| Kusadak | 676 Preševo granica | 341 | Beograd ranžirna – Niš (246 km): Kusadak na km 66, između Mladenovac (km 51) i Ćićevac (km 172) |
| Lovćenac | 501 Šid granica | 174 | Beograd ranžirna – Subotica gr. (200 km): Lovćenac na km 143, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Lovćenac | 591 Brasina granica | 228 | Beograd ranžirna – Subotica gr. (200 km): Lovćenac na km 143, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Lovćenac | 620 Dimitrovgrad granica | 515 | Beograd ranžirna – Subotica gr. (200 km): Lovćenac na km 143, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Lovćenac | 661 Vršac granica | 275 | Beograd ranžirna – Subotica gr. (200 km): Lovćenac na km 143, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Lovćenac | 671 Prijepolje teretna granica | 469 | Beograd ranžirna – Subotica gr. (200 km): Lovćenac na km 143, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Lovćenac | 676 Preševo granica | 566 | Beograd ranžirna – Subotica gr. (200 km): Lovćenac na km 143, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Lovćenac | 678 Đeneral Janković granica | 639 | Beograd ranžirna – Subotica gr. (200 km): Lovćenac na km 143, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Lovćenac | 711 Subotica granica | 57 | Beograd ranžirna – Subotica gr. (200 km): Lovćenac na km 143, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Lovćenac | 712 Horgoš granica | 81 | Beograd ranžirna – Subotica gr. (200 km): Lovćenac na km 143, između Novi Sad ranžirna (km 90) i Bačka Topola (km 159) |
| Lozovik-Saraorci | 620 Dimitrovgrad granica | 287 | Velika Plana – Smederevo (46 km): Lozovik-Saraorci na km 19, između Velika Plana (km 0) i Smederevo (km 46) |
| Lozovik-Saraorci | 671 Prijepolje teretna granica | 368 | Velika Plana – Smederevo (46 km): Lozovik-Saraorci na km 19, između Velika Plana (km 0) i Smederevo (km 46) |
| Lozovik-Saraorci | 676 Preševo granica | 338 | Velika Plana – Smederevo (46 km): Lozovik-Saraorci na km 19, između Velika Plana (km 0) i Smederevo (km 46) |
| Lozovik-Saraorci | 678 Đeneral Janković granica | 411 | Velika Plana – Smederevo (46 km): Lozovik-Saraorci na km 19, između Velika Plana (km 0) i Smederevo (km 46) |
| Mataruška Banja | 501 Šid granica | 349 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Mataruška Banja | 502 Bogojevo granica | 400 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Mataruška Banja | 591 Brasina granica | 403 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Mataruška Banja | 620 Dimitrovgrad granica | 264 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Mataruška Banja | 660 Kikinda granica | 430 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Mataruška Banja | 661 Vršac granica | 350 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Mataruška Banja | 671 Prijepolje teretna granica | 251 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Mataruška Banja | 676 Preševo granica | 315 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Mataruška Banja | 678 Đeneral Janković granica | 276 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Mataruška Banja | 711 Subotica granica | 420 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Mataruška Banja | 712 Horgoš granica | 444 | Lapovo – Đeneral Janković gr. (372 km): Mataruška Banja na km 96, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Melenci | 660 Kikinda granica | 73 | (pruga od 210 km, strana 37) (210 km): Melenci na km 137, između Elemir (km 128) i Banatsko Veliko Selo gr. (km 210) |
| Negotin | 620 Dimitrovgrad granica | 296 | Niš – Prahovo pristanište (196 km): Negotin na km 186, između Svrljig (km 42) i Prahovo (km 194) |
| Negotin | 671 Prijepolje teretna granica | 573 | Niš – Prahovo pristanište (196 km): Negotin na km 186, između Svrljig (km 42) i Prahovo (km 194) |
| Negotin | 676 Preševo granica | 347 | Niš – Prahovo pristanište (196 km): Negotin na km 186, između Svrljig (km 42) i Prahovo (km 194) |
| Negotin | 678 Đeneral Janković granica | 445 | Niš – Prahovo pristanište (196 km): Negotin na km 186, između Svrljig (km 42) i Prahovo (km 194) |
| Nova Pazova | 502 Bogojevo granica | 146 | Beograd ranžirna – Subotica gr. (200 km): Nova Pazova na km 34, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Nova Pazova | 620 Dimitrovgrad granica | 406 | Beograd ranžirna – Subotica gr. (200 km): Nova Pazova na km 34, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Nova Pazova | 671 Prijepolje teretna granica | 360 | Beograd ranžirna – Subotica gr. (200 km): Nova Pazova na km 34, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Nova Pazova | 676 Preševo granica | 457 | Beograd ranžirna – Subotica gr. (200 km): Nova Pazova na km 34, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Nova Pazova | 678 Đeneral Janković granica | 530 | Beograd ranžirna – Subotica gr. (200 km): Nova Pazova na km 34, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Nova Pazova | 711 Subotica granica | 166 | Beograd ranžirna – Subotica gr. (200 km): Nova Pazova na km 34, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Nova Pazova | 712 Horgoš granica | 190 | Beograd ranžirna – Subotica gr. (200 km): Nova Pazova na km 34, između Beograd ranžirna A (km 0) i Novi Sad ranžirna (km 90) |
| Novi Bečej | 660 Kikinda granica | 56 | (pruga od 210 km, strana 37) (210 km): Novi Bečej na km 154, između Elemir (km 128) i Banatsko Veliko Selo gr. (km 210) |
| Osipaonica stajalište | 620 Dimitrovgrad granica | 295 | Velika Plana – Smederevo (46 km): Osipaonica stajalište na km 27, između Velika Plana (km 0) i Smederevo (km 46) |
| Osipaonica stajalište | 671 Prijepolje teretna granica | 376 | Velika Plana – Smederevo (46 km): Osipaonica stajalište na km 27, između Velika Plana (km 0) i Smederevo (km 46) |
| Osipaonica stajalište | 676 Preševo granica | 346 | Velika Plana – Smederevo (46 km): Osipaonica stajalište na km 27, između Velika Plana (km 0) i Smederevo (km 46) |
| Osipaonica stajalište | 678 Đeneral Janković granica | 419 | Velika Plana – Smederevo (46 km): Osipaonica stajalište na km 27, između Velika Plana (km 0) i Smederevo (km 46) |
| Piskanja | 501 Šid granica | 396 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Piskanja | 502 Bogojevo granica | 447 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Piskanja | 591 Brasina granica | 450 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Piskanja | 620 Dimitrovgrad granica | 311 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Piskanja | 660 Kikinda granica | 477 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Piskanja | 661 Vršac granica | 397 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Piskanja | 671 Prijepolje teretna granica | 298 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Piskanja | 676 Preševo granica | 362 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Piskanja | 678 Đeneral Janković granica | 229 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Piskanja | 711 Subotica granica | 467 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Piskanja | 712 Horgoš granica | 491 | Lapovo – Đeneral Janković gr. (372 km): Piskanja na km 143, između Jošanička Banja (km 140) i Raška (km 157) |
| Podunavci | 620 Dimitrovgrad granica | 240 | Stalać – Požega (156 km): Podunavci na km 61, između Kruševac (km 16) i Kraljevo (km 76) |
| Podunavci | 671 Prijepolje teretna granica | 257 | Stalać – Požega (156 km): Podunavci na km 61, između Kruševac (km 16) i Kraljevo (km 76) |
| Podunavci | 676 Preševo granica | 291 | Stalać – Požega (156 km): Podunavci na km 61, između Kruševac (km 16) i Kraljevo (km 76) |
| Podunavci | 678 Đeneral Janković granica | 300 | Stalać – Požega (156 km): Podunavci na km 61, između Kruševac (km 16) i Kraljevo (km 76) |
| Predejane | 501 Šid granica | 462 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Predejane | 502 Bogojevo granica | 513 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Predejane | 591 Brasina granica | 516 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Predejane | 620 Dimitrovgrad granica | 181 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Predejane | 660 Kikinda granica | 543 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Predejane | 661 Vršac granica | 463 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Predejane | 671 Prijepolje teretna granica | 458 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Predejane | 676 Preševo granica | 90 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Predejane | 678 Đeneral Janković granica | 294 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Predejane | 711 Subotica granica | 533 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Predejane | 712 Horgoš granica | 557 | Niš – Preševo gr. (161 km): Predejane na km 71, između Leskovac (km 46) i Vranje (km 114) |
| Preševo | 676 Preševo granica | 7 | Niš – Preševo gr. (161 km): Preševo na km 154, između Ristovac (km 125) i Preševo gr. (km 161) |
| Prijevor | 620 Dimitrovgrad granica | 302 | Stalać – Požega (156 km): Prijevor na km 123, između Kraljevo (km 76) i Dragačevo (km 143) |
| Prijevor | 671 Prijepolje teretna granica | 195 | Stalać – Požega (156 km): Prijevor na km 123, između Kraljevo (km 76) i Dragačevo (km 143) |
| Prijevor | 676 Preševo granica | 353 | Stalać – Požega (156 km): Prijevor na km 123, između Kraljevo (km 76) i Dragačevo (km 143) |
| Prijevor | 678 Đeneral Janković granica | 332 | Stalać – Požega (156 km): Prijevor na km 123, između Kraljevo (km 76) i Dragačevo (km 143) |
| Rabrovo-Klenje | 501 Šid granica | 259 | Beograd ranžirna – Vražogrnac (300 km): Rabrovo-Klenje na km 130, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Rabrovo-Klenje | 502 Bogojevo granica | 310 | Beograd ranžirna – Vražogrnac (300 km): Rabrovo-Klenje na km 130, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Rabrovo-Klenje | 591 Brasina granica | 313 | Beograd ranžirna – Vražogrnac (300 km): Rabrovo-Klenje na km 130, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Rabrovo-Klenje | 660 Kikinda granica | 340 | Beograd ranžirna – Vražogrnac (300 km): Rabrovo-Klenje na km 130, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Rabrovo-Klenje | 661 Vršac granica | 260 | Beograd ranžirna – Vražogrnac (300 km): Rabrovo-Klenje na km 130, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Rabrovo-Klenje | 711 Subotica granica | 330 | Beograd ranžirna – Vražogrnac (300 km): Rabrovo-Klenje na km 130, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Rabrovo-Klenje | 712 Horgoš granica | 354 | Beograd ranžirna – Vražogrnac (300 km): Rabrovo-Klenje na km 130, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Rajac | 620 Dimitrovgrad granica | 273 | Niš – Prahovo pristanište (196 km): Rajac na km 163, između Svrljig (km 42) i Prahovo (km 194) |
| Rajac | 671 Prijepolje teretna granica | 550 | Niš – Prahovo pristanište (196 km): Rajac na km 163, između Svrljig (km 42) i Prahovo (km 194) |
| Rajac | 676 Preševo granica | 324 | Niš – Prahovo pristanište (196 km): Rajac na km 163, između Svrljig (km 42) i Prahovo (km 194) |
| Rajac | 678 Đeneral Janković granica | 422 | Niš – Prahovo pristanište (196 km): Rajac na km 163, između Svrljig (km 42) i Prahovo (km 194) |
| Ratina | 620 Dimitrovgrad granica | 249 | Stalać – Požega (156 km): Ratina na km 70, između Kruševac (km 16) i Kraljevo (km 76) |
| Ratina | 671 Prijepolje teretna granica | 248 | Stalać – Požega (156 km): Ratina na km 70, između Kruševac (km 16) i Kraljevo (km 76) |
| Ratina | 676 Preševo granica | 300 | Stalać – Požega (156 km): Ratina na km 70, između Kruševac (km 16) i Kraljevo (km 76) |
| Ratina | 678 Đeneral Janković granica | 291 | Stalać – Požega (156 km): Ratina na km 70, između Kruševac (km 16) i Kraljevo (km 76) |
| Ripanj | 501 Šid granica | 148 | Beograd ranžirna – Niš (246 km): Ripanj na km 19, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Ripanj | 502 Bogojevo granica | 199 | Beograd ranžirna – Niš (246 km): Ripanj na km 19, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Ripanj | 591 Brasina granica | 202 | Beograd ranžirna – Niš (246 km): Ripanj na km 19, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Ripanj | 660 Kikinda granica | 229 | Beograd ranžirna – Niš (246 km): Ripanj na km 19, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Ripanj | 661 Vršac granica | 149 | Beograd ranžirna – Niš (246 km): Ripanj na km 19, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Ripanj | 671 Prijepolje teretna granica | 345 | Beograd ranžirna – Niš (246 km): Ripanj na km 19, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Ripanj | 711 Subotica granica | 219 | Beograd ranžirna – Niš (246 km): Ripanj na km 19, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Ripanj | 712 Horgoš granica | 243 | Beograd ranžirna – Niš (246 km): Ripanj na km 19, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Rogljevo | 620 Dimitrovgrad granica | 276 | Niš – Prahovo pristanište (196 km): Rogljevo na km 166, između Svrljig (km 42) i Prahovo (km 194) |
| Rogljevo | 671 Prijepolje teretna granica | 553 | Niš – Prahovo pristanište (196 km): Rogljevo na km 166, između Svrljig (km 42) i Prahovo (km 194) |
| Rogljevo | 676 Preševo granica | 327 | Niš – Prahovo pristanište (196 km): Rogljevo na km 166, između Svrljig (km 42) i Prahovo (km 194) |
| Rogljevo | 678 Đeneral Janković granica | 425 | Niš – Prahovo pristanište (196 km): Rogljevo na km 166, između Svrljig (km 42) i Prahovo (km 194) |
| Samaila | 620 Dimitrovgrad granica | 269 | Stalać – Požega (156 km): Samaila na km 90, između Kraljevo (km 76) i Dragačevo (km 143) |
| Samaila | 671 Prijepolje teretna granica | 228 | Stalać – Požega (156 km): Samaila na km 90, između Kraljevo (km 76) i Dragačevo (km 143) |
| Samaila | 676 Preševo granica | 320 | Stalać – Požega (156 km): Samaila na km 90, između Kraljevo (km 76) i Dragačevo (km 143) |
| Samaila | 678 Đeneral Janković granica | 299 | Stalać – Požega (156 km): Samaila na km 90, između Kraljevo (km 76) i Dragačevo (km 143) |
| Sokolovica | 620 Dimitrovgrad granica | 250 | Niš – Prahovo pristanište (196 km): Sokolovica na km 140, između Svrljig (km 42) i Prahovo (km 194) |
| Sokolovica | 671 Prijepolje teretna granica | 527 | Niš – Prahovo pristanište (196 km): Sokolovica na km 140, između Svrljig (km 42) i Prahovo (km 194) |
| Sokolovica | 676 Preševo granica | 301 | Niš – Prahovo pristanište (196 km): Sokolovica na km 140, između Svrljig (km 42) i Prahovo (km 194) |
| Sokolovica | 678 Đeneral Janković granica | 399 | Niš – Prahovo pristanište (196 km): Sokolovica na km 140, između Svrljig (km 42) i Prahovo (km 194) |
| Sopot Kosmajski | 501 Šid granica | 168 | Beograd ranžirna – Niš (246 km): Sopot Kosmajski na km 39, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Sopot Kosmajski | 502 Bogojevo granica | 219 | Beograd ranžirna – Niš (246 km): Sopot Kosmajski na km 39, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Sopot Kosmajski | 591 Brasina granica | 222 | Beograd ranžirna – Niš (246 km): Sopot Kosmajski na km 39, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Sopot Kosmajski | 660 Kikinda granica | 249 | Beograd ranžirna – Niš (246 km): Sopot Kosmajski na km 39, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Sopot Kosmajski | 661 Vršac granica | 169 | Beograd ranžirna – Niš (246 km): Sopot Kosmajski na km 39, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Sopot Kosmajski | 671 Prijepolje teretna granica | 365 | Beograd ranžirna – Niš (246 km): Sopot Kosmajski na km 39, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Sopot Kosmajski | 711 Subotica granica | 239 | Beograd ranžirna – Niš (246 km): Sopot Kosmajski na km 39, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Sopot Kosmajski | 712 Horgoš granica | 263 | Beograd ranžirna – Niš (246 km): Sopot Kosmajski na km 39, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Stig | 501 Šid granica | 234 | Beograd ranžirna – Vražogrnac (300 km): Stig na km 105, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Stig | 502 Bogojevo granica | 285 | Beograd ranžirna – Vražogrnac (300 km): Stig na km 105, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Stig | 591 Brasina granica | 288 | Beograd ranžirna – Vražogrnac (300 km): Stig na km 105, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Stig | 660 Kikinda granica | 315 | Beograd ranžirna – Vražogrnac (300 km): Stig na km 105, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Stig | 661 Vršac granica | 235 | Beograd ranžirna – Vražogrnac (300 km): Stig na km 105, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Stig | 711 Subotica granica | 305 | Beograd ranžirna – Vražogrnac (300 km): Stig na km 105, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Stig | 712 Horgoš granica | 329 | Beograd ranžirna – Vražogrnac (300 km): Stig na km 105, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Stopanja | 620 Dimitrovgrad granica | 211 | Stalać – Požega (156 km): Stopanja na km 32, između Kruševac (km 16) i Kraljevo (km 76) |
| Stopanja | 671 Prijepolje teretna granica | 286 | Stalać – Požega (156 km): Stopanja na km 32, između Kruševac (km 16) i Kraljevo (km 76) |
| Stopanja | 676 Preševo granica | 262 | Stalać – Požega (156 km): Stopanja na km 32, između Kruševac (km 16) i Kraljevo (km 76) |
| Stopanja | 678 Đeneral Janković granica | 329 | Stalać – Požega (156 km): Stopanja na km 32, između Kruševac (km 16) i Kraljevo (km 76) |
| Sukovo | 501 Šid granica | 483 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Sukovo | 502 Bogojevo granica | 534 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Sukovo | 591 Brasina granica | 537 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Sukovo | 620 Dimitrovgrad granica | 18 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Sukovo | 660 Kikinda granica | 564 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Sukovo | 661 Vršac granica | 484 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Sukovo | 671 Prijepolje teretna granica | 479 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Sukovo | 676 Preševo granica | 253 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Sukovo | 678 Đeneral Janković granica | 351 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Sukovo | 711 Subotica granica | 554 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Sukovo | 712 Horgoš granica | 578 | Niš – Dimitrovgrad gr. (110 km): Sukovo na km 92, između Pirot (km 77) i Dimitrovgrad (km 104) |
| Suva Morava | 501 Šid granica | 484 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Suva Morava | 502 Bogojevo granica | 535 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Suva Morava | 591 Brasina granica | 538 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Suva Morava | 620 Dimitrovgrad granica | 203 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Suva Morava | 660 Kikinda granica | 565 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Suva Morava | 661 Vršac granica | 485 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Suva Morava | 671 Prijepolje teretna granica | 480 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Suva Morava | 676 Preševo granica | 68 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Suva Morava | 678 Đeneral Janković granica | 316 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Suva Morava | 711 Subotica granica | 555 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Suva Morava | 712 Horgoš granica | 579 | Niš – Preševo gr. (161 km): Suva Morava na km 93, između Leskovac (km 46) i Vranje (km 114) |
| Tabakovac | 620 Dimitrovgrad granica | 255 | Niš – Prahovo pristanište (196 km): Tabakovac na km 145, između Svrljig (km 42) i Prahovo (km 194) |
| Tabakovac | 671 Prijepolje teretna granica | 532 | Niš – Prahovo pristanište (196 km): Tabakovac na km 145, između Svrljig (km 42) i Prahovo (km 194) |
| Tabakovac | 676 Preševo granica | 306 | Niš – Prahovo pristanište (196 km): Tabakovac na km 145, između Svrljig (km 42) i Prahovo (km 194) |
| Tabakovac | 678 Đeneral Janković granica | 404 | Niš – Prahovo pristanište (196 km): Tabakovac na km 145, između Svrljig (km 42) i Prahovo (km 194) |
| Temerin | 501 Šid granica | 144 | Novi Sad ranžirna – Bečej (72 km): Temerin na km 23, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Temerin | 502 Bogojevo granica | 113 | Novi Sad ranžirna – Bečej (72 km): Temerin na km 23, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Temerin | 591 Brasina granica | 198 | Novi Sad ranžirna – Bečej (72 km): Temerin na km 23, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Temerin | 620 Dimitrovgrad granica | 485 | Novi Sad ranžirna – Bečej (72 km): Temerin na km 23, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Temerin | 671 Prijepolje teretna granica | 439 | Novi Sad ranžirna – Bečej (72 km): Temerin na km 23, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Temerin | 676 Preševo granica | 536 | Novi Sad ranžirna – Bečej (72 km): Temerin na km 23, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Temerin | 678 Đeneral Janković granica | 609 | Novi Sad ranžirna – Bečej (72 km): Temerin na km 23, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Temerin | 711 Subotica granica | 133 | Novi Sad ranžirna – Bečej (72 km): Temerin na km 23, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Temerin | 712 Horgoš granica | 157 | Novi Sad ranžirna – Bečej (72 km): Temerin na km 23, između Novi Sad ranžirna (km 0) i Žabalj (km 39) |
| Umčari | 501 Šid granica | 180 | Beograd ranžirna – Vražogrnac (300 km): Umčari na km 51, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Umčari | 502 Bogojevo granica | 231 | Beograd ranžirna – Vražogrnac (300 km): Umčari na km 51, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Umčari | 591 Brasina granica | 234 | Beograd ranžirna – Vražogrnac (300 km): Umčari na km 51, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Umčari | 660 Kikinda granica | 261 | Beograd ranžirna – Vražogrnac (300 km): Umčari na km 51, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Umčari | 661 Vršac granica | 181 | Beograd ranžirna – Vražogrnac (300 km): Umčari na km 51, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Umčari | 711 Subotica granica | 251 | Beograd ranžirna – Vražogrnac (300 km): Umčari na km 51, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Umčari | 712 Horgoš granica | 275 | Beograd ranžirna – Vražogrnac (300 km): Umčari na km 51, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Ušće | 501 Šid granica | 384 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Ušće | 502 Bogojevo granica | 435 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Ušće | 591 Brasina granica | 438 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Ušće | 620 Dimitrovgrad granica | 299 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Ušće | 660 Kikinda granica | 465 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Ušće | 661 Vršac granica | 385 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Ušće | 671 Prijepolje teretna granica | 286 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Ušće | 676 Preševo granica | 350 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Ušće | 678 Đeneral Janković granica | 241 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Ušće | 711 Subotica granica | 455 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Ušće | 712 Horgoš granica | 479 | Lapovo – Đeneral Janković gr. (372 km): Ušće na km 131, između Kraljevo (km 87) i Jošanička Banja (km 140) |
| Veliko Orašje | 620 Dimitrovgrad granica | 277 | Velika Plana – Smederevo (46 km): Veliko Orašje na km 9, između Velika Plana (km 0) i Smederevo (km 46) |
| Veliko Orašje | 671 Prijepolje teretna granica | 358 | Velika Plana – Smederevo (46 km): Veliko Orašje na km 9, između Velika Plana (km 0) i Smederevo (km 46) |
| Veliko Orašje | 676 Preševo granica | 328 | Velika Plana – Smederevo (46 km): Veliko Orašje na km 9, između Velika Plana (km 0) i Smederevo (km 46) |
| Veliko Orašje | 678 Đeneral Janković granica | 401 | Velika Plana – Smederevo (46 km): Veliko Orašje na km 9, između Velika Plana (km 0) i Smederevo (km 46) |
| Vitanovac | 501 Šid granica | 329 | Lapovo – Đeneral Janković gr. (372 km): Vitanovac na km 76, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitanovac | 502 Bogojevo granica | 380 | Lapovo – Đeneral Janković gr. (372 km): Vitanovac na km 76, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitanovac | 591 Brasina granica | 383 | Lapovo – Đeneral Janković gr. (372 km): Vitanovac na km 76, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitanovac | 660 Kikinda granica | 410 | Lapovo – Đeneral Janković gr. (372 km): Vitanovac na km 76, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitanovac | 661 Vršac granica | 330 | Lapovo – Đeneral Janković gr. (372 km): Vitanovac na km 76, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitanovac | 671 Prijepolje teretna granica | 253 | Lapovo – Đeneral Janković gr. (372 km): Vitanovac na km 76, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitanovac | 678 Đeneral Janković granica | 296 | Lapovo – Đeneral Janković gr. (372 km): Vitanovac na km 76, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitanovac | 711 Subotica granica | 400 | Lapovo – Đeneral Janković gr. (372 km): Vitanovac na km 76, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitanovac | 712 Horgoš granica | 424 | Lapovo – Đeneral Janković gr. (372 km): Vitanovac na km 76, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitkovac | 501 Šid granica | 321 | Lapovo – Đeneral Janković gr. (372 km): Vitkovac na km 68, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitkovac | 502 Bogojevo granica | 372 | Lapovo – Đeneral Janković gr. (372 km): Vitkovac na km 68, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitkovac | 591 Brasina granica | 375 | Lapovo – Đeneral Janković gr. (372 km): Vitkovac na km 68, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitkovac | 660 Kikinda granica | 402 | Lapovo – Đeneral Janković gr. (372 km): Vitkovac na km 68, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitkovac | 661 Vršac granica | 322 | Lapovo – Đeneral Janković gr. (372 km): Vitkovac na km 68, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitkovac | 671 Prijepolje teretna granica | 261 | Lapovo – Đeneral Janković gr. (372 km): Vitkovac na km 68, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitkovac | 678 Đeneral Janković granica | 304 | Lapovo – Đeneral Janković gr. (372 km): Vitkovac na km 68, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitkovac | 711 Subotica granica | 392 | Lapovo – Đeneral Janković gr. (372 km): Vitkovac na km 68, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vitkovac | 712 Horgoš granica | 416 | Lapovo – Đeneral Janković gr. (372 km): Vitkovac na km 68, između Kragujevac (km 30) i Kraljevo (km 87) |
| Vladičin Han | 501 Šid granica | 479 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladičin Han | 502 Bogojevo granica | 530 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladičin Han | 591 Brasina granica | 533 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladičin Han | 620 Dimitrovgrad granica | 198 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladičin Han | 660 Kikinda granica | 560 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladičin Han | 661 Vršac granica | 480 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladičin Han | 671 Prijepolje teretna granica | 475 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladičin Han | 676 Preševo granica | 73 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladičin Han | 678 Đeneral Janković granica | 311 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladičin Han | 711 Subotica granica | 550 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladičin Han | 712 Horgoš granica | 574 | Niš – Preševo gr. (161 km): Vladičin Han na km 88, između Leskovac (km 46) i Vranje (km 114) |
| Vladimirovac | 661 Vršac granica | 56 | Beograd ranžirna – Vršac gr. (130 km): Vladimirovac na km 74, između Pančevo varoš (km 45) i Vršac gr. (km 130) |
| Vlaško Polje | 501 Šid granica | 175 | Beograd ranžirna – Niš (246 km): Vlaško Polje na km 46, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Vlaško Polje | 502 Bogojevo granica | 226 | Beograd ranžirna – Niš (246 km): Vlaško Polje na km 46, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Vlaško Polje | 591 Brasina granica | 229 | Beograd ranžirna – Niš (246 km): Vlaško Polje na km 46, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Vlaško Polje | 660 Kikinda granica | 256 | Beograd ranžirna – Niš (246 km): Vlaško Polje na km 46, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Vlaško Polje | 661 Vršac granica | 176 | Beograd ranžirna – Niš (246 km): Vlaško Polje na km 46, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Vlaško Polje | 671 Prijepolje teretna granica | 372 | Beograd ranžirna – Niš (246 km): Vlaško Polje na km 46, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Vlaško Polje | 711 Subotica granica | 246 | Beograd ranžirna – Niš (246 km): Vlaško Polje na km 46, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Vlaško Polje | 712 Horgoš granica | 270 | Beograd ranžirna – Niš (246 km): Vlaško Polje na km 46, između Beograd ranžirna A (km 0) i Mladenovac (km 51) |
| Vranjska Banja | 501 Šid granica | 498 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vranjska Banja | 502 Bogojevo granica | 549 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vranjska Banja | 591 Brasina granica | 552 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vranjska Banja | 620 Dimitrovgrad granica | 217 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vranjska Banja | 660 Kikinda granica | 579 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vranjska Banja | 661 Vršac granica | 499 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vranjska Banja | 671 Prijepolje teretna granica | 494 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vranjska Banja | 676 Preševo granica | 54 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vranjska Banja | 678 Đeneral Janković granica | 330 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vranjska Banja | 711 Subotica granica | 569 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vranjska Banja | 712 Horgoš granica | 593 | Niš – Preševo gr. (161 km): Vranjska Banja na km 107, između Leskovac (km 46) i Vranje (km 114) |
| Vratarnica | 620 Dimitrovgrad granica | 213 | Niš – Prahovo pristanište (196 km): Vratarnica na km 103, između Svrljig (km 42) i Prahovo (km 194) |
| Vratarnica | 671 Prijepolje teretna granica | 490 | Niš – Prahovo pristanište (196 km): Vratarnica na km 103, između Svrljig (km 42) i Prahovo (km 194) |
| Vratarnica | 676 Preševo granica | 264 | Niš – Prahovo pristanište (196 km): Vratarnica na km 103, između Svrljig (km 42) i Prahovo (km 194) |
| Vratarnica | 678 Đeneral Janković granica | 362 | Niš – Prahovo pristanište (196 km): Vratarnica na km 103, između Svrljig (km 42) i Prahovo (km 194) |
| Vrčin | 501 Šid granica | 157 | Beograd ranžirna – Vražogrnac (300 km): Vrčin na km 28, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Vrčin | 502 Bogojevo granica | 208 | Beograd ranžirna – Vražogrnac (300 km): Vrčin na km 28, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Vrčin | 591 Brasina granica | 211 | Beograd ranžirna – Vražogrnac (300 km): Vrčin na km 28, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Vrčin | 660 Kikinda granica | 238 | Beograd ranžirna – Vražogrnac (300 km): Vrčin na km 28, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Vrčin | 661 Vršac granica | 158 | Beograd ranžirna – Vražogrnac (300 km): Vrčin na km 28, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Vrčin | 711 Subotica granica | 228 | Beograd ranžirna – Vražogrnac (300 km): Vrčin na km 28, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Vrčin | 712 Horgoš granica | 252 | Beograd ranžirna – Vražogrnac (300 km): Vrčin na km 28, između Beograd ranžirna A (km 0) i Kaona (km 149) |
| Vrnjačka Banja | 620 Dimitrovgrad granica | 232 | Stalać – Požega (156 km): Vrnjačka Banja na km 53, između Kruševac (km 16) i Kraljevo (km 76) |
| Vrnjačka Banja | 671 Prijepolje teretna granica | 265 | Stalać – Požega (156 km): Vrnjačka Banja na km 53, između Kruševac (km 16) i Kraljevo (km 76) |
| Vrnjačka Banja | 676 Preševo granica | 283 | Stalać – Požega (156 km): Vrnjačka Banja na km 53, između Kruševac (km 16) i Kraljevo (km 76) |
| Vrnjačka Banja | 678 Đeneral Janković granica | 308 | Stalać – Požega (156 km): Vrnjačka Banja na km 53, između Kruševac (km 16) i Kraljevo (km 76) |
| Žednik | 501 Šid granica | 205 | Beograd ranžirna – Subotica gr. (200 km): Žednik na km 174, između Bačka Topola (km 159) i Naumovićevo (km 183) |
| Žednik | 591 Brasina granica | 259 | Beograd ranžirna – Subotica gr. (200 km): Žednik na km 174, između Bačka Topola (km 159) i Naumovićevo (km 183) |
| Žednik | 620 Dimitrovgrad granica | 546 | Beograd ranžirna – Subotica gr. (200 km): Žednik na km 174, između Bačka Topola (km 159) i Naumovićevo (km 183) |
| Žednik | 660 Kikinda granica | 137 | Beograd ranžirna – Subotica gr. (200 km): Žednik na km 174, između Bačka Topola (km 159) i Naumovićevo (km 183) |
| Žednik | 671 Prijepolje teretna granica | 500 | Beograd ranžirna – Subotica gr. (200 km): Žednik na km 174, između Bačka Topola (km 159) i Naumovićevo (km 183) |
| Žednik | 676 Preševo granica | 597 | Beograd ranžirna – Subotica gr. (200 km): Žednik na km 174, između Bačka Topola (km 159) i Naumovićevo (km 183) |
| Žednik | 678 Đeneral Janković granica | 670 | Beograd ranžirna – Subotica gr. (200 km): Žednik na km 174, između Bačka Topola (km 159) i Naumovićevo (km 183) |
| Žednik | 711 Subotica granica | 26 | Beograd ranžirna – Subotica gr. (200 km): Žednik na km 174, između Bačka Topola (km 159) i Naumovićevo (km 183) |
| Žednik | 712 Horgoš granica | 50 | Beograd ranžirna – Subotica gr. (200 km): Žednik na km 174, između Bačka Topola (km 159) i Naumovićevo (km 183) |
