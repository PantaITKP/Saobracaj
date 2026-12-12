# Faktura iz stavke porudžbenice i iz Joba (Kombinovani prevoz)

Verzija 3, 12.12.2026. Ovo je specifikacija v2 (`RAZVOJ_Faktura_iz_porudzbenice_i_joba.md`) posle izrade. Odeljak 10 opisuje šta je urađeno i provereno, a odeljak 11 šta se razlikuje od v2 i zašto.

Forma **Fakture** je u meniju **Prodaja / Ponude**, posle „Važeće porudžbine“, bez lozinke. Iz stavki porudžbenice ili iz izvršenih Jobova pravi Largo fakturu (`dbo.Faktura`, `dbo.FakturaPostav`, `dbo.BankeFak`) u statusu **OD**. Preračun, potvrda (`PO`) i štampa (`fakturdomaci.rpt`) ostaju u Largu.

---

## 1. Tok rada

1. Izabrati platioca, izvor (*Iz porudžbenice* ili *Iz Joba*), datum fakture, datum prometa i po potrebi račun banke.
2. *Iz porudžbenice:* izabrati porudžbenicu, pa čekirati stavke. Čekirane stavke ostaju izabrane i kad se pređe na drugu porudžbenicu.
   *Iz Joba:* čekirati Jobove iz gornje liste. Donja lista prikazuje Jobove koji se ne mogu fakturisati, sa razlogom.
3. Po potrebi promeniti količinu, cenu (u valuti porudžbenice) i šifru PDV-a. Izmenljiva polja su žuta.
4. **Napravi predlog**: desno se prikazuju zaglavlje (napomene, kontakt, dana do plaćanja), stavke usluga, stavke poreza, zbir i upozorenja. Polja zaglavlja mogu da se menjaju.
5. **Probni upis**: ceo upis se izvrši sa okidačima Larga, proveri i poništi. Prikazuje se izveštaj.
6. **Upiši u Largo**: prvo probni upis. Ako je `FAKTURA_LARGO_UPIS = 1` i korisnik potvrdi, sledi stvarni upis, pa ponuda da se broj fakture kopira.

Svaka izmena izbora, datuma ili banke poništava predlog. Upis traži novi predlog, a pri upisu se proverava da se kurs i ukupan iznos nisu promenili od predloga.

---

## 2. Pravila fakture (proverena na fakturama 20261223, 20261224 i 20261225 i na svim fakturama iz 2026)

### 2.1 Brojevi

| Polje | Pravilo |
|---|---|
| `FaStFak` = `FaOznFak` = `FaVeza` | godina datuma fakture × 10000 + sledeći redni broj, zajednički za DOMA i INO. MAX iz `Faktura` i `FakturaArh` za tu godinu. Pre upisa se proverava da broj nije zauzet ni kao `FaOznFak`. |
| `FaPFakZap` | MAX + 1 preko `FakturaPostav` i `FakturaPArhiv` |
| `BFZapSt` | MAX + 1 preko `BankeFak` i `BankeFakArhiv` |

Svi brojevi se dodeljuju pod `sp_getapplock` (`LARGO_BROJACI_FAK`, `LARGO_BROJACI_BFAK`). U bazi nema tabele brojača za fakture: tabele `TKMN_*STEVEC` su prazne, a `RegisterStevilk` ima 0 redova. Largo broj dodeljuje u `docserialnum.lib.sam`, koji nije dostupan. Ako Largo baš u tom trenutku čuva fakturu, jedan od dva upisa pada na primarnom ključu i ništa se ne upiše napola.

### 2.2 Zaglavlje

