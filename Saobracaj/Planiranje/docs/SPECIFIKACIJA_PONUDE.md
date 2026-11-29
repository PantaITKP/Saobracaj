# Specifikacija: Ponude kupcima (meni Transport / Planiranje)

**Za:** Claude Code · **Projekat:** `Saobracaj` (WinForms) · **Verzija:** 1, 22.11.2026

Ovo je **dopuna** glavne specifikacije `SPECIFIKACIJA_PLANIRANJE.md` (isti folder `Planiranje/docs/`). Pročitaj je pre prvog koraka: ovaj dokument ne ponavlja njena pravila (odeljci 2, 3, 5), već samo navodi izuzetke i dopune. Kada se razlikuju, za ponude važi ovaj dokument. Predlog izgleda formi je u prezentaciji „Ponude kupcima — predlog rešenja“.

---

## 1. Cilj

Komercijalista danas pravi ponude u programu Largo (tabele `dbo.Ponudba` i `dbo.PonudbaPostav`), a cenu traži ručno u Excel cenovniku. Treba napraviti:

1. **Cenovnik 2027** u bazi i **kalkulator cene** po kilometraži i bruto masi voza.
2. **Predponudu**: forma sa mrežom pruga na kojoj se biraju stanice, a unose se bruto masa i platilac. Program nađe cenu, pokaže slične ponude i napravi predponudu (nacrt).
3. **Pretragu sličnih ponuda** po partneru, daljini, NHM i relaciji.
4. **Vezu ponude sa Job-om** (`planiranje.OP_Jobs`): pri pravljenju Job-a bira se stavka ponude na osnovu koje se prevoz vrši.
5. (Poslednja faza, tek uz odobrenje) **upis gotove ponude u Largo**.

Redosled u poslu je: ponuda pa Job. Najava se ne koristi i ne vezuje.

**Nije u obimu:** agent koji čita mejl (kasnije, logika ide u `Saobracaj.Common`), cenovnik „Šine“ (po broju vagona), štampa ponude, izmena Largo ponuda, tablet.

## 2. Odluke korisnika (22.11.2026)

1. Cenovnik je u **EUR**. Važi **crvena kolona „10%“ iz listova „… 2027“**, tj. cena 2026 uvećana za 10 %.
2. Cena se čita po **km** i **bruto masi**. Lista: `Jeftina roba 2027` i `RID roba 2027`. Koji važi, određuje **NHM**. Šifarnik NHM je `planiranje.tmpNHM` (tarifa Srbija Kargo, OP_916/OP_917), a RID roba je NHM sa **tarifnim razredom 2** (odluka korisnika 26.11.2026); korisnik može da promeni oznaku RID.
3. Iznad **2400 t** cena ne postoji (greška). Ispod **1200 t** važi cena za 1200 t. Između stepenika važi **linearna interpolacija** (2100 t je sredina cena za 2000 t i 2200 t).
4. **Km** zavise od unetih stanica i računaju se po registru pruga (graf, odeljak 6):
   - stanice 1 i 3: prevoz u **jednom pravcu**, to je km;
   - stanice 1, 2, 3: **dva pravca**;
   - koeficijenti (ispravka korisnika 26.11.2026, odeljak 5.3): cena iz cenovnika važi za puno-prazno ili prazno-puno (**1/1**); jedan pravac puno **2/3**; jedan pravac prazno **1/2**; puno-puno **4/3**. Km za cenu je km prvog pravca.
   Koeficijenti su u parametrima, ne u kodu.
5. **Različite težine definiše klijent.** Svaka masa je posebna stavka ponude.
6. **Platilac** je iz `dbo.Partnerji` (`PaSifra`).
7. U Largo ponudi stavka je **artikal (`MaticniPodatki`) koji opisuje rutu** `stanica1-stanica2-stanica3`, a NHM je u napomeni stavke (`PonPOpomba` = `NHM: <broj>`). NHM se vuče iz šifarnika.
8. Ako artikal za relaciju ne postoji, stavka dobija status „čeka artikal“, komercijalista se obaveštava i on otvara novi `MaticniPodatak`. Ni sve postojeće stavke nisu dobro urađene, pa se ne oslanjaj na stare ponude kao na istinu.
9. Dodatne usluge (manevrisanje, RCH vuča i slično) za sada formira komercijalista ručno.
10. Pretraga sličnih: **Partner, Daljina, NHM, Relacija**. Filteri su iznad grida.
11. **Ulazak u Ponude je pod šifrom** (prava pristupa forme, pravilo 12 glavne specifikacije).
12. Šemu (nazive i tipove) biraš sam; za značenje polja koja se popunjavaju u Largu **pitaj korisnika** (odeljak 11).
14. (26.11.2026) **Km za ponude:** mrežni km se prikazuju svuda kao i do sada, a pri izradi ponude korisnik bira cenu po **mrežnim** ili po **komercijalnim** (tarifnim, DIUM) km. Komercijalna rastojanja su u **novim kolonama i tabelama**; postojeća se ne menjaju. Detalji su u `DORADA_KOMERCIJALNI_KM.md` i odeljku 12.
13. Konekcioni string iz razgovora služi samo za proučavanje. **Ne upisuj lozinku** ni u kod ni u dokumente; koristi `WindowsFormsApplication1.Properties.Settings.NedraConnectionString`.

## 3. Pravila (dopuna pravilima 3.1–3.15 glavne specifikacije)

