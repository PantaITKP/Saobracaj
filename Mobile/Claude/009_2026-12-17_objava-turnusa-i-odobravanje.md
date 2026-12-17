# 009 – Saobracaj: objava turnusa zaposlenima, odobravanje zahteva za izmenu smene i odsustvo sa obaveštenjima

Datum: 17.12.2026.
Status: **završeno** (Faze 0–5, testirano na 298 / 131); čeka Stefanov odgovor na Otvorena pitanja 3
Repo: **Saobracaj**, folder **`C:\Users\Stefan\source\repos\Saobracaj_mobile`**, grana **`mobile`**.
Par sa: **kPrevozKP 009** (drugi Claude Code). On pravi tabele `planiranje.Mobile_*`, API i mobilni modul, i dopunjuje ugovor.

> **Jezik:** sve na srpskom (latinica), osim naziva iz koda i komandi.

---

## Prompt / zahtev (za Claude Code)

Radiš na repozitorijumu **Saobracaj**, folder `Saobracaj_mobile`, grana `mobile`. Važe pravila iz `CLAUDE.md` i iz fajlova `Mobile/Claude/007` i `008`:
- posle svakog završenog commita `[mobile]` prebaci na `master` (fetch, merge `origin/master`, build, `git push origin mobile:master` bez `--force`, `git push origin mobile`);
- tajne samo kroz DPAPI;
- ne diraš agente ni `Saobracaj.Common`;
- **klik, kucanje i slike ekrana samo u prozorima koje si ti pokrenuo.**

### Odluke Stefana (17.12.2026)

1. Zaposleni vidi turnus na telefonu tek kad planer u Saobracaju klikne **„Objavi zaposlenima”** za mesec. Tada zaposleni dobija obaveštenje **„Novi turnus”**. Izmene već objavljenog meseca idu zaposlenom tek ponovnom objavom, kao **„Promena turnusa”** sa spiskom promenjenih dana.
2. **Zahtev za izmenu smene** sa telefona (nova smena i obavezan razlog) stiže **planeru koji je objavio** turnus. Planer odobrava ili odbija **samo u Saobracaju**, a zaposleni dobija obaveštenje sa odlukom.
3. **Slobodan dan i godišnji odmor:** nadređeni je `dbo.Delavci.DeOdobrava`. Odobrava ili odbija **samo u Saobracaju** (postojeća forma `Mobile\frmSlobodniDani`). Zaposleni dobija obaveštenje sa odlukom, a **odobreno se automatski upisuje u turnus kao odsustvo** (smene u tim danima se ukidaju).

### Ugovor: obavezno pre Faze 2

Pročitaj `C:\Users\Stefan\source\repos\kPrevozKP\Docs\integracija-saobracaj.md`, odeljak „Turnus i zahtevi”: tabele `planiranje.Mobile_TurnusObjava`, `planiranje.Mobile_TurnusZahtev` i za odsustva, vrste obaveštenja i format `Putanja`.
- Drugi Code ih pravi u svojim Fazama 1–2.
- Ako odeljak još ne postoji, uradi Fazu 1 (analiza) i sačekaj ga tako što ćeš ponovo proveriti fajl. **Ne izmišljaj tabele.** Ako ga ni posle toga nema, zapiši u „Otvorena pitanja” i stani.

### Baza (`Perftech_Beograd`): pravila za ovu doradu

- **Saobracaj, kao aplikacija, u ovoj doradi upisuje:**
  - `planiranje.Mobile_TurnusObjava`, `planiranje.Mobile_TurnusZahtev` i tabelu za odsustva iz ugovora;
  - plan turnusa i odsustva **isključivo kroz postojeće repozitorijume** (`TurnusPlanRepo`, `SacuvajOdsustvo` / `OdsustvoTok`), sa istorijom;
  - `dbo.Notifikacije` **samo preko `dbo.InsertNotifikacije`**;
  - `dbo.EvidencijaZahteva` **samo preko postojećeg `UpdateEvidencijaZahteva`**.
- **Tokom testiranja:** svi upisi samo za test naloge `stefan.o` (DeSifra 298) i `panta` (131). Test obaveštenja sa „[TEST]”. Ništa se ne briše. Svaki upis zapiši (tabela, ID).
  - Ako je za test potreban turnus za 298 ili 131, smeš da im dodeliš turnus i generišeš ga **samo za njih**, kroz postojeće forme ili repozitorijume, uz napomenu „[TEST]”. Nikad za druge radnike.
- **Prekidač:** nove funkcije (Objavi, obaveštenja iz Saobracaja, forma zahteva) rade samo kad je `KpServer:Enabled = true`. Isključeno znači da Saobracaj radi kao danas.

### Server kPrevozKP (port 5000): zajednički, vlasnik je drugi Code

- Server pokreće i restartuje **Code u kPrevozKP**, jer ga u ovoj doradi menja. **Ti ga ne gasiš i ne pokrećeš drugi.**
  Online status i događaji su u memoriji jednog procesa: dva servera bi slala događaje pogrešnim klijentima.
- Ako port 5000 ne odgovara, sačekaj par minuta (restart posle izmene) i pokušaj ponovo.
  Tek ako server i posle 10 minuta ne radi, a u `C:\Users\Stefan\source\repos\kPrevozKP` nema drugog `dotnet` procesa za taj projekat, pokreni ga sam (`dotnet run --launch-profile kPrevozApp`). Zapiši to i na kraju ugasi **samo taj proces**.
- Restart servera tokom tvog testa je normalan: Saobracaj se sam ponovo povezuje (007).

### Faze

