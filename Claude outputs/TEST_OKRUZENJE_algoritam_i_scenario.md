# Test okruženje – algoritam i scenario poboljšanja

Datum: 11.12.2026 · Aplikacija: `Saobracaj.sln`, ekran **JOBS** → „Test: izbor najava“ · Kod: `Saobracaj/Planiranje/Podaci/TestOkruzenje.cs` (`NapraviZa`), dijalog `Forme/DijalogTestNajave.cs` · Osnova analize: `Reyultat.txt` (10.12.2026 22:58, 9 JOBS-ova).

---

## 1. Algoritam (kako nastaje Reyultat.txt)

Alat **ne izmišlja** pravila: svaki korak poziva istu logiku kao ekrani (Izbor rute, Predlog splita, Lokomotive za task, Popuni radna mesta, Ponuda osoblja), samo umesto čoveka uvek bira **prvi predlog**. Svaki korak je posebna transakcija; greška jednog taska se upiše u izveštaj i ide se dalje.

### Korak 0 – izbor i prenos najava
| Šta | Pravilo | Kod |
|---|---|---|
| Spisak najava | najave unete ili predviđene u periodu (−30/+30 dana), koje nisu u JOBS-u | `JobsRepo.AktuelneNajave` |
| „Popunjena“ | dve različite merodavne stanice (granica ako je stanica u inostranstvu) koje postoje u `OP_Stanice`, predviđeno primanje, bruto > 0, kola > 0, NHM, platilac | isto |
| Redosled | po broju najave rastuće (najstarija kreće prva) | `NapraviZa` |
| ETD | prvi pun sat posle sledećeg od trenutka pokretanja (u 22:58 → **00:00 sutra**), pa +60 min po poslu (>12 poslova +30 min) | `PrviEtd`, `KorakMin` |
| Prenos | `JobsRepo.PrenesiNajave(…, samo, etd)` – JOBS zadržava broj najave, jedan pravac S1 → S3; posao (OP_Posao) dobija ETD | |
| Pamćenje | ID-jevi puštenih najava se pamte u `%AppData%\Saobracaj\TestPusteneNajave.txt` | `ZapamtiPustene` |

### Korak 1 – početni task
`JobsRepo.NapraviPocetneTaskove(job)` – po jedan task po pravcu, bez rute (samo Od–Do). Pravac 2 kreće kad završi pravac 1.

### Korak 2 – ruta
1. Alternativne rute kao na ekranu Izbor rute: `Rutiranje.IzracunajSaZastojima` (3 alternative) → `ZadrziRazlicite` (razlika ≥ 20 km, najviše 5) → `KombinacijeTrasa.SaZastojima` (trase iz reda vožnje DispMain za bruto taska).
2. Rute se sortiraju po km, pa po km bez trase.
3. **Izbor:** prva ruta koja ima trase na svim deonicama (`KmBezTrase == 0`); ako nijedna nema – najkraća, i to je **problem u izveštaju**.
4. `TaskRepo.PromeniRutu` – upis rute; tu se automatski dodaju i radna mesta po vrsti taska (pravilo 8.15).

Linija u izveštaju: `Task N: Test: ruta R od M (km, trasa T, bez trase X km): stanice…`

### Korak 3 – split
1. **Mesta podele** = stanice gde se menja elektrifikacija susednih deonica (`PredlogSplita.PromeneElektrifikacije`, podatak `OP_Veze.Elektrificirana`). Nepoznata elektrifikacija ne deli.
2. **Bruto po delu** = `DeloviBruta(bruto, najmanja masa trase dela)`; deli se samo ako task nosi jednu najavu.
3. Nema promene i bruto staje → „bez splita“. Inače `PredlogSplita.Podeli` → `TaskRepo.Zameni` (stari task storniran, nastaju novi).
4. **Nema minimalne dužine dela** – svaka promena elektrifikacije daje novi task, i kad je deo dug 2 km.

Linija: `Split rute taska N → a, b, c (elektrifikacija se menja u: …); bruto delova: …`

### Korak 4 – lokomotive (svi taskovi svih JOBS-ova, po ETD-u)
1. GPS se čita jednom (`GpsLokomotive.Ucitaj`), a za svaki task veže za najbližu stanicu mreže.
2. Ponuda = `PonudaLokomotivaTaska.Izracunaj` – redosled: slobodne → vuča prema ruti (EL na elektrificiranoj, DZ ako ima deo bez mreže) → poznata lokacija → kašnjenje → vreme dolaska → km.
   Lokacija lokomotive: kraj prethodnog taska/posla → ručna stanica (u putu / rasformirana) → GPS → matična stanica → **nepoznata**.