1. Važe sva pravila iz odeljka 3 glavne specifikacije. Predponuda i cenovnik žive **samo u šemi `planiranje`** (tabele `OP_*`), a Largo tabele se samo čitaju kroz poglede.
2. **Jedini izuzetak od pravila 3.4 je faza 4 (upis u Largo)**, i to tek posle pisanog odobrenja korisnika i analize brojača (odeljak 10). Do tada grep iz pravila 3.4 mora biti prazan.
3. Nove forme: `frmOPPonude`, `frmOPCenovnik`. Svaka ima `public static string code = "frmOP…"` i poziva `PraviloPristupa.Proveri(code)` pre otvaranja (kao ostale forme planiranja). Bez prava forma se ne otvara i prikaže se poruka „Nemate pravo pristupa“.
4. Izmenu postojećih fajlova ograniči na: `MainP.Designer.cs` / `MainP.cs` (dugmad), `Saobracaj.csproj`, i **našu** formu `frmOPJobs` (polje „Stavka ponude“, odeljak 8.4). `frmOPJobs` je deo Planiranja, pa se ona sme menjati.
5. Cenu računa samo `Pravila/CenovnikObracun.cs` (čiste funkcije bez pristupa bazi). Forma i repozitorijum je samo pozivaju.
6. Svaka promena ponude upisuje `OP_PonudaDogadjaj` u **istoj transakciji** (kao pravilo 3.9).
7. Ručna cena zahteva razlog (`RazlogRucne`). Izračunata cena se uvek čuva pored ručne, radi poređenja.
8. SQL ide u nove skripte (pravilo 3.14): `OP_033_Ponude.sql` (šema i pogledi), `OP_034_FormePonude.sql` (prava za `frmOPPonude` i `frmOPCenovnik`, iste grupe kao `frmOPPosao`). Idempotentne, BOM UTF-8. Poslednja postojeća skripta je `OP_032`; proveri folder `SQL/` pre numeracije.

## 4. Model podataka

### 4.1 Nove tabele (šema `planiranje`)

Zajedničke kolone gde piše „audit“: `Izmenio nvarchar(50) NOT NULL`, `Izmenjeno datetime2(0) NOT NULL`, `RowVer rowversion`.

**`OP_Cenovnik`**: zaglavlje jednog cenovnika.

| Kolona | Tip | Napomena |
|---|---|---|
| `ID` | int identity | PK |
| `Vrsta` | nvarchar(10) NOT NULL | `JEFTINA` ili `RID` |
| `Godina` | smallint NOT NULL | 2027 |
| `VaziOd` / `VaziDo` | date / date NULL | verzije cenovnika |
| `Valuta` | char(3) NOT NULL | `EUR` |
| `Izvor` | nvarchar(200) NULL | ime Excel fajla i list |
| audit | | |

Jedinstveno: (`Vrsta`, `VaziOd`).

**`OP_CenovnikStavka`**: jedna ćelija cenovnika.

| Kolona | Tip | Napomena |
|---|---|---|
| `ID` | int identity | PK |
| `CenovnikID` | int NOT NULL | → `OP_Cenovnik.ID` |
| `KmOd`, `KmDo` | int NOT NULL | „do 50“ = 0–50, „51-60“ = 51–60 … „691-700“ = 691–700 |
| `MasaT` | int NOT NULL | 1200, 1600, 1800, 2000, 2200, 2400 |
| `Cena` | decimal(12,2) NULL | cena 2027 (kolona „10%“). `NULL` = nema cene (rupa) |
| `Cena2026` | decimal(12,2) NULL | radi provere (+10 %) |

Jedinstveno: (`CenovnikID`, `KmOd`, `MasaT`). Nula ili prazna ćelija u Excelu postaje `NULL`, nikad `0`.

**`OP_Ponuda`**: zaglavlje predponude.

| Kolona | Tip | Napomena |
|---|---|---|
| `ID` | int identity | PK; broj za prikaz je `P-` + ID sa 4 cifre |
| `Datum` | date NOT NULL | datum ponude; pamti se i za izbor cenovnika |
| `PlatilacID` | int NOT NULL | `Partnerji.PaSifra` (bez FK, pravilo 3.6) |
| `PlatilacNaziv` | nvarchar(100) NOT NULL | kopija naziva u trenutku pravljenja |
| `Status` | nvarchar(20) NOT NULL | `NACRT`, `CEKA_ARTIKAL`, `SPREMNA`, `UPISANA`, `OTKAZANA` |
| `Valuta` | char(3) NOT NULL | `EUR` |
| `Napomena` | nvarchar(500) NULL | |
| `LargoPonStPon` | int NULL | broj ponude u Largu posle upisa (faza 4) |
| audit | | |

Status ponude izvodi se iz stavki: ima stavku `NEMA` → `CEKA_ARTIKAL`; sve stavke imaju artikal → `SPREMNA`. Menja ga kod pri svakom čuvanju, osim `UPISANA` i `OTKAZANA`.

**`OP_PonudaStavka`**: jedna stavka (jedna masa jedne relacije ili jedna usluga).

| Kolona | Tip | Napomena |
|---|---|---|
| `ID` | int identity | PK |
| `PonudaID` | int NOT NULL | → `OP_Ponuda.ID` |
| `RB` | int NOT NULL | redni broj; jedinstveno sa `PonudaID` |
| `Tip` | nvarchar(10) NOT NULL | `PREVOZ` ili `USLUGA` |
| `Stanica1ID`, `Stanica2ID`, `Stanica3ID` | int NULL | `OP_Stanice.ID`; stanica 2 je prazna kad je jedan pravac |
| `Km1`, `Km2` | decimal(8,1) NULL | **mrežni** km po pravcu 1→2 (ili 1→3) i 2→3, po grafu; uvek se upisuju |
| `KmOsnov` | nvarchar(12) NOT NULL | `MREZNI` ili `KOMERCIJALNI`: km na osnovu kog je nađena cena (odeljak 12, `OP_037`) |
| `KmKom1`, `KmKom2` | decimal(8,1) NULL | **komercijalni** km po istim pravcima, kad postoje (odeljak 12) |
| `KmKomIzvor` | nvarchar(20) NULL | `DIUM`, `MREZA_KOM` (graf sa komercijalnim km, posle ST 34) ili `RUCNO` |
| `NHM` | nvarchar(10) NULL | šifra od 8 cifara iz `planiranje.tmpNHM` (`Kod8`), bez razmaka |
| `JeRID` | bit NOT NULL | iz `tmpNHM`: tarifni razred 2; bira cenovnik |
| `MasaT` | int NOT NULL | bruto masa koju je tražio klijent |
| `Pravac1Puno`, `Pravac2Puno` | bit NULL | `Pravac2Puno` je `NULL` kad nema pravca 2 |
| `CenovnikID` | int NULL | cenovnik koji je upotrebljen |
| `KmZaCenu` | int NULL | km zaokružen naviše, na osnovu kog je nađen red |
| `OsnovnaCena` | decimal(12,2) NULL | posle interpolacije, pre koeficijenta |
| `Koeficijent` | decimal(6,4) NULL | |
| `CenaIzracunata` | decimal(12,2) NULL | zaokruženo na cele EUR |
| `CenaRucna` | decimal(12,2) NULL | |
| `RazlogRucne` | nvarchar(200) NULL | obavezno kad je `CenaRucna` upisana |
| `ObjasnjenjeCene` | nvarchar(500) NULL | tekst izračunavanja (za tooltip) |
| `ArtikalSifra` | int NULL | šifra u `MaticniPodatki` |
| `ArtikalNaziv` | nvarchar(100) NULL | |
| `ArtikalStatus` | nvarchar(12) NOT NULL | `NADJEN`, `NEMA`, `RUCNO` |
| `Opis` | nvarchar(200) NULL | za usluge |
| `LargoPonPPonZap` | int NULL | ključ stavke u Largu posle upisa |
| audit | | |

