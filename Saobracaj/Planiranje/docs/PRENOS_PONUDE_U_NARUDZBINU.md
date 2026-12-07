# Prenos stavki ponude u zadnju porudžbinu platioca – izveštaj

Zadatak: `ZADATAK_PONUDA_U_NARUDZBINU.md` (odluke korisnika 07.12.2026).

**Stanje (07.12.2026):** kod je napisan, preveden (Debug x86, bez grešaka i upozorenja u novim fajlovima) i proban na `Planiranje_Proba` sa pravom strukturom Largo tabela iz lokalne stare kopije `Perftech_Beograd` (samo čitanje). Proba je vraćena iz `Planiranje_Proba_pre_narudzbina.bak`. Na radnoj bazi još ništa nije pušteno. Nije commitovano.

## 1. Šta je urađeno

| Fajl | Namena |
|---|---|
| `Podaci/PonudaUNarudzbinuRepo.cs` | Čitanje (platioci, zadnja porudžbina, ponude, stavke sa „Već preneto“) i `Prenesi` (probni i stvarni upis u jednoj transakciji) |
| `Forme/frmOPPonudaUNarudzbinu.cs`, `.Designer.cs`, `.NoviIzgled.cs` | Forma „Prodaja / Ponude / Ponude u porudžbinu“ |
| `MainP.NoviIzgled.cs` | Treće dugme u grupi „Ponude“, bez lozinke |
| `Saobracaj.csproj` | Četiri nova fajla |
| `SQL/OP_056_PonudaUNarudzbinu.sql` | Forma i prava (kao `frmOPPonude`), parametar `NARUDZBINA_IZ_PONUDE_UPIS = 0` |
| `SQL/OP_057_NarudzbinaAnaliza.sql` | Samo čitanje: identity, kolone, okidači, arhive, semafor, uzorak veze PON |

### Kako prenos radi
1. Zaključava se `LARGO_NAR_<porudžbina>`. Zadnja porudžbina platioca se čita ponovo; ako to više nije ista porudžbina, prenos se odbija („Osvežite prikaz“).
2. Ponuda mora biti istog platioca. Ponuda u EUR ima kurs 1. Za drugu valutu kurs se unosi ručno.
3. **Plan:** stavke idu redom iz ponude.
   - Glavna stavka nosi sve svoje podstavke, srazmerno novoj količini.
   - Podstavka sa količinom 0 se preskače.
   - Podstavka izabrana bez glavne ide kao samostalna stavka, na kraj.
4. **Šablon reda** je zadnja stavka iste porudžbine (ako je nema, zadnja stavka bilo koje porudžbine). Iz njega se uzimaju `NaPStatPlan` i obavezne kolone bez podrazumevane vrednosti.
5. **Ključ stavke.** Ako je `NaPNarZap` identity, ključ daje `SCOPE_IDENTITY()`, a glavnoj stavci se posle upisa postavi `NaPIntParent = NaPNarZap`. Ako nije, ključ je MAX + 1 sa arhivama (`NarociloPArhiv`) pod `LARGO_BROJACI_NAR`.
6. **Stavka** se prepisuje po tabeli 5.3 zadatka:
   - veza je `PON` / broj ponude / `PonPPonZap`, a status `OD`;
   - cene i iznosi se dele kursom i množe faktorom količine.
7. **`dbo.Povezave`:** upisuje se red `PON` / `PonPPonZap` → `NAR` / novi `NaPNarZap` sa prenetom količinom. Ako `PovStZapisa` nije identity, ključ je MAX + 1 pod `LARGO_POVEZAVE`.
8. **Veza na ponudi:** na stavci ponude se upisuje `NAR` / porudžbina / novi ključ, ali samo kad je veza prazna ili već `NAR`. Veza na radni nalog ostaje, a rezultat je navodi.
9. **Iznos porudžbine:** `NaZnes` se uvećava za zbir `NaPZnesPost` novih stavki.
10. **Provera pre potvrde:**
    - broj novih stavki sa vezom na ovu ponudu = broj stavki plana;
    - `NaZnes` = stari iznos + zbir.

    Ako nešto od toga ne važi, sve se poništava.
11. Probni upis se poništava (`ROLLBACK`), a stvarni se potvrđuje (`COMMIT`).

