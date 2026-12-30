# tmpJOBS – operativni plan iz poslova agenta

Forma **tmpJOBS** (`frmTmpJobsPlan`, Transport → Planiranje, pored JOBS) od poslova koje je agent upisao u `planiranje.tmpJobs` pravi predlog plana za narednih 6, 12 ili 24 h (ili ručno do 48 h): šta vozi koja lokomotiva, kojom trasom, kada i sa kim. Plan je samo predlog: ne pravi radni nalog, najavu, task ni smenu i ništa ne šalje. Čuva se u tabelama `planiranje.tmpPlan...`; tabele agenta, `OP_*` i `dbo` se samo čitaju (izuzetak je `OP_LokomotivaGps`, koju postojeći `GpsBaza` osvežava pri čitanju GPS-a, kao i na ostalim formama).

Napravljeno po zahtevu iz decembra 2026. (faze 1–9), dorađeno 25.12.2026. (dorada v2: posada, brzina i masa, poslovi bez ETD-a, voz umesto reži vožnje, deljenje voza, tekst) i 26.12.2026. (dorada v3: period, isključivanje lokomotiva, zatvori po koloseku, mašinovođa pre lokomotive, nova pretraga) i (dorada v4: automobili, kako osoblje stiže, smenjuje se i vraća, razlozi za neiskorišćene ljude). Dorada v5 (27–28.12.2026) dodaje dva izvora: „Plan iz najave“ i „Plan-Operatika“ (odeljak 1a). Dorade v6 (28–29.12.2026) i v7 (30.12.2026): strožiji odmor i dolazak, masa voza u Plan-Operatika, grafički prikaz, presedanje osoblja, razlog za svakoga bez povratka i nov izbor celih smena. Pravo pristupa je isto kao za „CIM poslovi (test)“ (`frmTmpJobs`).

## 1. Kako se koristi

| Radnja | Šta radi |
|---|---|
| Napravi plan | Čita sveže poslove i GPS, računa do 60 s i čuva **novu verziju**. Zaključani i ručni taskovi ostaju, uklonjeni se ne vraćaju. |
| Preračunaj | Isti taskovi, sveži podaci: vremena, osoblje i provere ponovo. |
| Poništi izmenu | Vraća poslednju ručnu izmenu (do 50 koraka, dok je forma otvorena). |
| Potvrdi plan | Zaključava verziju i upisuje ko i kada. Posle toga se menja samo nova verzija. |
| Period (6 / 12 / 24 h ili broj do 48) | Svaka izmena odmah pokreće nov račun i pravi novu verziju. Račun prekinut novom izmenom ne ostavlja verziju. |
| Isključi lokomotivu | Kvačica u spisku levo (desni klik: i razlog). Ako u planu ima zadatke, plan se odmah pravi ponovo; vraćanje takođe. Ako ima zaključane ili ručne zadatke, forma ih nabraja i traži potvrdu, a u novoj verziji se oslobađaju. |
| Prekini | Tokom računa zadržava najbolji plan do tada; tokom učitavanja odustaje. |

- **Plan:** levo lokomotive (ručna stanica važi 24 h, „Vrati na GPS“ je briše) i kartice posla; u sredini tekst po lokomotivama; desno poslovi u tri grupe: u planu, „Čeka mašinovođu“, nije u planu. Klik na jednom mestu označava isto na ostalima. Na užem ekranu je levi deo na početku sakriven.
- **Mapa plana:** boja je lokomotiva, isprekidano je reži, crveno je samo deo bez trase. Brojevi i trase su uvek vidljivi kad se izabere lokomotiva ili posao, a inače na većem zumu. „Kopiraj ad hoc zahteve“ kopira spisak; zahtev se ne šalje i ne upisuje.
- **Gantogram lokomotiva:** prevlačenje menja vreme ili lokomotivu, razvlačenje trajanje.
- **Prevoz osoblja:** gore automobili (mesto sa GPS-a, od kada je slobodan, kvačica „U planu“; ručno mesto važi `RUCNA_POZICIJA_H`), dole vožnje po stanicama sa vozačem i putnicima i ceo dan izabrane osobe. Vožnja može da se zaključa, da joj se promene vozilo, vozač i polazak ili da se doda kolega (`DijalogTmpVoznja`). Zaključavanjem se zaključavaju i ranije vožnje istog automobila.
- **Gantogram automobila:** po jedan red za svako vozilo koje vozi; službeni i svoj automobil.
- **Gantogram osoblja:** smene u pozadini, zadaci preko njih, nepopunjena mesta na dnu.
- **Grafički prikaz** (poseban prozor, v6): mapa u izabranom trenutku, vremenska traka po lokomotivama i po ljudima, grafikon pruge, tabla, slika i štampa A3. Uz smenu pišu sati od dolaska do kraja rada, a uz desnu ivicu „nema povratka“. „Zadrži“ čuva prikaz kad stigne nov plan.
- **Problemi:** neisplanirano sa razlogom, kršenja pravila, osoblje i podaci; dvoklik vodi na mesto u planu. „Znanje koje nedostaje“ je spisak pruga i serija koje bi pokrile najviše vozova iz grupe „Čeka mašinovođu“, po koristi.
- **Traka telegrama:** javlja se kad stigne ili se povuče telegram koji utiče na voz u planu, a plan ga ne uzima u obzir (provera na 5 min).

U tekstu je u pasusu lokomotive samo mašinovođa (ko, OJ, od kada, smena, produžena smena). Vozovođa, pomoćnik, pregledači i manevristi su u redu „Ostalo osoblje“ ispod pasusa, po stanicama. Razlozi za prazna mesta su u oblačiću zadatka i u tabu Problemi.

Zaključan ili ručno izmenjen deo voza zadržava u novoj verziji i ostale delove istog voza, inače kola ne bi stigla do njega.

Ručna izmena koja krši pravilo se prikazuje, a ne odbija. Odbija se samo ista osoba na dva mesta; ista lokomotiva ne može na dva mesta jer se vreme pomera, uz poruku.

