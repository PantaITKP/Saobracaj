# Dorada: izbor mrežnog ili komercijalnog km u ponudi (26.11.2026)

**Za:** Claude Code · **Projekat:** `Saobracaj` · **Dopuna:** `SPECIFIKACIJA_PONUDE.md` (isti folder `Planiranje/docs/`)

Pročitaj prvo `SPECIFIKACIJA_PONUDE.md` (naročito odeljke 3, 4, 5, 6 i 12). Ovaj dokument je dopunjuje i ima prednost kad se razlikuje.

> **Napomena o izvođenju (26.11.2026):** brojevi skripti su pomereni za jedan, jer su `OP_034_Ponude` i `OP_035_FormePonude` već zauzeti: komercijalna rastojanja su `OP_036_KomercijalnaRastojanja.sql`, a kolone u ponudi `OP_037_PonudaKmOsnov.sql`. Stanje i nalazi su u `PROVERA_KOMERCIJALNO.md`.

## 1. Odluke korisnika

1. **Mrežni km se prikazuju korisniku svuda** u Planiranju kao i do sada. Ništa u postojećim ekranima, pravilima i podacima se ne menja.
2. **Komercijalni km** (tarifna rastojanja po DIUM) koriste se **samo pri izradi ponuda**.
3. Pri izradi ponude korisniku se **nudi izbor**: cena po **mrežnim** ili po **komercijalnim** km.
4. Komercijalna rastojanja se upisuju u **nove kolone i nove tabele**; postojeća (`OP_MrezaVeza.DuzinaKm`, `OP_PrugaMesto.StacionazaKM`) se ne menjaju.
5. Izvor komercijalnih km je DIUM RS(72), izdanje 01.07.2021. Podaci su u fajlu `DIUM_RS72_2021-07-01_rastojanja.csv` (priložen, stavi ga u `Planiranje/docs/ulaz/`). ST 34 (JŽ, 2001) je skeniran i **ne uvodi se** u ovoj doradi (odeljak 7).
6. Skripte za bazu pišeš ti, po pravilima 3.14 glavne specifikacije (nove skripte, idempotentne, BOM UTF-8).

## 2. Podaci iz DIUM (ulaz)

CSV, separator `;`, kodiranje UTF-8 sa BOM. Kolone: `UIC`, `Naziv`, `JeGranica` (0 stanica, 1 granična tačka), pa jedanaest kolona granica `G711 … G502` (km, prazno = nema). Ima 104 stanice i 11 graničnih tačaka (redovi sa `UIC` od tri cifre su granične tačke i daju rastojanja između graničnih tačaka).

Granične tačke: 711 Subotica gr. (HU, Kelebia), 712 Horgoš gr. (HU, Roszke), 660 Kikinda gr. (RO, Jimbolia), 661 Vršac gr. (RO, Stamora Moravita), 620 Dimitrovgrad gr. (BG, Dragoman), 676 Preševo gr. (MK, Tabanovci), 678 Đeneral Janković gr. (Volkovo), 671 Prijepolje teretna gr. (ME, Bijelo Polje), 591 Brasina gr. (BA, Zvornik Novi), 501 Šid gr. (HR, Tovarnik), 502 Bogojevo gr. (HR, Erdut).

Rastojanje je simetrično (stanica ↔ granica). Proveri to u svakom redu granične tačke pri uvozu.

## 3. Baza

Priložena je skica `OP_035_KomercijalnaRastojanja.sql` kao **referenca** (prepravi je slobodno, nije obavezujuća). Skripte treba da naprave:

**`OP_035_KomercijalnaRastojanja.sql`** (samo dodaje):

