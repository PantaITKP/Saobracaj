# Ponude i porudžbine (Largo) – unos i izmena

Meni: **Prodaja / Ponude / Ponude i porudžbine** (forma `frmOPLargoDokumenti`, bez lozinke). Zahtev korisnika 07.12.2026: „ponuda i porudžbina kao u Largu, samo polja koja se koriste“. Uzor su Largo ekrani `ponudba.bdf` i `Narocilo.bdf`.

## Ekran

- **Gore:** izbor *Ponude / Porudžbine*, „Od datuma“ (podrazumevano 1.1. prethodne godine) i dugmad: Osveži, Nova, Kopiraj, Porudžbina iz ponude, Dodaj stavku, Obriši stavku, Sačuvaj, Odustani.
- **Levo:** lista dokumenata sa Excel filterom po kolonama (broj, datum, status, modul, platilac, valuta, iznos, broj stavki; kod ponude „Važi do“ i „U porudžbinama“, kod porudžbine broj kupca i „Iz ponude“).
- **Desno:** zaglavlje izabranog dokumenta i stavke.
  - Žuta polja stavki se menjaju: količina, količina 2, cena, rabat %, status (OD / ZA), napomena, neto kg.
  - Iznosi se računaju odmah.
  - Zelenom bojom su prikazane nove stavke. Narandžastom su stavke ponude koje su prenete u porudžbinu i otpremljene stavke porudžbine.

## Polja (po popunjenosti dokumenata od 1.1.2025, 2.262 ponude i 327 porudžbina)

| Zaglavlje | Ponuda | Porudžbina |
|---|---|---|
| Broj, status, datum | `PonStPon`, `PonStatus`/`PonAliasStatus`, `PonDatPon` | `NaStNar`, `NaStatus`/`NaAliasStatus`, `NaDatNar` |
| Samo ponuda / porudžbina | datum upita `PonDatPovpr`, važi do `PonDatVelja` | br. porudžbine kupca `NaStKupNar`, vrsta prevoza `NaSifObjekt` (`TipSaobPrevoza`) |
| Platilac, primalac | `PonPart`, `PonPartPrjm` | `NaPartPlac`, `NaPartPrjm` |
| Kontakt, referent (`Delavci`), mesto troška | `…KontOseba`, `…Refer`, `…SmSifra` | isto |
| Valuta, uslovi (`DobavPogoji`), način isporuke (`NacinDobave`), način plaćanja (`NacinPlac`), dana do plaćanja | `…ValutaCene`, `…DobPogoji`, `…NacinDobave`, `…NacinPlacila`, `…DniDoPlac` | isto |
| Jezik (`JezikIzp`), modul, tekst 1–3 | `…JezikIzp`, `…Modul`, `…Opomba1–3` | isto |

Ova polja se ne unose: kolone koje su prazne u svim dokumentima od 2025 (zastupnik, drugo mesto troška, špediteri, sanitarni pregled, granični prelaz, interni tekstovi…). Kolone `Naziv`, `UlicaHisnaSt`, `Kraj` i `DavSt` program uzima iz `Partnerji`. `Opis` (RTF), `NacOdg` i `PartSend` preuzima iz šablona.

**Stavke:** artikal (`MaticniPodatki`), naziv, jedinica mere 1 i 2, količina, količina 2, cena, rabat, iznos, PDV, ukupno, status, napomena i neto kg.

Kod nove stavke program popunjava i:
- oznaku, šifru stare kode i bar-kod;
- skladište, lokaciju „*“;
- roditelja (stavka je sama sebi roditelj).

To radi isto kao Largo i postojeći upis Leada (`PonudeLargoRepo`).

## Pravila

- **Brojevi:** MAX + 1 sa arhivama, pod aplikativnim zaključavanjem (`LARGO_BROJACI` za ponude i `LARGO_BROJACI_NAR` za porudžbine, isto kao Lead i Ponude u porudžbinu).
- **Šablon:** nov dokument uzima kolone koje ekran ne određuje iz poslednjeg dokumenta istog platioca. Ako platilac nema raniji dokument, uzima ih iz poslednjeg dokumenta uopšte, uz napomenu u rezultatu. Za stavke važi isto: šablon je poslednja stavka istog dokumenta.
- **Iznos stavke** = količina × cena × (1 − rabat %). Tako je računato u 98% stavki od 2025. Popust je negativan iznos.
  - PDV se ne računa iznova: izmenjena stavka zadržava odnos PDV-a prema iznosu iz Larga, a nova stavka ima PDV 0.
  - PDV ima samo 4% stavki. Tačan iznos daje Largo posle *Alati / Preračun*.
