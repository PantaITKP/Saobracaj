# Osoblje: susreti na susednim stanicama i koliko ljudi treba

**Osnova:** isti test kao za lokomotive (11 JOBS-ova, 27 taskova, 22 rezi vožnje).
**Podaci:** pročitani samo SELECT-om iz baze Perftech_Beograd:
- `OP_TaskOsoblje` (radna mesta);
- `OP_Zadatak` (predloženi radnik);
- `OP_OsobljePlan` (kvalifikacije i matična stanica, 87 aktivnih).

Stornirani celi taskovi nisu brojani. **Aplikacija i baza nisu menjane.**

**Pravila računanja:**
- Susedne stanice su stanice do 10 km po mreži.
- Prelaz radnika se računa sa 50 km/h.
- Smena je najviše 12 h, od prvog početka do poslednjeg kraja.

## 1. Stanje danas

| | |
|---|---:|
| Radnih mesta (bez rezi) | 174 |
| Popunjeno | 133 (76%) |
| Prazno | 41 |
| Različitih ljudi u predlogu | **46** |
| Ljudi sa sukobom u rasporedu | 10 |

### Sukobi u predlogu (isti čovek na dva mesta)

Sukob ima 10 ljudi. Trojica (336, 364, 298) imaju obe vrste sukoba.

**Isti voz, 7 ljudi** (231, 398, 332, 336, 364, 298, 343). Isti čovek je pregledač pri predaji na stanici i, od istog minuta, vozovođa sledećeg dela tog voza. Preklapanje je 60 min. Ovo je pitanje pravila: da li vozovođa sme sam da odradi predaju pre polaska?

**Pravi sukob, 6 ljudi.** Čovek je u isto vreme na dva voza ili ne može da stigne:

| Radnik | Šta | Problem |
|---|---|---|
| 364 | vozovođa T13 Ruma→Niš 07:49–18:48 i vozovođa T7 Ruma 10:20 | u vozu je za Niš, preklapanje 508 min |
| 439 | vozovođa T30, T20 i T10 iz Pančeva | tri voza u isto veče |
| 336 | vozovođa T4 Kraljevo→Prijepolje do 18:50, pa T33 iz Kraljeva 18:26 | ne stiže, 177 min |
| 239 | vozovođa T17 Šid gr.→N. Beograd 05:00–10:56, pa pregledač na Šidu gr. 08:08 | u vozu je |
| 298 | vozovođa T18 do 14:01, pa pregledač T8 13:51 | 10 min |
| 376 | dva pregledača u Pančevu 16:01–17:01 i 16:32–17:32 | 29 min, ista stanica |

**Uzrok:** vremena radnih mesta se ne pomeraju kad se pomeri ETD taska. Primer: task 2 ima ETD 04:19, a mašinovođa je upisan od 02:00. Pogođeni su taskovi 2, 4 i 6–10. Na njih se zato i ne vezuju rezi vožnje. Na primer, rezi do Brasine stiže u 04:18, a mašinovođa je upisan od 03:00.

## 2. Koliko se osoblja susreće na susednim stanicama

Stanice do 10 km čine 5 čvorova:
- Novi Beograd + Beograd Centar;
- Niš + Niš ranžirna + Crveni Krst;
- Dimitrovgrad + Dimitrovgrad gr.;
- Šid + Šid gr.;
- Subotica gr. + Aleksandrovo predgrađe.

Na tim čvorovima, i na istoj stanici, radnici iste struke se smenjuju. Jedan završi predaju, a drugi u roku od 4 h počinje prijem.
- Takvih susreta ima **119**: dva različita čoveka, ili jedno popunjeno i jedno prazno mesto.
- Još **8** puta su dva čoveka iste struke istovremeno na susednim stanicama.

Stanično osoblje po čvoru (ljudi u predlogu / prazna mesta / koliko treba ako čvor ima zajednički tim u smeni od 12 h):

| Čvor | Pregledač: ljudi / prazno / treba | Manevrista: ljudi / prazno / treba |
|---|---|---|
| Novi Beograd + Beograd Centar | 3 / 0 / **2** | 3 / 4 / 4 |
| Niš + Niš ranž. + Crveni Krst | 1 / 0 / 3 | 3 / 0 / 4 |
| Dimitrovgrad + Dimitrovgrad gr. | 3 / 1 / **2** | 2 / 4 / 4 |
| Šid + Šid gr. | 2 / 0 / **1** | 2 / 2 / 2 |
| Subotica gr. + Aleks. predgrađe | 3 / 0 / **2** | 1 / 3 / 4 |
| Pančevo varoš | bez promene | 6 / 0 / **2** |
| Ruma | 2 / 0 / **1** | 3 / 0 / **2** |
| Stalać | 3 / 0 / **2** | bez promene |
| Kraljevo | 2 / 0 / **1** | 1 / 3 / 2 |

