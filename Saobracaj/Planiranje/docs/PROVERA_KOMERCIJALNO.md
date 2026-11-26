# Provera: komercijalna rastojanja u ponudama (DIUM i ST 34)

Dorada `DORADA_KOMERCIJALNI_KM.md` i odluke korisnika od 26.11.2026.

| Deo | Fajl |
|---|---|
| DIUM rastojanja | `SQL/OP_036_KomercijalnaRastojanja.sql`, ulaz `docs/ulaz/DIUM_RS72_2021-07-01_rastojanja.csv`, alat `Alati/Gen_OP_036_DIUM.ps1` |
| Osnova km u ponudi, parametar | `SQL/OP_037_PonudaKmOsnov.sql` |
| ST 34 | `SQL/OP_038_KomercijalnaST34.sql`, ulaz `docs/ulaz/STP34_2001_ociscen.csv` (očišćen OCR), alat `Alati/Gen_OP_038_ST34.ps1` |
| Pravila | `Pravila/PonudeKm.cs`, `Pravila/KomercijalnoST34.cs`, `Pravila/CenovnikObracun.cs` |
| Spisak izvedenog iz ST 34 | `PROVERA_ST34_IZVEDENO.md` |

**Izveštaji ispod su sa probne baze `Planiranje_Proba`** (lokalna kopija, mreža bez KiM). Na radnoj bazi skripte pušta korisnik; njihove izveštaje (poslednji rezultati svake skripte) treba prepisati ovde, jer se stanice na radnoj bazi razlikuju.

## 1. Pravilo za komercijalni km (redom)

1. Dve granične tačke: tranzit iz DIUM.
2. Granična tačka i stanica sa DIUM redom: **DIUM**.
3. Granična tačka i stanica na delu pruge gde se **ST 34 slaže sa DIUM**: **STP34** (odeljak 5).
4. Granična tačka i stanica bez svog km: km **najbliže stanice** (po mreži) koja ima km do te granice, ako je najviše `PONUDA_KOM_NAJBLIZA_MAX_KM` (50 km) daleko: **DIUM_NAJBLIZA**. Mrežni km se ne dodaje. Stavka dobija upozorenje sa nazivom te stanice i udaljenošću.
5. Dve stanice koje nisu granične: razlika km na istoj pruzi ST 34, ako su obe na delu koji se slaže sa DIUM (**STP34**); inače komercijalnog km nema i cena po komercijalnom km se ne računa.

Odluke korisnika (26.11.2026), sve u skriptama:
- Crveni Krst iz DIUM važi i za **Niš ranžirnu** (tabela `OP_KomStanicaDodatna`).
- **Beograd ranžirna = „Beograd ranžirna A“**.
- **Kikinda granica (660) = Banatsko Veliko Selo gr.**, **Prijepolje teretna granica (671) = Vrbnica gr.**
- Stanica van DIUM dobija km **najbliže stanice**.
- **ST 34 se uvodi tamo gde se slaže sa DIUM.**
- Podrazumevano je Komercijalni; izbor važi za celu ponudu; bez komercijalnog km izbor ostaje, a cena je prazna; kod dva pravca cena ide po prvom pravcu.

## 2. Brojevi i numeracija skripti

- Redosled: `OP_034` → `OP_035` → `OP_036` → `OP_037` → `OP_038`. Brojevi iz dorade (035, 036) su pomereni, jer su `OP_034_Ponude` i `OP_035_FormePonude` već zauzeti.
- Ako se `OP_034` pusti ponovo (pravi poglede ponuda bez novih kolona), posle nje se pušta i `OP_037`.
- Baza je na nivou kompatibilnosti 80, pa skripte ne koriste `MERGE`: menjaju samo redove kojima se sadržaj promenio, pa dodaju nove.
- Program radi i bez `OP_036`–`OP_038`: bez `OP_036` nudi samo mrežni km (uz poruku), bez `OP_038` nema izvoda iz ST 34, a bez `OP_037` čuvanje ponude javlja da treba pustiti `OP_037`.

