# Pregled: Ponude kupcima i cenovnik (27.11.2026)

Pregled koda, pravila i skripti za ponude i cenovnik, sa testovima na lokalnoj bazi `Planiranje_Proba` (`.\SQLEXPRESS2008R2`). Radna baza nije menjana.

## Ukratko

- **Nađeno:** 29 grešaka i slabih mesta.
  - **Ispravljeno:** 22.
  - **Otvoreno:** 6. Za njih treba odluka (odeljak „Otvoreno“).
  - **Zabeleženo bez ispravke:** 1, do kojeg sada ne može da se dođe.
- **Build:** projekat se gradi bez grešaka posle svih ispravki osim poslednje dve (ispravka 1b i jedan komentar). One nisu prevedene.
- **Testovi:** svi testovi iz odeljka „Testovi“ prošli su pre ispravki. Posle ispravki testovi nisu pušteni, jer je disk `t:\` (radni folder sesije) postao nedostupan i nijedna komanda više ne može da se pokrene. Spisak testova koje treba pustiti je u odeljku „Testovi posle ispravki“.
- **Proba baza:** još nije vraćena iz `Planiranje_Proba_pre_km.bak`.
- **Skripte:** `OP_036` i `OP_038` su izmenjene i ostaju idempotentne. Treba ih pustiti ponovo na radnoj bazi, kad se provere na Proba bazi.

Ništa nije commitovano.

## Obim

| Oblast | Šta je pregledano |
|---|---|
| Cenovnik | Uvoz xlsx, pojasi km i mase, interpolacija, koeficijenti, kalkulator na ekranu Cenovnik |
| Ponude | Unos predponude, preračun stavki, ručna cena, izbor artikla, usluge, čuvanje, status |
| Komercijalni km | DIUM, najbliža stanica, ST 34 uz DIUM, veze granica, odluke korisnika u `OP_036` |
| Slične ponude i fakture | Filteri, granice broja redova, ruta iz naziva artikla |
| Veza sa Job-om | Lista stavki ponude na ekranu Jobs, upis veze u `JobsRepo` |
| Skripte | `OP_034`–`OP_040` |

Pregled su radila tri paralelna pregleda (cenovnik, ponude, komercijalni km), a svaki nalaz je proveren u kodu pre ispravke.

## Testovi (pre ispravki, svi prošli)

| Test | Rezultat |
|---|---|
| Skripte `OP_034`–`OP_040`, svaka puštena dva puta | Drugi prolaz ne menja ništa. Zbir postojećih kolona `OP_MrezaVeza` i `OP_PrugaMesto` je isti pre i posle. |
| Cenovnik: uvoz dva puta i 23 slučaja obračuna | 23 od 23. Granični slučajevi: 0, 50, 50,01, 51, 700 i 700,01 km, negativan km, km bez vrednosti, 1200/1201/2399 t i 0 t. |
| RID rupe u cenovniku | Prijavljuju se. Ne popunjavaju se. |
| Koeficijenti (275 km, 2000 t) | 9.955 (2/3), 7.466 (1/2), 14.933 (1/1), 19.910 (4/3). Prazno-prazno daje upozorenje. |
| `Tacan` (trećine) | 0,6667 → 2/3, 1,3333 → 4/3 |
| Komercijalni km | DIUM, ST 34, najbliža stanica, unutrašnji parovi ST 34, tranzit 548 |
| NHM iz `tmpNHM` | 12.406 redova. RID po tarifnom razredu 2. |
| Forma Ponude | Čuvanje, ponovno otvaranje, mešovita osnova km, slične ponude sa Largo stavkama, slične fakture, automatski artikal |
| JOBS iz stavke ponude | NHM 28011000 → `dbo.NHM` ID 1 |

## Ispravljeno

### Cenovnik i unos brojeva

| # | Ozbiljnost | Greška | Primer | Ispravka | Fajl |
|---|---|---|---|---|---|
| 1 | Visoka | Decimalni broj sa tačkom čitao se kao hiljade | „50.5“ → 505, „0.6667“ → 6667. Važi za sva polja modula, i za koeficijente u Parametrima. | Jedna tačka je decimalni zarez, osim kad liči na hiljade (tri cifre iza, ispred 1–3 cifre bez vodeće nule) | `Forme/EkranOP.cs` (`DecimalIliNull`) |
| 1b | Srednja | Dopuna ispravke 1: „0.500“ se i dalje čitalo kao 500 | Koeficijent „0.500“ | Vodeća nula isključuje hiljade. **Nije prevedeno.** | `Forme/EkranOP.cs` |
| 2 | Srednja | Prazan red usred tabele cenovnika tiho je odsecao sve pojaseve ispod | Prazan red usred lista: pojasi ispod njega se ne uvoze, bez greške | Greška uvoza sa brojem reda | `Pravila/CenovnikUvoz.cs` |
| 3 | Niska | Greška u `Rollback` posle prekinute veze skrivala je pravu grešku | Pad mreže usred uvoza | `Rollback` u sopstvenom `try` | `Podaci/CenovnikRepo.cs`, `Podaci/PonudeRepo.cs` |
| 4 | Srednja | Bruto sa decimalnom tačkom čitao se kao drugi broj tona | „150.5“ → 1505 t, uz ispravnu cenu za pogrešnu masu | Tačka važi samo kao razdvajač hiljada („1.200“). Inače je greška. | `Forme/frmOPCenovnik.cs` (`Mase`) |
| 5 | Niska | „2000, “ (zarez dok se kuca sledeća masa) bilo je greška | Pri kucanju | Prazan deo se preskače | `Forme/frmOPCenovnik.cs` (`Mase`) |
| 6 | Niska | Bez cenovnika stavka nije pamtila km za cenu | Nema cenovnika RID za datum | Km za cenu se upisuje pre provere cenovnika | `Pravila/CenovnikObracun.cs` |

### Ponude

| # | Ozbiljnost | Greška | Primer | Ispravka | Fajl |
|---|---|---|---|---|---|
| 7 | Visoka | Nepotpun unos brisao je sve stavke prevoza, pa i ručne cene, artikle, ID i veze sa Job-om. Čuvanje je onda padalo sa „vezana za Job“. | Bruto „2000, x“ ili obrisana stanica 3 dok se bira druga | Stavke ostaju iz poslednjeg ispravnog unosa, a status kaže zašto. Čuvanje odbija nepotpun unos. Prazan bruto i dalje namerno briše stavke. | `Forme/frmOPPonude.cs` (`Preracunaj`, `Sacuvaj`) |
| 8 | Srednja | Brisanje jedne stavke uz bruto sa greškom brisalo je sve stavke prevoza | Bruto „2000, x“ pa „Obriši stavku“ | Prvo se traži ispravan bruto | `Forme/frmOPPonude.cs` (`ObrisiStavku`) |
| 9 | Srednja | Izmena u dijalogu gubila se kad se odloženi preračun (400 ms) završi dok je dijalog otvoren | Promena bruta pa odmah „Ručna cena…“ ili „Izaberi artikal…“ | Preračun se radi pre dijaloga. Izabrana ostaje ista stavka. | `Forme/frmOPPonude.cs` (`IzabranaStavka`) |
| 10 | Srednja | Izbor artikla brisao je sva upozorenja stavke, i ona o ceni i km | Upozorenje „koeficijent nije definisan“ nestaje posle izbora artikla | Uklanja se samo poruka o artiklu | `Forme/frmOPPonude.cs` (`IzaberiArtikal`, `OsveziArtikle`) |
| 11 | Srednja | Rezervni izbor artikla po stanicama zaobilazio je pravilo iz odeljka 6 specifikacije: stanica bez Largo veze ne dobija artikal | Stanica bez `IzvorniID` | Bez Largo veze nema predloga artikla | `Forme/frmOPPonude.cs` (`ArtikliZaRelaciju`) |
| 12 | Niska | Poruka „prikazane su najnovije“ kod sličnih ponuda pogađala je po broju redova | Tačno 3.000 nađenih: poruka iako nema više. Uz filter relacije: nema poruke iako je pregledano samo 50.000. | Čita se red više od granice (n + 1), a poruka kaže i kad je relacija tražena samo među najnovijim stavkama | `Podaci/PonudeSlicneRepo.cs`, `Forme/frmOPPonude.cs` |

### Komercijalni km

| # | Ozbiljnost | Greška | Primer | Ispravka | Fajl |
|---|---|---|---|---|---|
| 13 | Srednja | Opšte povezivanje granica po nazivu išlo je pre odluka korisnika i moglo je da ih pretekne, bez traga u izveštaju | Ako u bazi postoji „Kikinda granicna“, 660 se veže za nju, a ne za Banatsko Veliko Selo gr. (radna baza piše „granicna“, npr. „Đeneral Janković granicna“) | Odluke se primenjuju pre povezivanja po nazivu. Izveštaj „Odluka korisnika nije primenjena“ prijavljuje i vezu koja vodi na drugu stanicu. | `SQL/OP_036_KomercijalnaRastojanja.sql` |
| 14 | Srednja | Dva km za istu stanicu i granicu: važio je red koji baza vrati poslednji, bez reda u upitu | Dve šifre DIUM spojene u jednu stanicu, ili dodatna veza uz sopstvenu | Važi sopstveni DIUM red pre dodatnog, pa manji ID. Nov izveštaj „Stanica ima dva km za istu granicu“. | `Podaci/PonudeRepo.cs` (`KomRastojanja`), `OP_036` |
| 15 | Srednja | Odsečen naziv artikla (35 znakova) prihvatan je kao cela ruta | „NOVI SAD RANZIRNA-RADINAC-SUBOTICA GR“ odsečeno na „…-SUBOTICA“: ruta završava u unutrašnjoj Subotici | Kad je naziv dug 34–35 znakova, a poslednja stanica je početak dužeg naziva stanice, ruta nije cela („naziv je možda odsečen“) | `Pravila/FaktureRuta.cs` |
| 16 | Niska | Naziv koji odgovara većem broju stanica zamenjivan je kraćim delom koji odgovara jednoj | Dvosmislen „Lozovik-Saraorci“ postajao je „Lozovik“ + „Saraorci“ | Dvosmislen naziv je nepoznat deo rute | `Pravila/FaktureRuta.cs` |
| 17 | Niska | Stavka sa dva pravca beležila je najslabiji izvor km oba pravca, iako je cena po pravcu 1 | Pravac 1 DIUM, pravac 2 najbliža stanica: stavka upisana kao „najbliža stanica“ | Izvor je izvor pravca 1. Upozorenje za pravac 2 kaže da ne utiče na cenu. | `Forme/frmOPPonude.cs` (`Preracunaj`) |
| 18 | Niska | Stanica odbačena zbog dve različite vrednosti ST 34 zadržavala je položaj na pruzi za pravilo „ista pruga“ | Sporna stanica na dve pruge | Sporna stanica nema položaj | `Pravila/KomercijalnoST34.cs` |
| 19 | Niska | Ispravljena šifra u CSV-u za ST 34 ostavljala je staru vezu sa stanicom | Ispravka šifre za Vitkovac ili Osipaonica | Promena šifre briše vezu, a korak 3 povezuje po novoj | `SQL/OP_038_KomercijalnaST34.sql` |

### Veza sa Job-om

| # | Ozbiljnost | Greška | Primer | Ispravka | Fajl |
|---|---|---|---|---|---|
| 20 | Visoka | Posao vezan za stavku posle otvaranja ekrana Jobs prikazivao se sa praznim poljem „Stavka ponude“, pa je čuvanje tiho uklanjalo vezu | Job napravljen iz Ponuda u drugom prozoru, pa izmena ETD na već otvorenom ekranu Jobs | Lista stavki se čita ponovo kad veza nije u njoj. Promena ili uklanjanje postojeće veze traži potvrdu. | `Forme/frmOPJobs.cs` |
| 21 | Srednja | Nov Job mogao je da se veže za stavku ponude koja nije spremna ni upisana, ili za uslugu | Lista nudi i ranije vezane stavke ponuda koje su se vratile u nacrt | Baza odbija novu vezu za ponudu koja nije spremna ni upisana, i za stavku koja nije prevoz. Postojeće veze se ne diraju. | `Podaci/JobsRepo.cs` (`VeziPonudu`) |

## Otvoreno (treba odluka)

| # | Ozbiljnost | Nalaz | Predlog |
|---|---|---|---|
| A | Srednja | **Kalkulator na ekranu Cenovnik računa samo po mrežnom km, a ponuda po komercijalnom.** Ista relacija daje dve cene. Primer: Subotica gr.–Radinac, jedan pravac: 9.528 u kalkulatoru, 9.955 u ponudi. | Kalkulator dobija izbor osnove km, sa komercijalnim kao podrazumevanim, kao u ponudi. |
| B | Niska | **Prikazani km i pojas se ne slažu na prvoj decimali.** Cena se računa od tačnog km zaokruženog naviše, a km se prikazuje na jednu decimalu. Primer: 270,04 km se prikazuje kao „270,0“, a pojas je 271–280. | Km zaokružiti na 0,1 pre zaokruživanja naviše, da se prikazano i naplaćeno slažu. Cena se menja samo za km do 0,05 iznad celog broja. |
| C | Srednja | **Granica bez veze sa stanicom računa se kao obična stanica.** Ako granična tačka nije povezana (dva kandidata ili pogrešna veza), njena stanica dobija km najbliže stanice umesto tranzita DIUM. Prati se samo upozorenje „najbliža stanica“. Primer, kad 660 nije povezana: Banatsko Veliko Selo gr.–Subotica gr. dobija 112 km (Kikinda) umesto 120 (tranzit). | Graničnu stanicu prepoznati i po šifri granice iz ST 34, a granici bez veze ne dati km najbliže stanice: stavka „nema komercijalnog km“ uz razlog. Pre toga treba pogledati izveštaj `OP_036` na radnoj bazi. |
| D | Niska | **Dva pravca bez rute za pravac 2 i dalje dobijaju cenu po pravcu 1.** To odgovara odluci „dva pravca se računaju po prvom pravcu“, ali stavka tada nema km pravca 2. | Potvrditi da je to željeno, ili tražiti rutu za oba pravca. |
| E | Niska | **Koeficijent se ne proverava.** `Tacan` prihvata koeficijent 0 ili negativan, a vrednost koja je do 0,0001 od trećine pretvara u trećinu. | Na ekranu Parametri odbiti koeficijent koji nije veći od nule. |
| F | Niska | **„gr“ varijante u nazivu artikla.** Ruta iz naziva artikla prepoznaje samo „ gr“ na kraju, a ne „granica“ i „granicna“, koje `OP_036` prepoznaje. Takođe, dva sidra DIUM nisu prava vrednost DIUM (dodatna stanica Crveni Krst i tranzit granica–granica). Simulacija pokazuje da nijedan deo pruge trenutno ne zavisi od njih. | Dodati varijante kad se pojavi takav artikal. Sidra za sada samo pratiti. |

Važenje cenovnika „VaziDo“ ima različito tumačenje (uključivo ili isključivo) na dva mesta, ali do te razlike sada ne može da se dođe. Zabeleženo je bez ispravke.

## Testovi posle ispravki (još nisu pušteni)

Na `Planiranje_Proba`, pa vratiti bazu iz `Planiranje_Proba_pre_km.bak`:

1. **Build.** Prevesti projekat (ispravka 1b još nije prevedena).
2. **Skripte.** `OP_036` i `OP_038` po dva puta. Očekuje se:
   - drugi prolaz ne menja ništa;
   - „Odluka korisnika nije primenjena“ je prazno;
   - „Stanica ima dva km za istu granicu“ je prazno;
   - izvedenih ST 34 vrednosti ima koliko i pre (479).
3. **Pravila:**
   - `Mase`: „2000, 2200“ daje dve mase; „2000, “ daje 2000; „1.200“ daje 1200; „150.5“ je greška; „x“ je greška.
   - `DecimalIliNull`: „50.5“ → 50,5; „0.500“ → 0,5; „0.6667“ → 0,6667; „1.200“ → 1200; „1,5“ → 1,5.
   - `FaktureRuta`: odsečen naziv „NOVI SAD RANZIRNA-RADINAC-SUBOTICA“ nije cela ruta, a pun naziv sa „SUBOTICA GR“ jeste.
4. **Forma Ponude:**
   - Bruto „2000, x“: stavke i ručna cena ostaju, a čuvanje odbija unos.
   - Obrisana stanica 3: stavke ostaju. Ponovo izabrana ista stanica: ručna cena ostaje.
   - Upozorenje o koeficijentu ostaje posle izbora artikla.
   - Ručna cena odmah posle promene bruta se ne gubi.
5. **Slične ponude:** poruka o odsecanju se pojavljuje samo kad nađenih ima više od 3.000.
6. **Jobs:**
   - Uklanjanje veze traži potvrdu.
   - Posao vezan u drugom prozoru prikazuje svoju stavku.
   - Veza sa stavkom nacrta se odbija.

## Izmenjeni fajlovi (nije commitovano)

- `Forme/EkranOP.cs`
- `Forme/frmOPCenovnik.cs`
- `Forme/frmOPPonude.cs`
- `Forme/frmOPJobs.cs`
- `Pravila/CenovnikUvoz.cs`
- `Pravila/CenovnikObracun.cs`
- `Pravila/FaktureRuta.cs`
- `Pravila/KomercijalnoST34.cs`
- `Podaci/CenovnikRepo.cs`
- `Podaci/PonudeRepo.cs`
- `Podaci/PonudeSlicneRepo.cs`
- `Podaci/JobsRepo.cs`
- `SQL/OP_036_KomercijalnaRastojanja.sql`
- `SQL/OP_038_KomercijalnaST34.sql`