**Faza 0: polje lozinke u prijavi (ispravka iz 008)**
- U formi za prijavu u Saobracaj, polje lozinke vraća upisani tekst čitljivo čitaču ekrana i alatima za automatizaciju.
- Podesi ga kao pravo polje za lozinku (`UseSystemPasswordChar = true` ili `PasswordChar` uz `ES_PASSWORD`), tako da Windows ne daje tekst drugim procesima. Proveri i ostala polja za lozinku u formama koje menjaš (npr. lozinka lokomotive, ako postoji).
- Commit `[mobile]` i prebacivanje na `master`.

**Faza 1: analiza (samo čitanje)**
- U `Planiranje\` pronađi:
  - kako se generiše i čuva plan (`TurnusPlanRepo`, `OP_TurnusPlanDan`);
  - šta znače tipovi dana (`D`, `N`, `S`, `R`, `K`…) i statusi (`P`, `V`, `X`);
  - pravilo zaključanih dana (`TurnusPlan.Otkljucan`);
  - kako izgleda ručna izmena „samo ovaj dan” (uloga, istorija, razlog, `Forma`);
  - kako ide unos odsustva (`OdsustvoTok`, `SacuvajOdsustvo`, preračun plana).
- U `Mobile\frmSlobodniDani` pronađi kako se odobrava i šta znače statusi 0 / 1 / 2 u `dbo.EvidencijaZahteva`, i mapiraj `VrstaZahtevaID` na vrstu odsustva u `OP_Odsustvo` (GODISNJI, SLOBODAN…).
- Zapiši nalaze u „Izmene”. **Pošalji ih i drugom Code-u preko ugovora:** ako nešto u ugovoru nije tačno (npr. značenje tipa dana), zapiši to u „Otvorena pitanja” ovde, jer ugovor menja kPrevozKP.

**Faza 2: „Objavi zaposlenima”**
- U formi **Turnusi**, za izabrani mesec i grupu ili stanicu koja se prikazuje, dodaj dugme **„Objavi zaposlenima”**.
  - Pregled pre objave: koliko zaposlenih, koji mesec, koliko dana je promenjeno od poslednje objave.
  - U **jednoj transakciji:**
    - upis ili dopuna `Mobile_TurnusObjava` po zaposlenom;
    - `dbo.InsertNotifikacije` po zaposlenom:
      - prva objava meseca: vrsta `Turnus`, tekst „Turnus za januar 2027. je objavljen.”;
      - ponovna objava: vrsta `TurnusPromena`, tekst „Promenjeni dani: 5.1, 12.1, 13.1.”, a promene se čitaju iz `OP_TurnusPlanDanIstorija` posle poslednje objave;
    - `Putanja` po ugovoru (`kp://turnus/2027-01`).
  - Zaposleni bez promena od poslednje objave ne dobija novo obaveštenje.
- U formi Turnusi dodaj oznaku stanja meseca za grupu: **„Nije objavljeno” / „Objavljeno dd.MM. HH:mm” / „Ima neobjavljenih izmena (N)”**.
- Ko je objavio: korisnik Saobracaja (`Korisnici.Korisnik`) i njegov DeSifra.

**Faza 3: zahtevi za izmenu smene**
- Nova forma ili panel **„Zahtevi zaposlenih”**, dostupan iz menija Planiranja i iz Windows obaveštenja `TurnusZahtev` (`Putanja kp://turnus-zahtev/<id>`):
  - zahtevi koji čekaju: zaposleni, datum, **trenutna smena → tražena smena**, razlog, kada je poslat; filter „Moji” (primalac = ja) / „Svi”;
  - **Odobri:**
    - menja dan kroz postojeću ručnu izmenu „samo ovaj dan” u `TurnusPlanRepo`, sa razlogom „Zahtev zaposlenog #id: <razlog>” i `Forma = "Mobilna – zahtev"`, uz istoriju i usklađivanje `OP_Smena`, kao kod ručne izmene;
    - poštuj ista pravila kao ručna izmena: zaključan dan se ne može odobriti; kratak odmor između smena (`TURNUS_MIN_ODMOR_H`) traži potvrdu planera;
    - pre upisa proveri da se dan nije promenio od trenutka zahteva (snimak u zahtevu). Ako jeste, prikaži razliku i traži potvrdu;
    - status zahteva `O`, ko je i kada odlučio;
  - **Odbij:** obavezna kratka napomena za zaposlenog, status `N`;
  - posle odluke `dbo.InsertNotifikacije` zaposlenom: vrsta `TurnusOdgovor`, tekst „Zahtev za dd.MM. (noćna → dnevna) je odobren.” ili „... je odbijen: <napomena>”.
- Zahtev koji je zaposleni povukao (`P`) više se ne može odlučiti.

**Faza 4: slobodan dan i godišnji odmor**
- **Obaveštenje nadređenom** šalje server (kPrevozKP) kad zaposleni pošalje zahtev. Klik na Windows obaveštenje `OdsustvoZahtev` otvara formu `frmSlobodniDani` na tom zahtevu.
- U `frmSlobodniDani` posle uspešnog `UpdateEvidencijaZahteva`:
  - **Odobreno:** u istoj radnji upiši odsustvo u turnus kroz `SacuvajOdsustvo` / `OdsustvoTok`. Vrsta je po `VrstaZahtevaID` (GODISNJI, SLOBODAN…), period `DatumOd`–`DatumDo`, a `OdobrioDeSifra` je odobravalac. Plan se preračunava kao kod ručnog unosa odsustva.
    - Ako se preklapa sa postojećim odsustvom ili ima ručnih dana, prikaži isto upozorenje kao `OdsustvoTok` i traži potvrdu.
    - Prikaži koje su smene ukinute.
  - **Obaveštenje zaposlenom** (`OdsustvoOdgovor`): „Godišnji odmor od dd.MM. do dd.MM. je odobren.” ili „... je odbijen: <napomena>”.
  - Upiši u tabelu za odsustva iz ugovora da je odluka javljena (da server ne šalje dvaput).