## 1a. Tri izvora plana (dorada v5)

Izbor je na vrhu forme: **Plan | Plan iz najave | Plan-Operatika**. Tabovi, mapa, gantogrami, prevoz, problemi, izmene, tekst, štampa i potvrda rade isto za sva tri.

| Izvor (`tmpPlan.Izvor`) | Šta se prevozi | Ko bira lokomotivu i redosled |
|---|---|---|
| `CIM` – Plan | `planiranje.tmpJobs` | program |
| `NAJAVA` – Plan iz najave | `dbo.Najava`, automatski | program |
| `OPERATIKA` – Plan-Operatika | nalepljen tekst | korisnik, tekstom |

- Izvor je deo ključa posla (`IzvorPlana.Kljuc`), problema i izuzetka, jer se `tmpJobs.ID` i `Najava.ID` poklapaju. Nikad ne porediti samo `JobID` i `Grupa`.
- Svaki izvor ima svoj niz verzija i svoj period. Prelazak otvara poslednju verziju i ne računa ništa.
- Zajedničko je sve što je činjenica o stanju: isključene lokomotive i automobili, ručna mesta, parametri, nazivi u genitivu. Planovi su nezavisni: ista osoba ili lokomotiva sme da bude u sva tri.

### Plan iz najave

- **Ulaze** statusi 1–4 sa `PredvidjenoPrimanje` od „sada − dana unazad“ do kraja perioda. Status 4 ulazi i kad je primljen ranije. Najava bez predviđenog primanja ulazi ako je uneta u tom rasponu (prvi red u `NajavaLog`).
- **Ne ulaze** najave sa upisanom `StvarnaPredaja` i statusi 5–9. Statusi 5, 6 i 9 su u spisku „nije u planu“ sa statusom kao razlogom, a 7 i 8 se ne prikazuju.
- **Obavezno:** dve različite merodavne stanice koje postoje u `OP_Stanice`, bruto i broj kola. NHM i platilac su samo napomena. Šta fali, piše u spisku.
- **Merodavna stanica** je stanica najave ako je u Srbiji, inače granica (pravilo iz `JobsRepo.MerodavneNajave`); stanica „Nema“ znači da granice nema. ID se prevodi preko `OP_Stanice.IzvorniID` i `DuplikatOd`.
- **Masa** po kolima ispod `NAJAVA_MIN_T_PO_KOLIMA` ili iznad `NAJAVA_MAX_T_PO_KOLIMA`: „proveriti masu“, najava ne ulazi u plan. Program masu ne ispravlja.
- **tov. / praz.** se određuje po neto masi; `Tovareno` samo kad neta nema, jer u oko 5 % najava protivreči netu.
- `PredvidjenaPredaja` je rok: plan koji stiže kasnije nosi upozorenje. Datumi pre 1950. znače da vreme nije upisano.
- U tekstu je `ID` poslednje 4 cifre najave (261001 → `ID 1001`), a ceo broj kad dve najave u planu imaju iste 4. U bazi, tabelama i karticama je uvek ceo.

### Plan-Operatika

„Uzmi poslednji plan iz Planera“ (v7) stavlja u polje tekst poslednje sačuvane verzije iz Planera; samo ga čita. „Zalepi plan“ otvara pregled: levo tekst, desno zadaci, klik označava par. „Planiraj osoblje i trase“ pravi verziju. Tekst se čuva nepromenjen sa ispravkama (`tmpPlanOperatika`, `tmpPlanOperatikaStavka`), pa se pri dopuni ista mesta ne pitaju ponovo. Potvrđena stanica se pamti za sve (`tmpPlanOperatikaPojam`).

**Oblik teksta.** Jedan pasus je jedna lokomotiva ili više njih zajedno. Veličina slova, kvačice, ćirilica, vrsta navodnika i crtica, tvrdi razmaci i prelomi reda nisu važni.

| Šta | Primeri |
|---|---|
| početak pasusa | `185.681 –`, `lok. 647-103:`, `646.001/647.005 -` |
| prevoz | `prevlači 18 Ea tov. (ID 1584) do Valjeva`, `Iz Valjeva prevlači x Ua praz. (ID 1571/1591) do …`, `(Via Bogojevo)`, `nakon završetka carinskih formalnosti` (180 min) |
| reži | `Iz Rume ide reži do Subotice` |
| dve vučne | `zajedno sa lok. 647-001 prevlači …` |
| prevoz lokomotive | `… + lok. 647-103 do Rume`, `je lok. 185-691 zajedno sa 30 Ua tov. (ID 1578) prevlači do Rume` |
| manevra | `radi utovar / istovar / postavku / izvlačenje / izmenu … na IK „FIAT“`, `na 1. kolosek`, `po potrebi` |
| raspuštanje (v7) | `do Beograd ranžirne (20 Ea tov. ID 1806, raspustiti na 3. kolosek, park A)`: manevra u krajnjoj stanici, uvek „proveriti“ |
| napomene (v7) | `PLAN AKTIVNOSTI LOKOMOTIVA:`, `do Dragačeva (CA Požega)`, `na elektrificirani kolosek` |
| mesto van šifarnika (v7) | `Iz HIP-a`, `Iz Granexporta`: početna stanica najave kao predlog; `(Via Orlovat)`: duži naziv iz šifarnika kao predlog. Oba su „proveriti“, a potvrda se pamti |
| stajanje | `raspremljena u st. …`, `rasprema se do sutra u 06h`, `do 20h`, `do večeras`, `na poziv` |
| izbor stanice | `do Ralje/Mladenovca`: predlaže se prva, a izbor važi za ceo plan |