### Forma
- **Gore:** platilac (pretraga kucanjem), zadnja porudžbina (broj, modul i oznaka, datum, status, iznos, valuta) i period ponuda.
- **Ispod**, podeljeno mišem: ponude platioca i stavke izabrane ponude.
- **Stavke:**
  - menjaju se samo „Izaberi“ i „Kol. za prenos“;
  - čekiranje glavne stavke čekira podstavke, a nova količina glavne srazmerno menja količine podstavki;
  - već preneta stavka je tamnonarandžasta, a oblačić kaže „preneto X u porudžbinu Y“.
- **„Prenesi u porudžbinu“:**
  1. provere izbora i količina;
  2. upozorenje za već prenete stavke;
  3. kurs, ako ponuda nije u EUR;
  4. potvrda („Porudžbina ne sme biti otvorena za izmenu u Largu…“);
  5. probni upis;
  6. sa parametrom 0: poruka sa rezultatom i imenom parametra; sa parametrom 1: „Upisati stvarno…?“;
  7. posle upisa: osvežavanje, a izabrana ponuda ostaje izabrana.

## 2. Izlaz OP_057

**Radna baza: čeka korisnika.** Skriptu treba pustiti na `Perftech_Beograd` i poslati izlaz.

Do tada je skripta puštena na lokalnoj staroj kopiji `Perftech_Beograd` (samo čitanje):

| Deo | Lokalna kopija | Posledica za kod |
|---|---|---|
| 1. Identity | `NaPNarZap`, `NaStNar`, `PovStZapisa`, `PonPPonZap` – **nijedan nije identity** (korisnik misli da `NaPNarZap` jeste) | Kod radi u obe varijante i proban je u obe |
| 2. Kolone | `NarociloPostav` 95, `Narocilo` 62, `PonudbaPostav` 71, `Povezave` 8 kolona. Sve kolone iz mapiranja 5.3 postoje (`PonPStStandarda` → `NaPStand`) | – |
| 3. Okidači | `Narocilo`: `NarZg_ins` (dnevnik `NarociloZG`) i `RazpolozljivostNar`. `NarociloPostav`: `RazpolozljivostNarP`. Nad `Povezave` i `PonudbaPostav` okidača nema | Naš `UPDATE NaZnes` upiše u dnevnik „popravi zapis“. Raspoloživost zaliha (`RazpZaloga`) radi samo za stavke oznake `I` i kad je `config.AUTORAZP = 1`, isto kao kad stavku unese Largo |
| 4. Arhive | `NarociloPArhiv` (prazna) | Uključena u MAX + 1 |
| 5. Semafor | Nema tabela `%Semaf%`, `%Lock%` ni `%Zaklep%`. Aplikativnih zaključavanja nema | Vidi odeljak 4, tačka 1 |
| 6. Veza PON | Nema nijedne stavke porudžbine sa `PON` (kopija ima jednu porudžbinu). `Povezave` ima `PR→IZ`, `PR→PR`, `NAR→STO`, `NAR→PDN` | Da su `PovStZapNad` i `PovStZapPod` ključevi **stavki** potvrdiće tek izlaz sa radne baze |

## 3. Provera (tabela 9 zadatka, `Planiranje_Proba`)

Na Probi su postavljene prave strukture tabela `Ponudba`, `PonudbaPostav`, `Narocilo`, `NarociloPostav`, `NarociloPArhiv`, `Povezave` i `NarociloZG`, sa podrazumevanim vrednostima i okidačima `NarZg_ins` i `RazpolozljivostNar`. `RazpolozljivostNarP` nije postavljen jer probna `MaticniPodatki` nema njegove kolone, a bez `AUTORAZP` ionako ništa ne radi.

Test podaci:
- ponuda 9001 (EUR, 8 stavki: obične, rabat, K sa tri M, veza `RDN`, stavka bez količine);
- ponuda 9002 (RSD);
- porudžbine 5001 (OD) i 5002 (PO, zadnja);
- arhivski ključ 9000.

Testovi su u `scratchpad/narudzbina` ove sesije: `priprema.sql`, `identitet.sql`, `test_prenos.ps1` i `test_forma.ps1`.

