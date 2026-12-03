# Predlog izmena: Lead (L-0001) → Tražnja kupca + Ponuda u Largu

Dopuna `PRENOS_PONUDE_U_LARGO.md` i `SPECIFIKACIJA_PONUDE.md`. Predlog od 30.11.2026.
Izvor za Tražnju: Largo skripta `povpkup.bdf` (forma „Potražnja kupca“, tabele `PovKupcev` i `PovKupcevPostav`) i slike Tražnje 8940.

## Stanje implementacije (30.11.2026)

Faze A i B su urađene, prevedene (x64) i probane na `Planiranje_Proba` sa pravom strukturom Largo tabela (Proba vraćena iz `Planiranje_Proba_pre_lead.bak`). Na radnoj bazi skripte nisu puštene.

| Deo | Stanje |
|---|---|
| Naziv „Lead“, broj `L-0001` (model, lista, pogled u `OP_043`), meni „Leadovi“, nazivi tabova i dugmadi | urađeno |
| Skripta: **`OP_044_Lead.sql`** (broj 043 je zauzet razdvajanjem puno-prazno): kolone iz 3.2, `LargoPkPPovZap`, prekidač `PONUDA_LARGO_TRAZNJA_UPIS = 0` | urađeno, nije puštena |
| Ekran: polje „Tekst mejla kupca“ (prvo ispod broja), kontakt osoba, referent (`dbo.Delavci`), uslovi isporuke (`dbo.DobavPogoji`), primalac, mesto troška, modul; posle izbora platioca prazna polja se popunjavaju iz poslednje Tražnje (ili ponude) partnera, uz poruku odakle | urađeno |
| Predpregled: „Prema Vašem upitu:“ i tekst mejla, prelom na širinu strane i nastavak na sledećim stranama | urađeno |
| Upis: Tražnja (`PovKupcev`, `PovKupcevPostav`) pa Ponuda u jednoj transakciji, veza stavka na stavku, tekst mejla u `PkOpomba3`/`PonOpomba3`, provera posle upisa | urađeno |
| Stvarni upis Tražnje | **isključen** dok je `PONUDA_LARGO_TRAZNJA_UPIS = 0`: probni upis pravi Tražnju i Ponudu, stvarni samo Ponudu (kao do sada) |
| Faza D („Predloži iz mejla“) | nije rađena |

Provereno čitanjem radne baze (30.11.2026, ponude 9491 i 9508, Tražnje 8928 i 8940) i ugrađeno:
- stavke ponude: `PonPVrstDokRef = 'PKU'`, `PonPStDokRef` = broj Tražnje, `PonPDokZap = PkPPovZap` (veza potvrđena za sve stavke);
- **zaglavlje ponude nema vezu**: `PonVrstDokRef` prazan i `PonStDokRef = 0` i kod ponuda iz Tražnje;
- `PkOznaka = PkStPov` kod svih 8.941 Tražnji; zaglavlje Tražnje sa ponudom je `PO`, a njene stavke ostaju `OD`;
- Tražnja čuva cenu u stavci (8928: 10.869; 8940: 0) pa se upisuje cena iz Leada; tone se u Tražnju ne upisuju (`PkPEM2` prazno, `PkPKol2 = 0`);
- `PkOpomba3` i `PonOpomba3` su `varchar(2048)`: duži mejl se skraćuje, probni upis i predpregled to javljaju;
- okidači na `PovKupcev` i `Ponudba` samo pišu istoriju (`PovKupcevZG`, `PonudbaZG`); `PovKupcev` nema arhivu, brojevi su MAX + 1;
- referent i uslovi isporuke se u Largu ručno razlikuju između Tražnje i ponude (8940: referent 2, uslovi 3; 9508: 132 i 6); iz Leada se u oba upisuje isto.