| `Faktura` | Izvor |
|---|---|
| FaModul | **po državi platioca**: `PaSifDrzave` SRB → DOMA, ostale → INO (vidi 11.1) |
| FaValutaCene | DOMA → RSD; INO → valuta porudžbenice |
| FaPartPlac, FaPartPrjm | izabrani platilac |
| FaNaziv, FaUlicaHisnaSt, FaKraj, FaMatSt | `Partnerji`: `PaNaziv`, `PaUlicaHisnaSt`, `PaKraj`, `PaDMatSt` (PIB) |
| FaIzdDavki | `PaDDV` = 1 → 1, inače 0 |
| FaVrstDok, FaStatus, FaAliasStatus | `RA`, `OD`, `OD` |
| FaVrsteTec | 1 |
| FaDatFak / FaDatDUR, FaObdobje | datum fakture / datum prometa (sa ekrana) |
| FaDniDoPlac | ekran; predlog: porudžbenica (> 0), inače poslednja faktura platioca |
| FaDatVal | FaDatFak + FaDniDoPlac |
| FaNacinPlacila, FaDobPogoji, FaNacinDobave | porudžbenica; ako je 0, poslednja faktura platioca |
| FaKontOseba | ekran; predlog: porudžbenica, pa poslednja faktura platioca |
| FaOpomba1, FaOpomba2 | ekran; predlog: **poslednja faktura platioca** (vidi 11.3) |
| FaOpomba3 | ekran; predlog za DOMA iz EUR: „Srednji kurs EUR na dan ispostavljanja racuna iznosi: 1 EUR = … RSD“ |
| FaRefer, FaSifPrenosa | poslednja faktura platioca (FaRefer: ako je 0, porudžbenica) |
| FaSmSifra, FaJezikIzp, FaZastopnik | porudžbenica (prva izabrana stavka) |
| FaStKupNar | `NaStKupNar` korišćenih porudžbenica, odvojeno zarezom |
| FaZnesFak | zbir `FaPZnesSk` stavki usluga |
| numeričke kolone bez podrazumevane vrednosti | 0, kao u fakturama iz Larga |

### 2.3 Stavka usluge (`FaPOznaka` iz stavke porudžbenice, obično `S`)

| `FakturaPostav` | Vrednost |
|---|---|
| FaPIntParent | = `FaPFakZap` |
| FaPSifra, FaPKoda, FaPSifMpPopa, FaPEM, FaPEM2, FaPTipCen, FaPSmSifra, FaPLokac, FaPSifSkl, FaPNote, FaPBarCode | prepisano iz stavke porudžbenice |
| FaPNaziv, FaPOpomba | `NaPNaziv`, `NaPOpomba` |
| FaPKolOdpr | količina sa ekrana; FaPKolOdpr2 = 0 |
| FaPCenaEM | cena sa ekrana; DOMA iz EUR × srednji kurs na datum fakture, na 2 decimale |
| FaPZnesPost | količina × cena × (1 − rabat), na 2 decimale; FaPZnesPopusta = razlika do količina × cena |
| FaPDavZapSt, FaPZnesDavka | šifra sa ekrana; osnovica × `DavProcForw`, na 2 decimale. FaPProcDavka = 0, kao u Largu. |
| FaPZnesSk | osnovica + PDV |
| FaPNetZnObrVal | dinarska osnovica: DOMA = osnovica, INO = osnovica × kurs (4 decimale; 6.814 × 117,7042 = 802.036,4188) |
| FaPVrstDokRef / FaPStDokRef / FaPDokZap | `NAR` / `NaStNar` / `NaPNarZap` |

### 2.4 Stavka iz Joba, dodatna polja

| `FakturaPostav` | Vrednost |
|---|---|
| FaPVrstDokVez / FaPStDokVez / FaPDokVezZap | `JOB` / ID Joba / pravac |
| FaPOpomba2 (35) | „ID <Job>“ (+ „/ BrojNajave“ ako se razlikuje) |
| FaPOpomba3 | relacija pravca „Stanica od - Stanica do“ (vidi 11.4) |
| FaPDatPrevoza / FaPDatRazlaganja | najraniji ATD (inače ETD) / najkasniji ATA taskova Joba (`OP_TaskNajava`) |
| FaPBrutoKg, FaPNetoKg | bruto i neto pravca × 1000 (u Jobu su tone) |
| FaPOpomba | napomena stavke porudžbenice; ako je prazna, „NHM: …, kola: …, bruto: … t“ |