- Ako je odobravalac odobrio, a upis u turnus nije uspeo, zahtev ostaje odobren, korisnik dobija jasnu poruku, a u turnus se upisuje ručno. Ništa se ne vraća tiho.

**Faza 5: provera (samo test nalozi)**
- Koristi server kPrevozKP na portu 5000 po pravilu iz odeljka „Server kPrevozKP”. Ne pokreći drugi i ne gasi tuđi.
- **Saobracaj** koji si sam pokrenuo, prijava kao `panta` (planer i nadređeni za 298):
  1. Test turnus za `stefan.o` (298), samo za njega, za januar 2027. → **Objavi** → obaveštenje „Novi turnus” za 298 (proveri kroz API ili na emulatoru preko drugog Code-a).
  2. Promeni jedan dan → ponovo **Objavi** → „Promena turnusa” sa tim danom.
  3. Zahtev za izmenu: napravi ga kroz API kPrevozKP kao `stefan.o` (test skripta, ne klik u tuđ prozor) → Windows obaveštenje `TurnusZahtev` kod `panta` → **Odobri** → dan je promenjen, istorija ima razlog → zaposleni dobija `TurnusOdgovor`. Ponovi sa **Odbij**.
  4. Zahtev za godišnji: napravi ga kao `stefan.o` kroz web API ili stranicu koju si sam otvorio → obaveštenje `OdsustvoZahtev` kod `panta` → **Odobri** u `frmSlobodniDani` → odsustvo je u turnusu, a smene u tim danima su ukinute → `stefan.o` dobija `OdsustvoOdgovor`.