Proba (30.11.2026): Lead se čuva i učitava sa mejlom od 15.977 znakova bez razlike; predlog zaglavlja dolazi iz Tražnje (ili ponude za partnera bez Tražnje); predpregled ima 3 strane sa nastavkom mejla; probni upis ostavlja Largo nepromenjen; stvarni upis sa isključenom Tražnjom pravi samo ponudu bez veze; sa uključenom pravi Tražnju (`PO`, stavke `OD`) i ponudu povezanu stavka na stavku, a okidač upisuje istoriju.

Za fazu C (stvarni upis Tražnje na radnoj bazi): pustiti `OP_043` ponovo (broj `L-` u pogledu) i `OP_044`, napraviti jedan Lead, pogledati probni upis i tek onda, uz odobrenje, `PONUDA_LARGO_TRAZNJA_UPIS = 1`.

## 1. Tok rada (novi)
1. Korisnik **kopira tekst mejla** kupca u prozor (novo polje „Tekst mejla“).
2. Prema tekstu pravi **Lead** (do sada „predponuda“, broj `L-0001`): više stavki za različite relacije, bruto mase i dodatne usluge. Obračun cene, km, artikal i NHM ostaju kao do sada.
3. „Prenesi u Largo“ iz Leada formira u Largu **Tražnju (PKU)** i **Ponudu**, povezane među sobom. Tekst mejla ide u **Tekst 3** i Tražnje i Ponude.

## 2. Šta je poznato o vezi Tražnja ↔ Ponuda
| Nalaz | Izvor |
|---|---|
| Tražnja je `PovKupcev` (zaglavlje, ključ `PkStPov`) i `PovKupcevPostav` (stavke, ključ `PkPPovZap`, veza `PkPStPov`) | `povpkup.bdf` |
| Vrsta dokumenta je `PKU` (stavke `PKP`) | `const vrstaDok = "PKU"` |
| Ponuda iz Tražnje se pravi dugmetom „Generiši ponudu“ (`Orodja("6")`), funkcija `Uvoz` u `PovkvPon.sam`; pre toga se status Tražnje `OD` menja (`povst.sam`, `SpremeniStatus1`), u ekranu je `PO` | `povpkup.bdf`, slika 8940 |
| Stavke ponude imaju `PonPVrstDokRef = 'PKU'`, `PonPStDokRef` = broj Tražnje (npr. 8928) i `PonPDokZap` = ključ stavke Tražnje (pretpostavka, proveriti) | podaci ponude 9491 |
| Tekst 1/2/3 Tražnje su `PkOpomba1/2/3` (`PkOpomba3` varchar(2048) je tekst mejla) | `.bdf`, slika |
| Cena u Tražnji je 0 (`PkPCena`), NHM je u napomeni stavke (`PkPOpomba` = `NHM: 9922 10`) | slika 8940 |

**Ispravka ranijeg rešenja:** `PonPStDokRef` i `PonPDokZap` NISU brojači. To su reference na Tražnju. Dosadašnji `SledeciBrojevi` (MAX+1 za PKU i `PonPDokZap` po 21 tabeli) treba ukloniti. Preostaju brojači koji stvarno postoje: `PonStPon`, `PonPPonZap`, `PkStPov`, `PkPPovZap` (i `PkOznaka`, ako ga Largo dodeljuje).

## 3. Izmene

### 3.1 Naziv i prikaz (bez promene tabela)
- Broj: `P-0001` → `L-0001` (`PonudaOP.BrojZa`, `PonudeRepo.Lista`, naslovi, poruke). Postojeće predponude postaju `L-<ID>`.
- Naslovi: „Ponude kupcima“ → „Leadovi“, tab „Predponuda“ → „Lead“, „Sve ponude“ → „Svi leadovi“, dugme „Napravi predponudu“ → „Sačuvaj Lead“, „Prenesi u Largo“ → „Prenesi u Largo (Tražnja + Ponuda)“. „Slične ponude“ ostaje (to su Largo ponude).
- Tabele `OP_Ponuda*` se ne preimenuju (manje rizika).