### 2.5 Stavke poreza (`FaPOznaka = 'D'`), kao `generatetaxes` u Largu

Po jedna za svaku upotrebljenu šifru, redom prve pojave, i kad je porez 0%: `FaPSifra` = šifra, `FaPSifMpPopa` = šifra kao tekst, `FaPNaziv` = `FaPNote` = „RTRIM(DavNaziv) [stopa sa 4 decimale%]“, `FaPKolOdpr` = `FaPKolOdpr2` = 1, `FaPCenaEM` = `FaPZnesPost` = `FaPZnesSk` = zbir PDV-a, `FaPZDavkom` = `NE`, `FaPIntParent` = `FaPDavZapSt` = `FaPZnesDavka` = 0.

### 2.6 PDV

Šifre se nude iz `dbo.Davek` gde je **`DavSifra` = 'PDV'** (`DavVrsta` je oznaka člana zakona, npr. 241). Predlog: poslednja faktura iste stavke porudžbenice, pa istog artikla i platioca. Inače je polje prazno, a upis se ne dozvoljava dok se šifra ne izabere.

### 2.7 Račun banke (`dbo.BankeFak`)

Largo pri novoj fakturi dodaje red sa računom banke (`ResetBanke`), a štampa ga ispisuje. Sve tri ogledne fakture ga imaju. Predlog je banka sa poslednje fakture platioca u istoj valuti, inače sa poslednje fakture u toj valuti. Izbor nudi banke sa faktura iz ove i prethodne godine. Upisuje se jedan red (`BFStPos` = 1) sa `BFTransRac` i `BFOpomba` sa poslednje fakture sa tom bankom.

### 2.8 Porudžbenica

- Fakturiše se samo iz potvrđene porudžbenice (`NaStatus = 'PO'`) i iz stavke koja nije stornirana. Porudžbenica 2343 (OD) se zato odbija (pitanje 8 i dalje važi).
- `NaPKolOdpr += količina` u istoj transakciji. Prekoračenje naručene količine je upozorenje, ne zabrana.
- Okidač `RazpolozljivostNarP` menja zalihe samo za stavke `NaPOznaka = 'I'`, pa usluge ne dira.
- Sve izabrane stavke moraju biti u istoj valuti porudžbenice. Porudžbenica drugog partnera je dozvoljena (čekiranje „Porudžbenice svih partnera“), uz upozorenje, jer se tako radilo i u Largu (20261224: platilac 1969, porudžbenica partnera 2251).

### 2.9 Kurs

Srednji kurs (`Tecaj`, `TeVrstaTec = 1`, `TeVrednost / TeMul`) na tačan datum fakture. Za DOMA iz EUR, ako kursa nema, upis se odbija. Za INO fakturu bez kursa upis je dozvoljen, uz upozorenje da je `FaPNetZnObrVal` 0 i da je Largo računa pri preračunu.

---

## 3. Jobovi

### 3.1 Spreman za fakturisanje (pogled `planiranje.OP_vJobZaFakturisanje`, kolona `Razlog`)

Redom provere: status nije Predato (7) → nema stavke ponude (`OP_PonudaJob`) → stavka ponude nije upisana u Largo → stavka ponude je za drugi pravac (razdvojena stavka, OP_043) → ponuda nema porudžbenicu → porudžbenica nije potvrđena (status) → već fakturisan (faktura …). Otkazani Jobovi (status 8) se ne prikazuju.

„Već fakturisan“ znači: postoji red u `OP_JobFaktura` bez storna, a njegova stavka postoji u Largu na fakturi koja nije `ST`. Pri svakom osvežavanju i pre upisa se veze na obrisane ili stornirane fakture označavaju kao storno, pa se Job ponovo nudi.