- Slike ekrana u `Mobile\Claude\009_screens\`. Popuni „Izmene”, „Testiranje” (svi upisi sa ID-jevima) i „Otvorena pitanja”, promeni Status, commit `[mobile]` i prebaci na `master`. Na kraju ugasi sve što si ti pokrenuo (svoj Saobracaj, test skripte, a server samo ako si ga ti pokrenuo).

### Pravila

- Bez izmena `dbo` strukture i bez novih `dbo` procedura. Nove tabele pravi samo kPrevozKP (zbirna skripta), a ti ih ne praviš.
- Plan i odsustva menjaš samo kroz postojeće repozitorijume, sa istorijom.
- Upisi tokom testa samo za 298 i 131. Tajne nikad u git, log ili izveštaj.
- Stani i pitaj Stefana:
  - ako odobravanje traži izmenu `dbo` strukture;
  - ako ugovor ne odgovara onome što Saobracaj radi;
  - ako je za test potrebno dirati druge radnike.

---

## Cilj

- Planer objavljuje turnus zaposlenima jednim dugmetom, a zaposleni dobijaju obaveštenje o novom ili promenjenom turnusu.
- Zahtevi za izmenu smene i za odsustvo se odobravaju ili odbijaju u Saobracaju, uz pravila turnusa, istoriju i obaveštenje zaposlenom.
- Odobreno odsustvo se automatski upisuje u turnus.

## Izmene

### Faza 0: polje lozinke

Proba u sopstvenom malom programu (isti Syncfusion 18.4, x86, sa i bez `EnableVisualStyles`), čitanje iz **drugog** procesa:

| Polje | UIA `Name` | UIA `Value` | `WM_GETTEXT` iz drugog procesa |
|---|---|---|---|
| `TextBoxExt` kao u prijavi (`PasswordChar` + `UseSystemPasswordChar`) | naziv kontrole | odbijeno (`IsPassword = true`) | **lozinka** |
| običan `TextBox`, `UseSystemPasswordChar = true` | **lozinka** | odbijeno | **lozinka** |
| `PoljeLozinke` (novo) | „Lozinka” | odbijeno | prazno |

Zaključak: `ES_PASSWORD` je već bio postavljen, ali Windows ne odbija `WM_GETTEXT` koji stigne iz drugog procesa, a običan WinForms `TextBox` daje tekst i kao UIA `Name`. Samo podešavanje `UseSystemPasswordChar` zato nije dovoljno.

- `Saobracaj\Tema\Controls\PoljeLozinke.cs` (novo): nasleđuje `TextBoxExt`, pa izgled nove prijave ostaje isti.
  - `WM_GETTEXT`, `WM_GETTEXTLENGTH`, `EM_GETLINE` i `EM_SETPASSWORDCHAR` (skidanje maske) koji stignu iz druge niti (`InSendMessageEx` = `ISMEX_SEND`) dobijaju prazan odgovor. Sopstveni kod čita `Text` na UI niti i radi kao do sada.
  - UIA/MSAA: `Name` = „Lozinka”, `Value` prazan; `UseSystemPasswordChar = true` podrazumevano.
- `frmLogovanje`: `txtPassword` je `PoljeLozinke`, `AccessibleName = "Lozinka"`.
- `MainP.NoviIzgled.cs`: dijalog lozinke za Ponude i Cenovnik koristi `PoljeLozinke` (menjam `MainP` u Fazi 3). Ostala polja sa `UseSystemPasswordChar` su u formama koje ova dorada ne dira (Dokumenta: zarade, finansije); forme Turnusi i `frmSlobodniDani` nemaju polja za lozinku.
- Provera na pravoj formi prijave (moj Saobracaj, PID proveren): upisan probni tekst `WM_SETTEXT`-om, pa iz drugog procesa: `Name = 'Lozinka'`, `Value` odbijen, `WM_GETTEXT = ''`. Da prijava i dalje čita lozinku, potvrđuje prijava u Fazi 5.

### Faza 1: analiza (samo čitanje)

**Plan turnusa** (`planiranje.OP_TurnusPlanDan`, jedan red po radniku i danu; `Planiranje\Podaci\TurnusPlanRepo*.cs`, `Pravila\TurnusPlan.cs`):
- Generator (`TurnusPlanRepo.Generisi` / `Dopuni`, forma Turnusi → Generisanje) računa dan ciklusa iz datuma početka grupe (`OP_TurnusStanica`) i pomaka radnika (`OP_OsobljePlan.TurnusPomak`, izmene u `OP_TurnusPomakPromena`) i pravi redove za **tekući i sledeći mesec**. Generator piše samo redove sa `PromenioUloga = 'G'` i `Status = 'P'`; ručne ne dira.
- Svaka izmena reda prvo kopira stari red u `OP_TurnusPlanDanIstorija` (`Radnja`, `Promenio`, `Promenjeno`, `Uloga`, `Razlog`, `Forma`). Istoriju pišu i generator (preračun, brisanje) i potvrda smene, pa „promenjen dan” za objavu nije svaki red istorije (vidi Fazu 2).
- Smene u `OP_Smena` (izvor `TURNUS`) se usklađuju posle svake izmene (`UpisiSmenuIzPlana`).

**Tipovi dana** (`OP_TurnusPlanDan.Tip`, `TurnusStavke.NazivTipa`): `D` dnevna, `N` noćna, `S` slobodan, `K` kod kuće, `R` odmor iz noćne, `O` ostalo (i dan „dan ili noć” čija podrazumevana varijanta nije radna). `I` („dan ili noć”) je tip **pravila dana**, ne dana: dan dobija `D` ili `N` po varijanti `A`/`B` (`Varijanta`). Smena = `D`/`N` sa `Od`/`Do` i bez `Odsustvo`.
**Statusi:** `P` planirano, `V` potvrđeno (zaključan dan dok se potvrda ne skine), `X` otkazano. **Uloga** (`PromenioUloga`): `G` generator, `P` planer, `R` radnik (ručna izmena „traži radnik”).
**Odsustvo u danu** (`OP_TurnusPlanDan.Odsustvo`): `GO`, `SD`, `LP`, `BO`, `OS`, `SL` (slava), `IL`/`IP` (istekao lekarski / periodični). Dan zadržava sadržaj turnusa (ciklus teče), ali nema smenu.

**Zaključani dani** (`TurnusPlan.Otkljucan`, `TurnusPlanRepo.ProveriOtkljucan` / `ProveriMenjiv`): prošli dan nikad (i okidač `TR_OP_TurnusPlanDan_ProsliDani` u bazi); današnji dan samo dok smena nije počela i **uz razlog** (≥ 3 znaka, inače `RazlogPotrebanException`); potvrđen dan (`V`) ne dok se potvrda ne skine.

**Ručna izmena „samo ovaj dan”** = `TurnusPlanRepo.PromeniTip(deSifra, [dan], praviloDanID, varijanta, blok: false, uloga, napomena, sada)` (forma Turnusi, desni klik „Promeni u →” → pravilo → „traži planer” / „traži radnik”):
- dan dobija pravilo dana (tip i vreme), `Status = 'P'`, ulogu `P` ili `R`; pozicija u ciklusu ostaje; odsustvo se ponovo računa; smena u `OP_Smena` se usklađuje;
- istorija sa razlogom i formom iz okvira `IzmenaPlana.U(forma, razlog, …)` (`Forma` je `nvarchar(30)`).
- **Kratak odmor (`TURNUS_MIN_ODMOR_H`, 12 h) ručna izmena turnusa ne proverava**; proverava ga samo gantogram taskova (`frmOPGanttTaskova.KratakOdmor`, meko pravilo uz potvrdu). Za odobravanje zahteva ću istu proveru (odmor do prethodne i sledeće smene u planu) dodati kao potvrdu planera.

**Odsustva** (`OP_064`, `TurnusPlanRepo.Odsustva.cs`, `Forme\OdsustvoTok.cs`):
- `SacuvajOdsustvo` upisuje `planiranje.OP_Odsustvo` (`Vrsta` GODISNJI/SLOBODAN/LEKARSKI/BOLOVANJE/OSTALO, `OdobrioDeSifra`) + istoriju, pa `PrimeniNaPlan`: preračun redova generatora od danas, a ručni dani dobijaju oznaku samo posle potvrde (`CekaPotvrdu` + lista; `OdsustvoTok.Sacuvaj` pita „Označiti ih kao odsustvo?”); ručne smene (`OP_Smena` ≠ TURNUS) se samo navode.
- Provera preklapanja (`TurnusPlan.ProveriOdsustvo`) odbija unos koji se preklapa sa **potvrđenim** odsustvom iz bilo kog izvora pogleda.
- **Pogled `planiranje.OP_vOdsustvoPlan` (OP_065) već sadrži izvor `ZAHTEV` = `dbo.EvidencijaZahteva`**: `Status 2` → potvrđeno (blokira smenu), `0` → zahtevano (vidi se šrafirano, ne blokira), `1` se ne vidi; zahtev koji se preklapa sa godišnjim iz kadrovske (`DopustStavke`) se ne ponavlja. „Osveži odsustva” (`UskladiOdsustva`) ga primenjuje na redove generatora; ručne dane samo navodi.

**`frmSlobodniDani` i `dbo.EvidencijaZahteva`:**
- Status: **0 = novo (čeka), 1 = odbijeno, 2 = odobreno**. `VrstaZahtevaID` (`EvidencujaZahtevaVrsta`): **1 = slobodni dani → `SD` (SLOBODAN), 2 = godišnji odmor → `GO` (GODISNJI)**, ostalo → `OS` (isto mapiranje kao pogled OP_065).
- „Odobri” / „Odbij”: provera da je prijavljeni korisnik (`Korisnici.DeSifra`) `Delavci.DeOdobrava` zaposlenog, pa `InsertSlobodniDani.UpdSlobodniDani` → `dbo.UpdateEvidencijaZahteva(@ID, @Napomena, @Odobrio, @Status)` (samo `UPDATE` napomene, odobravaoca i statusa) u sopstvenoj vezi i transakciji. Posle odobrenja pita „Potrebno je da evidentirate GO i izdate rešenje?” i otvara `frmEvidencijaGodišnjihOdmora` (kadrovska evidencija).
- `dbo.InsertNotifikacije` ne vraća ID (`MAX(ID) + 1` u proceduri).

**Test nalozi:** `stefan.o` = 298 (`DeOdobrava` = 131), `panta` = 131 (`DeOdobrava` = 2). 298 ima turnus 29, matična stanica 41, plan od 16.12.2026. do 31.01.2027. (47 dana). Tabele iz ugovora (odeljak 10) postoje u bazi i prazne su.

### Faza 2: „Objavi zaposlenima”

Ugovor (odeljak 10) je pročitan pre ove faze; tabele `planiranje.Mobile_TurnusObjava`, `Mobile_TurnusZahtev`, `Mobile_ZahtevOdsustvaObavestenje` postoje u bazi (napravio ih je kPrevozKP).

- `Planiranje\Podaci\MobilniTurnusRepo.cs` (novo), zajedničko za Faze 2–4:
  - `Ukljuceno` = `KpServer:Enabled`; isključeno = forme rade kao ranije (nema dugmeta, oznake ni obaveštenja).
  - **Zaštita za test:** lokalni ključ `KpServer:TestSamoZaposleni` (npr. `298,131`, samo u `Lozinke.config` pored exe-a, van git-a) dozvoljava upis i obaveštenje samo tim zaposlenima i dodaje „[TEST] ” na početak teksta. Bez ključa (produkcija) nema ograničenja; pogrešno upisan ključ znači „nikome”.
  - `Obavesti`: samo `dbo.InsertNotifikacije`, u transakciji pozivaoca; ID obaveštenja se čita posle `EXEC` (procedura ga ne vraća) i ide u log i izveštaj.
- `Planiranje\Podaci\MobilniTurnusRepo.Objava.cs` (novo):
  - `Pregled(radnici, mesec)`: po zaposlenom dani plana u mesecu, poslednja objava i promenjeni dani.
  - **Promenjen dan:** istorija čuva red *pre* izmene, pa je prvi snimak posle poslednje objave stanje koje zaposleni zna. Ako se ono razlikuje od trenutnog reda (tip, vreme, odsustvo, otkazano), dan je promenjen. Generator koji je dan vratio na isto, potvrda smene i izmene iz odobrenog zahteva (`Forma = "Mobilna – zahtev"`, za njih je već poslat `TurnusOdgovor`) se ne broje.
  - `Objavi(mesec, izabrani)`: **jedna transakcija za sve izabrane** (zaključavanje `Mobile_TurnusObjava_<yyyyMM>`, promene se ponovo računaju u transakciji). Po zaposlenom: `INSERT` (prva objava, `Turnus`, „Turnus za januar 2027. je objavljen.”), odnosno `UPDATE` `PoslednjaObjava`/`BrojObjava`/`ObjavioKorisnik`/`ObjavioDeSifra` i `TurnusPromena` „Promenjeni dani: 5.1, 12.1.” samo ako ima promena. `Putanja` = `kp://turnus/GGGG-MM`. `ObjavioKorisnik` = `Korisnici.Korisnik`, `ObjavioDeSifra` i `@Kreirao` = njegov `DeSifra` (bez njega objava se odbija, jer zahtevi ne bi imali primaoca).