- Svako mesto je **prepoznato**, **proveriti** ili **nije prepoznato**; ništa ne nestaje. Sa neprepoznatim redovima se planira samo uz potvrdu.
- Rečenice o osoblju i prevozu koje je napisao program se preskaču po tačnom obliku (`TmpOperatikaTekst.Programska`). **Kad se menja rečenica u `TmpTekst`, menja se i taj obrazac.** Trajanja i vremena u zagradi, koja piše program, ne važe kao zadata.
- `ID` se traži samo u `dbo.Najava` (kratak broj po `BrojNajave`: tekuća godina, pa prethodna). Predata ili otkazana najava, ili druge stanice, broj kola, tov./praz. = „proveriti“. Od v7 ne traže potvrdu, a razlika piše uz zadatak: druga serija uz isti broj kola i stanice, deo obilaznog puta najave i manevra kola predatih u toj stanici u poslednjih 30 dana. Kad se tekst i najava razlikuju, važi tekst.
- Isti voz u pasusima dve lokomotive je jedan zadatak; kad se pasusi ne slažu, bira korisnik.
- `večeras` i `veče` = `OPERATIKA_VECE_H`, `sutra` bez sata = `OPERATIKA_SUTRA_H`. „Sutra“ se računa od početka plana.

**Raspored** (`TmpRasporedTeksta`) ne koristi ALNS: lokomotive, redosled, vozovi, `Via` i upisana vremena su zadati, a računaju se vremena, trase, osoblje i prevoz. Period je od početka do kraja poslednjeg zadatka, najviše 48 h. Zadatak bez mašinovođe ostaje na mestu („Čeka mašinovođu“). Što nije po pravilima a potiče iz teksta je „Upozorenje iz teksta“ i broji se odvojeno. Kad provera nađe da je program prekršio pravilo za čoveka, ta osoba se za to vreme isključuje sa te lokomotive (`TmpLjudi.Zabrane`) i raspored se ponavlja.

### Uporedi sa planom operatike

Dugme u Plan iz najave i Plan-Operatika. Odgovara na jedno pitanje: kad čovek i program imaju iste najave i iste lokomotive, po čemu se razlikuje raspored.

1. **Tekst:** poslednji plan iz Planera ili (otvorena, inače poslednja) verzija Plan-Operatika. Planer se samo čita.
2. **Pregled:** spisak najava i lokomotiva iz teksta sa kvačicama. Izbačeno ide iz oba plana. Predata ili otkazana najava ne može da se vrati; najava bez mase ulazi tek kad se masa upiše („Masa…“). Dodata najava ili lokomotiva ulazi samo u plan programa. Dole piše šta je izostavljeno i zašto.
3. **Račun:** oba plana iz istog, jednom pročitanog ulaza (`TmpPoredjenje`). Čovek: vozovi, lokomotive i redosled iz teksta. Program: samo šta se vozi, odakle i dokle, sa istom masom; ko vuče i kojim redom bira sam. Cilj je stanica do koje čovek dovodi najavu. Period je 24 h, granica `RACUN_MAX_S` za svaki plan.
4. **Rezultat** (`frmTmpPoredjenje`): zbirno, po najavi, po lokomotivi, traka. Dvoklik otvara zadatak u tom planu. „Proveri razlog“ ponavlja račun programa tako da izabranu najavu voze lokomotive iz plana čoveka i ispisuje da li je razlog tačan; bez toga piše „pretpostavka“. U kolonu „Zašto je čovek ovako uradio“ upisuje operatika.

Oba plana ostaju u bazi kao obične verzije sa oznakom „poređenje <datum>“, a razlozi i odgovori u `tmpPlanPoredjenje` i `tmpPlanPoredjenjeStavka` (OP_957). Isključene lokomotive, izuzeci i drugi planovi se ne menjaju: lokomotiva iz teksta koja je u bazi isključena koristi se u oba plana samo u memoriji.

Ograničenja koja treba znati pri čitanju:

- Vremena, ljude i automobile u oba plana računa program. Poredi se raspored, a ne stvarni dan.
- Manevre iz teksta u planu programa radi prva dizel lokomotiva iz spiska koja je u toj stanici i ima mašinovođu, inače lokomotiva iz teksta. Ako u 24 h nema mašinovođe, manevra ne ulazi, a voz koji je čeka ne kreće.
- Vozovi koje je čovek spojio su jedan prevoz i u planu programa. Program ne vozi sa tri lokomotive.
- Kad se usput menja sastav, u programu su to dva prevoza; posle prvog lokomotiva ima pauzu od 3 h, a u planu iz teksta nema.
- Ista relacija može u dva plana da dobije različito trajanje (druga istorija vožnji). Tada razlog piše „podatak je loš ili nedostaje“.

## 2. Kod