3. **Izbor:** prva koja je slobodna + vuča odgovara + lokacija poznata + **ne kasni**. Ako takve nema: prva slobodna sa dobrom vučom (i kad kasni ili joj lokacija nije poznata), pa prva slobodna uopšte → **problem u izveštaju** („kasni X min“, „lokacija nije poznata“, „vuča ne odgovara“).
4. **Rezi vožnja** (pravilo sa ekrana Taskovi): ako lokomotiva nije u polaznoj stanici, `TaskRepo.PripremiReziVoznju` pravi rezi task (ruta + trase od lokacije do polazne stanice). Ako stiže posle ETD-a, **ETD taska se pomera** na dolazak rezi vožnje (i sledeći taskovi niza).
5. Delovi rezi vožnje bez trase → `ZatraziAdHocReziVoznje` **upisuje zahtev za ad hoc trasu** („zatražena“ / „zahtev već postoji (ID)“).
6. Jedna vučna po tasku; potisak se ne dodaje.

### Korak 5 – radna mesta
1. Vrsta taska iz stanica (`RadnaMestaTaska.PredlogVrste`): granica–granica = Tranzit, granica→ = Prijem GR/Predaja UN, →granica = Prijem UN/Predaja GR, inače Prijem UN/Predaja UN.
2. Mesta po pravilima `OP_TaskVrstaOsoblje` (OP_054): mašinovođa, vozovođa, pregledač prijem/predaja, 2 manevrista (osim tranzita), pomoćnik samo uz dizel; mašinovođa za svaku dodatnu lokomotivu.
3. Pravilo 8.20: manevrista drugog taska u istoj stanici i vremenu pokriva i ovaj task.
4. Dodaju se samo mesta koja nedostaju („dodato sada“ – najčešće pomoćnik posle dodele dizela).

### Korak 6 – radnici (zadatak PREDLOZEN, bez maila)
1. **Smene se simuliraju:** svaki aktivan radnik dobija u memoriji smenu za ceo period (plan raspoloživosti nije unet). Isključuju ga samo odsustva, drugi zadaci i kvalifikacije.
2. Ponuda po mestu kao u Ponudi osoblja: mašinovođa `Masinovodje` (serija lokomotive + pruge rute + 12 h rada), pregledači `Pregledaci`, ostali `ZaMesto`, mašinovođa dodatne lokomotive `ZaMasinovodjuLokomotive`.
3. **Izbor:** prvi kandidat koji `Prolazi`, nije vozač (prevoz se ne koristi) i:
   - stiže sa prethodnog mesta istog testa (km po grafu / `BRZINA_PRAZNE_VOZNJE_KMH`); preklapanje je dozvoljeno samo pregledaču i vozovođi u istoj ili susednoj stanici (pravilo 8.18);
   - nije već u istoj ulozi na istom poslu (jedinstven indeks zadatka).
4. Raniji predlozi ovog pokretanja ulaze u ponudu kao zauzetost (samo u memoriji).
5. Nema kandidata → problem sa **razlogom prvog u ponudi** i brojanje u „Nepopunjena radna mesta po razlogu“.

### Šta se upisuje u bazu (i ostaje posle „Test: obriši JOBS i taskove“)
| Upis | Briše ga dugme za brisanje? |
|---|---|
| OP_Jobs, OP_Posao, OP_Task (+stanice, lokomotive, osoblje), OP_Zadatak, OP_RezijskaVoznja, LOG, događaji | da |
| **Zahtevi za ad hoc trasu** (rezi vožnja) – `planiranje.OP_Trase`, AdHoc, status `ZAHTEV` | **ne** – ostaju posle brisanja (zato „zahtev već postoji (1460)…“) |
| `%AppData%\…\TestPusteneNajave.txt` | ne (namerno) |

---

## 2. Rezultat 10.12. 22:58 – osnovna merenja (baseline)

Test skup: najave **261786, 261788, 261791, 261792, 261793, 261794, 261795, 261801, 261803**.