Konačna cena stavke je `COALESCE(CenaRucna, CenaIzracunata)` (u pogledu, ne kolona).

**`OP_PonudaJob`**: veza Job → stavka ponude.

| Kolona | Tip | Napomena |
|---|---|---|
| `ID` | int identity | PK |
| `JobID` | int NOT NULL | `OP_Jobs.ID`, **jedinstveno** (jedan Job, jedna stavka) |
| `PonudaStavkaID` | int NOT NULL | → `OP_PonudaStavka.ID` |
| `Izmenio`, `Izmenjeno` | | |

**`OP_PonudaDogadjaj`**: evidencija (`ID`, `PonudaID`, `StavkaID NULL`, `Vrsta nvarchar(30)`, `Opis nvarchar(500)`, `Json nvarchar(max) NULL`, `Korisnik`, `Vreme`). Vrste: `NACRT_NAPRAVLJEN`, `STAVKA_IZMENJENA`, `RUCNA_CENA`, `ARTIKAL_DODELJEN`, `KOMERCIJALISTA_OBAVESTEN`, `JOB_VEZAN`, `UPISANA_U_LARGO`.

### 4.2 Parametri (ključevi u `OP_Parametri`, upiši ih u `OP_033`)

| Ključ | Podrazumevano | Značenje |
|---|---|---|
| `PONUDA_KOEF_PUNO_JEDAN_PRAVAC` | 0,6667 (2/3), odluka 26.11.2026, `OP_037` | jedan pravac, pun |
| `PONUDA_KOEF_PRAZNO_JEDAN_PRAVAC` | 0,5 | jedan pravac, prazan |
| `PONUDA_KOEF_PUNO_PRAZNO` | 1, odluka 26.11.2026, `OP_037` | dva pravca, puno-prazno ili prazno-puno |
| `PONUDA_KOEF_PUNO_PUNO` | 1,3333 (4/3), odluka 26.11.2026, `OP_037` | dva pravca, oba puna |
| `PONUDA_KM_TOLERANCIJA` | 15 | početni opseg „Daljina“ u pretrazi sličnih (± km) |
| `PONUDA_KOM_NAJBLIZA_MAX_KM` | 50, `OP_037` | najbliža stanica za komercijalni km (odeljak 12) |

Ne ugrađuj koeficijente u kod. Kad parametar nije upisan, kalkulator vraća osnovnu cenu uz upozorenje „koeficijent nije definisan“. Parametar ima četiri decimale, pa obračun vrednost koja je trećina (0,6667; 1,3333) računa kao tačnu trećinu.

### 4.3 Pogledi (u `OP_033`)

| Pogled | Sadržaj |
|---|---|
| `OP_vPonudaStavka` | stavke sa konačnom cenom, nazivima stanica i brojem Job-ova |
| `OP_vPonudaLargo` | **samo čitanje** `dbo.Ponudba` + `dbo.PonudbaPostav` + `dbo.Partnerji`: broj, datum, partner, naziv artikla (relacija kao tekst), masa (`PonPKol2`), cena (`PonPCenaEM`), NHM izvučen iz `PonPOpomba` (`NHM: <broj>`), `Km` = `NULL` |
| `OP_vPonudaSlicne` | `UNION ALL` strukturiranih stavki (`Izvor = 'NACRT'` / `'UPISANA'`) i Largo stavki (`Izvor = 'LARGO'`), isti skup kolona |
| `OP_vPonudaArtikal` | artikli iz `dbo.MaticniPodatki` (šifra, naziv, normalizovan naziv) za traženje po relaciji |

Nazive kolona Largo tabela (`MaticniPodatki`, `Ponudba`, `PonudbaPostav`, `Partnerji`) proveri u bazi pre pisanja pogleda. Ako nešto nije jasno, pitaj korisnika. Poznato iz uzoraka ponuda 9467 i 9480 je u Dodatku A.

## 5. Obračun cene (`Pravila/CenovnikObracun.cs`)

### 5.1 Ulaz i izlaz

Ulaz: `km` (decimal), `masaT` (int), `jeRID`, `datumPonude`, koeficijent (iz parametara), cenovnik (učitan). Izlaz: `Km zaokružen`, `pojas (KmOd–KmDo)`, `osnovnaCena`, `koeficijent`, `cena (cele EUR)`, `objasnjenje` (tekst), `greska` / `upozorenje`.

### 5.2 Koraci

1. **Km → pojas.** `kmZaCenu = ceil(km)`. „do 50“ važi za 0–50, a dalje pojasi od 10 km (51–60 … 691–700). Km veći od 700 ili nepoznat: greška „nema pojasa“.
2. **Cenovnik.** Vrsta po `jeRID` (`RID` ili `JEFTINA`). Uzmi cenovnik koji važi na `datumPonude` (odluka „po datumu ili uvek najnoviji“ je otvorena, odeljak 11; do odgovora koristi najnoviji).
3. **Masa.** `masaT > 2400` → greška „iznad 2400 t ne postoji“. `masaT ≤ 1200` → cena za 1200 t. Inače nađi susedna stepenika `m0 ≤ masaT ≤ m1` i uradi `c0 + (c1 − c0) · (masaT − m0) / (m1 − m0)`.
4. **Rupa.** Ako je cena jednog od potrebnih stepenika `NULL`, nema cene: stavka ostaje bez izračunate cene, korisnik unosi ručnu cenu. **Ne popunjavaj rupe tiho.** U uvozu ispiši spisak rupa; popunjavanje (npr. linearno po km) predlaže se korisniku na odobrenje.
5. **Koeficijent.** Prema odeljku 5.3.
6. **Zaokruživanje.** `Math.Round(x, 0, MidpointRounding.AwayFromZero)`, na kraju (interpolacija i koeficijent se računaju bez zaokruživanja).