### 3.2 Baza (nova skripta `OP_043_Lead.sql`, idempotentna)
`planiranje.OP_Ponuda` dobija:
| Kolona | Tip | Namena |
|---|---|---|
| `TekstMaila` | nvarchar(max) NULL | tekst mejla kupca (izvor istine u Leadu) |
| `KontaktOsoba` | nvarchar(35) NULL | `PkKontOseba` / `PonKontOseba` |
| `ReferentSifra` | int NULL | `PkRefer` / `PonRefer`; podrazumevano ulogovani komercijalista |
| `MestoTroska` | nvarchar(8) NULL | `PkSmSifra` / `PonSmSifra` (npr. `VUCA`) |
| `Modul` | nvarchar(10) NULL | `PkModul` / `PonModul` (`DOMA`, `INO`) |
| `UsloviIsporukeSifra` | smallint NULL | `PkDobPogoji` / `PonDobPogoji` |
| `PrimalacID` | int NULL | `PkPrejemnik` (podrazumevano platilac) |
| `LargoTraznjaStPov` | int NULL | broj Tražnje u Largu posle upisa |

`planiranje.OP_PonudaStavka` dobija `LargoPkPPovZap int NULL`. Statusi Leada ostaju `NACRT`, `CEKA_ARTIKAL`, `SPREMNA`, `UPISANA` (= Tražnja i Ponuda upisane), `OTKAZANA`.
Podrazumevane vrednosti (referent, uslovi, mesto troška, modul) uzimaju se iz **poslednje Tražnje istog partnera**, a korisnik ih menja u polju. Time se rešava otvoreno pitanje o šiframa iz šablona ponude.

### 3.3 Ekran `frmOPPonude`
- Novo višelinijsko polje **„Tekst mejla“** (nalepi se Ctrl+V), čuva se uz Lead, prikazuje se i u predpregledu.
- Nova polja: kontakt osoba, referent, uslovi isporuke, mesto troška, modul (sa podrazumevanim vrednostima iz 3.2).
- Faza 2 (opciono): „Predloži iz mejla“ izvlači iz teksta NHM, mase (`t`), stanice (preko `StationNames.Normalize`) i nudi ih kao **predlog** koji korisnik potvrđuje; ništa se ne popunjava tiho.

### 3.4 Predpregled (`PonudaPredpregled`)
Posle tabele ispisuje „Prema Vašem upitu:“ i **tekst mejla** (kao Tekst 3 na ponudi 9491). Duge tekstove stranici (već postoji brojanje strana; dodati visinu teksta).

### 3.5 Upis u Largo (`PonudeLargoRepo.Upisi`): dva dokumenta, jedna transakcija
Redosled (prvo uvek probni upis sa `ROLLBACK`, kao do sada):
1. **Tražnja:** `PovKupcev` (`PkStPov`, `PkOznaka`, `PkDatPovpr`, `PkRefer`, `PkPart`, `PkPrejemnik`, `PkNaziv`, `PkNaslov`, `PkKraj`, `PkTelefon`, `PkFaks`, `PkKontOseba`, `PkSmSifra`, `PkValutaCene`, `PkModul`, `PkDobPogoji`, `PkOpomba1/2/3` = tekst mejla u 3) i `PovKupcevPostav` po jedna stavka za svaku stavku Leada (`PkPPovZap`, `PkPStPov`, `PkPStPos`, `PkPOznaka`='S', `PkPSifra`, `PkPNaziv`, `PkPEM`='VOZ', `PkPKol`=1, `PkPCena`=0, `PkPOpomba`=`NHM: …`). Kolone i podrazumevane vrednosti se čitaju iz `sys.columns`; ostale se kopiraju iz poslednje Tražnje (isti mehanizam kao za ponudu).
2. **Ponuda:** kao do sada, ali zaglavlje iz Tražnje (`PonRefer`, `PonSmSifra`, `PonDobPogoji`, `PonModul`, `PonKontOseba`), `PonOpomba3` = tekst mejla, a stavke sa `PonPVrstDokRef='PKU'`, `PonPStDokRef=PkStPov`, `PonPDokZap=PkPPovZap` odgovarajuće stavke Tražnje.
3. Status Tražnje `OD` → `PO` (kao Largo posle generisanja ponude); okidači Larga pišu istoriju (`PonudbaZG` i verovatno `PovKupcevZG`).
4. `OP_Ponuda`: `Status=UPISANA`, `LargoTraznjaStPov`, `LargoPonStPon`; stavke: `LargoPkPPovZap`, `LargoPonPPonZap`; događaj `UPISANA_U_LARGO`.
5. Provera pre potvrde: broj stavki i zbir u Tražnji i Ponudi, veza stavka-na-stavku (`PonPDokZap = PkPPovZap`).
Kontrole: PK na `PkStPov`/`PkPPovZap`/`PonStPon`/`PonPPonZap` (proveriti), `PONUDA_LARGO_UPIS = 0` ostaje prekidač za stvarni upis.