| # | Slučaj | Rezultat |
|---|---|---|
| – | `OP_056` dva puta | Prošlo: forma, pravo i parametar upisani jednom; drugi prolaz ne menja ništa |
| 1 | Platilac bez porudžbine | Prošlo: „Platilac 1002 nema nijednu porudžbinu u Largu.“; forma ga odbija pre upisa |
| 2 | EUR, 2 obične stavke | Prošlo: ključevi 9001 i 9002 (preko arhive 9000), redni brojevi 2 i 3, svaka stavka sama sebi roditelj, iznosi kao u ponudi, `PON 9001/101`, plan iz šablona; `NaZnes` 250 → 2.150; 2 reda u `Povezave`; veza `NAR 5002` na ponudi |
| 3 | Pola količine | Prošlo: količina 0,5, Kol. 2 1.000, iznos 500, sa PDV 600, PDV 100; cena ostaje 1.000 |
| 4 | K sa podstavkama M, čekirana samo glavna (količina 1 od 2) | Prošlo: 3 stavke (podstavka sa količinom 0 preskočena); podstavke imaju `NaPIntParent` = novi ključ glavne; količine 1 i 2 |
| 5 | RSD, kurs 117,2 | Prošlo: 117.200 / 117,2 = 1.000; PDV 200; poruka sa kursom. Kurs 0 je odbijen |
| 6 | Ista stavka drugi put | Prošlo: „Već preneto“ = 1,5 (1 + 0,5); forma pita „Ove stavke su već prenete… Preneti ih ponovo?“ |
| 7 | Zadnja porudžbina u statusu PO | Prošlo: upis prolazi, a status je u poruci |
| 8 | Stavka sa vezom `RDN` | Prošlo: na ponudi ostaje `RDN 55`, nova stavka porudžbine nosi `RDN 55/66`, red u `Povezave` postoji; rezultat navodi „RB 7 (RDN 55)“ |
| 9 | Nastala je novija porudžbina | Prošlo: prenos u 5001 dok je zadnja 5002 je odbijen („Osvežite prikaz“) i ništa nije upisano |
| 10 | Probni upis | Prošlo: posle njega isti su broj redova u `NarociloPostav`, `Povezave` i `NarociloZG`, `NaZnes` i veze na ponudi |
| 11 | Korisnik bez prava | Nije probano posebno. Isti `PraviloPristupa.Proveri` kao na ostalim formama; korisnik sa pravom (grupa 1) otvara formu |
| 12 | Porudžbina u Largu posle upisa | Nije moguće bez Larga – čeka korisnika |
| – | Stvarni upis sa parametrom 0 | Prošlo: odbijen |
| – | Ponuda drugog platioca | Prošlo: odbijena |
| – | Stavka ponude bez količine; podstavka bez glavne | Prošlo: iznos 3 × 250 × 0,8 = 600 uz upozorenje „preračunajte u Largu“; podstavka ide kao samostalna, sama sebi roditelj |
| – | `NaZnes` = zbir svih stavki porudžbine | Prošlo (8.100 = 8.100) |
| – | Isto sa `NaPNarZap` i `PovStZapisa` kao IDENTITY | Prošlo, sa jednom razlikom: probni upis troši identity vrednosti, pa stvarni dobija 9003 i 9004 (vidi 4.4) |

**Forma** je probana automatski u programu, na Probi, korisnikom `proba`:
- otvaranje i lista platilaca;
- zadnja porudžbina i ponude;
- izbor ponude i stavki;
- čekiranje glavne stavke i promena njene količine;
- prenos sa parametrom 0 i sa parametrom 1;
- osvežavanje posle upisa;
- upozorenje za već prenetu stavku.

Dijalog kursa nije kliknut. Kurs je proban kroz repozitorijum.

Proba forme je našla dve greške, obe ispravljene:
- **Podstavka sa količinom 0 blokirala je prenos.** Čekiranje glavne čekira i takvu podstavku, a provera količine je onda odbijala prenos. Sada se podstavke koje idu sa čekiranom glavnom ne proveravaju i ne šalju posebno.
- **Kolone `__filter_…` su dodavane tek pri vezivanju.** Tabela je zato povremeno prikazivala te kolone, a čekiranje nije stizalo do podstavki. Kolone se sada dodaju još pri čitanju (`GridColumnFilters.Prepare`, kao u `DispMain`).