| Objekat | Sadržaj |
|---|---|
| `OP_MrezaVeza.KmKomercijalno` decimal(8,2) NULL, `KmKomIzvor` nvarchar(20) NULL | rezervisano za kasniji uvod ST 34 (ostaje prazno) |
| `OP_PrugaMesto.StacionazaKomKM` decimal(10,3) NULL | isto, ostaje prazno |
| `OP_KomGranica` | `Sifra` char(3) PK, `Naziv`, `Drzava`, `SusednaStanica`, `StanicaID` NULL (→ `OP_Stanice.ID`), audit |
| `OP_KomRastojanje` | `UIC`, `Naziv`, `JeGranica`, `StanicaID` NULL, `GranicaSifra`, `Km` int NULL, `Izvor` (`DIUM_2021-07-01`), audit; jedinstveno (`UIC`, `GranicaSifra`) |
| `OP_vKomRastojanje` | pogled za kod (rastojanje + naziv granice + `StanicaID` granice) |
| podaci | svih 115 redova iz CSV, kroz `MERGE` (ponovno pokretanje ne duplira i osvežava izmenjene km) |
| veza sa stanicama | `StanicaID` po UIC (poredi se šest cifara, bez crtice i bez prefiksa države), granične tačke po nazivu; izveštaj nepovezanih na kraju skripte |

SQL Server 2008: bez `VALUES` preko 1000 redova u jednom izrazu, bez `THROW`, bez `IIF`. Podatke generiši iz CSV (mali alat u `Planiranje/Alati/` ili jednokratno), ali u skripti moraju biti upisani direktno, da skripta radi bez CSV fajla.

**Kolone u ponudi.** Ako `OP_033` (ponude) još nije napravljena, stavi sledeće direktno u njenu definiciju `OP_PonudaStavka`; ako jeste, nova skripta `OP_036_PonudaKmOsnov.sql` ih dodaje preko `ALTER TABLE`:

| Kolona | Tip | Napomena |
|---|---|---|
| `KmOsnov` | nvarchar(12) NOT NULL | `MREZNI` ili `KOMERCIJALNI`; ono što je korisnik izabrao za ovu stavku |
| `Km1`, `Km2` | decimal(8,1) NULL | mrežni km po pravcima, uvek se upisuju |
| `KmKom1`, `KmKom2` | decimal(8,1) NULL | komercijalni km po pravcima, upisuju se kad postoje |
| `KmKomIzvor` | nvarchar(20) NULL | `DIUM`, `MREZA_KOM` ili `RUCNO` |
| `KmZaCenu` | int NULL | `ceil` km izabrane osnove |

Za `OP_PonudaStavka` koja već postoji, postojeći redovi dobijaju `KmOsnov = 'MREZNI'` (njihova cena je do sada išla po mrežnom km).

## 4. Pravila (`Pravila/PonudeKm.cs`, `Pravila/CenovnikObracun.cs`)

1. `PonudeKm` vraća za par stanica **oba** rastojanja: mrežno (graf, kao do sada) i komercijalno, uz izvor. Postojeći kod grafa (`Ruta.cs`, `Graf`) ne menjaj.
2. Komercijalno rastojanje, redom:
   1. jedna stanica je granična tačka, a druga ima red u `OP_vKomRastojanje` → DIUM vrednost (`KmKomIzvor = DIUM`); dve granične tačke → tranzitni red iz DIUM;
   2. dve stanice koje nisu granične: komercijalno rastojanje **nije dostupno** (jer `OP_MrezaVeza.KmKomercijalno` je prazno). Ne izvodi ga iz mrežnog, ne množi koeficijentom, ne zbiraj preko granice. Vrati „nema komercijalnog km“.
3. Stanica iz DIUM mora imati `StanicaID` (preko UIC). Ako nema, to je „nepovezana stanica“ i komercijalni km nisu dostupni; forma kaže zašto.
4. Mrežno rastojanje se računa uvek (i prikazuje), komercijalno samo kad ga ima.
5. Cenu računa `CenovnikObracun` iz **km izabrane osnove**: `KmZaCenu = ceil(km)` osnove iz `KmOsnov`. Ostali koraci (pojas, interpolacija mase, koeficijent, zaokruživanje) ostaju kao u odeljku 5 specifikacije ponuda.
6. Ako je izabrana osnova `KOMERCIJALNI`, a komercijalnog km nema, cena se **ne računa** i stavka dobija upozorenje „Nema komercijalnog rastojanja za ovu relaciju“; korisnik bira mrežni km ili unosi ručnu cenu (`CenaRucna` sa razlogom, kao i do sada). Nikad tiho ne prelazi na mrežni km.
7. Promena osnove u formi preračunava sve stavke predponude u memoriji; upis ide tek na „Napravi predponudu“ ili „Sačuvaj“.