| Deo | Fajlovi |
|---|---|
| Račun, bez baze i ekrana | `Planiranje/TmpPlan/`: `TmpPlaner` (ulazna tačka), `TmpPoslovi` (redosled spiska), `TmpMreza` (rute, trase), `TmpZatvori` (zatvori po koloseku i smeru), `TmpVucnaMoc`, `TmpTrajanja`, `TmpAlgoritam` (dekoder rasporeda) i `TmpAlgoritam.Pretraga` (ALNS), `TmpPosada` (mašinovođa na lokomotivi: ista pravila za sve delove računa), `TmpSmene` (tabu izbor smena), `TmpZnanje` (šta kome nedostaje), `TmpDopuna` (vremena, manevra, stajanja), `TmpPomeranje` (kasniji polazak, deljenje i spajanje vožnje zbog posade), `TmpOsoblje` (ostalo osoblje), `TmpAutomobili` (gde koji automobil stoji), `TmpPutevi` (vremena po matrici puteva), `TmpIzborSmena` i `TmpHighs` (izbor celih smena i rešavač, v7), `TmpStanje` i `TmpGrafikonPruge` (grafički prikaz), `TmpOperatikaMasa` (masa voza iz teksta), `TmpPrevoz` (raspored vožnji), `TmpPrevozPlana` (veza prevoza i plana), `TmpPrikazPrevoza`, `TmpIzmenePrevoza` (ručne izmene), `TmpZadrzavanje` (preračun menja samo narušeno), `TmpNeiskorisceno` (ko nema posao i zašto voz čeka), `TmpProvera` i `TmpProveraPrevoza` (nezavisna provera), `TmpTekst` i `TmpGenitiv`, `TmpIzmene` |
| Izvori v5, bez baze i ekrana | `TmpNajave` (pravila za najave), `TmpOperatikaTekst` (rečenice), `TmpOperatikaStanice` (genitiv unazad), `TmpOperatika` (povezivanje, neslaganja, ispravke), `TmpRasporedTeksta` (raspored po tekstu); ulaz: `TmpPlaner.IzTeksta` |
| Baza | `Planiranje/Podaci/TmpPlanUlazRepo.cs` (čitanje), `TmpPlanNajavaRepo.cs` (najave), `TmpPlanOperatikaRepo.cs` (šifarnik za tekst, ispravke, pojmovi), `TmpPlanRepo.cs` (plan), `TmpPlanAutoRepo.cs` (automobili i matrica); GPS vozila: `GpsLokomotive.Automobili` |
| Forma | `Planiranje/Forme/frmTmpJobsPlan*.cs` (prevoz: `.Prevoz.cs`), `PregledTekstaPlana.cs`, `DijalogTmpZadatak.cs`, `DijalogTmpVoznja.cs`, `DijalogStanica.cs`, `DijalogOperatika.cs`, `TekstSaMestima.cs`; `Planiranje/Kontrole/KontrolaMapePlana.cs` |
| SQL | `Planiranje/SQL/OP_950_tmpPlan.sql`, pa `OP_951_tmpPlan_v2.sql`, pa `OP_952_tmpPlan_v3.sql`, pa `OP_953_tmpPlan_v4.sql`, pa `OP_954_tmpPlan_v5.sql`, pa `OP_955_tmpPlan_v6.sql`, pa `OP_956_tmpPlan_v7.sql`, pa `OP_957_tmpPlan_poredjenje.sql` (mogu da se puste više puta; prvo proba, pa COMMIT) |
| Matrica puteva | `Planiranje/Alati/PutAuto/` (računa se van aplikacije, sa mape; uputstvo u `README.md`) |
| Testovi | `Saobracaj.Planiranje.Tests` (bez baze) |

## 3. Kako algoritam radi

**Prevozi.** Grupa 1 je Stanica1 → Stanica2, grupa 2 Stanica2 → Stanica3, tranzit Stanica1 → Stanica3. Pripojeni poslovi, stanje `CEKA` i vremena starija od perioda ne ulaze. Grupa 2 čeka dolazak grupe 1 i svoj ETD. Bez ETD-a su kola koja već stoje spremna odmah, a kola koja dovozi ovaj plan tačno `STAJANJE_KOLA_BEZ_ETD_MIN` (3 h) posle dolaska; ako u to vreme ne staju postavka i izvlačenje, piše upozorenje; uz takav prevoz piše „ETD nije upisan – proveriti da li su kola spremna“. Prevoz bez stanice, mase ili broja kola se ne planira i dobija razlog.

**Početna pozicija.** Ručna stanica, pa poslednji GPS, pa šifarnik uz upozorenje. Dalje od 2 km od stanice lokomotiva prvo ide reži do najbliže. Voz sa kolima ne polazi pre `PRIPREMA_NA_POCETKU_MIN` od početka plana.

**Izbor posla.** Prvo posao iz stanice u kojoj je lokomotiva, bez obzira na prioritete. Reži vožnja dolazi u obzir tek kad takvog nema, i to do najbliže stanice sa izvodljivim poslom (najviše 250 km). Isto pravilo važi i tokom cele pretrage. U krajnjoj stanici prevoza lokomotiva stoji `PAUZA_MIN` (3 h); posle reži vožnje pauze nema.

**Voz umesto reži vožnje.** Pre svake reži vožnje traži se voz: na celom putu, na delu puta, uz obilazak do `OBILAZAK_UMESTO_REZI_KM`, pa prevoz lokomotive u drugom vozu. Provera je i u računu i posle njega, dok ima promena. Uz svaku preostalu reži vožnju u oblačiću piše „Zašto reži“.

**Brzina i masa.** Vmax je gornja granica: voz vozi najmanjom od brzina Vmax deonice, Vmax serije, `VMAX_TERETNOG_VOZA_KMH` i brzine iz tablice za tu masu i merodavni uspon. Masa je dozvoljena ako je red tablice ima bar u najmanjoj koloni; ispod nje podatka nema, pa voz ne može. Dve lokomotive su zbir × `FAKTOR_DVE_LOK`. Ispod `MIN_BRZINA_UPOZORENJE_KMH` voz ide uz upozorenje. Serija bez tablice (193) sme da vozi, uz „masa nije proverena“. Osovinsko opterećenje važi i za lokomotivu koja se prevozi.

**Pretežak voz.** Jedna lokomotiva, predaja na kraju kontaktne mreže, dve lokomotive, pa deljenje (najviše 6 delova, po stvarnim kolima iz teretnice). Delovi se biraju prema lokomotivama iz plana, mogu da budu različiti i svaki sme da vuku dve. Deo voza se ne šalje ako svi delovi ne stižu do kraja (`TmpProvera`: „deo voza“).

**Trajanje.** Osnova je istorija: prosek poslednjih 10 ispravnih prevoza bez ekstrema (ista trasa i par stanica; isti par; zbir deonica). Na 50 km i više istorijski red ne važi ako traje duže od `MAX_ODNOS_VOZ` (reži `MAX_ODNOS_REZI`) puta računatog vremena, jer je to stajanje upisano kao vožnja. Računato vreme je zbir km / brzina po deonicama + `DODATAK_POLAZAK_STAJANJE_MIN`; ne sadrži ukrštanja i čekanja, pa ne zamenjuje istoriju, ali se uzima kad je duže od nje (težak voz). Gde istorije nema: voz po brzini iz istorije te pruge, reži po računatom vremenu × koeficijent pruge (bar 10 vožnji) ili mreže. Izvor i računato vreme su u oblačiću. Keš je `tmpPlanVremeVoznje2`, jednom dnevno; `tmpPlanVremeVoznje` čita samo verzija pre dorade. Vreme ubrzanja i kočenja između deonica se ne računa.