Kad ima više stavki porudžbenice za istu stavku ponude, bira se stavka iz važeće porudžbenice platioca, pa poslednja potvrđena.

### 3.2 Količina po jedinici mere (parametri `FAKTURA_KOL_JM_<JM>`)

| Vrednost | Količina | Podrazumevano za |
|---|---|---|
| 1 | 1 po Jobu; kod stavke razdvojene po pravcu 1 po pravcu | VOZ i ostale JM |
| 2 | broj kola pravca | VAG |
| 3 | bruto pravca u tonama | T |
| 4 | zbir `TrajanjeMin` taskova manevre (`VrstaTaska` počinje sa MANEV) / 60 | SAT |

Kod količine 1 po Jobu i stavke koja nije razdvojena po pravcu fakturiše se samo pravac 1 (relacija celog posla), a pravac 2 je na listi „ne može“ sa razlogom „obračunat uz pravac 1“. Količina je uvek izmenljiva. Na bazi trenutno nema taskova manevre, pa je za JM SAT količina 0 i mora se upisati ručno.

### 3.3 Dvostruko fakturisanje (`planiranje.OP_JobFaktura`)

Jedinstven filtrirani indeks (`JobID`, `Pravac`) `WHERE Storno = 'FALSE'`. Pre upisa, pod `LARGO_FAK_JOB`, ponovo se proverava da Job nije u međuvremenu fakturisan.

---

## 4. Upis (`FaktureLargoRepo.Upisi`), jedna transakcija

1. Zaključavanja: `LARGO_BROJACI_FAK`, `LARGO_NAR_<broj>` za svaku porudžbenicu, `LARGO_FAK_JOB` kod Jobova.
2. Ponovo se pravi predlog iz baze i proverava: stavka nije promenjena od čitanja (`NaPKolOdpr` i cena), porudžbenica je PO, Job nije fakturisan, kurs i ukupno su isti kao u prikazanom predlogu.
3. Brojevi (2.1), `INSERT Faktura` (okidač `FakturaZg_Ins` piše istoriju u `FakturaZG`), stavke usluga, stavke poreza, `NaPKolOdpr`, `BankeFak`, `OP_JobFaktura`.
4. Provera: jedno zaglavlje; broj stavki usluga i poreza; svaka usluga ima vezu `NAR`; zbir usluga = `FaZnesFak`; zbir poreza = zbir PDV-a; `NaPKolOdpr` je uvećan tačno za količinu.
5. Probni upis → `ROLLBACK`. Stvarni upis (`FAKTURA_LARGO_UPIS = 1` i potvrda korisnika) → `COMMIT`.

---

## 5. Fajlovi

| Fajl | Sadržaj |
|---|---|
| `Planiranje/Pravila/FakturaObracun.cs` | modul, valuta, cena po kursu, iznosi, porezi, broj, količina po JM, predlog PDV-a. Čista pravila, bez baze. |
| `Planiranje/Modeli/FakturaPredlog.cs` | ulaz (`FakturaUlaz`, `FakturaIzbor`) i predlog (zaglavlje, `FakturaStavka`, `FakturaPorez`, upozorenja) |
| `Planiranje/Podaci/LargoUpis.cs` | zajednički `Ubaci`, `Najveci`, `Identitet`, `Kolone`, `Prijavi`… Za sada ga koristi samo faktura; tri postojeća Largo upisa prelaze na njega u posebnom koraku, uz ponovljenu probu. |
| `Planiranje/Podaci/FaktureLargoRepo.cs` | čitanje (platioci, banke, porezi, porudžbenice, stavke, Jobovi), predlog i upis |
| `Planiranje/Forme/frmOPFakture*.cs` | ekran |
| `MainP.NoviIzgled.cs` | dugme „Fakture“ (`tsbOPFakture`) |
| `Planiranje/SQL/OP_074_FakturaIzPorudzbine.sql` | `OP_JobFaktura`, pogled, parametri (`FAKTURA_LARGO_UPIS = 0`, `FAKTURA_KOL_JM_*`), forma `frmOPFakture` i prava kao na `frmOPPonude` |