### 5.3 Koeficijenti (odluka korisnika 26.11.2026)

Cena iz cenovnika je cena za prevoz tamo i nazad sa jednim punim pravcem. Km za cenu je km prvog pravca (`Km1`).

| Slučaj | Koeficijent | Subotica gr. – Radinac (277 km), 2000 t |
|---|---|---|
| Jedan pravac (stanice 1 i 3), puno | 2/3 | 9.955 EUR |
| Jedan pravac, prazno | 1/2 cene za **1600 t**, bez obzira na bruto (dopuna 28.11.2026) | |
| Dva pravca (stanice 1, 2, 3), puno-prazno ili prazno-puno | 1/1 | 14.933 EUR (kao ponude 9467 i 9480) |
| Dva pravca, puno-puno | 4/3 | 19.910 EUR |
| Dva pravca, prazno-prazno | ne postoji (korisnik 28.11.2026): nema cene, a predponuda se ne može sačuvati | |

Ranija protivurečnost (ponude 9467 i 9480 sa tri stanice imaju cenu pojasa 271–280 bez koeficijenta) je rešena: to je puno-prazno, koeficijent 1, po komercijalnom km (DIUM 277).

**Dopuna 28.11.2026 (korisnik, `OP_043_PonudaRazdvoji.sql`):**

- **Jedan pravac, prazno.** Cena je 1/2 cene iz cenovnika za 1600 t, ista za svaki bruto. Masa je u parametru `PONUDA_MASA_PRAZNO_T`. Isto pravilo važi i u kalkulatoru na ekranu Cenovnik.
- **Razdvoji puno i prazno.** Kod dva pravca puno-prazno ili prazno-puno, uz čekirano „Razdvoji puno i prazno“, svaka masa daje dve stavke: pun pravac 2/3 (`PONUDA_KOEF_RAZDVOJENO_PUNO`) i prazan pravac 1/3 (`PONUDA_KOEF_RAZDVOJENO_PRAZNO`). Zbir je 1/1. Stavka pamti pravac u `OP_PonudaStavka.RazdvojeniPravac` (1 ili 2). Za druge slučajeve čekiranje ne važi i stavka to kaže.
  - Udeli se primenjuju na koeficijent puno-prazno (`PONUDA_KOEF_PUNO_PRAZNO`), pa delovi zajedno uvek daju cenu cele stavke.
  - Prazan deo je zaokružena cela cena minus zaokružen pun deo, da zbir ne odstupi za 1 EUR zbog zaokruživanja.
  - Bez udela (OP_043 nije puštena) deo nema cenu, umesto da dobije celu cenu.
  - Uključivanje i isključivanje „Razdvoji“ čuva stavku: ceo prevoz i deo za pun pravac prelaze jedan u drugi (ID, artikal, veza sa Job-om); ručna cena ostaje samo na istom delu.
  - Delovi su označeni pravcem u tabeli predponude, na izboru stavke za Job, u štampi i u napomeni stavke u Largu (`PonPOpomba`). Količina (t) je za oba dela bruto.
  - Slične ponude prikazuju razdvojenu stavku kao jedan red sa zbirom oba dela (pogled `OP_vPonudaSlicne` iz OP_043).
- **Tonaža između kolona cenovnika** (na primer 1300 t između 1200 i 1600) dobija proporcionalnu cenu, kao i do sada.

Proba (Subotica gr. – Radinac, mrežni km 258,9, pojas 251–260):

| Slučaj | Cena |
|---|---|
| Jedan pravac, puno: 1200 / 1300 / 1400 / 1600 t | 8.397 / 8.463 / 8.529 / 8.661 |
| Jedan pravac, prazno: svaki bruto | 6.496 (1/2 od 12.992,10 za 1600 t) |
| Puno-prazno, 2000 t | 14.291 |
| Puno-prazno, razdvojeno | 9.528 + 4.763 (ranije 4.764, zbir 14.292) |
| Puno-puno | 19.055 |

### 5.4 Provera ulaza cenovnika (uvoz iz Excela, `frmOPCenovnik`)

Fajl: `cenovnik_Branko_2027.xlsx`. Čitaj samo listove **`Jeftina roba 2027`** (→ `JEFTINA`) i **`RID roba 2027`** (→ `RID`). Ostali listovi (`Jeftina roba`, `RID roba`, `Šine`) se ne uvoze.

- Red 4 je zaglavlje. Redovi 5–70 su pojasi: kolona **A** je tekst pojasa (`" do 50"`, `"51-60"` … `"691-700"`).
- Stepenici mase su blokovi kolona, a **cena 2027 je poslednja kolona bloka (zaglavlje `10%`)**:

| Masa | Kolona „10%“ |
|---|---|
| 1200 t | E |
| 1600 t | H |
| 1800 t | K |
| 2000 t | N |
| 2200 t | Q |
| 2400 t | T |

  Odgovarajuća kolona 2026 je prva kolona bloka (B, F, I, L, O, R). Zaglavlje (redovi 1 i 4) proveri po tekstu `10%` pre čitanja i prijavi grešku ako se raspored razlikuje.
- Kolone desno (W i dalje, „relacija“, „roba“, „po km“) su pomoćne i ne uvoze se.
- Nula ili prazno = rupa (`NULL`). U listu RID ima mnogo rupa (npr. pojasi 61–70 i 71–80 za mase od 1600 t); uvoz ih broji i ispisuje u `docs/PROVERA_UVOZ_CENOVNIKA.md`.
- Proveri svaku ćeliju: `Cena ≈ Cena2026 × 1,10` (tolerancija 1 EUR). Odstupanja (npr. ćelija 161–170 km, 2400 t u RID listu, vrednost oko 10.015) ispiši kao upozorenja, ne ispravljaj ih.
- Ponovni uvoz iste (`Vrsta`, `VaziOd`) zamenjuje stavke u jednoj transakciji.