- `Planiranje\Forme\frmOPTurnusi.Objava.cs` (novo) i 5 redova u `frmOPTurnusi.Plan.cs`, tab **Generisanje**:
  - polje **„Mesec za objavu”** (tekući / sledeći, kao plan na tabu), dugme **„Objavi zaposlenima…”**, oznaka **„Objava zaposlenima, januar 2027: Nije objavljeno / Objavljeno dd.MM. HH:mm / Ima neobjavljenih izmena (N)”** (uz „nije objavljeno za K od M zaposlenih” kad je grupa delimično objavljena). Oznaka se osvežava posle svakog učitavanja plana i promene meseca.
  - Pregled pre objave: grupa, mesec, broj zaposlenih sa planom, broj prvih objava i promena (i dana), spisak zaposlenih sa opisom („prva objava (31 dan plana)”, „promenjeno 2: 5.1, 12.1”, „bez promena … – bez obaveštenja”). Podrazumevano su čekirani oni koji dobijaju obaveštenje; u test režimu ostali se ne mogu čekirati.

### Faza 3: zahtevi za izmenu smene

- `Planiranje\Forme\frmZahteviZaposlenih.cs` (nova forma **„Zahtevi zaposlenih”**, pristup kao forma Turnusi, jer kod nove forme nije upisan u `dbo.Forme`):
  - tabela zahteva koji čekaju (`Status = 'C'`): zahtev, zaposleni, datum, **trenutna → tražena smena**, „sada u planu” (uz „promenjeno posle zahteva”), razlog, kada je poslat, primalac (i izvor: objava / nadređeni);
  - filter **„Moji (primalac sam ja)” / „Svi koji čekaju”**; spisak se sam osvežava kad stigne obaveštenje `TurnusZahtev`;
  - **Odobri…** (i dvoklik):
    1. zahtev se ponovo čita, i ako više ne čeka (povučen `P`, ili je odlučeno), odluka nije moguća;
    2. dan bez reda u planu, zaključan dan (`TurnusPlan.Otkljucan`) i potvrđen dan se ne odobravaju;
    3. snimak iz zahteva (`Trenutni*`) se poredi sa trenutnim redom; razlika se prikaže i traži se potvrda (vidi Otvorena pitanja 2);
    4. izbor pravila dana za traženi tip: isto pravilo „dan ili noć” sa traženom varijantom, pa pravila iz turnusa radnika, pa šifarnik (samo jednodnevna); ako ih je više, bira planer;
    5. **kratak odmor**: odmor do prethodne i sledeće smene u planu kraći od `TURNUS_MIN_ODMOR_H` (ili preklapanje) traži potvrdu;
    6. završna potvrda, pa `MobilniTurnus.Odluci`;
  - **Odbij…**: obavezna napomena za zaposlenog (`DijalogRazloga`, najmanje 3 znaka).
