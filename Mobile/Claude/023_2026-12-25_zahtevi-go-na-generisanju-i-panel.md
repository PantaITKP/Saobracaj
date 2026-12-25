# 023 – Turnusi → Generisanje: zahtevi za GO i slobodan dan vidljivi planeru, panel plana sa pomeranjem gore-dole

Datum: 25.12.2026.
Status: **završeno** (25.12.2026; test zahtev 6419 ostavljen na čekanju)
Repo: Saobracaj, glavni folder `C:\Users\Stefan\source\repos\Saobracaj`, grana `master`.

> **Jezik:** srpski (latinica).

---

## Početak u novom razgovoru

Ako je razgovor nov, pročitaj odeljak „Početak u novom razgovoru” u `Mobile/Claude/017_…md`:
- **Saobracaj je jedan projekat:** sve se radi direktno na `master`-u u glavnom folderu, bez kopija, worktree-a i novih grana;
- `git pull --ff-only` pre rada i pre push-a, pa push bez `--force`;
- gradi se i pokreće samo Debug; Stefanov Release Saobracaj se ne dira.

Pročitaj i:
- `Mobile/Claude/010_…md` i `011_…md` (odsustvo iz zahteva, pogledi `OP_vOdsustvo` i `OP_vOdsustvoPlan`, izvor `ZAHTEV` sa `Potvrdjeno`);
- `015_…md` (odluka samo kroz procedure, odlučuje samo nadređeni, zaključani dani);
- `017_…md`, `019_…md` i `020_…md` (forma Turnusi, vrste turnusa, parovi, filter po zvanju).

`CLAUDE.md` u korenu je za agenta CimProvera.

**Važno:** forma Turnusi pri otvaranju **sama dopunjava plan svih grupa**. Ne otvaraj je sa pravim podacima da bi gledao izgled. Proveru izgleda radi kroz kod, kroz formu napravljenu bez prikazivanja (kao u 017) ili kroz probni program koji crta kontrolu sa test podacima. Konačno gledanje radi Stefan.

## Odluke (Stefan, 25.12.2026)

### 1. Zahtevi koji čekaju odluku vidljivi na Generisanju

**Problem:** kad zaposleni pošalje **zahtev za godišnji odmor** (ili slobodan dan), na kartici **Turnusi → Generisanje** planer ga **ne vidi**. Planer treba da vidi te datume, da bi znao da li zahtev može da se odobri.

**Zadatak:**
- **Analiza (zapiši u 023):** zašto se zahtev na čekanju ne vidi.
  - Odakle mreža plana na Generisanju čita odsustva (`OP_vOdsustvoPlan`, izvor `ZAHTEV` sa `Potvrdjeno = 0` za `EvidencijaZahteva.Status = 0`, i `DOPUST` sa `StatusGodmora = 1` „zahtevano”)?
  - Gde se takvi redovi filtriraju ili ne crtaju?
- **Prikaz u mreži plana**, za svaki dan zahteva **koji čeka odluku**:
  - jasno, ali različito od odobrenog odsustva, npr. šrafirana ili isprekidana ivica u boji GO / SD i oznaka `GO?` ili `SD?`;
  - **plan i smena tog dana ostaju vidljivi**, jer zahtev još ne blokira i plan se zbog njega ne menja;
  - tooltip: vrsta, period, kada je poslato, napomena zaposlenog, broj zahteva i „Čeka odluku nadređenog: Ime Prezime”;
  - važi za oba izvora: zahteve sa mobilnog i web-a (`EvidencijaZahteva`, status 0) i zahteve iz kadrovske (`DopustStavke`, `StatusGodmora = 1`).
- **Odobren** zahtev se prikazuje kao do sada (odsustvo, katanac iz 015). **Odbijen ili povučen** se ne prikazuje.
- **Iz menija dana** (desni klik) na dan sa zahtevom: stavka **„Otvori zahtev”**. Otvara formu za odluku na tom zahtevu (`Mobilni obrada` za odsustvo, ista kao „Otvori zahtev” iz zvonceta, 012). Odluka i dalje ide **samo kroz procedure i samo za nadređenog** (015). Planer koji nije nadređeni vidi zahtev samo za čitanje, uz napomenu „Odlučuje nadređeni: Ime Prezime”.
- **Legenda** na formi dobija stavku „Zahtev čeka odluku”.
- **Filter po zvanju** (020) i ostali filteri rade i sa ovim prikazom.

### 2. Panel plana sa pomeranjem gore-dole

**Zadatak:**
- Na kartici **Generisanje** (mreža plana turnusa) napravi panel kojem korisnik **mišem pomera granicu gore-dole** (razdelnik), isto kao na kartici **Pravila turnusa**. Prvo pogledaj kako je to tamo urađeno (`SplitContainer` ili slično) i uradi isto, istim izgledom.
- Mreža plana dobija više mesta kad se granica pomeri. Deo iznad ili ispod (podešavanja, legenda, detalji) se smanjuje, ali ne nestaje.
- Položaj razdelnika se pamti **po korisniku** između pokretanja (gde Saobracaj već pamti podešavanja forme). Ako to ne postoji, bar dok je forma otvorena.
- Promena veličine prozora ne kvari raspored: mreža se širi, skrol radi.