---

## 6. Otvorena pitanja

1. ~~Status za fakturisanje~~: rešeno 12.12.2026, status 7 (Predato).
2. **Datum prometa**: za sada se unosi na ekranu (podrazumevano danas). Da li je za Job datum predaje, kraj poslednjeg taska ili kraj meseca (Pepeo)?
3. **PDV šifre po vrsti prevoza** (62, 56, 50, 57): pravilo daje finansijska služba. Do tada važi predlog iz 2.6.
4. **Zbirno ili pojedinačno**: urađeno je pojedinačno, jedna stavka po Jobu i pravcu.
5. ~~Jedinica bruta~~: u Jobu su tone (npr. 1.775,52 t), na fakturi kg.
6. **Dva pravca**: Job ima jednu stavku ponude. Za ponudu razdvojenu po pravcu fakturiše se samo pravac te stavke. Treba li `OP_PonudaJob` da dobije kolonu `Pravac`?
7. **Stvarni upis u `dbo.Faktura`**: traži pisano odobrenje. Do tada je `FAKTURA_LARGO_UPIS = 0`.
8. **Potvrda porudžbenice**: važeća porudžbenica 2343 je OD, pa se iz nje (i iz Joba 261756 sa stavkom 136) ne može fakturisati. Ostaje li zahtev PO?
9. **Novo, napomene**: Napomena 1 i 2 se predlažu sa poslednje fakture platioca, a ne iz porudžbenice (11.3). Da li je to dobro?

---

## 7. Test slučajevi (probni upis na radnoj bazi 12.12.2026, sve poništeno)

| # | Slučaj | Rezultat |
|---|---|---|
| T1 | 1584, 2278/7958, 1 VOZ, PDV 62, INO EUR, 11.12.2026 | faktura 20261226, 6.814,00 EUR, stavka D „CLAN 24 STAV 1 TACKA 8 [0,0000%]“ = 0, banka 26, dana 30 ✔ |
| T2 | 1969, 2273/7847 (INO porudžbenica drugog partnera), 11.12.2026 | DOMA RSD, 609.707,76 (kurs 117,7042), banka 25, dva upozorenja ✔ |
| T3 | 2246, 1603: 88.500 + 27.140 + 27.140, PDV 50 | osnovica 142.780, PDV 28.556, ukupno 171.336, jedna stavka D, dana 7, banka 24 ✔ |
| T4 | DOMA iz EUR, 13.12.2026 (nema kursa) | odbijeno: „Nema kursa EUR za 13.12.2026“ ✔ |
| T5 | stavka bez PDV-a | odbijeno ✔ |
| T6 | količina preko naručene | upozorenje, upis dozvoljen ✔ (T1–T3) |
| T7 | porudžbenica 2343 (OD) | odbijeno: „nije potvrđena (status OD)“ ✔ |
| T8 | Job 261756 sa vezom na stavku 136 (veza dodata u transakciji koja se poništava, uz OP_074) | pogled daje razlog „porudžbenica nije potvrđena (OD)“ ✔. Upis iz Joba nije proban, jer na bazi nema OP_074 ni potvrđene porudžbenice sa vezom. |
| T9, T10 | isti Job drugi put, obrisana faktura | nije probano (isti razlog kao T8) |
| T11 | fakturisano na ekranu 1, u bazi 2 | odbijeno: „u međuvremenu promenjena“ ✔ |
| T12 | broj redova Faktura / FakturaPostav / BankeFak / FakturaZG i Σ NaPKolOdpr pre i posle | isto (14031 / 32902 / 14284 / 78367 / 36) ✔ |
| – | pravila bez baze (17 provera: kurs, nazivi poreza, broj, količina po JM, T3, INO protivvrednost) | sve OK ✔ |
| – | OP_074 u transakciji koja se poništava | forma 10139, prava grupe 1, 5 parametara, pogled ✔ |
| – | ekran: platilac 1584, porudžbenica 2278 (135 stavki), stavka 7958, predlog, probni upis | radi; predlog nosi napomene i banku sa poslednje fakture platioca ✔ |