| # | Merenje | Vrednost | Cilj |
|---|---|---|---|
| M1 | JOBS / taskova / rezi vožnji | 9 / 26 / 21 | – |
| M2 | Taskova po JOBS-u (prosek) | 2,9 (261791: 5, 261788: 4, 261792: 4) | ≤ 2 |
| M3 | Kratki taskovi (deo između dve promene elektrifikacije, ≈2–15 km) | **7** (7, 13, 18, 20, 23, 26, 32) | 0 |
| M4 | JOBS-ova sa delom rute bez trase / km bez trase | 5 / 550,7 km (261786: svih 311,9 km) | podatak |
| M5 | Lokomotiva bez poznate lokacije | 3 (185.717, 193.089, 193.099) | 0 |
| M6 | Taskova kojima je ETD pomeren zbog lokomotive / najveće pomeranje | 6 / **297 min** (task 8) | ≤ 60 min |
| M7 | Rezi vožnja duža od samog posla | task 44: Stalać → Kraljevo **367 km** (direktno 71 km, ali neelektrificirano) | – |
| M8 | Radnih mesta / popunjeno | 168 / 134 (**80 %**) | ≥ 95 % |
| M9 | Nepopunjeno: nije na lokaciji, bez AUTO / kvalifikacije / 12 h / zauzet | 22 / 7 / 1 / 1 (+ 4 „Preporučen“) | – |
| M10 | Problema u izveštaju | 47 | – |

---

## 3. Nalazi (šta rezultat pokazuje)

**N1 – Split pravi kratke taskove (najveći uzrok svega ostalog).** Deonice Novi Beograd – Beograd Centar, Sajlovo – NS lokoteretna – NS ranžirna, Crveni Krst – Niš i Dimitrovgrad gr. – Dimitrovgrad su u mreži neelektrificirane ili se razlikuju od susednih. Zato električni voz dobija umetnut dizel task od par km, sa svojom lokomotivom, rezi vožnjom i 6–7 radnih mesta. Posledica: task 26 (3 km) „potroši“ 185.717 u Dimitrovgradu, pa ga task 8 vuče 340 km nazad (kasni 297 min). *Uzrok: podatak elektrifikacije + nema minimalne dužine dela.*

**N2 – Rezi vožnja električne lokomotive ide okolo.** Task 4 (Kraljevo – Prijepolje, EL) dobija 4415130 iz Stalaća; pošto Stalać – Kraljevo nema mrežu, rezi vožnja ide 367 km preko Ćuprije i Požege. U praksi bi lokomotiva išla „mrtva“ u sastavu voza (task 3) ili bi ceo voz vukao dizel.

**N3 – Lokomotiva se bira i kad kasni satima.** Pravilo „prva slobodna sa dobrom vučom“ prihvata kašnjenje 172–297 min i pomera ETD; nema granice kašnjenja ni poređenja sa lokomotivom druge vuče koja je blizu.

**N4 – Lokacija lokomotive nepoznata** (3 lokomotive): nema GPS-a, matične ni ručne stanice → ponuda je bira „na slepo“ (0 km, bez rezi vožnje). *Podatak.*

**N5 – Pun sastav posade na svakom delu splita.** Svaki deo dobija 2 manevrista, oba pregledača i vozovođu, i tamo gde se samo menja lokomotiva (168 mesta za 9 vozova).

**N6 – Dugi task za jednog mašinovođu.** Task 24 NS ranžirna – Preševo gr. traje > 12 h („Posao je duži od 12 h“) – nema podele po radnom vremenu (smena posade).

**N7 – Radnici bez AUTO-a i bez prevoza (22 mesta).** Alat ne koristi par ni vozača iz Ponude osoblja.

**N8 – Pogrešan razlog „Preporučen“ (4 mesta).** Kandidat prolazi u ponudi, ali ga test odbije (već je na drugom mestu istog testa, npr. KECMAN BORKO u Rumi), a izveštaj ispiše razlog prvog u ponudi. *Greška izveštaja.*

**N9 – Jedan čovek na tri mesta istog taska** (GAZIBARIĆ: pregledač prijem + predaja + vozovođa na tasku 2). Dozvoljeno pravilom 8.18, ali treba potvrditi da je to željeno.

**N10 – Kvalifikacije** (serija 647, pruge M26, R11/R13, M29–M31, M6): mašinovođe bez upisanog poznavanja. *Podatak.*

**N11 – Test ostavlja zahteve za ad hoc trase u bazi** (~18 zahteva po pokretanju); brisanje ih ne briše.

**N12 – ETD „danas“ posle 22:00 pada na sutra** (pokretanje u 22:58 → 11.12. 00:00).

---

## 4. Scenario poboljšanja preko Claude-a (krug)

Jedan krug = jedna izmena pravila ili podatka, isto test skup, uporedivi brojevi.