**Trase.** Lanac trasa sa najmanje kilometara bez trase. Uzastopni delovi istog voza bez trase su jedan ad hoc zahtev.

**Prevoz lokomotive u vozu.** Zamenjuje reži vožnju kad voz ide istim putem i masa, dužina i osovinsko opterećenje dozvoljavaju. Lokomotiva sme da sačeka voz dok je ušteda veća od cene kašnjenja (najviše 6 h).

**Pretraga.** ALNS: iz rasporeda se izbaci 5–15 povezanih vozova (blizina, lanac jedne lokomotive, najskuplji, bez mašinovođe, slučajni), vraćaju se najjeftinije ili po žaljenju (regret-2, regret-3), a dekoder pravi nov raspored sa svim pravilima i mašinovođama. Težine postupaka se prilagođavaju, a lošije rešenje se prihvata po simuliranom kaljenju. Na svakih 100 koraka `TmpSmene` tabu pretragom menja smene (i lanac A od B, B od C), pa se raspored pravi ponovo sa tim ljudima. Šest uporednih lanaca ima fiksno seme; neparni prvo rešavaju deo po deo perioda (6 h, preklapanje 3 h), a parni ceo odjednom. Bira se rešenje sa više isplaniranih vozova, pa sa manjom ocenom.

**Mašinovođa.** Lokomotiva ne kreće, ni reži, dok mašinovođa ne dođe do nje (početak smene + put od OJ po matrici puteva + 10 min, najviše `MAX_CEKANJE_H`). Redosled od v4: svi redovni iz turnusa do 100 km, a tek onda dežurni i na poziv. Na redovnog lokomotiva čeka do `CEKANJE_REDOVNOG_H` (2 h); uz svakog na poziv piše zašto redovni nije mogao. Prednost ima ko pokriva ceo niz zadataka. Mora da zna seriju i put.

- Isti čovek ostaje do kraja smene. Na drugu lokomotivu prelazi samo kad na svojoj više nema posla, ili ne zna dalje prugu, a na novoj ima bar `MIN_VOZNJA_PRELAZ_H` vožnje. Pošto je lokomotivu pred kraj turnusa preuzela naredna smena, sme da odveze još jednu. Na lokomotivu sa koje je sišao u istoj smeni se ne vraća.
- **Smena redovnih** nije tačno u 07:00 i 19:00. Voz koji u krajnju stanicu stiže najkasnije 60 min posle kraja turnusa vozi ista posada do kraja. Inače je smena u poslednjoj pogodnoj stanici pre toga, najranije `SMENA_NAJRANIJE_MIN` pre kraja turnusa, a mesto se bira prema prevozu. Voz sme da čeka novu posadu do `SMENA_CEKA_POSADU_MIN`. Rad duži od 13 h je upozorenje.
- **Lokomotiva sa koje redovni prelazi** zauzeta je dok on zaista ne pređe, a ostatak istog voza vozi samo on ako zna put i stiže. „Redovni je mogao“ (uz čoveka na poziv) gleda se za ceo rad do prvog mesta gde ima vremena za primopredaju, a ne samo za prvih nekoliko minuta do stanice.
- **Odmor** (12 h) teče od dolaska u OJ: kraj vožnje + 10 min + put do OJ + 30 min za skretanje. Od toga se računa i najraniji polazak na sledeću smenu.
- **Duga pauza u istom dežurstvu** (8 h i više, odlazak kući) za prevoz i proveru je nova smena, pa traži odmor. Ostalo osoblje koje to prekrši raspoređuje se ponovo (`TmpPlaner.Osoblje`, `PauzaJeSmena`). Od v6 isto važi za mašinovođe već u pretrazi (`TmpPosada.DugaPauza`), a ko nema povratak u OJ ne kreće iz nje na novu smenu. Granica: isto dežurstvo se posle takve pauze ne koristi ponovo ni kad je odmor duži od 12 h, što je strože od pravila.
- **Dolazak** (v6): redovni dolazi najviše `DOLAZAK_PRE_PREUZIMANJA_MAX_H` pre preuzimanja, osim ko tu stanuje. Dežurnom i na poziv 12 h teče od dolaska u stanicu.
- Dežurni i na poziv rade najviše `MAX_RAD_POZIV_H`, pa odmaraju; red od više dana se deli po danima.
- Smena je samo u stanici (`VrstaMesta = 'stanica'`) i traje `PRIMOPREDAJA_MIN`. Vožnja se tada deli na dva zadatka.
- Posao koji prelazi kraj smene manje od `PRODUZENJE_SMENE_MAX_MIN` završava ista posada („produžena smena N min“).
- **Spoj bez znanja:** neprekidan deo do `SPOJ_BEZ_ZNANJA_KM` između dve pruge koje zna, na istoj vožnji, nije prepreka. Beleži se uz plan, u tekstu i kao upozorenje. Na početku ili kraju puta nije dozvoljen.
- **Čeka mašinovođu:** voz za koji postoji lokomotiva, a nema ko da ga vozi na celom putu. Ne broji se kao isplaniran i lokomotiva se zbog njega ne pomera. Piše predložena lokomotiva, od kada su kola spremna, gde i zašto nedostaje čovek.
- Vozovođa, pomoćnik, pregledač i manevrista se biraju posle; kad ih nema, piše NEDOSTAJE, a voz ostaje u planu.
- Preračun i svaka ručna izmena prvo spoje vožnju podeljenu zbog posade, pa je dele ponovo. Zadatak koji tada ostane bez mašinovođe je kršenje (ručni i zaključan: upozorenje). Mašinovođa iz tog plana računa se kao da je već krenuo iz OJ, pa ga preračun posle nekoliko minuta ne gubi; isto važi u novom planu za mašinovođe zaključanih i ručnih zadataka.