## Test i kraj

1. **Test podaci (samo 298 i 131):** napravi zahtev za GO za 298 kroz server (API kao `stefan.o`, tekst „[TEST] 023”) i ostavi ga na čekanju. Proveri da se u mreži plana vidi kao zahtev koji čeka, sa tooltip-om, i da „Otvori zahtev” otvara formu za odluku. Zahtev **ne odlučuj**; zapiši njegov ID za Stefana.
2. Proveri i jedan postojeći zahtev na čekanju (npr. 6388 ili 6383 za 298), ako je u periodu plana.
3. Proveri da odobreni i odbijeni zahtevi rade kao pre (6382 odobren, 6384 odbijen).
4. Build Debug mora da prođe. Napravi slike kontrole ili forme bez prikazivanja pravih grupa, u `Mobile/Claude/023_screens/`.
5. Popuni „Izmene”, „Testiranje” i „Uputstvo za Stefana” (šta da pogleda kad otvori Turnusi) i promeni Status.
6. Commit `[mobile] 023: …`, `git pull --ff-only`, push bez `--force`.

Bez izmena baze, osim test zahteva za 298 kroz server. Ako je pogled potrebno menjati, to ide skriptom `OP_08x` (proba, pa `-Potvrdi`, uz rezervnu kopiju; dozvola kao u 019/020). Server na KPSRV-NOVI se ne dira.

---

## Izmene

### Analiza: zašto se zahtev nije video

Mreža je i do sada čitala zahteve na čekanju (`OP_vOdsustvoPlan`, izvori `ZAHTEV` i `DOPUST` sa `Potvrdjeno = 0`) i šrafirala dan (OP_065). Nije ih prikazivala u ovim slučajevima:

1. **Zaposleni na turnusu „Na poziv”** (298, 23 i drugi): dan nema red u `OP_TurnusPlanDan`, a oznaka se postavljala samo na dane sa redom plana. **To je glavni uzrok.**
2. **Obrnut period („do” pre „od”)**: pogled izostavlja takav zahtev. Danas su stigla dva: **6416** (zaposleni 23, „GO 3 dana”) i **6418** (298), oba 04.01.2027 – 06.12.2026. Server pri slanju ne proverava da je „do” posle „od”.
3. Zahtev koji se makar jednim danom preklapa sa kadrovskom (`DopustStavke`) pogled izostavlja ceo. Trenutno nema takvog.
4. Otkazan dan i dan koji već ima drugo odsustvo nisu prikazivali zahtev.
5. I kada se videla, oznaka je bila samo šrafura preko slova smene, bez teksta „GO?”, i u meniju dana nije bilo načina da se zahtev otvori.

Mreža prikazuje samo zaposlene sa turnusom u izabranoj grupi. Zahtevi ostalih (npr. kancelarija) se zato i dalje ne vide na Turnusima, samo u „Mobilni obrada”.

### 1. Zahtevi na čekanju u mreži

- **Čitanje:** `TurnusPlanRepo.ZahteviNaCekanju` čita direktno `EvidencijaZahteva` (status 0) i `DopustStavke` (`StatusGodmora = 1`), sa nadređenim iz `Delavci.DeOdobrava`. Služi samo za prikaz; pogled, generator i preračun nisu menjani, pa nema SQL skripte.
- **Prikaz:** isprekidan okvir i šrafura u boji vrste, a na dnu ćelije oznaka `GO?` / `SD?` / `OS?`. Šrafura je sada ispod slova, pa smena ostaje čitljiva. Isto važi za Pregled i „Turnus radnika”.
- **Tooltip:** vrsta, period, broj zahteva, vreme slanja, napomena i „Čeka odluku nadređenog: Ime Prezime”.
- **Obrnut period:** oznaka je samo na prvom danu, uz „NEISPRAVAN PERIOD” u tooltip-u.
- **Desni klik → „Otvori zahtev #ID”:** otvara „Mobilni obrada” na tom zahtevu, istim putem kao zvonce. Posle odluke se plan sam osvežava.
- **Ko nije nadređeni:** u meniju piše „(samo čitanje)”, a na formi „Mobilni obrada” su „Odobri” i „Odbij” onemogućeni, uz „Odlučuje nadređeni: Ime Prezime”. Dodata je i kolona „Odlučuje nadređeni”. Provera u proceduri ostaje.
- **„Mobilni obrada” prikazuje i zahteve bez upisane vrste** (npr. 6413), kojih ranije nije bilo u spisku.
- **Zahtev samo iz kadrovske (`DOPUST`):** vidi se u mreži, ali nema „Otvori zahtev”, jer ne postoji u „Mobilni obrada”; meni upućuje na Evidenciju godišnjih odmora. Trenutno nema nijednog takvog.
- **Legenda:** „Zahtev čeka odluku (GO? / SD?)”; visina legende sada prati broj redova.