| Korak | Ko | Šta |
|---|---|---|
| 1 | Vi | JOBS → **Test: obriši JOBS i taskove** |
| 2 | Vi | JOBS → **Test: izbor najava** → čekirati **isti test skup** (9 najava iz odeljka 2) → Napravi |
| 3 | Vi | Izveštaj sačuvati kao `Claude outputs\TestOkruzenje\Rezultat_<yyyyMMdd_HHmm>.txt` i napisati Claude-u: „krug N, rezultat je u fajlu“ (ili nalepiti) |
| 4 | Claude | Izračuna M1–M10, uporedi sa prethodnim krugom (tabela pre → posle), označi šta se popravilo i šta pokvarilo |
| 5 | Claude | Predloži **jednu** sledeću izmenu iz liste (odeljak 5): hipoteza, šta se menja u kodu ili podatku, koje merenje treba da se pomeri |
| 6 | Vi | Odluka: prihvatam / menjam / preskačem (pravila su vaša – npr. koliko km je „kratak deo“) |
| 7 | Claude | Izmena koda + build (Debug x64) + zapis u `docs\SPECIFIKACIJA_PLANIRANJE.md` (pravilo) i u ovaj fajl (dnevnik krugova); podatke (mreža, kvalifikacije, lokacije) menja korisnik ili SQL skripta koju pokreće korisnik |
| 8 | Vi | Zatvoriti aplikaciju pre build-a, pa nazad na korak 1 |

Pravila kruga:
- Test skup se ne menja dok ne kažete; nov skup = nov baseline.
- Jedna izmena po krugu, da se zna šta je pomerilo brojeve.
- Izmena pravila važi i za ekrane (alat koristi istu logiku) – zato se svaka dogovara.
- Brisanje i pravljenje radite vi u aplikaciji; Claude ne radi sa bazom.

---

## 5. Lista poboljšanja (predlog redosleda)

| # | Nalaz | Izmena | Vrsta | Odluka koju treba doneti | Očekivano |
|---|---|---|---|---|---|
| P1 | N1 | Proveriti elektrifikaciju deonica NBG–BG Centar, Sajlovo–NS lokoteretna–NS ranžirna, Crveni Krst–Niš, Dimitrovgrad gr.–Dimitrovgrad (`OP_Veze`) | podatak | ko ispravlja mrežu | M3 ↓, M6 ↓ |
| P2 | N1 | Predlog splita: deo kraći od **X km** se ne izdvaja (pripaja se susednom delu; vuča po dužem delu) | pravilo (kod) | koliko je X (predlog 25 km) | M3 → 0, M2 ↓, M8 ↓ broj mesta |
| P3 | N3 | Lokomotiva: granica kašnjenja (npr. 60 min); preko toga uzeti lokomotivu druge vuče koja stiže na vreme, ili ostaviti task bez lokomotive i prijaviti | pravilo | granica i šta kad nema | M6 ↓ |
| P4 | N2 | Električna lokomotiva do polazne stanice preko neelektrificiranog dela ide „mrtva“ u sastavu prethodnog taska istog JOBS-a umesto rezi vožnje okolo | pravilo | da li je to dozvoljeno u praksi | M7 ↓ |
| P5 | N5 | Vrsta taska „Promena lokomotive“ za deo nastao splitom rute: samo mašinovođa (+ pomoćnik uz dizel) | pravilo + OP_054 red | koja mesta | M8 ↓ broj mesta, ↑ % |
| P6 | N8 | Izveštaj: tačan razlog odbijanja („zauzet na tasku N u ovom testu“) | kod izveštaja | – | tačnost |
| P7 | N11 | Test ne pravi zahteve za ad hoc trasu (samo navede), ili ih briše dugme za brisanje | kod | koje od dva | čista baza |
| P8 | N7 | Radnik bez AUTO-a: koristiti par/vozača iz Ponude osoblja | kod | – | M9 ↓ |
| P9 | N6 | Task duži od 12 h: predlog smene posade (podela po radnom vremenu na stanici smene) | pravilo | stanice smene posade | M9 ↓ |
| P10 | N4, N10 | Matične/ručne stanice lokomotiva i poznavanje pruga/serija | podatak | ko unosi | M5 → 0 |
| P11 | N12 | ETD: posle 20:00 početak sutra u 06:00, ili izbor početka u dijalogu | kod | šta želite | – |
| P12 | N9 | Najviše 2 uloge po osobi na istom tasku | pravilo | da/ne | – |

**Predlog za krug 1: P2 (+ P1 ako mrežu možete brzo da proverite)** – najviše utiče na sve ostale brojeve.

---

## 6. Dnevnik krugova

| Krug | Datum | Izmena | M2 | M3 | M6 max | M8 % | M10 | Napomena |
|---|---|---|---|---|---|---|---|---|
| 0 | 10.12. 22:58 | baseline | 2,9 | 7 | 297 min | 80 % | 47 | 9 najava |
