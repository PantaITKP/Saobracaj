# Predpregled ponude i prenos u Largo (faza 4)

Dopuna `SPECIFIKACIJA_PONUDE.md` (odeljci 4.1, 10 i Dodatak A).

**Stanje (28.11.2026):** prevedeno, probano na `Planiranje_Proba` sa pravom strukturom Largo tabela i usklađeno sa kodom ponude iz Larga (`ponudba.bdf`). **Stvarni upis je uključen na radnoj bazi** (`PONUDA_LARGO_UPIS = 1`, na zahtev korisnika 28.11.2026). Probni upis na radnoj bazi pre toga nije potvrđen, jer nijedna predponuda tamo nije bila SPREMNA. Svaki prenos i dalje prvo radi probni upis, prikaže njegov rezultat i traži potvrdu. Isključuje se sa `UPDATE planiranje.OP_Parametri SET Vrednost = 0 WHERE Kljuc = N'PONUDA_LARGO_UPIS'`.

## Šta je dodato
| Fajl | Namena |
|---|---|
| `Pravila/PonudaPredpregled.cs` | Predpregled i štampa A4 (`PrintPreviewDialog`): zaglavlje firme, okvir platioca, podaci o ponudi, stavke, tekstovi, referent i broj strana |
| `Modeli/PonudaIspis.cs` | Podaci za ispis |
| `Podaci/PonudeLargoRepo.cs` | `Ispis` (samo čitanje) i `Upisi(ponuda, probni)` (INSERT u `dbo.Ponudba` i `dbo.PonudbaPostav`) |
| `Forme/frmOPPonude.Largo.cs` | Dugmad „Predpregled / štampa“ i „Prenesi u Largo“ |
| `Forme/frmOPPonude.NoviIzgled.cs` | Dva nova dugmeta u traci |
| `SQL/OP_041_LargoAnaliza.sql` | Samo čitanje: brojači, okidači, ključevi i šifarnici Larga |
| `SQL/OP_042_PonudaLargoUpis.sql` | Parametar `PONUDA_LARGO_UPIS` (0 = samo probni upis) |

Svi novi fajlovi su u `Saobracaj.csproj`.

## Kako upis radi
1. **Uslov.** Ponuda je sačuvana i `SPREMNA`: sve stavke imaju artikal i cenu. Ponuda koja je već upisana odbija se porukom sa brojem iz Larga.
2. **Šablon.** Šablon je poslednja Largo ponuda istog platioca. Ako je platilac nema, šablon je poslednja ponuda uopšte, uz upozorenje i bez njene kontakt osobe.
   - **Zaglavlje iz šablona:** samo podešavanja: kontakt osoba, zastupnik, referent, mesto troška (1 i 2), vrsta kursa, način odgovora, uslovi isporuke, način isporuke, način plaćanja, dani do plaćanja, jezik i modul.
   - **Stavka iz šablona:** samo podešavanja: plan, tip cene, PDV (oznaka i stopa), broj izjave i popust u iznosu.
   - **Ostale kolone** dobijaju podrazumevanu vrednost tabele, pa opis, objekat, popust, beleške, težine i šarža tuđe ponude ne prelaze u novu. Iz šablona se uzima i svaka obavezna kolona bez podrazumevane vrednosti, ako je novija verzija Larga ima.
3. **Naše vrednosti.** Preko šablona se upisuju:
   - broj i datumi (ponuda važi 15 dana);
   - platilac sa nazivom, adresom i PIB-om;
   - valuta i iznos;
   - napomene i prazan RTF opis;
   - artikli, količine (1 voz, bruto u t) i cene;
   - `NHM: …` u napomeni stavke.

   Stavka se puni kao u Largu (`ponudba.bdf`, `SetPostavka` i `ValidRow`):
   - `PonPSifMpPopa` je šifra artikla, a `PonPKoda` je stara šifra artikla (`MpStaraSif`).
   - Jedinice mere, osnovno skladište i oznaka (`MpSifKarKljInt`) uzimaju se iz artikla. Ako ih artikal nema, ostaju VOZ, T i S.
   - `PonPIsCenaEM1 = 1`.
   - `PonPStPos` je redni broj.
   - `PonPIntParent = PonPPonZap`, jer je glavna stavka sama sebi roditelj.
4. **Brojevi.** Ponuda troši samo dva broja: `PonStPon` i `PonPPonZap`. Oba su `MAX + 1` pod `sp_getapplock`, uključujući arhive `PonudbaArh` i `PonudbaPArhiv`. Largo ih dodeljuje tek pri čuvanju, a tabelu brojača lokalna kopija nema.

   **`PonPVrstDokRef`, `PonPStDokRef` i `PonPDokZap` nisu brojači.** To je veza stavke na izvorni dokument: vrsta, broj i ključ stavke. Na primer, PKU je upit kupca (`PovKupcev`), a PON je ranija ponuda. Largo ih popunjava pri uvozu upita ili ponude, a briše ih kad kopira ponudu (`Reset1`). Predponuda nema upit u Largu, pa su prazni: `''`, 0 i 0.