- **Iznos zaglavlja** = zbir „Ukupno“ svih stavki. To važi za sve dokumente od 2025.
- **Status:**
  - zatvorena ponuda (ZA) zatvara i svoje stavke, kao u Largu (1.175 od 1.175 stavki);
  - status porudžbine ne menja status stavki;
  - status stavke je OD ili ZA.
- **Brisanje stavke:** stavka ponude koja je preneta u porudžbinu i otpremljena stavka porudžbine se ne brišu, nego se zatvaraju (ZA). Kad se briše stavka porudžbine, briše se i njena veza `Povezave` / polja veze na stavci ponude.
- **Porudžbina iz ponude:** prenose se zaglavlje i otvorene stavke ponude. Za delimično prenetu stavku prenosi se preostala količina.
  - Svaka stavka dobija vezu `PON` (`NaPVrstDokRef`, `NaPStDokRef`, `NaPDokZap`), kao kad Largo uvozi ponudu.
  - Veza se upisuje i na stavci ponude (`PonPVrstDokVez = 'NAR'`) i u `Povezave`, kao kod forme Ponude u porudžbinu.
- **Istovremena izmena:** pri čuvanju se dokument poredi sa stanjem u kom je pročitan (zaglavlje, broj stavki, zbir, poslednja izmena). Ako ga je u međuvremenu promenio Largo ili drugi računar, čuvanje se odbija („Osvežite prikaz“).
  - Semafor Larga (`Prod30_NAR_<broj>`) nije nađen u bazi (OP_057). Zato potvrda upozorava da dokument ne sme biti otvoren za izmenu u Largu.
- **Probni upis:** svako čuvanje se prvo izvrši u transakciji, pa poništi (ROLLBACK).
  - Stvarni upis važi tek uz `LARGO_DOKUMENTI_UPIS = 1` (OP_058) i potvrdu rezultata probe.

## Provera (07.12.2026, Perftech_Beograd, samo probni upisi)

| # | Slučaj | Rezultat |
|---|---|---|
| 1 | Lista ponuda / porudžbina od 2025 | 2.262 / 327 redova |
| 2 | Učitavanje ponude 9540 | 10 stavki, iznos i šifre kao u Largu |
| 3 | Cena prve stavke + 1 | 1 izmenjena stavka, iznos 346.141 → 346.142 |
| 4 | Nova stavka (cena 100) | 11 stavki, iznos + 100 |
| 5 | Nova ponuda sa 2 stavke | Broj 9541, 2 stavke, iznos = zbir |
| 6 | Porudžbina iz ponude 9540 | Broj 2343, 10 stavki sa vezom PON, iznos kao ponuda |
| 7 | Brisanje otpremljene stavke porudžbine 2342 | Odbijeno: „otpremljena…, zatvorite je“ |
| 8 | Zatvaranje ponude (ZA) | Zatvoreno i 10 stavki |
| 9 | Dokument promenjen u međuvremenu | Odbijeno: „Osvežite prikaz“ |
| – | Posle svih proba | Broj redova `Ponudba`, `PonudbaPostav`, `Narocilo`, `NarociloPostav`, `Povezave` i zbir `PonZnes` isti kao pre |

Forma je prevedena (build x64), ali nije probana uživo.

## Otvoreno

1. Pustiti `OP_058` sa potvrdom (forma, prava, parametar 0), pa probati formu na radnoj bazi u probnom upisu.
2. Posle pisane potvrde uključiti stvarni upis (`UPDATE planiranje.OP_Parametri SET Vrednost = 1 WHERE Kljuc = N'LARGO_DOKUMENTI_UPIS'`). Prvi pravi dokument otvoriti u Largu i uraditi *Alati / Preračun*.
3. Štampa ponude i porudžbine ostaje u Largu.