- `Planiranje\Podaci\MobilniTurnusRepo.Zahtevi.cs` (novo), `Odluci` u **jednoj transakciji** (ugovor 10.3):
  - `UPDATE … SET Status = 'O' / 'N', Odlucio, OdlucioKorisnik, Odluceno, NapomenaOdluke WHERE ID = @id AND Status = 'C'`, a ako nije promenjen tačno jedan red, sve se vraća;
  - odobrenje: `TurnusPlanRepo.PromeniTip(… [dan], pravilo, varijanta, blok: false, uloga R …)` u okviru `IzmenaPlana.Postavi("Mobilna – zahtev", "Zahtev zaposlenog #<id>: <razlog>")`, isti put kao ručna izmena „samo ovaj dan” (istorija, `OP_Smena`, provera zaključanog i potvrđenog dana; današnji dan ima razlog);
  - `TurnusOdgovor` „Zahtev za 05.01. (noćna → dnevna) je odobren.” / „… je odbijen: <napomena>”, `Putanja kp://turnus-zahtev/<id>`, pa `OdgovorJavljen`.
- `Planiranje\Podaci\TurnusPlanRepo.Zahtevi.cs` (novo): samo pristup za čitanje dana radnika (privatne metode repoa); postojeće radnje repoa nisu menjane.
- `MainP.KpServer.cs`, `MainP.NoviIzgled.cs`: stavka **Planiranje → „Zahtevi zaposlenih”** (samo uz `KpServer:Enabled`) i obrada klika na Windows obaveštenje.
- `Saobracaj.KpKlijent`:
  - toast nosi vrstu (`kind`), a Saobracaj prijavljuje `OtvoriUSaobracaju`;
  - klik na `turnuszahtev` / `odsustvozahtev` čita `dbo.Notifikacije.Putanja` po ID-ju obaveštenja (Otvorena pitanja 4) i otvara „Zahtevi zaposlenih” na `#id`, odnosno `frmSlobodniDani` na zahtevu; nepoznata putanja otvara ugrađeni prozor obaveštenja kao ranije;
  - novi događaj `ObavestenjeStiglo`;
  - vrste turnusa i zahteva su „važne” (ostaju na ekranu, ugovor 10.5).
- `Mobile\frmSlobodniDani.Mobilni.cs` (novo): otvaranje na zahtevu (`frmSlobodniDani(korisnik, zahtevId)`, `IzaberiZahtev`).

### Faza 4: slobodni dani / godišnji (frmSlobodniDani)

Novi tok važi samo uz `KpServer:Enabled = true` (u test režimu samo za zaposlene iz `KpServer:TestSamoZaposleni`); inače dugmad rade kao do sada. Provera nadređenog (`Delavci.DeOdobrava`) je ostala ista.