### 5.5 Probni slučajevi (obavezno ih proveri i upiši u `docs/PROVERA_PONUDE.md`)

Cenovnik `Jeftina roba 2027`, pojas 271–280 (red 28), cene 2027: 1200 t = 13.178; 1600 t = 13.575,1; 1800 t = 14.253,855; 2000 t = 14.932,61; 2200 t = 15.611,365; 2400 t = 16.061,265.

| km | masa | očekivano (bez koeficijenta) |
|---|---|---|
| 275 | 2000 | **14.933** (kao u ponudama 9467 i 9480) |
| 275 | 1800 | 14.254 |
| 275 | 2200 | 15.611 |
| 275 | 2400 | 16.061 |
| 275 | 2100 | 15.272 (sredina 2000 i 2200) |
| 275 | 1700 | 13.914 (sredina 1600 i 1800) |
| 275 | 1000 | 13.178 (cena za 1200 t) |
| 275 | 2500 | greška „iznad 2400 t“ |
| 271 | 2000 | isti pojas kao 275 |
| 280,2 | 2000 | pojas 281–290 (`ceil`) |
| 701 | 2000 | greška „nema pojasa“ |

## 6. Kilometraža po registru pruga

- Km se računa u jednom pravcu između dve stanice kroz graf registra: `planiranje.OP_MrezaVeza`, klasa `Graf` (Dijkstra) u `Pravila/Ruta.cs`. Pogledaj kako `frmOPMapa` i `Rutiranje.cs` pozivaju graf i iscrtavaju rutu (`CrtajRute`, `OznaciTacke`) i ponovi isti obrazac; ne piši drugi graf.
- Napravi `Pravila/PonudeKm.cs` sa funkcijom koja za dve `OP_Stanice.ID` vraća km (ili `null` kad nema puta). `Km1` = stanica 1 → 2 (ili 1 → 3 kad nema stanice 2), `Km2` = stanica 2 → 3.
- **Dva identiteta stanice.** Mapa koristi `OP_Stanice.ID`. Job i artikli koriste `dbo.stanice.ID`. Veza je `OP_Stanice.IzvorniID` (uz `COALESCE(DuplikatOd, ID)`, kao u `frmOPJobs`). Stanica iz Registra bez `IzvorniID` može da se koristi za km i cenu, ali **ne može da se upotrebi za Job ni za artikal**; prikaži upozorenje i predloži povezivanje u `frmOPRegistar`.

## 7. Artikal po relaciji (Largo `MaticniPodatki`)

- Naziv artikla opisuje rutu u obliku `S1-S2-S3`, npr. „SUBOTICA GR-RADINAC-SUBOTICA GR“ (artikal 1845) ili „SUBOTICA GR-BRASINA GR-SUBOTICA GR“ (1401). Sve su i usluge poput manevrisanja (1641) i RCH vuče (2964).
- Pravilo za prevoz: sastavi `S1-S2-S3` (ili `S1-S3`) od naziva `dbo.stanice` za stanice stavke, normalizuj ga postojećom `StationNames.Normalize` i poredi sa normalizovanim nazivima artikala (`OP_vPonudaArtikal`). `PonPNaziv` u Largu je `char(70)`: poredi i skraćeno ako je naziv duži.
- Nađen tačno jedan artikal → `ArtikalStatus = NADJEN`. Nijedan → `NEMA`. Više → prikaži izbor, status `NADJEN` tek posle izbora.
- Za `NEMA` stavka ostaje u ponudi, ponuda postaje `CEKA_ARTIKAL`, a dugme **„Obavesti komercijalistu“** upisuje događaj `KOMERCIJALISTA_OBAVESTEN` i, ako je kanal poznat (odeljak 11), šalje poruku. Komercijalista otvara novi `MaticniPodatak` u Largu; posle toga „Osveži artikle“ traži ponovo i status prelazi u `NADJEN`.
- Nikad ne pravi artikal u Largu iz našeg koda.
- **Dopuna 26.11.2026 (zahtev korisnika):**
  - Za prevoz se nude samo artikli sa `MpSifProdSkup = 1` (`OP_040_PonudaArtikalGrupa.sql` dodaje grupu u `OP_vPonudaArtikal`); „Dodaj uslugu“ i dalje nudi sve artikle.
  - `MpSifra` je šifra koja se upisuje u stavku, a `MpNaziv` (uz `MpDoNaziv` kad je naziv odsečen na 35 znakova) je ruta, tj. niz stanica. `Pravila/FaktureRuta.cs` razlaže naziv na stanice mreže (stanica sa crticom u imenu, npr. Lozovik-Saraorci, se prepoznaje; tačan naziv stanice ima prednost nad varijantom sa „gr“ ili bez njega).
  - Kad nijedan naziv ne odgovara relaciji, artikal čija ruta ima iste stanice istim redom važi kao nađen (`NADJEN`).
  - „Izaberi artikal…“ ređa artikle prevoza po sličnosti rute sa relacijom (`Pravila/ArtikalSlicnost.cs`): prvo ★ (odgovara relaciji), pa od najmanjeg odstupanja. Odstupanje je zbir mrežnih km između stanica na istom mestu u ruti; kad se broj stanica razlikuje, porede se prva i poslednja, uz 100 km za svaku stanicu viška ili manjka. Uz svaki artikal piše zašto je sličan (npr. „odstupanje 4 km: Radinac umesto Mala Krsna“).

## 8. Ekrani

Meni: Transport / Planiranje, nova grupa „Ponude“ pored „JOBS“, dugmad **Ponude** (`frmOPPonude`) i **Cenovnik** (`frmOPCenovnik`). Naslovi počinju sa „Planiranje · “. Sve forme nasleđuju `BaseForm`, imaju `*.NoviIzgled.cs`, a grid koristi `GridColumnFilters` i `GridTitles` (pravilo 3.11).

### 8.1 `frmOPPonude`, tab „Predponuda“