## 3. Provera ulaza (alati)

| Provera | Rezultat |
|---|---|
| DIUM: redova u CSV | 115 (104 stanice, 11 graničnih tačaka), 1265 rastojanja |
| DIUM: rastojanje granice do same sebe | 0 za svih 11 |
| DIUM: simetrija granica | svih 55 parova jednako |
| ST 34: redova u očišćenom CSV | 218 (24 pruge i ogranka); vrsta, km od 0 do dužine pruge, šifra granice i šifra stanice provereni |

**Čišćenje OCR-a ST 34** (`STP34_ocr_za_pregled.csv`, 245 redova): nazivi su prepisani latinicom kao u `OP_Stanice`, uz petocifrenu UIC šifru. Uvedeni su:
- redovi kojima je zbir km od početka i od kraja jednak dužini pruge (OK);
- početak i kraj pruge iz zaglavlja (KRAJ), a kraj na granici nosi šifru granice;
- DIUM stanice kojima zbir ne odgovara (SIDRO: samo kao DIUM tačke, jer ih DIUM proverava);
- dva kraja pruga kojih nema u OCR-u, a slažu se sa DIUM (IZVEDENO): Sombor na kraju pruge od 100 km (strana 34) i Beograd ranžirna i Kikinda gr. na pruzi od 210 km (strana 37).

Izostavljeni su redovi sa nejasnim nazivom i redovi kojima zbir ne odgovara, a nisu DIUM stanice (npr. Ralja, Palanka, Počekovina, Grošnica, Dragobraća, Podvis, Minićevo, Mali Izvor, Golubinci, Lukićevo, Petrovac-Gložan, Ratkovo, Pavliš, Jasenovo, Vršački ritovi, „Заинце“). Dva naziva su pretpostavka i proverena po mreži: „Гран“ = Grljan, „РАЦ“ = Rajac. Strane 30/32 i 31/33 su iste pruge i spojene su.

## 4. Skripte na `Planiranje_Proba` (OP_034, OP_035, pa OP_036, OP_037 i OP_038 po dva puta)

| Provera | Rezultat |
|---|---|
| Svi prolazi | bez greške |
| Prvi prolaz | dodato 11 granica, 1265 rastojanja, 218 redova ST 34 |
| Drugi prolaz OP_036, OP_037, OP_038 | nijedan red dodat, izmenjen ni obrisan |
| `CHECKSUM_AGG` ranijih kolona `OP_MrezaVeza` | −815609340 / 812 redova, isto pre i posle |
| `CHECKSUM_AGG` ranijih kolona `OP_PrugaMesto` | −840418773 / 1838 redova, isto pre i posle |
| `KmKomercijalno`, `KmKomIzvor`, `StacionazaKomKM` | prazne (ST 34 ima svoje pruge, koje se ne poklapaju sa prugama registra, pa ide u `OP_KomST34`) |
| Nesimetrična rastojanja granica | nema |
| Novi izvori `DIUM_NAJBLIZA` i `STP34` u `OP_PonudaStavka.KmKomIzvor` | ograničenje ih prima |
| Parametar `PONUDA_KOM_NAJBLIZA_MAX_KM` | upisan, 50 km |

Baza je posle probe vraćena iz rezervne kopije.

## 5. ST 34 uz DIUM: kako i koliko

Na istoj pruzi ST 34, za svaku graničnu tačku, DIUM tačke (DIUM stanice i granice) se ređaju po km iz ST 34. Kad je za dve susedne tačke razlika DIUM km **tačno** jednaka razlici km po ST 34, taj deo pruge je potvrđen, i stanica između dobija km tačke uvećan ili umanjen za razliku po ST 34. Primer: Beograd ranžirna – Vršac gr., Pančevo varoš na km 45, Vršac gr. na km 130; DIUM Pančevo varoš → Vršac gr. = 85 = 130 − 45, pa je Alibunar (km 82) 48 km do Vršca gr. Gde se razlike ne slažu (DIUM ide drugim putem), ST 34 se za tu granicu ne koristi.