## 5. Ekrani

**`frmOPPonude`, tab „Predponuda“**

- Iznad „Predlog cene“ dodaj izbor **„Km za cenu“**: dva radio dugmeta „Komercijalni (DIUM)“ i „Mrežni“. Podrazumevano je **Komercijalni**; ako za izabranu relaciju komercijalnog nema, izbor se sam prebaci na prazno stanje sa upozorenjem iz pravila 4.6 (ne na mrežni).
- Ispod mape prikaži **oba** rastojanja: „Km: mreža 270 · komercijalno 277 (DIUM)“. Ako komercijalnog nema, „komercijalno: nema“ sa razlogom (`nema graničnu tačku` ili `stanica nije povezana`) u tooltipu.
- Kolona „Km“ u gridu „Predlog cene“ prikazuje km izabrane osnove, a tooltip kolone prikazuje oba i izvor.
- Izbor važi za sve stavke predponude. Pri otvaranju postojeće ponude učita se osnova iz stavki (ako su mešovite, prikaži poruku i prvu osnovu, nikad ne menjaj tiho).

**`frmOPPonude`, tab „Slične ponude“.** Filter „Daljina od – do“ poredi se sa km **iste osnove** kakva je izabrana u predponudi (`KmZaCenu` stavke sa istom `KmOsnov`). Za stavke druge osnove i za Largo ponude (bez km) važi kvačica „Uključi ponude bez km“.

**Ostali ekrani.** `frmOPMapa`, `frmOPJobs`, Plan, Taskovi i ostalo prikazuju samo mrežni km, kao do sada.

## 6. Provera i prihvatanje

1. Skripte se puštaju dva puta uzastopno: drugi prolaz ne dodaje ni menja redove. `OP_MrezaVeza` i `OP_PrugaMesto` imaju iste vrednosti ranijih kolona pre i posle (uporedi `CHECKSUM_AGG` pre i posle).
2. Broj redova: `OP_KomGranica` = 11, `OP_KomRastojanje` = 115 × 11 = 1265. Izveštaj nepovezanih stanica se upiše u `docs/PROVERA_KOMERCIJALNO.md` (koji UIC nije našao `OP_Stanice`); nepovezane **ne popunjavaj nagađanjem**.
3. Simetrija: za svaki par granica `Km(A→B) = Km(B→A)`; odstupanja ispiši.
4. Probni slučajevi (DIUM):

| Relacija | Komercijalno | Napomena |
|---|---|---|
| Subotica gr. (711) – Radinac | 277 km | `ceil` = 277, pojas 271–280; 2000 t, `Jeftina roba 2027`, jedan pravac puno → **14.933 EUR** |
| Subotica gr. (711) – Novi Sad ranžirna | 110 km | |
| Dimitrovgrad gr. (620) – Niš ranžirna | 118 km | |
| Dve stanice koje nisu granične (npr. Radinac – Smederevo) | nema | stavka dobija upozorenje, ne računa se cena po komercijalnom km |

5. Forma: izbor „Mrežni“ računa cenu iz mrežnog km i ne dira komercijalne; izbor „Komercijalni“ za relaciju bez komercijalnog km ne računa cenu i prikazuje upozorenje; promena osnove menja cenu bez gubitka ručnih cena i napomena.
6. Grep iz pravila 3.4 glavne specifikacije je prazan; nijedna postojeća forma osim `frmOPPonude` nije menjana.

## 7. Nije u ovoj doradi