**Zaključak:** zajednički tim po čvoru oslobađa **12 ljudi** (7 pregledača i 5 manevrista) koji se sada „sreću“. Na istim čvorovima ostaje 20 praznih mesta za manevriste. Deo tih mesta mogu da popune upravo oslobođeni ljudi.

## 3. Koliko osoblja treba za ovaj dan

Sva mesta (i rezi za mašinovođe) ulančana su u smene: jedan čovek redom radi mesta do kojih stiže, u smeni do 12 h.

| Struka | Mesta | Smena (= ljudi) potrebno | Kvalifikovanih u bazi | Ljudi u predlogu |
|---|---:|---:|---:|---:|
| Mašinovođa (taskovi + 22 rezi) | 49 | **25** | 48 | 13 |
| Vozovođa | 27 | **17** | 22 | 17 |
| Pomoćnik mašinovođe | 12 | **9** | 10 | 6 |
| Pregledač kola | 54 | **15** | 16 | 18 |
| Manevrista | 54 | **22** | 18 | 17 |
| **Ukupno** | 196 | **88** | | 46 (sa sukobima) |

Kad se smene dodele stvarnim ljudima (kvalifikacija, put od matične stanice do početka najviše 3 h, jedna smena po čoveku), **pokriveno je 53 od 88 smena, a nedostaje 35**. Manjak je skoro sav u staničnim strukama i na udaljenim stanicama:

- **Manevristi (19):** Brasina gr., Bogojevo gr., Šid gr., Dimitrovgrad gr., Prijepolje teretna, Stalać, Niš, Niš ranžirna, Beograd Centar, Subotica gr.
- **Pregledači (9):** Brasina, Šabac, Šid gr., Dimitrovgrad gr., Niš, Niš ranž., Prijepolje, Vršac gr., Stalać.
- **Vozovođe / pomoćnici / mašinovođe (7):** Brasina gr., Prijepolje teretna, Dimitrovgrad, Niš.

Mašinovođa ima dovoljno (48 kvalifikovanih, a treba 25). Manevrista ima manje od potrebnog (18, a treba 22), još i pre puta.

## 4. Predlog: kako naći potrebno osoblje (odluka je tvoja)

1. **Prvo izračunati potrebu, pa tek onda tražiti ljude.**
   - Sada se svako mesto popunjava posebno, pa jedan čovek završi na dva mesta, a drugo ostane prazno.
   - Bolje je mesta prvo ulančati u smene po struci: najpre isti čvor, pa mesta do kojih se stiže. To daje broj „smena potrebno“ po čvoru i struci.
2. **Stanično osoblje (pregledač, manevrista) planirati po čvoru, a ne po stanici.**
   - Novi Beograd + Beograd Centar, Niš + ranžirna + Crveni Krst, Šid + Šid gr. itd. imaju zajednički tim u smeni.
   - Samo to oslobađa 12 ljudi na ovom testu.
3. **Vozno osoblje prati voz.**
   - Mašinovođa vozi rezi do voza, pa voz (npr. Novi Sad→Šabac pa Šabac→Ruma).
   - Posada ostaje na sledećem delu istog voza dok to smena dozvoljava (npr. T8 → T9 → T10 isti mašinovođa).
4. **Dodela ljudi smenama kao jedno rešenje.** Dodela treba da bude najmanji ukupni put od matične stanice, a ne „prvi slobodan“ po mestu. Redosled je od najređe kvalifikacije: pomoćnik, manevrista, pregledač, vozovođa, mašinovođa. Ljudi sa više kvalifikacija (npr. 298, 215, 140, 398) ostaju za kraj, da pokriju rupe.
5. **Smene koje ostanu bez čoveka su spisak potrebe.** To je „nedostaje X manevrista u čvoru Y od–do“. Takav spisak ide dispečeru za pozajmicu iz susednog čvora, prekovremeni rad ili teren (`Teren`/`TerenStanicaID` u OP_OsobljePlan, sada niko nije na terenu).
6. **Pre svega ovoga ispraviti dve greške:**
   - Vremena radnih mesta treba pomerati zajedno sa ETD taska.
   - Isti čovek ne sme dobiti preklopljena mesta na dva različita voza. Kod 6 ljudi to se sada dešava.

## 5. Ograničenja

- Prelaz 50 km/h i granica „do 3 h od matične“ su pretpostavke. Ne gledaju se odmor između smena, lekarski, ispiti ni stvarni red vožnje putničkih vozova.
- Ulančavanje je pohlepno (dobro, ali ne garantovano najmanje). Pravi minimum može biti za nekoliko smena manji.
- Ovo je jedan dan i jedan test. Za čvrst zaključak treba ponoviti na drugom izboru najava.