- **Levo:** mapa (`KontrolaMape`). Klik postavlja redom stanicu 1, 2, 3; ruta se crta (`CrtajRute`), tačke se označavaju (`OznaciTacke`). Ispod mape je „Km: … u jednom pravcu“ (ili „… + … u dva pravca“).
- **Gore desno:** Platilac (izbor iz `Partnerji`, sa pretragom), NHM (izbor iz šifarnika, uz oznaku RID), Bruto (t) (jedna ili više masa, razdvojenih zarezom; svaka je posebna stavka), Stanica 1/2/3 (izbor sa pretragom, usklađen sa mapom), Smer (puno ili prazno po pravcu).
- **Sredina, „Predlog cene“:** po jedan red za svaku masu: Bruto, Km, Cenovnik, Osnova, Koef., Cena EUR, Artikal (čip „nađen“ / „čeka artikal“). Tooltip prikazuje `ObjasnjenjeCene`. Ćelija cene dozvoljava ručnu cenu (traži razlog). Upozorenja (rupa, koeficijent nedefinisan, masa iznad 2400) prikaži u redu, ne u prozorčiću.
- **Dugmad:** „Napravi predponudu“ (upisuje `OP_Ponuda` + stavke + događaj u jednoj transakciji), „Dodaj uslugu“ (ručna stavka `USLUGA`: opis, artikal, cena), „Obavesti komercijalistu“ (samo za stavke sa `NEMA`).
- Dok se unose podaci, tab „Slične ponude“ se osvežava po km, NHM i relaciji iz ove forme (dugme „Prenesi iz predponude“).

### 8.2 `frmOPPonude`, tab „Slične ponude“

**Filteri su iznad grida.** Redom: Partner (izbor, „Svi partneri“), Daljina od – do (km; podrazumevano `Km ± PONUDA_KM_TOLERANCIJA` iz predponude), NHM, Relacija (tekst, traži normalizovano u nazivu relacije), dugme **Traži**.

Grid (`OP_vPonudaSlicne`): Ponuda, Datum, Partner, Relacija, Km, NHM, Bruto, EUR, Izvor (`Largo` / `Nacrt` / `Upisana`). Ispod grida traka sa dugmadima: **Otvori** (dupli klik isto), **Uporedi** (prikaz izabrane ponude pored predloga: razlika u km i u ceni u %), **Primeni cenu** (upisuje cenu izabrane stavke kao `CenaRucna` sa razlogom „po ponudi <broj>“).

Ograničenje: Largo ponude imaju relaciju samo kao tekst u nazivu artikla, pa im je `Km = NULL`. Dodaj kvačicu **„Uključi ponude bez km“** (podrazumevano uključena): filter po daljini se na takve redove ne primenjuje, a filter po relaciji radi nad tekstom. Dopuna (faza 2b, ako korisnik odobri): računanje km za stare ponude parsiranjem naziva artikla u stanice kroz `StationNames.Normalize` i `OP_Stanice`, uz upis u keš tabelu; redovi koji se ne mogu parsirati ostaju bez km.

### 8.2a `frmOPPonude`, tab „Slične fakture“ (dopuna 26.11.2026)

Kao „Slične ponude“, nad stavkama Largo faktura (`dbo.Faktur`, `dbo.FakturPostav`), samo čitanje kroz `OP_vFakturaLargo` (`OP_039_SlicneFakture.sql`).

- Naziv artikla na fakturi može biti izmenjen, pa se relacija uzima iz **današnjeg naziva artikla** u `MaticniPodatki` po šifri; naziv sa fakture se prikazuje pored njega.
- Nazivi kolona faktura se proveravaju u bazi (po uzoru na `Ponudba`/`PonudbaPostav`: `FakStFak`, `FakDatFak`, `FakPart`, `FakPStFak`, `FakPSifra`, `FakPCenaEM` …). Ako obavezna kolona ne postoji, pogled je prazan, a izveštaj skripte ispisuje stvarne kolone.
- **Masa (bruto, t)** je količina čija je jedinica mere „T“ (`FakPEM`/`FakPEM2`, kao `PonPEM2 = 'T'` u ponudama); bez jedinica mere uzima se druga količina. Obe količine i jedinice se prikazuju.
- Filteri: partner, datum fakture od–do, daljina (km prvog pravca rute, iste osnove kao predponuda), NHM, reči relacije (u nazivu artikla ili na fakturi), „Ista relacija kao predponuda (po stanicama)“, „Uključi fakture bez km“. Dugmad: Traži, Prenesi iz predponude.
- Grid: Faktura, Datum, Partner, Relacija, Na fakturi, Stanice (prepoznate iz naziva), Km, Izvor km, NHM, Količina, JM, Količina 2, JM 2, Bruto (t), Cena, Valuta. Ispod: Otvori (sve stavke fakture), Uporedi, Primeni cenu (ručna cena sa razlogom „po fakturi <broj> (Largo)“).

### 8.3 `frmOPPonude`, tab „Sve ponude“

Lista `OP_Ponuda` sa statusom, platiocem, brojem stavki i brojem stavki koje čekaju artikal. Filteri iznad liste: Status, Platilac, Datum od–do. Otvaranje ponude učitava je u tab „Predponuda“ radi izmene (osim `UPISANA`, koja je samo za čitanje).

### 8.4 Job iz stavke (izmena `frmOPJobs`)

- Dodaj polje **„Stavka ponude“** (izbor stavki platioca sa statusom ponude `SPREMNA` ili `UPISANA` i tipom `PREVOZ`). Izbor popunjava platioca, stanice 1–3 (preko `IzvorniID`), NHM i bruto (iz stavke), korisnik ih može promeniti.
- Čuvanje upisuje `OP_PonudaJob` u istoj transakciji kao `OP_Jobs` i `OP_JobsLog` (nov red, „vezan za stavku ponude P-… / RB“).
- **Provera mase:** ako je bruto Job-a veći od mase stavke, prikaži upozorenje „Bruto je veći od mase u stavci ponude“ (ne blokiraj; odluka „upozoriti ili blokirati“ je otvorena, odeljak 11).
- Stavka sa statusom `NEMA` ne nudi se u izboru. Za stavku bez `IzvorniID` na stanici prikaži poruku iz odeljka 6.
- Na ekranu Ponude dugme **„Napravi Job iz stavke“** otvara `frmOPJobs` sa unapred izabranom stavkom.

### 8.5 `frmOPCenovnik`