Stanica između se proverava i po mreži: mora po mreži biti između te dve tačke i na srazmerno istom mestu kao po ST 34. Poredi se srazmera, a ne km, jer su tarifni km na brdskim prugama (npr. Majdanpek – Bor, Dragačevo – Požega) i do dva puta veći od mrežnih.

Na Probi: izvedeno je **479 rastojanja stanica–granica** na 13 pruga, a **124 stanice** imaju potvrđen položaj na pruzi (za par dve stanice u unutrašnjosti). Odbačene su samo tačke bez puta po mreži (Kosovo i Metohija nisu u probnoj mreži). Neslaganja (ista stanica sa dve različite vrednosti sa dve pruge) nema. Ceo spisak je u `PROVERA_ST34_IZVEDENO.md`.

## 6. Veze sa `OP_Stanice` (Proba)

**DIUM.** UIC u `OP_Stanice` je oblika `72` + pet cifara (`7223450`), a u DIUM pet cifara + kontrolna cifra (`23450-0`), pa se poredi petocifrena šifra. Veza se upisuje samo kad je kandidat jedan, osim odluka korisnika. Povezano je **75 od 104** stanice. Nepovezano je 29 stanica sa Kosova i Metohije, kojih nema u mreži probne baze.

Granice:
- Po nazivu je povezano 8 od 11: Šid, Bogojevo, Brasina, Dimitrovgrad, Vršac, Preševo, Subotica i Horgoš gr.
- Po odluci korisnika: 660 = Banatsko Veliko Selo gr., 671 = Vrbnica gr.
- Nije povezana 678 Đeneral Janković granica (nema je na Probi). Na kopiji radne baze postoji „Đeneral Janković granicna“, koju skripta vezuje po nazivu ako je napisana sa „Đ“; to treba proveriti u izveštaju radne baze.

Dodatna stanica: Niš ranžirna → DIUM Crveni Krst.

**ST 34.** Povezano je 202 od 218 redova (po šifri, kod dve stanice iste šifre po šifri i nazivu, bez šifre po nazivu). Nepovezano je 15 stanica sa Kosova i Metohije. Ručno su rešene dve dvosmislene stanice: Osipaonica stajalište je 13501 (između Skobalja i Male Krsne), a Vitkovac je 13216 (pruga Kragujevac – Kraljevo).

## 7. Probni slučajevi (Proba, `Jeftina roba 2027`, 2000 t, osnova Komercijalni)

Cene u tabeli su osnovne cene (koeficijent 1/1, tj. tamo puno – nazad prazno). Po koeficijentima od 26.11.2026 (`PROVERA_PONUDE.md`) jedan pravac puno je 2/3 tih cena: na primer, Subotica gr. – Radinac u jednom pravcu je 9.955 EUR, a Subotica gr. – Radinac – Subotica gr. puno-prazno je 14.933 EUR.