- **ST 34 (JŽ, 2001)**: skenirani daljinar po prugama, potreban za komercijalna rastojanja stanica–stanica u unutrašnjosti. Postoji OCR za pregled (`STP34_ocr_za_pregled.csv`), ali je nepotpun i nepouzdan; ne uvozi ga. Kolone `KmKomercijalno` i `StacionazaKomKM` su napravljene unapred, a popunjavaju se tek posle ručne provere. Do tada komercijalni km za dve unutrašnje stanice nije dostupan (pravilo 4.2.2).
- Izračunavanje komercijalnog km grafom sa težinama `KmKomercijalno` (dolazi sa ST 34).
- Prikaz komercijalnih km van ponuda.

## 8. Otvorena pitanja (pitaj korisnika kad dođeš do njih)

1. Podrazumevana osnova u formi: predlog je **Komercijalni**; potvrditi.
2. Da li izbor osnove treba da bude jedan za celu ponudu (predlog) ili posebno po stavci.
3. Da li DIUM pokriva sve stanice koje komercijalisti koriste. Spisak nepovezanih ide u `docs/PROVERA_KOMERCIJALNO.md`; stanice koje fale korisnik dopunjuje ručno.
4. Ko i kada proverava ST 34 i da li se na kraju uvodi.

## Dopuna 28.11.2026: izbor rute na ponudi (odluka korisnika)

Na mapi ponude se po pravcu nude alternativne rute, kao na Google mapama. Rute čija se mrežna dužina razlikuje do 20 km ne prikazuju se kao posebne. Klik na rutu (liniju ili oblačić) bira je, a km stavke i cena se preračunaju. Sloj telegrama je na mapi ponude uključen.

Korisnik je odlučio da se komercijalni km računa po izabranoj ruti.

**Zbir po ruti** (`PonudeKm.KomercijalnoPoRuti`): ruta se deli na delove između stanica koje imaju tarifni km (granična tačka, stanica DIUM, stanica na potvrđenom delu ST 34). Km dela se određuje redom:

1. Dve granične tačke: tranzit DIUM.
2. Obe stanice su na istoj pruzi ST 34: razlika km na pruzi.
3. Granična tačka i stanica: DIUM. Tarifa sme da bude 0,7–2,5 puta veća od mrežnog km.
4. Obe stanice imaju km do iste granice: razlika, ako se slaže sa mrežom dela (±15 %, najmanje 2 km).

Stanica koja se ne slaže preskače se. Ako deo rute ni tada nema tarifni km, ruta nema komercijalni km.

**Km za cenu** (`PonudeKm.IzracunajSaRutama`):

| Ruta | Komercijalni km | Izvor |
|---|---|---|
| Prva (najkraća po mreži) | Tarifa između krajeva kao do sada (DIUM, ST 34, najbliža stanica). Bez tarife važi zbir po ruti. | Tarifa, ili `MREZA_KOM` kad je zbir |
| Ostale | Tarifa prve rute + (zbir po izabranoj − zbir po prvoj). Bez tarife ili bez zbira prve rute važi zbir po izabranoj ruti. | `MREZA_KOM` |

Razlika se uzima zato što je tarifa DIUM obično veća od zbira po delovima (Prahovo – Šid gr.: DIUM 497, zbir po prvoj ruti 436). Sa golim zbirom duža ruta bi ispala jeftinija.

Primeri sa Proba baze:

| Relacija | Ruta 1 | Ruta 2 | Ruta 3 | Ruta 4 | Ruta 5 |
|---|---|---|---|---|---|
| Prahovo – Šid gr. | 497 | 537 | 614 | | |
| Dimitrovgrad gr. – Subotica gr. | 548 | 593 | 630 | 666 | 700 |
| Beograd ranžirna – Niš ranžirna | 239 | 255 | 315 | 386 | nema |

Za Beograd ranžirnu – Niš ranžirnu ranije nije bilo komercijalnog km, a sada je ruta 1 zbir po ruti.

**Sačuvana ponuda.** Ponovo otvorena ponuda bira rutu čiji mrežni km odgovara upisanom `Km1` (i `Km2`).