---

## 8. Kriterijumi prihvatanja

1. Faktura upisana iz aplikacije, otvorena u Largu i preračunata, ima iste iznose, poreze i stavke kao pre preračuna (proverava se posle prvog stvarnog upisa).
2. Štampa prikazuje broj porudžbenice po stavci i broj Joba u veznim dokumentima.
3. `NaPKolOdpr` je posle fakture jednak zbiru fakturisanih količina sa stavke.
4. Isti Job (pravac) ne može biti na dve aktivne fakture.
5. Za svaki Job koji se ne nudi ekran prikazuje razlog.
6. Bez `FAKTURA_LARGO_UPIS = 1` u Largo se ne upisuje ništa.

---

## 9. Sledeći koraci

1. ~~Pustiti `OP_074_FakturaIzPorudzbine.sql` na radnoj bazi~~: puštena 12.12.2026 u 01:10, sa COMMIT (log `SQL/OP_074_FakturaIzPorudzbine.log`): tabela, pogled, 5 parametara (upis 0), forma 10139 sa pravima grupe 1.
2. Probati izvor *Iz Joba* (T8–T10) kad postoji predat Job sa vezom na stavku potvrđene porudžbenice.
3. Pisano odobrenje, `FAKTURA_LARGO_UPIS = 1`, prva prava faktura, pa preračun i štampa u Largu (kriterijumi 1 i 2).
4. Prevesti `PonudeLargoRepo`, `PonudaUNarudzbinuRepo` i `LargoDokumentiRepo` na `LargoUpis`, uz ponovljenu probu.

---

## 10. Šta je urađeno (12.12.2026)

Sve iz plana v2, koraci 2–8, osim prevođenja tri postojeća repoa na `LargoUpis` i probe izvora *Iz Joba* na stvarnom upisu. Build x64 prolazi. Stvarni upis je isključen. OP_074 je puštena na radnoj bazi 12.12.2026.

## 11. Razlike u odnosu na v2 (nađeno u podacima i u `Faktura.bdf`)

1. **Modul po platiocu, ne po porudžbenici.** U 2026. su sve fakture partnera iz Srbije DOMA, a ostalih INO (1.224 od 1.225; izuzetak je 20261207, DOMA u EUR). 221 DOMA faktura je napravljena iz INO porudžbenice, među njima i 20261224 (T2).
2. **`DavSifra`, a ne `DavVrsta`**, nosi oznaku PDV u `dbo.Davek`.
3. **Napomene 1 i 2 i FaRefer** u fakturama nisu iz porudžbenice. 20261225 ima „Based on our offer from June 28, 2018…“, a porudžbenica 2278 „Note: maximum allowed train length…“. FaRefer je 114, a porudžbenice imaju 132. Zato se uzimaju sa poslednje fakture platioca.
4. **`FaPKraj1`/`FaPKraj2` se ne popunjavaju.** To su šifre iz Largo tabele `Kraji`, a ne ID stanica aplikacije, i nijedna stavka ih ne koristi. Relacija ide u `FaPOpomba3`.
5. **`BankeFak`**: v2 je nije pominjala, a Largo je puni za svaku fakturu.
6. **Stavka D**: `FaPKolOdpr2 = 1`, a `FaPNote` = naziv poreza (iz podataka).
7. **`FaPNetZnObrVal`** (dinarska osnovica) se popunjava kao u Largu.
8. **Filtrirani indeks** na `bit` koloni traži konstantu `'FALSE'`. Sa `0` SQL Server 2008 R2 odbija indeks.