**Automobili.** Sva GPS vozila osim Cisterne i BG VAGON (njega GPS i ne vraća). Mesto je najbliža stanica; automobil dalje od `AUTO_STANICA_KM`, bez pozicije ili sa pozicijom starijom od `AUTO_GPS_MAX_H` ne koristi se dok korisnik ne upiše mesto. Ko vozi određuje „AUTO“ na formi Osoblje. Automobil je slobodan 10 min pošto poslednji čovek stigne i ostaje tamo gde ga je on ostavio.

**Put automobilom.** Aplikacija ne zove servis za puteve: čita gotovu matricu (`tmpPlanPutAuto`: km i minuti pri ograničenju, između svih parova stanica). Vreme = minuti / `AUTO_FAKTOR_BRZINE` + `AUTO_GUZVA_PCT` + 5 min za polazak i parkiranje, a u špicu radnog dana još `AUTO_GUZVA_SPIC_PCT` za deo kroz Beograd, Novi Sad i Niš. Provera na 67 GPS vožnji bez zadržavanja: stvarno vreme je 1,18 puta duže od vremena pri ograničenju (medijana), što odgovara faktoru 0,85. Kad se doda ili pomeri stanica, matricu treba ponovo izračunati.

**Prevoz osoblja.** Za svakoga: OJ → voz → (druga lokomotiva) → OJ. Načini: automobil koji već ide ili stoji u stanici (do `AUTO_MESTA` ljudi, usput pokupi kolegu uz skretanje do `AUTO_SKRETANJE_MAX_MIN`), naš voz kao putnik (do `LOK_PUTNIKA_MAX`, čekanje do `POVRATAK_CEKANJE_MIN`; usputno stajanje 5 min), kolega iz smene bez drugog posla, i na kraju predlog da ide svojim automobilom, sa povratkom po njega. `TmpPrevoz` umeće putovanja redom na najjeftiniji način, pa menja izbore; računa se i tokom pretrage lokomotiva, tako da mesto smene i izbor čoveka zavise od prevoza. Mašinovođa bez dolaska: voz ne ide. Bez povratka: samo upozorenje.

**Presedanje (v7).** Na povratku i na dolasku sme najviše jedno presedanje: automobil, naš voz i svoj automobil u bilo kom redosledu, uz čekanje do `PRESEDANJE_CEKANJE_MAX_MIN`, a na dolasku i sa rezervom od bar `PRESEDANJE_REZERVA_MIN`. Oba dela postoje ili nijedan. Kolega koji vozi druge sme da čeka do `KOLEGA_CEKA_MAX_MIN`, da skrene i da radi duže ako se automobil vraća do kraja smene, a za dvoje i više koji čekaju dolazi posebno. U tekstu piše „vraća se autom BG-… do Novog Sada, dalje autom BG-…“.

**Bez povratka (v7).** Pretraga za mašinovođu bez povratka proba raniji silazak, drugog čoveka ili drugu lokomotivu (`TmpAlgoritam.VratiLjude`) i uzima samo ono što je po istom poretku bolje; voz se zbog povratka ne izbacuje. Ko ipak ostane, ima konkretan razlog (koji automobil prolazi i zašto ne može, kada ide naš voz, koliko je daleko kolega) u Problemima, u danu osobe i u grafičkom prikazu, a voz nosi upozorenje. Lanac računa daje dva plana, a `TmpPlaner` bira po tačnom računu: kršenja, neisplanirani vozovi, zadaci bez mašinovođe, mašinovođe bez dolaska, pa bez povratka.

**Izbor celih smena (v7, `IZBOR_SMENA` = 1).** Posle pretrage, za do četiri najbolja rasporeda lokomotiva: `TmpIzborSmena` za svakog mašinovođu nabroji cele dozvoljene smene (pravila su iz `TmpPosada`), a rešavač HiGHS bira skup u kome je svaki deo vožnje pokriven najviše jednom i svaki čovek ima najviše jedan dan. Vremena, vozovi i lokomotive se ne menjaju, pa se posada može smeniti samo gde za to već ima vremena. Prevoz je tu procena. Šest različitih rešenja po krugu ide na tačan račun osoblja, prevoza i provere; ko ostane bez dolaska ili povratka dobija kaznu, a rešenja koja su već probana se preskaču. Novi raspored se uzima samo ako je po tačnoj oceni bolji, pa plan ne može da bude gori od dosadašnjeg izbora za isti raspored lokomotiva. Pretraga tada dobija 65 % granice računa umesto 80 %.

`highs.dll` (HiGHS 1.16.1, NuGet `Highs.Native`, licenca MIT, win-x86, bez drugih zavisnosti, 11 MB) stoji uz program: u `Saobracaj.csproj` je `Content` sa kopiranjem u izlazni folder. Kad je nema, plan se pravi na dosadašnji način i u Problemima piše „izbor smena“ sa razlogom.

**Ko nema posao i zašto voz čeka.** Uz svakog mašinovođu bez posla i svaki voz iz „Čeka mašinovođu“ u Problemima piše razlog, a zbirno koliko bi vozova krenulo kad bi otpalo samo znanje, samo raspored smena, samo zauzetost ljudi ili samo prevoz. Računa se sa zatvorima: ako je put zatvoren, gleda se znanje obilaska. Na kraju računa vozovi za koje postoje slobodna lokomotiva i slobodan čovek dopisuju se u plan, pa „slobodan čovek koji može“ treba da bude 0.

**Zatvori.** Telegram sa kolosekom važi po smeru vožnje: zatvoren kolosek kojim voz ide traži obilazak ili kasniji polazak, a zatvoren suprotan dodaje `ZATVOR_KOLOSEKA_DODATAK_MIN` i upozorenje. Desni kolosek je sa desne strane gledano od početka ka kraju pruge, a vozovi redovno idu desnim kolosekom u smeru vožnje (Saobraćajni pravilnik, paragraf.rs). Zato je `DESNI_KOLOSEK_RAST_STACIONAZE` = 1 (korisnik potvrdio 26.12.2026): od početka ka kraju pruge vozi se desnim, a nazad levim. Smer se čita iz rednog broja mesta na pruzi (RB). Na jednokolosečnoj pruzi zatvor važi ceo.