## 4. Fajlovi koji se menjaju
| Fajl | Izmena |
|---|---|
| `SQL/OP_043_Lead.sql` (novo) | kolone iz 3.2 |
| `Modeli/Ponuda.cs`, `Modeli/PonudaStavka.cs` | nova polja, `BrojZa` → `L-` |
| `Podaci/PonudeRepo.cs` | čuvanje i učitavanje novih polja, `Lista`, poruke |
| `Podaci/PonudeLargoRepo.cs` | Tražnja + Ponuda, uklanjanje MAX+1 za PKU/`PonPDokZap`, podrazumevane vrednosti iz poslednje Tražnje |
| `Forme/frmOPPonude*.cs` | polja, nazivi, dugmad |
| `Pravila/PonudaPredpregled.cs`, `Modeli/PonudaIspis.cs` | tekst mejla |
| (faza 2) `Pravila/PonudaIzMaila.cs` | predlozi iz teksta mejla |

## 5. Šta mi treba da bih ovo implementirao
1. Izlaz upita za ponudu **9508** i njenu Tražnju: `Ponudba`/`PonudbaPostav` (`PonVrstDokRef`, `PonStDokRef`, `PonPDokZap`), `PovKupcev`, `PovKupcevPostav`, provera da li je `PonPDokZap = PkPPovZap` (upiti su u prethodnoj poruci).
2. Struktura i okidači `PovKupcev` i `PovKupcevPostav`, maksimumi `PkStPov`, `PkPPovZap`, `PkOznaka`.
3. Largo skripte `PovkvPon.sam` (funkcija `Uvoz`) i `povst.sam` (`SpremeniStatus1`): tačno šta Largo radi pri pravljenju ponude iz Tražnje.
4. Kako se dodeljuje `PkOznaka` (`FunProd.CreateDenForDoc`) i `PkStPov` (`docserialnum.lib.sam`): iz tih skripti ili upita.

## 6. Faze
| Faza | Sadržaj | Prihvatanje |
|---|---|---|
| A | Preimenovanje u Lead (`L-`), polje „Tekst mejla“, nova polja, `OP_043`, predpregled sa tekstom mejla | Lead se čuva i učitava sa tekstom; predpregled ga prikazuje |
| B | Upis Tražnje i Ponude (probni upis) | Probni upis prolazi, brojevi i veza se slažu sa ponudom 9508 |
| C | Stvarni upis (na kopiji baze, pa produkcija) | Nova Tražnja i Ponuda se u Largu vide povezane; status Tražnje `PO` |
| D | „Predloži iz mejla“ | Predlozi za NHM, mase i stanice iz teksta, uz potvrdu korisnika |

## 7. Rizici i napomene
- Upis ide direktno u tabele Larga u dva dokumenta; bez probnog upisa i kopije baze ne uključivati stvarni upis.
- Veza `PonPDokZap = PkPPovZap` je pretpostavka dok se ne vidi 9508.
- Lozinka za bazu je napisana u ćaskanju: promeniti je; aplikacija ne treba da koristi nalog `sa`, a lozinka se ne upisuje u kod ni u dokumente.
- Kopiranje sadržaja iz poslednje Tražnje istog partnera može preneti pogrešnu šifru; zato su polja vidljiva i izmenljiva.