Tabovi: **Uvoz** (izbor Excel fajla, pregled po listu, dugme „Uvezi“, izveštaj o rupama i odstupanjima), **Pregled** (grid pojas × masa za izabrani cenovnik, cena 2027 i 2026), **Istorija** (verzije cenovnika). Za čitanje Excela koristi istu biblioteku kao `Agenti jobs/ExcelRoutes.cs`.

## 9. Struktura koda

```
Planiranje/
  SQL/       OP_033_Ponude.sql, OP_034_FormePonude.sql
  Modeli/    Ponuda.cs, PonudaStavka.cs, CenovnikRed.cs, ObracunCene.cs
  Podaci/    CenovnikRepo.cs, PonudeRepo.cs, PonudeSlicneRepo.cs, PonudeArtikalRepo.cs
  Pravila/   CenovnikObracun.cs, PonudeKm.cs, PonudeArtikal.cs, CenovnikUvoz.cs
  Forme/     frmOPPonude.cs (+ .Designer.cs, .NoviIzgled.cs), frmOPCenovnik.cs (+ isti), dopuna frmOPJobs
  docs/      SPECIFIKACIJA_PONUDE.md (ovaj fajl), PROVERA_UVOZ_CENOVNIKA.md, PROVERA_PONUDE.md
```

Repozitorijumi prate obrazac iz odeljka 5.1 glavne specifikacije (`Db.Open/Command/Table/Lock`, parametri, `RowVer`). Transakcija ponude prati obrazac 5.2: zaključaj `Db.Lock(c, tx, "OP_Ponuda_" + id)`, upiši, događaj, `Commit`.

## 10. Faze rada i prihvatanje

| Faza | Sadržaj | Prihvatanje |
|---|---|---|
| **1** | `OP_033` (tabele i parametri), `OP_034` (prava), `CenovnikUvoz`, `CenovnikObracun`, `PonudeKm`, `frmOPCenovnik`, meni | Drugi prolaz skripti ne dodaje redove; uvoz daje izveštaj rupa; svih 11 probnih slučajeva iz 5.5 daje očekivano; grep iz pravila 3.4 je prazan |
| **2** | `frmOPPonude` (tabovi Predponuda, Slične ponude, Sve ponude), pogledi, artikal po relaciji, događaji | Predponuda sa tri mase upisuje jednu ponudu i tri stavke; „Primeni cenu“ radi; bez prava forma se ne otvara; stavka bez artikla daje status `CEKA_ARTIKAL` |
| **2b** | (opciono) km za stare Largo ponude | Prihvata korisnik posle pregleda uzorka |
| **3** | Polje „Stavka ponude“ u `frmOPJobs`, `OP_PonudaJob` | Job se čuva sa vezom i događajem; upozorenje o masi radi; drugi Job na istu stavku je dozvoljen ili ne prema odluci korisnika |
| **4** | Upis ponude u Largo (**samo uz pisano odobrenje**) | Tek posle analize brojača i probnog upisa na kopiji baze |

**Pre faze 4 je obavezna analiza (ne piši kod dok se ne uradi i ne odobri):** ponuda u Largu troši **četiri brojača** (`PonStPon`, `PonPStDokRef` sa vrstom dokumenta `PKU`, `PonPDokZap` koji je zajednički sa drugim dokumentima, `PonPPonZap`). Verovatno je `RegisterStevilk` tabela brojača, ali mehanizam dodele nije poznat. Takođe postoje okidači (npr. `PonudbaZg_ins`) i ograničenja. Zatraži od korisnika izlaz read-only skripte: `RegisterStevilk`, okidači nad `Ponudba` / `PonudbaPostav`, PK i podrazumevane vrednosti, `MAX` / `COUNT` brojača, uzorak `MaticniPodatki` za artikle 1845, 1401, 2964, 1641 i šifarnici `DobavPogoji`, `NacinDobave`, `MaliSifranti`. Bez toga ne upisuj ništa u `dbo`.

Na kraju svake faze upiši u `docs/PLAN_RAZVOJA_OP.md` „Urađeno“, datum i otvorena pitanja.

## 12. Komercijalna rastojanja (DIUM i ST 34), dopuna od 26.11.2026

Važi `DORADA_KOMERCIJALNI_KM.md` (ima prednost gde se razlikuju). Ukratko:

- **DIUM RS(72)**, izdanje 01.07.2021. („Srbija Kargo“): za 104 stanice rastojanje do 11 graničnih tačaka i rastojanja između graničnih tačaka. Ulaz je `docs/ulaz/DIUM_RS72_2021-07-01_rastojanja.csv`, a skripta `OP_036_KomercijalnaRastojanja.sql` (brojevi 035 i 036 iz dorade su pomereni jer je `OP_035_FormePonude` zauzet) pravi `OP_KomGranica`, `OP_KomRastojanje` i `OP_vKomRastojanje`, i unapred prazne kolone `OP_MrezaVeza.KmKomercijalno`, `KmKomIzvor`, `OP_PrugaMesto.StacionazaKomKM`. Podatke u skripti pravi `Alati/Gen_OP_036_DIUM.ps1`.
- **ST 34 (JŽ, 2001)** je skeniran. Po odluci korisnika (26.11.2026) uvodi se **tamo gde se slaže sa DIUM**: `OP_038_KomercijalnaST34.sql` (očišćen OCR) i `Pravila/KomercijalnoST34.cs`. Na delu pruge između dve DIUM tačke čija je razlika km tačno ista kao po ST 34, stanica dobija km (izvor `STP34`). Dve stanice na takvom delu iste pruge dobijaju razliku km po ST 34. Kolone `KmKomercijalno` i `StacionazaKomKM` ostaju prazne, jer ST 34 ima svoje pruge.
- **Najbliža stanica** (odluka korisnika 26.11.2026): stanica bez svog komercijalnog km dobija km najbliže stanice po mreži koja ga ima, najviše `PONUDA_KOM_NAJBLIZA_MAX_KM` (50 km) daleko (izvor `DIUM_NAJBLIZA`), uz upozorenje u stavci.
- `OP_037_PonudaKmOsnov.sql` dodaje u `OP_PonudaStavka` kolone `KmOsnov`, `KmKom1`, `KmKom2`, `KmKomIzvor` (postojeće stavke dobijaju `MREZNI`) i pravi ponovo `OP_vPonudaStavka` i `OP_vPonudaSlicne`.
- Pravilo (`Pravila/PonudeKm.cs`), redom: dve granične tačke → tranzit iz DIUM; granična tačka i stanica sa DIUM redom → DIUM; sa ST 34 potvrđenim po DIUM → STP34; inače najbliža stanica (DIUM_NAJBLIZA); dve stanice u unutrašnjosti → razlika po ST 34 ako su na istoj potvrđenoj pruzi, inače nema. Mrežni km se nikad ne meša sa komercijalnim. Za komercijalnu osnovu bez komercijalnog km cena se ne računa i stavka dobija upozorenje.
- Forma prikazuje oba km („Km: mreža 258,9 · komercijalno 277 (DIUM)“), a korisnik bira „Km za cenu“: Komercijalni (DIUM) ili Mrežni. `KmZaCenu` je `ceil` km izabrane osnove.
- Probni slučaj: Subotica gr.–Radinac je po DIUM 277 km (pojas 271–280), pa 2000 t, `Jeftina roba 2027` daje osnovnu cenu **14.933 EUR**. To je cena za Subotica gr. – Radinac – Subotica gr., puno-prazno (koeficijent 1/1), kao ponude 9467 i 9480; u jednom pravcu puno je 2/3, tj. 9.955 EUR (odeljak 5.3).
- Odluke korisnika 26.11.2026: podrazumevano je Komercijalni; izbor važi za celu ponudu; kad komercijalnog km nema, izbor ostaje, a cena je prazna; kod dva pravca cena ide po prvom pravcu. Niš ranžirna koristi DIUM rastojanja Crvenog Krsta (Dimitrovgrad gr. – Niš ranžirna je 113 km), Beograd ranžirna je „Beograd ranžirna A“, Kikinda granica (660) je Banatsko Veliko Selo gr., a Prijepolje teretna granica (671) je Vrbnica gr.