5. **Probni upis.** Prvo se uvek izvrši probni upis, zajedno sa okidačem Larga `PonudbaZg_ins`. Proveri se broj stavki i zbir, pa sledi `ROLLBACK`. Stvarni upis ide samo kad je `PONUDA_LARGO_UPIS = 1` i korisnik ga potvrdi.
6. **Posle stvarnog upisa.** U istoj transakciji se upisuju:
   - `OP_Ponuda.Status = UPISANA` i `LargoPonStPon`;
   - `OP_PonudaStavka.LargoPonPPonZap`;
   - događaj `UPISANA_U_LARGO`.

   Ponuda se u sličnim ponudama vidi jednom, kao naša, jer pogled isključuje Largo red sa istim brojem.

## Predpregled
- **Šifarnici:** nazivi su iz istih šifarnika kao u Largu (`RelSel` u `ponudba.bdf`):
  - način plaćanja iz `dbo.NacinPlac`;
  - način otpreme iz `dbo.NacinDobave`;
  - uslovi isporuke iz `dbo.DobavPogoji`.
- **Referent:** ime iz `dbo.Delavci` po `PonRefer` (`DeSifra`). Ako ga nema, referent je ulogovani korisnik.
- **Dve strane i više:** zaglavlje tabele se ponavlja, a zbir, napomena i referent su na poslednjoj strani.

## Proba (28.11.2026, `Planiranje_Proba`)
Probne tabele `dbo.Ponudba` i `dbo.PonudbaPostav` (6 i 8 kolona) privremeno su zamenjene pravom strukturom iz lokalne stare kopije Larga (`Perftech_Beograd`, čitanje). Zamena je obuhvatila:

- 41 i 71 kolonu;
- ključeve i podrazumevane vrednosti;
- okidač `PonudbaZg_ins` i dnevnik `PonudbaZG`;
- arhive i jednu `FakturaPostav` sa `FaPDokZap = 5000`.

Posle probe baza je vraćena iz `Planiranje_Proba_pre_largo.bak`.

| Provera | Rezultat |
|---|---|
| `OP_042` dva puta | Jedan parametar, drugi prolaz ne menja ništa |
| Predpregled, 1 i 40 stavki | Jedna, odnosno dve strane. Kolone se ne preklapaju. |
| Probni upis | Brojevi su 9491 (arhiva ima 9490) i 60001 (arhiva stavki ima 60000). Posle `ROLLBACK` broj redova u Largu je isti. |
| Stvarni upis sa parametrom 0 | Odbijen |
| Stvarni upis sa parametrom 1 | Zaglavlje i stavka su upisani kako je opisano. Okidač je upisao „nov zapis“. Ponuda je `UPISANA`, a događaj i `LargoPonPPonZap` su upisani. Tuđi objekat, popust, beleška i šarža nisu preneti. |
| Ponovni upis | Odbijen i kada se ponuda ponovo učita i kada se uzme stari objekat ponude |
| Druga ponuda (2 stavke) | Brojevi 9492 i 60002–60003. Svaka stavka je sama sebi roditelj, a veza na izvorni dokument je prazna. |
| Stavka iz artikla (druga proba, posle analize `ponudba.bdf`) | `PonPSifMpPopa` 1501, `PonPKoda` „SUB-RAD“ (stara šifra), VOZ/T, skladište 8, oznaka S, `PonPIsCenaEM1` 1. `PonPVrstDokRef`, `PonPStDokRef` i `PonPDokZap` su `''`, 0 i 0. |
| Nazivi šifara | Rade na staroj kopiji. Kad nema tabele ili kolone, ostaje šifra bez greške. |

Dugmad na ekranu nisu klikana u programu. Proveren je samo kod iza njih.

## Izlaz OP_041 od korisnika (28.11.2026, delimičan)
Stigli su odeljci 1, 2, 3 i 5:

- **Kolone:** `Ponudba` ima 41 kolonu, a `PonudbaPostav` 71. Tipovi, NULL i podrazumevane vrednosti su isti kao u strukturi na kojoj je urađena proba.
- **Ključevi:** samo primarni ključevi (`PonStPon`, `PonPPonZap`). Spoljnih ključeva nema.
- **Okidači:** jedan, `PonudbaZg_ins` nad `Ponudba` (dnevnik `PonudbaZG`, MAX+1). Nad `PonudbaPostav` okidača nema.
- **Kolone `…DokZap`:** u 20 tabela, isto kao u lokalnoj kopiji.

## Kod ponude iz Larga (`ponudba.bdf`, korisnik 28.11.2026)
Korisnik je dostavio kod ekrana ponude u starom Largu i ocenio da brojač nije zajednički. Iz koda sledi:

- **Veza na izvorni dokument.** `PonPVrstDokRef`, `PonPStDokRef` i `PonPDokZap` (kolone 31–33 stavke) su veza na izvorni dokument:
  - `UvozPredPonudb` ih puni sa `'PON'`, brojem i `PonPPonZap` izvorne ponude;
  - uvoz upita kupca ih puni sa `PKU`;
  - `Reset1` (kopiranje ponude) ih briše.

  Zato se ne dodeljuju, nego ostaju prazni.
- **Brojevi.** `PonStPon` je 0 do čuvanja i dodeljuje ga Largo (`docserialnum.lib.sam`). Ni u lokalnoj kopiji ni u OP_041 nije nađena tabela serijskih brojeva, pa je i za `PonStPon` i za `PonPPonZap` ostao `MAX + 1` sa arhivom.
- **Stavke.** Kolone stavke se pune kao u `SetPostavka`, a `PonPStPos` je redni broj kao u `ValidRow`. Glavna stavka ima `PonPIntParent = PonPPonZap` (stablo `Tree=PonPIntParent:PonPPonZap`).
- **Nazivi šifara.** `RelSel` polja daju šifarnike za predpregled (`NacinPlac`, `NacinDobave`, `DobavPogoji`, `Delavci`).
- **Oznaka ponude.** `PonOznPon` se u Largu dobija iz `CreateDenForDoc("PON", …)`. Kada je uključeno označavanje po modulu (`OZNPONMF = DA`), oznaka se broji po modulu. U uzorcima je `PonOznPon = PonStPon`, pa se tako i upisuje.

## Radna baza (samo čitanje, 28.11.2026)
Korisnik je dao pristup radnoj bazi. Pušteni su samo upiti za čitanje.

- **Oznaka ponude.** U bazi je 9.503 ponuda (poslednja 9503). `PonOznPon` je jednak `PonStPon` u svim novim ponudama, i u modulu INO i u modulu DOMA. Razlikuje se u 109 ponuda, ali to su ručno unete oznake (na primer 678912 ili 89239486), od kojih je poslednja ponuda 9487. Nijedna ručna oznaka nije u rasponu 9504–9999, pa upis oznake jednake broju ponude nema sukoba.
- **Brojevi.** Arhive `PonudbaArh` i `PonudbaPArhiv` su prazne. Sledeći brojevi bi bili 9504 i 39512.
- **Stavke.**
  - Od ponude 9300, 781 stavka ima vezu PKU (upit kupca), a 120 stavki nema vezu.
  - `PonPKoda` je šifra artikla u svih 2.240 stavki od ponude 9000, jer je stara šifra artikla jednaka šifri.
  - Stavka koju korisnik dodaje ručno u Largu (ponuda 9502, stavka 3) ima `PonPSifMpPopa` = šifra i `PonPIsCenaEM1` = 1. Tako ih popunjava i naš upis.
- **Šifarnici.** Šifarnici se razrešavaju za sve poslednje ponude: referent (2 = Branko Petković, 132 = Jelena Pecikoza), način plaćanja, način isporuke i uslovi isporuke.
- **Način isporuke.** Način isporuke na radnoj bazi opisuje slučaj prevoza:

  | Šifra | Opis |
  |---|---|
  | 5 | puno |
  | 6 | prazno |
  | 7 | prazno/puno |
  | 8 | puno/prazno |
  | 9 | prazno/prazno |
  | 10 | puno/puno |

  Zato se ne preuzima iz šablona, nego se računa iz stavke prevoza. Ako ponuda nema stavku prevoza, važi šablon.

## Otvoreno pre uključivanja stvarnog upisa
1. **Probni upis na radnoj bazi.** Dugme „Prenesi u Largo“ sa `PONUDA_LARGO_UPIS = 0` radi samo probni upis i ne ostavlja nijedan red. To je prva provera na radnoj bazi. Poruka pokazuje brojeve koji bi bili dodeljeni i kolone koje nedostaju.
2. **Istovremeni rad.** Largo pri čuvanju dodeljuje broj sam. Ako u istom trenutku neko čuva ponudu i u Largu, oba mogu dobiti isti `MAX + 1`. Tada jedan upis pada na primarnom ključu i ništa se ne upisuje pola. Takav upis treba samo ponoviti.
3. **Polja koja predponuda nema.** Kontakt osoba se preuzima iz poslednje ponude partnera, a `Opomba3` (tekst upita klijenta) ostaje prazan.
4. **Obrazac.** Ispis je na srpskom. Engleski obrazac („OFFER No“, ponuda 9493) nije napravljen. Logo nije u kodu, samo tekst firme.
5. **Pravilo 3.4.** Pravilo 3.4 (bez upisa u `dbo`) menja se samo za fazu 4, i to tek uz pisano odobrenje. Do tada parametar ostaje 0.