### 2. Razdelnik

- Kao na Pravilima: `SplitContainer`, tri dela odozgo nadole (podešavanja, mreža, napomena sa legendom), pa se pomeraju **dve** granice.
- Gornji i donji deo se smanjuju do minimuma i tada imaju uspravni skrol; ne nestaju.
- Pri promeni veličine prozora širi se mreža. Izabrana granica se vraća i kada je prozor bio privremeno manji.
- Položaj se pamti po Windows korisniku, tamo gde forma već pamti grupu i stanicu (`HKCU\Software\Saobracaj\Planiranje\Turnusi`, `RazdelnikGore` i `RazdelnikDole`).

Fajlovi: `Planiranje/Pravila/TurnusPlan.cs`, `Planiranje/Podaci/TurnusPlanRepo(.Radnik, .Zahtevi).cs`, `Planiranje/Kontrole/PlanTurnusa.cs`, `Planiranje/Forme/frmOPTurnusi.Plan.cs` i `.NoviIzgled.cs`, `Mobile/frmSlobodniDani*.cs`, `MainP.KpServer.cs`.

## Testiranje

**Test zahtev: `6419`** – 298, GO 19.–21.01.2027, „[TEST] 023: …”, poslat kroz server (KPSRV-NOVI) kao `stefan.o`. **Ostavljen na čekanju.**

Build Debug x86 prolazi. Probni program zove isti kod kao forme i samo čita bazu; nijedna forma nije prikazana. Sve provere su prošle, a plan, istorija, smene, odsustva i statusi zahteva su isti pre i posle.

| Provera | Rezultat |
|---|---|
| Svi zahtevi na čekanju u svim OJ, 01.12.–31.01. | 12 zahteva, 54 dana označena, nijedna greška |
| 6419 na 19. i 20.01. (Na poziv) i 21.01. (plan S) | `GO?`, smena ostaje, tooltip potpun |
| 6417 (04.–06.12.) i 6418 (obrnut period) | vide se; 6418 na 04.01. uz upozorenje |
| 6383 i 6388 (februar) | čitaju se kao zahtevi na čekanju; u mreži tek kada period uđe u prikaz (sada do 31.01.) |
| 6382 odobren | GO i katanac kao pre, bez `GO?` |
| 6384, 6385, 6399 odbijeni | ne vide se |
| Meni dana kao panta / kao stefan.o | „Otvori zahtev #6419” / „… (samo čitanje)” |
| „Mobilni obrada” na 6419 kao panta / kao stefan.o | odluka moguća / onemogućena, uz ime nadređenog |
| Razdelnik | mreža 439 → 712 px, delovi ne nestaju, položaj zapamćen i vraćen, prozor 300×120 – 1900×1050 |
| `Saobracaj.Planiranje.Tests` | 115 / 115 |

Tri dana zahteva nemaju oznaku jer tada nije bilo reda plana: 6365 (14. i 15.12.) i 6381 (19.12.), prošli dani.

**Nije probano:** sam klik na „Otvori zahtev” u pokrenutom Saobracaju, osvežavanje plana posle odluke i pomeranje granice mišem (pomeranje je simulirano kroz iste događaje).

Slike (`023_screens/`, samo 298, 131 i jedan izmišljen red): `1_generisanje_podrazumevano.png`, `2_generisanje_pomereno.png`, `3_mreza_uvecano.png`.

## Uputstvo za Stefana

Važi tek posle tvog novog Release build-a; ja sam gradio samo Debug.

1. **Turnusi → Generisanje**, grupa „Po OJ”, OJ zaposlenog 298, pa skrol do 19.–21.01.2027: oznaka `GO?` sa isprekidanim okvirom.
2. Zadrži miš na danu: vrsta, period, broj, vreme, napomena i ko odlučuje.
3. **Desni klik → „Otvori zahtev #6419”.** Kao `panta` možeš da odlučiš; kao `stefan.o` je samo za čitanje.
4. Povuci granicu iznad mreže i granicu ispod nje, zatvori formu i otvori je ponovo: položaj ostaje.
5. Zahtev poslat dok je forma otvorena vidi se posle „Osveži”.

**Za tebe:**
- **6416 (zaposleni 23):** period je obrnut (04.01.2027 – 06.12.2026), verovatno je hteo 04.–06.01.2027. Neka pošalje nov zahtev, a ovaj neka nadređeni odbije.
- **6417 i 6418** su tvoje današnje probe za 298; i dalje čekaju.
- **Predlog za kPrevozKP:** `EmployeeFreeDays/Save` da odbije zahtev kome je „do” pre „od”. Server nisam dirao.