RB raste, a stacionaža opada ili stoji na 11 mesta (26.12.2026): pruga 101 Mala Krsna – odv. skr. 28; 102 Subotica – Subotica teretna; 104 Pančevo glavna – Pančevo varoš; 105 Požega teretna – Požega putnička (ista stacionaža); 106 odv. skr. – Kosovska Mitrovica sever; 116 Beograd ranžirna „A“ – rasputnica T; 132 Kikinda – Banatsko Veliko Selo; 133 odv. skr. 22 Senta – Senta; 139 Šabac – rasputnica 2 Šabac i rasputnica Donja Borina – državna granica; 142 odv. skr. 72 – odv. skr. 73 Kraljevo. Uglavnom stacionaža tu počinje ispočetka jer se kilometar meri od druge pruge. Dva koloseka ima samo Pančevo glavna – Pančevo varoš (19,3 → 18,2 km): po stacionaži bi smer bio obrnut, ali pruga i dalje ide od Beograda ka Vršcu, pa važi RB.

**Električna pod mrežom.** Svaki km dizel lokomotive pod mrežom košta `TEZINA_DIZEL_POD_MREZOM_KM`. Serija 193 je ravnopravna; bez tablice opterećenja ne ide u paru i nosi napomenu.

**Nezavisna provera.** `TmpProvera` posle svakog računa ponovo proverava stroga pravila, bez koda algoritma. Kršenje je u „Problemi“. `TmpProveraPrevoza` iz gotovog plana slaže dan svakog automobila i svakog čoveka: broj ljudi i vozač na svakom delu puta, da li je automobil tamo odakle kreće, vreme puta prema matrici, 10 min pre druge lokomotive, da niko nije na dva mesta, putnici u kabini, povratak po svoj automobil, odmor od dolaska u OJ i isključen automobil.

**Ponovljivost.** Isti ulaz daje isti plan. Pretraga se zaustavlja po broju koraka, a ne po satu. Izuzetak je računar na kome račun udari u granicu `RACUN_MAX_S`: tada se vraća najbolje rešenje do tada. To je redovno za 48 h.

## 4. Tabele (`planiranje`)

| Tabela | Sadržaj |
|---|---|
| `tmpPlan` | verzija: period, status, ko i kada, mere, `RowVer` |
| `tmpPlanLokomotiva` | početna pozicija i napomena lokomotive u verziji |
| `tmpPlanZadatak`, `tmpPlanZadatakTrasa`, `tmpPlanZadatakLok`, `tmpPlanZadatakJob` | taskovi, delovi puta po trasama, lokomotive i poslovi na tasku |
| `tmpPlanOsoblje` | mesta: osoba ili NEDOSTAJE sa razlogom, OJ, udaljenost, korak |
| `tmpPlanSpoj` | spojevi bez položenog znanja u verziji: mašinovođa, pruga, od, do, km (OP_952) |
| `tmpPlanLokIskljucena` | lokomotive isključene iz plana, sa razlogom (OP_952) |
| `tmpPlanProblem` | neisplanirano, kršenja, upozorenja |
| `tmpPlanAutomobil` | automobili u verziji: početno mesto, izvor, od kada je slobodan (OP_953) |
| `tmpPlanVoznja`, `tmpPlanVoznjaStanica`, `tmpPlanVoznjaPutnik` | vožnje automobila, mesta redom sa vozačem i putnici (OP_953) |
| `tmpPlanPutovanje` | kako svaka osoba stiže, prelazi i vraća se (OP_953) |
| `tmpPlanAutoPozicija`, `tmpPlanAutoIskljucen` | ručna mesta i isključeni automobili (OP_953) |
| `tmpPlanPutAuto`, `tmpPlanPutStanica` | matrica puteva i koordinate sa kojima je računata (OP_953) |
| `tmpPlanOperatika`, `tmpPlanOperatikaStavka` | nalepljen tekst uz verziju, početak i ispravke (OP_954) |
| `tmpPlanOperatikaPojam` | potvrđeni nazivi stanica iz teksta, za sve planove (OP_954) |
| `tmpPlanLokPozicija` | ručne pozicije lokomotiva |
| `tmpPlanIzuzetak` | uklonjeni taskovi i izostavljeni poslovi |
| `tmpPlanVremeVoznje2` | izračunata trajanja i koeficijenti (keš, OP_951) |
| `tmpPlanVremeVoznje` | keš verzije pre dorade v2; ostaje dok je neko koristi |
| `tmpPlanNazivStanice` | ispravljeni oblici naziva u tekstu |
| `tmpPlanParametar` | parametri |
| `tmpPlanDogadjaj` | istorija: ko je šta i kada menjao |

OP_954 dodaje i kolone `Izvor` (`tmpPlan`, `tmpPlanZadatakJob`, `tmpPlanProblem`, `tmpPlanIzuzetak`; stari redovi su `CIM`), `tmpPlanZadatakJob.Oznaka` (broj u tekstu) i `tmpPlanZadatak.TekstRB`, `Najranije`, `NaPoziv`. Jedinstveni ključevi verzije i izuzetka sadrže izvor.

## 5. Parametri (`tmpPlanParametar`)

Kolona `Izvor`: `KORISNIK` je zadao korisnik, `PROMPT` je početna vrednost iz zahteva, `CLAUDE` je izabrana pri izradi i treba je potvrditi. Promena važi od sledećeg „Napravi plan“ ili „Preračunaj“.