| Relacija | Očekivano | Dobijeno |
|---|---|---|
| Subotica gr. – Radinac | DIUM 277, **14.933 EUR** | 277 (DIUM), 14.933 EUR; mreža 258,9 |
| Subotica gr. – Radinac, osnova Mrežni | cena po mrežnom km | 258,9 km → pojas 251–260, 14.291 EUR; `KmKom1` ostaje 277 |
| Subotica gr. – Novi Sad ranžirna | DIUM 110 | 110, 7.473 EUR |
| Dimitrovgrad gr. – Niš ranžirna | 113 (Crveni Krst, odluka; dorada je navela 118) | 113 „po DIUM Crveni Krst“, 7.993 EUR |
| Subotica gr. – Beograd ranžirna A | DIUM 200 (odluka A) | 200, 12.367 EUR |
| Banatsko Veliko Selo gr. – Kikinda | DIUM 15 (660 = BVS gr.) | 15 |
| Vrbnica gr. – Prijepolje teretna | DIUM 32 (671 = Vrbnica gr.) | 32 |
| Subotica gr. – Kisač | ST 34: 95 | 95 (ST 34 uz DIUM, između Novog Sada ranžirne i Bačke Topole) |
| Vršac gr. – Alibunar | ST 34: 48 | 48 |
| Subotica gr. – Knić | ST 34: Kragujevac 354 + 19 = 373 | 373 |
| Dimitrovgrad gr. – Knjaževac | ST 34: Svrljig 152 + 31 = 183 | 183 |
| Kragujevac – Kraljevo (dve stanice u unutrašnjosti) | ST 34: 57 | 57 (mreža 58,6), 4.363 EUR |
| Knić – Ušće | ST 34: 82 | 82 |
| Subotica gr. – Pančevo Vojlovica | najbliža stanica | 230 po Pančevu varoši (2,3 km po mreži), 13.329 EUR, upozorenje u stavci |
| Subotica gr. – Beograd ranžirna B | najbliža stanica | 211 po Topčideru (7,4 km) |
| Radinac – Smederevo | nema (nisu na istoj potvrđenoj pruzi ST 34) | nema, bez cene, upozorenje |
| Subotica gr. – Dimitrovgrad gr. | tranzit 548 | 548 |

**Najbliža stanica, udaljenosti (Proba, do Subotice gr.).** Od 623 stanice bez svog km, polovina ima stanicu sa km na manje od 10,7 km, 90 % na manje od 32,8 km. Njih 27 je dalje od 50 km (najdalje 163 km): one ostaju bez komercijalnog km. Granica se menja parametrom `PONUDA_KOM_NAJBLIZA_MAX_KM`.

### Forma `frmOPPonude` (Proba, kroz formu)

| Provera | Rezultat |
|---|---|
| Nova ponuda | „Km za cenu“ = Komercijalni (DIUM) |
| Subotica gr. – Radinac, 2000 t | kolona Km 277, cena 14.933; ispod mape „Km: mreža 258,9 · komercijalno 277 (DIUM)“; oblačić kolone Km: osnova, mreža, komercijalno i izvor |
| Prebacivanje na Mrežni | 259 / 14.291, `KmKom1` ostaje 277 |
| Ručna cena 15.000, pa Komercijalni | ručna cena i razlog ostaju |
| Radinac – Smederevo, Komercijalni | Km „nema“, bez cene, upozorenje u redu; izbor ostaje Komercijalni |
| Čuvanje (komercijalni) | `KmOsnov` KOMERCIJALNI, `Km1` 258,9, `KmKom1` 277, `KmKomIzvor` DIUM, `KmZaCenu` 277 |
| Slične, 250–285 km, osnova komercijalni | samo ponude iste osnove; sa kvačicom „bez km“ i ostale |
| Otvaranje ponude sa mešovitim stavkama | poruka, osnova prve stavke, stavke nepromenjene |

Grep iz pravila 3.4: samo dozvoljeni izuzetak u `OsobljeRepo` (`dbo.Delavci`). Od formi je menjana samo `frmOPPonude`.

## 8. Otvoreno

1. Izveštaje skripti `OP_036` i `OP_038` sa radne baze prepisati ovde (veze stanica, Đeneral Janković granica).
2. Pokrivenost (pitanje 8.3 dorade): stanice dalje od 50 km od stanice sa komercijalnim km ostaju bez njega. Spisak daje proba sa radne baze.
3. ST 34: OCR pokriva samo deo pruga i stanica. Pruge bez dve DIUM tačke (npr. Niš – Peć na KiM, Zrenjanin – Bela Crkva, Banatsko Miloševo – Subotica) ne daju izvedene km. Ako se kasnije pročita ceo ST 34, isti alat i pravilo ga uvode bez izmene koda.
4. Ručni unos komercijalnog km (`RUCNO`) nije napravljen; vrednost je dozvoljena u bazi.