- **Odobri:**
  1. pre bilo kakvog upisa `TurnusPlanRepo.ProbaOdobrenogZahteva` (samo čitanje): preklapanje sa drugim odsustvom (upozorenje i potvrda), ručno menjani dani (ista lista i ista potvrda kao `OdsustvoTok`; „Ne” = zahtev se ne odobrava) i spisak smena koje se ukidaju;
  2. završna potvrda;
  3. `MobilniTurnus.OdluciOdsustvo` u **jednoj transakciji**: `dbo.UpdateEvidencijaZahteva` (status 2, `Odobrio` = odobravalac, napomena sa forme), `UPDATE planiranje.Mobile_ZahtevOdsustvaObavestenje … WHERE ZahtevID = @id AND OdlukaJavljena IS NULL`, i samo ako je promenjen tačno jedan red `OdsustvoOdgovor` kroz `dbo.InsertNotifikacije` („Zahtev za godišnji odmor od 05.01. do 09.01. je odobren.”, `kp://odsustvo-zahtev/<ID>`), pa `OdlukaNotifikacijaID`. Zahtev bez reda u toj tabeli (stari, nije stigao preko servera) se odobri bez obaveštenja, uz poruku;
  4. posle toga, u **posebnoj transakciji**, `TurnusPlanRepo.PrimeniOdobrenZahtev` (uloga planer, istorija sa opisom „Odobren zahtev #<ID>: Godišnji odmor 05.01.–09.01.”): dani generatora se preračunavaju, ručni dani dobijaju oznaku, smene tih dana se uklanjaju (vidi Otvorena pitanja 3). Ako ovo ne uspe, odobrenje ostaje i javljeno je, a planer dobija poruku da odsustvo unese ručno;
  5. zatim, kao do sada, pitanje za evidenciju GO i rešenje.
- **Odbij:** razlog je obavezan (napomena sa forme ili `DijalogRazloga`, najmanje 3 znaka); isti tok bez provere plana, poruka „… je odbijen: <razlog>”. Ako je zahtev ranije bio odobren, plan perioda se vraća na turnus istim putem (`PrimeniOdobrenZahtev`).
- `Planiranje\Podaci\MobilniTurnusRepo.Odsustva.cs` (novo): `ZahtevOdsustvaPoId`, `OdluciOdsustvo`; tekst „slobodan dan 05.01.” / „slobodne dane od … do …” / „godišnji odmor od … do …” po `VrstaZahtevaID`.
- `OdsustvoTok.Izvestaj` je postao `internal` (isti izveštaj o preračunu posle odobrenja).
- Ispravke posle testa (Faza 5):
  - pri izboru reda `frmSlobodniDani` upisuje napomenu **zaposlenog** u polje Napomena; ona se više ne uzima kao razlog odbijanja (ako je polje jednako napomeni iz zahteva, traži se razlog kroz `DijalogRazloga`);
  - istorija preračuna dobija `Forma = 'Mobilni obrada'` (`IzmenaPlana.U`), ranije je bila prazna;
  - dvostruka tačka u poruci („14.01..”);
  - „Zahtevi zaposlenih”: dan u nedelji u koloni Datum je bio ćirilicom („ср.”), sada `sr-Latn-RS` („sre”).

## Testiranje

Okruženje: moj Saobracaj (Debug x86, `Saobracaj_mobile\Saobracaj\bin\x86\Debug`, PID 36708, pa posle ispravki PID 30392), prijava **panta (131)**; zaposleni **stefan.o (298)** preko servera na portu 5000 (server drugog Code-a, nisam ga pokretao ni gasio). U lokalnom `Lozinke.config` (van git-a) dodat `KpServer:TestSamoZaposleni = 298,131`. Klikovi, unos i slike samo u mojim prozorima (alat `Vodi.exe` u scratchpad-u: UIA, `WM_SETTEXT`, `PostMessage`, `PrintWindow`, uvek uz PID). Lozinke samo u promenljivoj okruženja test procesa. Slike: `Mobile\Claude\009_screens\01`–`25`.

Stanje pre testa: `Mobile_TurnusObjava` 1 (298, 2027-01) i 2 (298, 2026-12) i `Mobile_TurnusZahtev` 1 je napravio drugi Code (17:32–17:41); zahtevi 1, 4 i `EvidencijaZahteva` 6383 su njegovi, nisam ih dirao.

| # | Korak | Rezultat | Upisi (tabela: ID) |
|---|---|---|---|
| F0 | Prijava kroz `PoljeLozinke` (`WM_SETTEXT` u moj prozor) | prijava uspela; čitanje polja spolja ranije provereno (Faza 0) | – |
| 1 | Turnusi → Generisanje, OJ Inđija (298), januar 2027 | oznaka „Objavljeno 17.12. 17:32”; dijalog: 298 „bez promena – bez obaveštenja”, test režim naveden (slika 06) | – |
| 2 | Ručna izmena 21.01. D → S („traži planer”, napomena „[TEST] …”) | oznaka „Ima neobjavljenih izmena (1)” | `OP_TurnusPlanDan` 8995; `OP_TurnusPlanDanIstorija` 8409 (Turnusi, P) |
| 3 | Objavi zaposlenima → 298 | „promena turnusa 1” (slika 10) | `Mobile_TurnusObjava` 1 (BrojObjava 1 → 2, ObjavioKorisnik panta); `Notifikacije` **84** `TurnusPromena` „[TEST] Promenjeni dani: 21.1.” `kp://turnus/2027-01` |
| 4 | Zahtev #2 preko API-ja (stefan.o): 27.01. D → S | server: `TurnusZahtev` 85 za 131; red se vidi u „Zahtevi zaposlenih” (slika 11) | `Mobile_TurnusZahtev` 2, `Notifikacije` 85 (server) |
| 5 | Odobri #2 | plan 27.01. = S, uloga R; istorija sa razlogom „Zahtev zaposlenog #2: …”, forma „Mobilna – zahtev” | `OP_TurnusPlanDan` 9001; `OP_TurnusPlanDanIstorija` 8410; `Mobile_TurnusZahtev` 2 → O, OdgovorJavljen; `Notifikacije` **86** `TurnusOdgovor` „[TEST] Zahtev za 27.01. (dnevna → slobodan) je odobren.” |
| 6 | Zahtev #3: 30.01. D → N; spisak se **sam osvežio** na obaveštenje (slika 14) | | `Mobile_TurnusZahtev` 3, `Notifikacije` 87 (server) |
| 7 | Odbij #3 sa razlogom | plan 30.01. nedirnut (bez istorije) | `Mobile_TurnusZahtev` 3 → N; `Notifikacije` **88** `TurnusOdgovor` „… je odbijen: [TEST] 009: nocne su popunjene” |
| 8 | GO 12.–14.01. kao stefan.o (web `EmployeeFreeDays`, kroz `mobile-sso`) | server: red 1 „javljeno”, `OdsustvoZahtev` 89 | `EvidencijaZahteva` 6382 (web); `Mobile_ZahtevOdsustvaObavestenje` 1, `Notifikacije` 89 (server) |
| 9 | „Mobilni obrada” → 6382 → Odobri | potvrda sa smenama koje se ukidaju (uto 12.01. D, sre 13.01. N), pa „ODOBREN … Notifikacije ID 92; preračunato dana generatora 3” (slike 18, 19); na pitanje o evidenciji GO odgovoreno „Ne” | `EvidencijaZahteva` 6382 → Status 2, Odobrio 131 (`UpdateEvidencijaZahteva`); `Mobile_ZahtevOdsustvaObavestenje` 1 → OdlukaStatus 2, OdlukaNotifikacijaID 92, OdlukuJavio panta; `Notifikacije` **92** `OdsustvoOdgovor` „[TEST] Zahtev za godišnji odmor od 12.01. do 14.01. je odobren.”; `OP_TurnusPlanDan` 8986–8988 → Odsustvo GO; `OP_TurnusPlanDanIstorija` 8411–8413 (PRERACUN, „Odobren zahtev #6382: …”); `OP_Smena` za 12.–14.01.: 0 redova |
| 10 | Slobodan dan 26.01. kao stefan.o, pa Odbi (posle ispravke napomene: traži razlog) | dijalog razloga, potvrda, „odbijen … Notifikacije ID 94” (slike 20–23); plan 26.01. nedirnut | `EvidencijaZahteva` 6384 (web) → Status 1, Odobrio 131, Napomena = razlog; `Mobile_ZahtevOdsustvaObavestenje` 3 → OdlukaStatus 1, OdlukaNotifikacijaID 94; `Notifikacije` 93 (server), **94** `OdsustvoOdgovor` „[TEST] Zahtev za slobodan dan 26.01. je odbijen: [TEST] 009: tog dana je popis kola” |
| 11 | Zahtev #5 (29.01. S → D) samo za proveru prikaza, pa povučen preko API-ja | Datum „pet 29.01.2027” latinicom (slika 25) | `Mobile_TurnusZahtev` 5 → P; `Notifikacije` 95 (server) |

Moji upisi u `dbo.Notifikacije`: 84, 86, 88, 92, 94 (svi za 298, svi sa „[TEST]”). Ništa nije obrisano. Build Debug x86 posle ispravki prošao; oba moja procesa Saobracaj su ugašena (36708, 30392).

**Nije testirano:**
- prva objava meseca (`Turnus`, „Turnus za januar 2027. je objavljen.”): redove za decembar i januar je već napravio drugi Code, a forma nudi samo tekući i sledeći mesec;
- klik na Windows obaveštenje (toast pripada ljusci Windows-a, nije moj prozor); proveren je samo put kroz `ObavestenjeStiglo` (automatsko osvežavanje spiska);
- „Forma = Mobilni obrada” u istoriji preračuna: ispravka je posle testa 9 (isti mehanizam `IzmenaPlana.U` kao u Fazi 3, gde je forma upisana, 8410);
- odbijanje ranije odobrenog zahteva (vraćanje plana) i put kad preračun ne uspe.

## Otvorena pitanja

Neslaganja ugovora (`kPrevozKP\Docs\integracija-saobracaj.md`, odeljak 10) i Saobracaja; ugovor menja kPrevozKP.

1. **Tip `O`** (10.3, „Nazivi tipova”): ugovor kaže `O` = slobodan, a u Saobracaju je `O` = **ostalo** (`TurnusStavke.NazivTipa`, `TurnusPlan.Tekst`). Predlog za ugovor: `O` ostalo. Slobodan je `S`.
2. **Dan promenjen posle zahteva** (10.3, tačka 2): ugovor kaže „ne menjati plan, planer zahtev odbija”, a prompt 009 kaže „prikaži razliku i traži potvrdu”. Uradio sam po promptu: planer vidi razliku i odobrava samo uz izričitu potvrdu. Zaključan dan se nikad ne odobrava.
3. **Odobren slobodan dan / godišnji i `SacuvajOdsustvo`** (10.4 i prompt, Faza 4): odobren zahtev (`EvidencijaZahteva.Status = 2`) je **već** odsustvo u planu kroz pogled `OP_vOdsustvoPlan` (izvor `ZAHTEV`, OP_065). Novi red u `OP_Odsustvo` kroz `SacuvajOdsustvo` bi bio drugi zapis istog odsustva: provera preklapanja ga odbija („Preklapa se sa odsustvom … (kadrovska evidencija)”), a i kad ne bi, isto odsustvo bi se na Osoblju videlo dvaput, i brisanje jednog ne bi vratilo smene. Odluka koju sam doneo sam (vidi Fazu 4): plan se menja istim putem repozitorijuma kao `SacuvajOdsustvo` (preračun dana generatora, ručni dani uz istu potvrdu i listu kao `OdsustvoTok`, istorija), ali bez drugog zapisa u `OP_Odsustvo`. Izvor odsustva ostaje `EvidencijaZahteva` (`Odobrio` = odobravalac). **Stefane:** potvrdi ili javi ako ipak želiš red u `OP_Odsustvo`.
4. **`url` u događaju `notifications`:** server za `kp://…` šalje `url = null` (`NotificationService.WebUrl` prihvata samo http(s) i `/…`), pa Saobracaj iz događaja ne zna ID zahteva. Klik na Windows obaveštenje `TurnusZahtev` / `OdsustvoZahtev` zato čita `dbo.Notifikacije.Putanja` po ID-ju obaveštenja (samo čitanje). Predlog za ugovor: polje sa `kp://…` u `added`.
5. **Kratak odmor:** ručna izmena turnusa danas ne proverava `TURNUS_MIN_ODMOR_H` (samo gantogram taskova). Za odobravanje zahteva proveru dodajem kao potvrdu planera; ručna izmena na formi Turnusi ostaje kakva je.
6. **Obaveštenja koja šalje server nemaju „[TEST]”** (85, 87, 89, 93, 95 – `TurnusZahtev` / `OdsustvoZahtev`): za drugi Code, ako test obaveštenja treba da se razlikuju i na serveru.
7. **Test režim i drugi zaposleni u „Mobilni obrada”:** uz `KpServer:TestSamoZaposleni` zahtevi ostalih zaposlenih idu starim putem (bez obaveštenja i bez upisa u turnus), da bi forma ostala upotrebljiva. U produkciji (bez ključa) novi put važi za sve.
8. **Napomena na formi „Mobilni obrada”:** dosadašnje dugme upisuje polje Napomena preko napomene zaposlenog (`UpdateEvidencijaZahteva`), i pri odobrenju i pri odbijanju. Zadržao sam to ponašanje; pri odbijanju u napomenu ide razlog. Ako napomena zaposlenog treba da ostane, to traži izmenu forme (ne dbo).
9. **Tekst `DijalogRazloga`** („Razlog ide u istoriju dana”) je opšti; pri odbijanju zahteva razlog ide u obaveštenje i u napomenu zahteva, ne u istoriju dana. Sitnica, nisam menjao zajednički dijalog.