## 4. Otvorena pitanja i rizici

1. **Semafor Larga (`Prod30_NAR_<broj>`).** U lokalnoj kopiji nema tabele semafora. Zato prenos za sada samo upozorava u potvrdi da porudžbina ne sme biti otvorena za izmenu u Largu. Ovo je **nerešen rizik**: ako je porudžbina otvorena u Largu, čuvanje u Largu može da prepiše naše stavke. Odeljak 5 skripte `OP_057` ispisuje sadržaj svih kandidata, pa je najbolje pustiti je dok neka porudžbina stoji otvorena na Popravi u Largu.
2. **Identity na radnoj bazi.** Korisnik misli da je `NaPNarZap` identity, a u lokalnoj kopiji nije. Kod radi u oba slučaja, a izlaz `OP_057` (deo 1) to potvrđuje.
3. **`Povezave`.** Upisuju se ključevi stavki (`PonPPonZap` → `NaPNarZap`), kako kaže zadatak. Da li Largo za vezu `PON → NAR` piše ključ stavke ili broj dokumenta, pokazaće izlaz `OP_057` (deo 6, ako na radnoj bazi postoje takvi redovi).
4. **Identity i probni upis.** Ako je ključ identity, svaki probni upis potroši toliko brojeva koliko ima stavki, i oni ostaju kao rupe. To ne smeta upisu.
5. **`PonPKolNar`.** Stavka ponude ima kolonu „naručena količina“. Po zadatku se na ponudi menjaju samo polja veze, pa se ova kolona ne dira. Treba proveriti da li je Largo popunjava pri uvozu ponude u porudžbinu.
6. **Istovremeni rad sa Largom.** Ako ključ nije identity, Largo i naš upis mogu u istom trenutku dobiti isti MAX + 1. Tada naš upis pada na primarnom ključu, ništa se ne upisuje i prenos treba samo ponoviti (isto kao kod upisa ponude).

## 5. Odluke koje sam doneo sam

- **Veza na raniju porudžbinu.** Veza `NAR` na stavci ponude (od ranijeg prenosa) **ne** prelazi u novu stavku porudžbine. Prelazi samo veza na drugi dokument (`RDN`…), kao u Largu.
- **Zaokruživanje.** Kad nema preračuna (EUR i cela količina), cene i iznosi se prepisuju tačno, bez zaokruživanja na 2 decimale. Tako je iznos isti kao u ponudi. Inače se zaokružuju na 2 decimale. Količina 2 se zaokružuje na 4 decimale.
- **Podstavke uz glavnu.** Kad je glavna čekirana, količine podstavki računa upis iz količine glavne, a ručno uneta količina podstavke se ne koristi. Forma zato pri promeni količine glavne sama usklađuje količine podstavki.
- **Bez unapred izabrane ponude.** Posle izbora platioca nijedna ponuda nije izabrana. Korisnik je bira sam.
- **Ponuda bez valute.** Ako ponuda nema upisanu valutu, traži se kurs kao za drugu valutu.
- **Unos kursa.** „117,2“ i „117.2“ znače isto; tačka se ovde čita kao decimalni zarez.
- **Provera `NaZnes`.** Provera pre potvrde uključuje i iznos zaglavlja (stari + zbir).

## 6. Sledeći koraci (korisnik)

1. Pustiti `OP_057_NarudzbinaAnaliza.sql` na radnoj bazi, po mogućstvu dok je jedna porudžbina otvorena na Popravi u Largu, i poslati izlaz.
2. Pustiti `OP_056_PonudaUNarudzbinu.sql` (forma, prava, parametar 0).
3. Na radnoj bazi uraditi probni upis sa formom; parametar je 0, pa se ništa ne upisuje.
4. Posle pisane potvrde uključiti stvarni upis (`UPDATE planiranje.OP_Parametri SET Vrednost = 1 WHERE Kljuc = N'NARUDZBINA_IZ_PONUDE_UPIS'`). Zatim prvi pravi prenos otvoriti u Largu i uraditi Alati / Preračun (slučaj 12).