## 11. Otvorena pitanja (pitaj korisnika kad dođeš do njih)

1. (Rešeno 26.11.2026) Koeficijenti za tri stanice i km za cenu (prvi pravac), odeljak 5.3.
2. (Rešeno 26.11.2026) Koeficijent za dva pravca puno-puno je 4/3.
3. Kanal obaveštenja komercijaliste: mejl (`MailRepository`, na koju adresu) ili samo događaj i oznaka u programu.
4. Uvlače li se stare Largo ponude u pretragu sličnih samo kao tekst (faza 2) ili i sa računatim km (faza 2b).
5. Cenovnik po datumu ponude ili uvek najnoviji.
6. Upozoriti ili blokirati kad bruto Job-a premašuje masu stavke; sme li više Job-ova na istu stavku.
7. Popunjavanje rupa u RID listu (predlog: linearno po km, uz odobrenje) i provera ćelije 161–170 km / 2400 t (oko 10.015).
8. (Rešeno 26.11.2026) Šifarnik NHM je `planiranje.tmpNHM`, a RID roba je tarifni razred 2. JOBS i dalje čuva ID iz `dbo.NHM` (i najave ga tako donose), pa se za Job iz stavke uzima najduža šifra iz `dbo.NHM` kojom NHM stavke počinje.
9. Tačni nazivi kolona u `MaticniPodatki` i `Partnerji` za poglede iz 4.3, ako ih ne možeš pročitati iz koda.
10. Pravila za normalizaciju naziva stanica kad naziv artikla ne odgovara nijednoj stanici (npr. skraćenice, `char(70)`).
11. (Rešeno 26.11.2026) ST 34 se uvodi tamo gde se slaže sa DIUM (odeljak 12); OCR je očišćen u `docs/ulaz/STP34_2001_ociscen.csv`. Ostaje: ceo ST 34 nije pročitan, pa pruge bez dve DIUM tačke ne daju izvedene km.
12. (Rešeno 26.11.2026) Mrežni km se prikazuju korisniku svuda; komercijalni se koriste samo u ponudama, uz izbor osnove pri izradi ponude. Videti `DORADA_KOMERCIJALNI_KM.md`.

---

## Dodatak A. Mapiranje u Largo (samo za fazu 4, iz uzoraka ponuda 9467 i 9480)

**`dbo.Ponudba` (zaglavlje):** `PonStPon` (broj), `PonStatus` `'OD'`, `PonDatPon` / `PonDatPovpr` / `PonDatVelja` (datumi), `PonRefer` 132, `PonSmSifra` `'VUCA'`, `PonValutaCene` `'EUR'`, `PonVrsteTec` 1, `PonNacOdg` `'1'`, `PonDobPogoji` 3, `PonNacinDobave` 8, `PonNacinPlacila` 1, `PonZnes`, `PonDniDoPlac` 30, `PonJezikIzp` `'SR'`, `PonOpomba1/2/3`, `PonModul` `'DOMA'`, `PonOznPon` = `PonStPon`, `PonPart` = `PonPartPrjm` = `PaSifra` platioca. Naziv, ulica, mesto i PIB se kopiraju iz `Partnerji`.

**`dbo.PonudbaPostav` (stavka):** `PonPPonZap` (ključ), `PonPStPon` (broj ponude), `PonPStPos` (redni broj), `PonPSifra` (artikal), `PonPNaziv` (naziv artikla, `char(70)`), `PonPEM` `'VOZ'`, `PonPEM2` `'T'`, `PonPKol` 1, `PonPKol2` = masa, `PonPCenaEM` = cena, `PonPOpomba` = `NHM: <broj>`, `PonPStatus` `'OD'`, `PonPOznaka` `'S'`, `PonPKoda`, `PonPSmSifra`, `PonPLokac` `'*'`, `PonPBarCode` (po artiklu), `PonPDokZap`, `PonPStDokRef` / `PonPVrstDokRef` `'PKU'`.

Vrednosti koje se ponavljaju u svim uzorcima (`PonRefer`, `PonDobPogoji`, `PonNacinDobave` itd.) ne ugrađuj u kod bez provere značenja sa korisnikom. Upis ide u jednoj transakciji sa `sp_getapplock` na brojaču, uz događaj `UPISANA_U_LARGO` i postavljanje `LargoPonStPon` i `LargoPonPPonZap`.