| Parametar | Vrednost | Izvor |
|---|---|---|
| `PERIOD_DANA`, `HORIZONT_H`, `PAUZA_MIN` | 15 dana, 24 h, 180 min | KORISNIK |
| `KRUG_1_KM`, `KRUG_2_KM`, `KRUG_3_KM` | 20, 50, 100 km | KORISNIK |
| `BROJ_PREVOZA`, `RUCNA_POZICIJA_H` | 10, 24 h | KORISNIK |
| `RACUN_MAX_S`, `MAX_REZI_KM_PO_POSLU` | 60 s, 250 km | PROMPT |
| `BRZINA_TABLICE_BEZ_VMAX_KMH`, `GPS_STANICA_KM` | 30 km/h, 2 km | PROMPT |
| `FAKTOR_DVE_LOK` | 0,9 | PROMPT |
| `ZADRZAVANJE_H` | 24 h; od dorade v2 se ne koristi | PROMPT |
| `EKSTREM_PCT`, `MIN_PREVOZA` | 40 %, 3 | PROMPT |
| `BRZINA_VOZ_KMH`, `BRZINA_REZI_KMH` | 40, 50 km/h | PROMPT |
| `MAX_CEKANJE_H`, `USPON_BEZ_PODATKA_PROMIL`, `MIN_DEO_PUTA_KM` | 6 h, 5 ‰, 30 km | CLAUDE |
| `MANEVRA_MIN`, `MANEVRA_KRUG_KM`, `RASPREMA_OD_H` | 120 min, 30 km, 4 h | CLAUDE |
| `BRZINA_PUTA_OSOBLJA_KMH`, `MAX_RAD_POZIV_H` | 50 km/h (od v4 samo kad nema matrice puteva), 12 h | CLAUDE |
| `CEKANJE_REDOVNOG_H`, `AUTO_MESTA` | 2 h, 5 | KORISNIK |
| `AUTO_FAKTOR_BRZINE`, `AUTO_GUZVA_PCT`, `AUTO_GUZVA_SPIC_PCT` | 0,85, 10 %, 30 % | PROMPT |
| `AUTO_SKRETANJE_MAX_MIN`, `AUTO_GPS_MAX_H`, `POVRATAK_CEKANJE_MIN`, `LOK_PUTNIKA_MAX` | 30 min, 24 h, 60 min, 2 | PROMPT |
| `SMENA_NAJRANIJE_MIN`, `SMENA_CEKA_POSADU_MIN` | 120, 60 min | PROMPT |
| `AUTO_STANICA_KM` | 5 km | CLAUDE |
| `TEZINA_REZI`, `TEZINA_KASNJENJE`, `TEZINA_STAJANJE` | 1 po km, 3 po h, 0,2 po h i danu stajanja | CLAUDE |
| `TEZINA_NEPREVEZEN`, `TEZINA_BEZ_MASINOVODJE` | 1000, 120 | CLAUDE |
| `PRODUZENJE_SMENE_MAX_MIN`, `SMENA_CEKANJE_MAX_MIN` | 60, 120 min | `PRODUZENJE…` KORISNIK, drugi PROMPT |
| `PRIPREMA_NA_POCETKU_MIN`, `DODATAK_POLAZAK_STAJANJE_MIN` | 60, 5 min | PROMPT |
| `SPREMNOST_BEZ_ETD_MIN` | 90 min; od dorade v3 se ne koristi (zamenjen sa `STAJANJE_KOLA_BEZ_ETD_MIN`) | PROMPT |
| `STAJANJE_KOLA_BEZ_ETD_MIN`, `ZATVOR_KOLOSEKA_DODATAK_MIN`, `SPOJ_BEZ_ZNANJA_KM` | 180 min, 15 min, 25 km | KORISNIK |
| `MIN_VOZNJA_PRELAZ_H` | 2 h | PROMPT |
| `DESNI_KOLOSEK_RAST_STACIONAZE` | 1 | KORISNIK (potvrđeno 26.12.2026) |
| `TEZINA_DIZEL_POD_MREZOM_KM`, `TEZINA_SMENJIVANJE` | 0,5 po km, 5 po smenjivanju | CLAUDE |
| `VMAX_TERETNOG_VOZA_KMH`, `MIN_BRZINA_UPOZORENJE_KMH` | 100, 25 km/h | PROMPT |
| `MAX_ODNOS_VOZ`, `MAX_ODNOS_REZI`, `OBILAZAK_UMESTO_REZI_KM` | 3, 2,5, 30 km | PROMPT |
| `PRIMOPREDAJA_MIN` | 10 min | CLAUDE |
| `TEZINA_SAT_BEZ_MASINOVODJE`, `TEZINA_PRELAZ_SMENE`, `TEZINA_SAT_VOZNJE` | 30 po h, 20, 1 po h | CLAUDE |
| `DOLAZAK_PRE_PREUZIMANJA_MAX_H` | 2 h (OP_955) | PROMPT |
| `PRESEDANJE_CEKANJE_MAX_MIN`, `PRESEDANJE_REZERVA_MIN`, `KOLEGA_CEKA_MAX_MIN` | 60, 30, 120 min (OP_956) | PROMPT |
| `IZBOR_SMENA` | 1 (OP_956; 0 = dosadašnji izbor) | PROMPT |
| `NAJAVA_MIN_T_PO_KOLIMA` | 8 t | PROMPT |
| `NAJAVA_MAX_T_PO_KOLIMA` | 125 t (u zahtevu 100; zglobna kola imaju i do 120 t) | NAJAVE |
| `OPERATIKA_VECE_H`, `OPERATIKA_SUTRA_H` | 19 h, 7 h | PROMPT |

## 6. Održavanje

- Nova kolona ili parametar: nova OP skripta samo sa dodavanjem (IF NOT EXISTS), jer deo korisnika može da radi sa starijom verzijom, i `TmpPlanRepo`.
- `SqlBulkCopy` uvek sa `CheckConstraints`, jer servisni i korisnički nalozi nemaju ALTER.
- Boje lokomotiva su u `BojeLokomotiva`; crvena se ne dodaje, jer znači „nedostaje trasa“.
- „Otvori u CIM poslovima“ poziva privatnu metodu `frmTmpJobs.OtvoriPosao(int)`; ako se preimenuje, forma ispisuje da se posao potraži u pretrazi.
- Mapa traži internet (Leaflet i OpenStreetMap), kao i postojeća mapa.
