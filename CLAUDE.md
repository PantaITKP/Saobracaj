# CLAUDE.md – Saobracaj / agent CimProvera

Ovaj fajl čita svaki novi razgovor sa Claude Code-om. Dopunjava se posle svake verzije agenta (odeljak „Istorija verzija“ i „Odluke korisnika“).
Jezik: srpski, latinica. Kratko i konkretno; tabele „treba / upisano / uzrok“.

## 1. Sistem

- **Repo:** `C:\Users\Stefan\source\repos\Saobracaj`, radna grana `novi-izgled` (glavna `master`).
  - `Saobracaj.Agent.CimProvera` – exe agenta (komande, `--proveri-folder`, skripte `*.ps1`, `IZMENE.md`, `docs\ODLUKE.md`).
  - `Saobracaj.Agent.CimProvera.Jezgro` – čitanje (OCR, API, šabloni, Excel/Word/K501), pravila (`Pravila\Provere.cs`, `Motor.cs`), upis u bazu (`Baza\UpisUBazu.cs`, `UpisVoza.cs`, `PosaoIzDokumenata.cs`, `ParoviPoslova.cs`), dosije, CIT 7.
  - `Saobracaj.Agent.CimProvera.Tests` – jedinični testovi (`V3xxTests.cs` po verziji), `SqlProvera\SuvaProveraSql.cs`, `Snimak\` (snimak kalibracije).
  - `Saobracaj.Common` (deljeno sa aplikacijom: `TmpJobsUpiti.cs`, najava iz tmp), aplikacija `Saobracaj` (forma `Planiranje\Forme\frmTmpJobs*.cs`, `frmNajava`, `NajavaIzTmp.cs`).
  - SQL: `Saobracaj\Planiranje\SQL\OP_9xx_*.sql` (šema) i `Saobracaj\Planiranje\SQL\Ispravke\` (ispravke podataka).
- **Server:** KPSRV-NOVI (192.168.1.6), share `S:\Agenti\CimProvera` = `\\192.168.1.6\Cloude\Agenti\CimProvera`. Zadatak `\Saobracaj\Agent CimProvera` na svaka 2 min, **Test režim** (slanje samo na agenti@kprevoz.co.rs).
  - `logs\CimProvera-<yyyyMMdd>.log`, `Analiza\<yyyy-MM-dd>\` (INDEKS.md, SAZETAK.md, rezultati.jsonl, poslovi_agent.json, folder po mailu), `arhiva\INBOX\<UID>.eml` (samo čitanje), `backup-pre-<verzija>-<datum>`.
- **Baza:** Perftech_Beograd (compat 80 → `SET ARITHABORT ON`). Agent piše samo u šemu `planiranje`: tmpJobs, tmpTeretnica, tmpTeretnicaStavke, tmpDokument, tmpJobsIstorija, tmpJobsPolje, tmpJobsDogadjaj, tmpSinonimi, OP_Stanice. `dbo` i `Partnerji` se samo čitaju. Kolona `Izvor`: `Agent` (server), `Alat` (CimRadionica), `Provera` (laptop, briše se posle provere).
  - Jedinice u `dbo.TeretnicaStavke`: t i m (ne kg/mm). `Najava.Zadatak` = broj voza.
- **Dokumentacija korisnika:** `C:\Users\Stefan\Desktop\Claude outputs\` (PROMPT_v*.md, nacrti, IZVESTAJ_Agent_*.md dnevne analize, IZVESTAJ_Testovi_*.md, OTVORENA_PITANJA_*.md). Moji izveštaji: `C:\Users\Stefan\Desktop\Testiranje\_Provera_3.3\IZVESTAJ_v3.3.<n>.md`. Registar grešaka: `_Provera_3.3\REGISTAR_GRESAKA.md`.
- **Lokalno (laptop STEFAN-LP):** ključevi u `%LOCALAPPDATA%\Saobracaj\CimProvera\` (ApiKljuc.dpapi, Konekcija.dpapi, Syncfusion.dpapi – DPAPI, nikad u repo/chat/log), OCR keš `...\kes`, API keš `...\api_kes`.

## 2. Model posla (pravila koja važe)

- **Posao = jedan obrt kola oko stanice u Srbiji (Stanica2).** Grupa 1 = dolazak (ulazna granica Stanica1 → Stanica2), grupa 2 = odlazak (Stanica2 → izlazna granica Stanica3). Otpravna posla = otpravna grupe 1, uputna posla = uputna grupe 2. TRANZIT i DOMACI imaju samo grupu 1 (tranzit: Stanica1 → Stanica3).
- **Jedan voz = jedan posao.** Više tovarnih listova istog voza: mase se sabiraju, teretnica ima sva kola. Primerci (Original, 2–5, Duplikat), poleđine (rubrike 70–99) i kopije istog lista su jedan list. Različit r62 (broj otpravljanja) ili različite mase r25 i kola = drugi list, i u istom PDF-u.
- **Pravilo para 1.1.1 (korisnik 8.12., važi ispred svih ranijih pravila para):** dolazak i **prvi sledeći** odlazak iste Stanica2 sa ≥ 80 % istih kola = jedan posao, u svim kombinacijama prazan/pun. Dva posla samo uz **evidenciju** (dokument istih kola između dolaska i odlaska; dolazak posle odlaska = sledeći obrt). Oznaka voza, referenca, ID najave i r15 su **samo potvrda** (B12 ukinut). Bez brojeva kola ili sa više kandidata na bilo kojoj strani → samo predlog + INTERNO. Tranzit istih kola u suprotnom smeru = jedan posao (od 3.3.10 C1 agent spaja sam, u upisu i noćnoj proveri: raniji prolaz po datumu dokumenta ostaje grupa 1, kasniji postaje grupa 2 i PRIPOJEN; uzajamno jedini kandidati, ne istog dana, bez evidencije izlaska, bez zaštite, bez istih kola u trećem poslu – inače predlog + INTERNO). **Od 3.3.11 (#154, odluka 12.12. 11:12):** razmak tranzita > 60 dana (`PragoviSigurnosti.MaxRazmakTranzitaDana`, appSettings) = samo predlog + INTERNO; hronologija po `Primljeno`, pri istom mailu po datumu dokumenta; napomena „razmak N dana“ uvek.
  - **A (3.3.7):** spajanje samo kada su oba posla jedan drugom jedini kandidat; pripojen posao se **ne briše** – StanjeGrupe1/2 = PRIPOJEN, `PripojenPoslu` (OP_931); ista kola ne smeju ostati aktivna u dva posla (inače ROLLBACK spajanja + INTERNO).
- **Spajanje dolaska i odlaska (do 3.3.6, delom zamenjeno 1.1.1):** ista Stanica2 **i** bar jedan znak: kola ≥ 80 %, primalac dolaska = pošiljalac odlaska, ista ponuda / prepiska / ID najave. Suprotan znak: preklapanje kola < 20 %, oba posla već imaju obe grupe.
  - **r15 (B12 iz 2.12. UKINUT 8.12.):** r15 „Vlak br. X“ je samo potvrda, nikad sukob. Oznaka voza presuđuje samo **između spiskova** (V1: spisak voza 279 ne ide na voz 288; spisak ranijeg obrta > 4 dana se ne vezuje).
  - **Bor (55) i Bor teretna (56)** su za Stanica2 i spajanje isti čvor – upisuje se 56 (odluka 2.12., B10).
  - **Šatl – jedan posao po obrtu (2.12., B11):** dolazak praznih otvara posao (grupa 1), prvi sledeći odlazak punih istih kola je grupa 2; pun voz bez praznog dolaska u bazi = nov posao. List istog broja voza sa datumom > 4 dana od listova grupe posla = drugi obrt (nov posao).
  - Od 3.3.4: različit ID najave („ID 313“ ≠ „ID 328“) je **neutralan**; isti ID je jak znak. **Oba prolaza** (za vreme upisa i posle upisa maila) primenjuju **ista pravila** (znake i sukobe).
  - **Redosled u vremenu:** dolazak koji stiže posle odlaska istih kola je početak sledećeg obrta (novi posao, NEPOTPUN, grupa 1). Kod šatlova 100 % istih kola nije dovoljno. E/F posle broja voza = prazan/pun.
  - Posao sa NajavaID ili ručnim izmenama ostaje, drugi se pripaja njemu. Ručna UputnaID = Stanica2ID sme da postane uputna odlaska pri spajanju (3.3.1).
  - Tranzit istih kola u suprotnom smeru (Vt 0033 / Vt 0072, RO39) je po 1.1.1 **jedan posao** (odluka 30.11. „dva posla“ povučena 8.12.); parove 1866+3473 i 2450+2451 rešava noćna provera po pravilu C1 uz INTERNO (prompt 3.3.10; suva provera 12.12.: 1866 ← 3473, 2450 ← 2451).
- **CIT 7** se obrađuje posle tovarnih listova istog maila i vezuje se na posao baš tog lista (r62, pošiljalac/primalac, broj voza iz imena fajla, kola) – **nikad samo po stanici**. Bez veze čeka (`stanje\cit7_cekaju.json`). Box 10/12 → uputna (i Stanica2 kod CUV dolaska), Box 4 → primalac, Box 13/50 → Napomena. Posle CIT 7 ponovna provera para.
- **Dosije** se gradi samo po sadržaju (r62/ključ, kola, ID najave, broj voza, r8 sa cifrom). Opšti naslov („Najava voza“, „Status najave“, „Dokumentacija“, „instrukcije“, „Slike“, prazan) sam nikad ne spaja. NOVA_VERZIJA nikad ne menja Otpravnu/Uputnu/Stanicu1/Stanicu2. Dosije po kolima samo u istom smeru.
- **Prepisivanje:** kasniji dokument samo popunjava prazno; ručno menjano polje (`tmpJobsPolje.RucnoIzmenjeno`, `Izmenio` ≠ CimProvera) se ne dira; **lošiji izvor ne prepisuje bolji** (3.3.3).
- **Isti list u istom mailu:** primerci samo uz pretežno ista kola; dva skena sa istim masama natovarenih kola (neto i bruto ± 0,1 %) i istim brojem kola su jedan list (1703). Spiskovi sa različitom oznakom KP u imenu fajla (GG054 / GG056) se ne sabiraju. Drugi broj voza istog smera (288F posle 279F) nikad nije nova verzija posla.
- **Mase:** bruto = neto + tara (stroga invarijanta – ako ne važi, nijedna masa se ne upisuje, INTERNO). **CIT 23 (spisak) je merodavan** (odluka 2.12., B2/J2) – i kada je razlika prema r25 ≤ 1 %; r25 samo za proveru (veća razlika INTERNO). Dokumenti su u kg, teretnica i posao u t; tara po kolima van 8–45 t se ne upisuje (INTERNO). Prazna kola: neto 0, bruto = tara. Vozila na sopstvenim točkovima (NHM 8601–8606): neto = masa vozila, tara 0. Spiskovi različitih vozova se nikad ne sabiraju. Mase se računaju jednom po mailu, posle svih dokumenata. **Tovarne jedinice (3.3.6 Q1):** neto posla = masa robe („Masa robe (Netto TJ)“ / r25 / CIT 7 Box 25), tara = bruto − masa robe (kola + TJ); nepotpun CIT 23 nije merodavan kada r25 ima neto (E4).
- **Teretnica:** RB = 1…N automatski, **kola tačno redom glavnog spiska** (tim redom su u vozu). Jedan izvor redosleda; prioritet: tekst/Excel i teretnica stranog prevoznika → K-200/KOL-65 PDF → OCR → API → fotografija. Ostali spiskovi samo dopunjuju prazna polja po broju kola. Broj kola mora proći kontrolnu cifru UIC (sudija između izvora). Osovine 2–12. VRNP = NHM robe. Stanice stavki po delu puta KP. Kolone po zaglavlju; plombe i NHM nikad nisu masa; jedinica (kg/t) po veličini i zbiru. Tabela se „zatvara“ (redovi = poslednji RB/Ukupno/r21; zbir = Ukupno/r25 ±1 %), inače API, pa INTERNO „nepotpun“.
- **Platilac:** KP („KP 3212“, „Plaćanje u RS KP : 3212“) naveden kao platilac za deonicu kroz Srbiju = **GREŠKA** dokumenta (KP7-NIJE-PLATILAC); PlatilacID ostaje NULL za ručni unos na formi. Platilac druge deonice („fuer ŽRS Strecke ist …“) nije kandidat. „FREIGHT PAYER FOR … KP – CINKOTURK“ je u redu (platilac Cinkoturk). Nalogodavac se ne upisuje automatski. Ponuda drugog partnera nego r7 → platilac iz r7 + INTERNO (J7, konzervativno do odluke korisnika); platilac nije nađen u Partnerji → INTERNO (E5).
- **Pečat:** bez pečata (radna verzija) nalazi R16/R25/R29/X26 i KP7/KP3/KP57 (KP samo u drugoj rubrici) su upozorenja, sa pečatom greške. **R62 je uvek GREŠKA** (prazna ili nepotpuna, i na radnoj verziji i za list drugog izdavaoca – 2.12., B7); nesigurno pročitana r62 sa skena → INTERNO.
- **KP u r7, r13 i r57 (2.12., B8):** KP mora biti naveden u sve tri rubrike u bilo kom obliku (KP, Kombinovani prevoz, UIC 3212, „SRB: KP 3212“, „KP 7492/25“ iza naziva firme = broj ponude), ali nikad kao platilac kroz Srbiju. r7 bez KP → KP7 (GREŠKA; menja odluku 2.7). Pečat = plavi/ljubičasti otisak u okviru r58a ili tekst pečata koji je API pročitao. Otisak van okvira r58a se ne traži (žig stanice r61 / carinski žig = lažna overa, 3.3.4).
- **Sken (3.3.4):** svaka skenirana strana lista ide na API; kod neslaganja važi API (citat + provera). GREŠKA pošiljaocu sa rubrike skena samo kada je rubrika pročitana preko API-ja ili ≥ 0,90 – inače INTERNO.
  - **Prioritetne rubrike (2.12., B4):** r1, r4, r7, r10, r13, r16, r18, r21, r23, r24, r57, r62 (+ r58a pečat) – na skenu važi API ≥ 0,70; r13/r57/r58a nisu „tuđa rubrika“ jedna drugoj.
  - **Primerci (2.12., B1):** ceo se čita samo prvi primerak; strana koja je sigurno primerak (isti broj otpravljanja i mase, ili ista r8 i mase r25) ne ide na API; nesigurne rubrike (< 0,80) se uzimaju sa sledećeg primerka.
  - **Granice (2.12., B5):** Stanica1/Stanica3 iz r13 i r57; r50 samo kada one ne daju granicu; razlika → INTERNO.
- **K501 / domaći list:** DOMACI, samo grupa 1; u r27 je obavezan platilac za KP (K27); K-pravila umesto pravila CIM-a.
- **Samo CIT 23 sa kolima 31** (odluka 1.12.): CIM nije potreban; agent nalazi posao kojim su kola ušla i dopunjuje drugi smer. Teretnica bez posla uvek ide uz INTERNO. **Važi samo za prazna kola** (3.3.5, voz 280): natovaren CIT 23 bez CIM-a – teretnica bez posla (ili grupa 2 posla otvorenog praznim dolaskom istih kola); CIM istog voza je kasnije pripaja svom poslu.
- **ZAHTEV ZA OM BROJ** (RID zahtev infrastrukturi) i spisak bez tare nisu nova verzija teretnice – samo dopunjuju prazna polja; prazna vrednost nikad ne briše taru (3.3.5, C3).
- **RID** (odluka 1.12., 1.1.6 od 8.12.): r23 „RID da“ + UN broj iz r21 → **RIDBroj „Kemler/UN“** (85/2031; bez Kemlera samo UN), klasa i PG u napomeni; **agent nikad ne piše OMBroj** (unosi samo korisnik); prazni neočišćeni tankovi su RID. Broj odobrenja vanredne pošiljke nije RID. r23 bez UN broja i bez RID robe je samo info.
- **Mase (1.1.2, 8.12.):** razlika CIT 23 / r25 > 0,5 % → INTERNO sa obe vrednosti (upisuje se CIT 23). **R62 (1.1.3):** država mora odgovarati šifri preduzeća (`Pravila\RicsKodovi.cs`). **ETA (1.1.7):** ETA1/ETA2 po pravcu, srpsko vreme (OP_931). **Granica prema Crnoj Gori:** Vrbnica gr. 802 (277 Prijepolje teretna nije prelaz, 7.12.).
- **Pragovi sigurnosti (3.3.11, odluka 12.12. 12:28 – #155–#157):** partner od 0,80 samo uz proveru razlikovnih reči (pravne forme i opšte reči se ne broje; c/o → prazno + INTERNO; ispod 0,85 uvek INTERNO), stanica od 0,80 uz reči i istu državu (opšti prag 0,88), r25 sa API-ja od 0,60 uz tačnu invarijantu. Vrednosti i liste reči su u appSettings (`PragoviSigurnosti`).
- **Prazna kola (3.3.11 #151):** samo uz NHM 9921/9922 (ili CUV/„prazna“ u r21 bez robe i neta); nesigurna vrsta lista → samo INTERNO. **#152:** broj kola i mase grupe prema zbiru svih listova istog voza.
- **Loše ranije mase (3.3.11 K5b):** kada je nova masa odbijena, a stara krši bruto = neto + tara, polje se prazni (ručno menjano ostaje) uz INTERNO.
- **Nedeljni plan (3.3.11 A5/A8, #125):** plan šatla Novi Sad – Herne otvara poslove NAJAVLJENO po vozu (oznaka „SAD-HER 89“ normalizovana) samo uz `PosaoIzPlana=true` u config-u servera – **podrazumevano isključeno**; A8 (98 mailova, 9 planova) = 0 duplikata; uključuje korisnik.
- **Prilozi po pravcu (3.3.11 D7, #135):** spojen posao (dokumenti obe grupe) – `<ID>\pravac1` / `<ID>\pravac2`; postojeće priloge premešta korisnik komandom `--pravci-priloga-suvo`, pa `--pravci-priloga` (Pokreni-KaoServis.ps1).
- **CIT 7 koji čeka 30 dana (3.3.11 #34):** uklanja se iz čekajućih uz INTERNO (ranije tiho).
- **Isti list u dva šablona (3.3.7 K14):** isti CUV u PDF-u pročitan po K-505 i po CIT (ista r57, r62 jednog je početak r62 drugog) = jedan list; važi čitanje sa više sidara.
- **Referenca:** r8 ima prednost; inače deo za KP iz r7 („KP 42/26“). „po ponudbi KP št. RC 10/2026“ → BrojPonude. OCR smeće nikad nije referenca.
- **Događaji:** ETA/ETD samo sa satom; zona samo kada je izričita, inače Europe/Belgrade; pitanje/molba nije događaj.
- **Stari primeri** (2025, mart 2026) su namerni – datum dokumenta nikad nije razlog za odbijanje ili nespajanje.
- **Ograničenje po mailu:** 20 min (od 3.3.4), proverava se i usred priloga; posle prekida INTERNO „obrada prekinuta – ručna provera“, mail se ne gubi.

## 3. Bezbednosne granice 1–9 (uvek, bez izuzetka – nisu pitanje dozvole)

1. **Test režim:** slanje mailova samo na agenti@kprevoz.co.rs. Prelazak na slanje pošiljaocima je odluka korisnika. Ponovna obrada iz arhive je bez slanja (`Izvor = 'Provera'`, redovi se brišu posle provere).
2. **Iz sandučeta se ništa ne briše.** Arhiva je samo za čitanje.
3. **Tajne samo DPAPI** – nikad u kodu, logu, repou, paketu ili chatu. Korisnik nikad ne lepi kodove za prijavu u chat.
4. **Baza:** upis samo u šemu `planiranje`; `dbo` i `Partnerji` samo čitanje. Pre izmene podataka rezervna kopija `planiranje.bkp_<verzija>_<tabela>`; svaka skripta u transakciji (pre → izmena → posle → provera → COMMIT, inače ROLLBACK). Brisanje iz tmp samo DELETE.
5. **Poslovi sa `NajavaID1`/`NajavaID2` i ručno menjana polja se ne diraju** – samo se navedu u izveštaju.
6. **Postavljanje** samo skriptom `Saobracaj.Agent.CimProvera\Azuriraj-Agenta.ps1` (`-Build … -Suvo`, pa pravo), **van 07:05–07:15 i 15:05–15:15**; skripta pravi `backup-pre-*`; posle postavljanja prati 2–3 prolaza u logu, a ako agent ne radi – `-Vrati <backup>` i zapiši zašto.
7. Bez izmena bezbednosnih podešavanja Windows-a i prava; agent ne radi pod `sa`.
8. **Agent ništa ne prebacuje u najavu** – nikad `dbo.Najava`/`NajavaLog`/`InsertNajava`. Dugme „Prebaci u najavu“ (frmTmpJobs) pokreće samo korisnik ručno; Claude ga ne pokreće i ne testira na pravim podacima.
9. **Stari primeri su namerni.**

Dodatno: filter dozvola alata se nikad ne zaobilazi drugim putem (C#, PowerShell, drugi alat) – tada se skripta ostavlja korisniku i u izveštaju se navodi koje pravilo treba promeniti.

## 4. Način rada

### Tok jedne verzije (3.3.n)
1. Pročitaj `PROMPT_v3.3.<n>.md` (Claude outputs), prethodni izveštaj, nacrt i ovaj fajl. Napiši kratko šta si razumeo i nastavi bez čekanja (ako prompt daje punu kontrolu).
2. Kod + jedinični testovi (`V3xxTests.cs`) za svaku tačku; svaka nova greška dobija red u registru i test.
3. Verzija u oba csproj-a (`Saobracaj.Agent.CimProvera`, `.Jezgro`); `IZMENE.md` i `docs\ODLUKE.md` (odeljak 17.x).
4. Build (Debug x86, net462) → `Proveri-Testove.ps1` (svi, 0 palo) → `Proveri-ZlatniSkup.ps1 -Build <bin>` (sve provere prolaze).
5. Commit → **build posle commita** (oznaka `3.3.n+<commit>`) → ponovi testove i zlatni skup na tom build-u (Azuriraj-Agenta.ps1 odbija build noviji od dokaza testova) → tag `cimprovera-3.3.n` → push (grana i tag).
6. `Azuriraj-Agenta.ps1 -Build <bin> -Suvo`, pa pravo (van zabranjenih termina; ako agent obrađuje veliki mail, skripta čeka do 10 min – ponovi). Prati 3 prolaza („Program 3.3.n“, režim Test, bez ERROR).
7. SQL ispravke (ako su potrebne) – posle postavljanja, redosledom ispod.
8. Izveštaj `IZVESTAJ_v3.3.<n>.md`; dopuni ovaj CLAUDE.md; poruka „GOTOVO – 3.3.n postavljena“ ili „NIJE ZAVRŠENO – …“.

### Testovi
- **Jedinični:** `powershell -ExecutionPolicy Bypass -File Saobracaj.Agent.CimProvera\Proveri-Testove.ps1` (vstest x86) → `Saobracaj.Agent.CimProvera\TestResults\jedinicni_poslednji.json`. 10 testova se preskače (nema sačuvanih podataka) – to je normalno.
- **Snimak kalibracije** (`Tests\Snimak`, sačuvani mailovi): namerne promene se ažuriraju sa `CIMPROVERA_SNIMAK_AZURIRAJ=1` i objašnjavaju u izveštaju.
- **Zlatni skup:** `C:\Users\Stefan\Desktop\Testiranje\_ZlatniSkup\` (`ulaz\UID_<n>.eml`, `ocekivano.json`, `rucno.json`); pokretanje `Proveri-ZlatniSkup.ps1 -Build "<repo>\Saobracaj.Agent.CimProvera\bin\x86\Debug\net462"` → `TestResults\zlatni_skup_poslednji.json`. Stara očekivanja se čuvaju kao `ocekivano_<verzija>.json`. Svaka provera mora da prođe; nova greška = nova stavka.
- **Registar grešaka** (`_Provera_3.3\REGISTAR_GRESAKA.md`): svaka greška ima oznaku R-nnn, datum/UID/posao, opis, pravilo, verziju ispravke, **automatski test** (jedinični ili zlatni skup) i status. Greška bez testa = verzija nije završena.
- **Ponovna obrada (Provera režim):** `Saobracaj.Agent.CimProvera.exe --proveri-folder <folder sa UID_n.eml> --izlaz <folder> --api [--api-limit N] [--radnika 2] [--izvor Alat] [--zadrzi]`. Upisuje `Izvor = 'Provera'` (ili `'Alat'` uz `--izvor Alat`, od 3.3.4) i briše te redove na početku i na kraju (`--zadrzi` ih ostavlja za SQL generator) – **dve provere sa istim Izvor ne smeju da rade istovremeno**; zlatni skup uz arhivu: `Proveri-ZlatniSkup.ps1 -Izvor Alat`. API u proveri ima svoj brojač (ne troši limit servera od 300 strana/dan); keš odgovora `%LOCALAPPDATA%\...\api_kes`.
- **Suva provera SQL-a:** `Tests\SqlProvera\SuvaProveraSql.cs` – stanje „pre“ iz `bkp_*` (SELECT) u `stanje_<verzija>.json`, izvršavanje naredbi skripte nad modelom, svi uslovi provere. Pravilo spajanja u SQL-u = `UpisUBazu.PlanSpajanja`.

### SQL redosled (ispravke podataka)
1. Suva provera (SuvaProveraSql) – mora da prođe.
2. Rezervna kopija pogođenih redova `planiranje.bkp_<ver>_<tabela>` (skripta je pravi pre transakcije).
3. Proba `@Potvrdi = 0` (ROLLBACK) – proveri izlaz („PROBA – ROLLBACK (provera prošla)“).
4. COMMIT `@Potvrdi = 1` samo ako je proba prošla; nikad COMMIT skripte koja je pala.
5. SELECT provera posle COMMIT-a; u izveštaj: broj redova po tabeli, nazivi rezervnih kopija, pre → posle po poslu.
- Ko pokreće: podrazumevano **korisnik** (u SSMS-u). Claude ih pokreće sam samo kada prompt verzije/korisnik to izričito dozvoli (3.3.2, 3.3.4). Konekcija: Windows nalog, ne `sa`.

### Postavljanje
- `powershell -ExecutionPolicy Bypass -File Saobracaj.Agent.CimProvera\Azuriraj-Agenta.ps1 -Build "<repo>\Saobracaj.Agent.CimProvera\bin\x86\Debug\net462" -Suvo`, pa bez `-Suvo`. Ne radi 07:05–07:15 i 15:05–15:15 (arhiviranje). Vraćanje: `-Vrati "\\192.168.1.6\Cloude\Agenti\CimProvera\backup-pre-<ver>-<datum>"`.
- Aplikaciju Saobracaj korisnicima ne postavlja Claude – u izveštaju navedi fajlove (`Saobracaj.exe`, `Saobracaj.Common.dll`).

### Pravila saradnje
- Commit/push samo kada prompt verzije ili korisnik to dozvoli (verzije 3.3.x to dozvoljavaju).
- Pre ponovne obrade koja nije deo zadatka – obrazloži; u zadacima sa punom kontrolom pokreći sam.
- Kada nešto nije jasno: izaberi rešenje najbliže pravilima, zapiši ga u izveštaj („Odluke koje sam doneo sam“) i nastavi.
- PowerShell skripte u repou su bez slova sa kvačicama (PS 5.1 čita .ps1 bez BOM-a kao ANSI).

## 5. Odluke korisnika (hronološki, najvažnije)

- **30.11.:** agent ništa ne prebacuje u najavu; stari primeri su namerni; RB teretnice automatski 1…N, a kola redom sa dokumenta; tranzitni parovi istih kola ostaju dva posla; ručna uputna = Stanica2 sme da postane uputna odlaska (2296).
- **1.12.:**
  - KP kao platilac kroz Srbiju = GREŠKA, platilac prazan i ručno se bira na formi;
  - referenca „KP 42/26“ za 2546 je dobra; Nova Alumina Zvornik = Partnerji 1669;
  - ograničenje po mailu 20 min;
  - 279E (povratak praznih posle odlaska 279F) je **početak novog posla**, ne deo 2157;
  - 2603 i 2604 imaju istih 10 kola – jedan posao; različit ID najave je neutralan;
  - samo CIT 23 sa kolima 31 – CIM nije potreban, dopuna drugog smera posla kojim su kola ušla; teretnica bez posla uvek uz INTERNO;
  - RID mora da se upiše.
- **2.12. (sastanak prijema i otpreme, PROMPT_v3.3.5 deo B):** primerci se čitaju jednom (r18/r21 na svakom); CIT 23 merodavan za kola i mase; bitni dokumenti (tovarni list, CIT 23, carinski, faktura, tranzitni), ostale strane samo razvrstati; prioritetne rubrike r1, r4, r7, r10, r13, r16, r18, r21, r23, r24, r57, r62; granice iz r13/r57; dokumenti u kg → teretnica u t; R62 uvek GREŠKA; greške zbog kojih se list vraća (stanice, pošiljalac, prevoznik, KP kao platilac; KP u r7, r13, r57); radna i konačna verzija – agent ne čeka konačnu; Bor 55 = Bor teretna 56; šatl – jedan posao po obrtu; r15 – broj voza presuđuje; najave se zanemaruju; INTERNO u Live → priprema@kprevoz.co.rs (adresa čeka potvrdu). Posle 3.3.5 – **zamrzavanje koda** (samo ozbiljne greške).

## 6. Istorija verzija (dopunjava se posle svake)

| Verzija | Commit / tag | Na serveru | Glavno |
|---|---|---|---|
| 3.3.0 | `715e7c5` / cimprovera-3.3.0 | 30.11. 19:06 | dosije po sadržaju, CIT 7 posle lista i čekajući, parovi, poljski spisak, K501 |
| 3.3.1 | `cfe35bb` / cimprovera-3.3.1 | 30.11. 21:08 | ručna uputna i spajanje, suva provera SQL-a, overeni sken i kopija, pošiljalac/primalac na formi |
| 3.3.2 | `9141823` / cimprovera-3.3.2 | 1.12. 01:19 | teretnica (redosled, RB, kontrolna cifra), više listova u PDF-u, K-200/KOL-65, tranzit; SQL 3.3.2 COMMIT |
| 3.3.3 | `d8f3cd3` / cimprovera-3.3.3 | 1.12. 12:33 | lošiji spisak ne prepisuje bolji, CIT 23 sa skena, stanice i platilac KP, pečat po boji |
| 3.3.5 | `bc3714d` / cimprovera-3.3.5 | 2.12. 22:52 (bez -PreskociTestove) | odluke 2.12. (primerci, CIT 23 merodavan, prioritetne rubrike, R62 uvek GREŠKA, KP u r7/r13/r57, Bor 55=56, šatl po obrtu, r15 broj voza), voz 280 / 26G742 / ZAHTEV ZA OM, upis 1937 (CHECK) i deadlock, kategorija testova Otvoreno; SQL 1730/3211, 1731/3079, 1797 COMMIT; 2296 samo proba |
| 3.3.6 | `fb53d17` / cimprovera-3.3.6 (master `0d48a03`) | 7.12. 03:33 | pad nativnog OCR-a ne obara proces (1973), LAA + oslobađanje slika (2250), bezbedni režim priloga; dupli poslovi (voz 284, Surčin, Futog), broj kola 2105, platilac po deonici, nesiguran dokaz samo INTERNO, tovarne jedinice neto = masa robe, RID prepoznavač, M (posle najave), O (NapomenaKorisnika); SQL F1/F2 (2296, 1851) i F3/F4/F5/F7/F8 COMMIT; N, x64, F6/F9/F10 → 3.3.7 |
| 3.3.7 | `0cd33c8` / cimprovera-3.3.7 (master `1b95d54`) | 9.12. 02:30 | A (pripojen posao ostaje, uzajamni kandidati), pravilo para 1.1.1 (i tranzit – predlog), mase 0,5 %, RID bez OM (Kemler/UN), r62 država = preduzeće, ETA1/ETA2 (OP_931), K14 (jedan CUV u dva šablona), V1–V5, K2–K30; SQL F6/F9/F11–F15/F17/F19–F23/F25–F28 i sinonimi K15 COMMIT; azuriranje.log pri svakom postavljanju; N, K25, spajanje tranzita → 3.3.8 |
| 3.3.7.1 | `eb5eb23` / cimprovera-3.3.7.1 | nije posebno postavljena (ušla u 3.3.8) | A: noćna provera = upis pri obradi (hronologija, evidencija iz teretnica, šatl samo predlog), Q1 pri izmeni, `--nocna-provera-suvo` |
| 3.3.8 | `b81da86` / cimprovera-3.3.8; `c147a69` / cimprovera-3.3.8-r364 (master `e5d6433`) | 10.12. 00:01, R-L364 u 03:40 | B1 početna teretnica iz r18/r21, B2 partner po najbližem nazivu (0,70–0,85 uz iste reči + INTERNO), W1 instrukcija za CIM nije list, C1 spisak kao drugi deo voza, C3/C4/W9 predaja i događaji, W2/W5/W6/W7, E4 prekinuta obrada → INTERNO odmah, E5 r25 drugog reda veličine, R-L363 (ref-ključ koji nije broj voza je slaba veza); R-L364 (ime „Instrukcie“ ne čini uputstvo od obrasca CUV); SQL F3/F5/F6/F8, F11 (2546 → voz 07 = 4314), F1/F2 COMMIT; N, E2, E3, E6, E7 → 3.3.9 |
| 3.3.9 | `90426c0` + `f8e3653` / cimprovera-3.3.9 (master `b04ae7f`) | 11.12. 12:39 | A posao iz najave (NAJAVLJENO, izmena, otkaz; V13 instrukcija za utovar), #139 jaka veza samo pun r62 (V1/V15/V6, voz 291), #144 teretnica poslu čiji list nosi kola, V7 kopije CUV = jedan list, #136/V5 jedna teretnica grupe (GG058+059), B2 grupa po znacima, B4, V2 Dokument, V3 RID, V14 tara u tonama; R-L377–R-L382 iz zlatnog skupa; čitač L47; SQL F6/F7/F8/F10/F13 COMMIT; V4, V8–V12, F1–F3/F9/F11/F12, APP → 3.3.10 |
| 3.3.10 | `c7830b1` + `8a75e98` + `dbded24` / cimprovera-3.3.10 (master `90a12a1`) | 12.12. 02:13 | C1 tranzit po 1.1.1 automatski (upis i noćna, uz proveru kola u trećem poslu), S2 stanice premeštene teretnice (#148), S3 najava ↔ posao bez kola (#149), S4 probni izvor (#150), E1–E6/B6 događaji (#145–#147: strana stanica nije ETA, priloženi mail, tuđi voz, predložena predaja, pozicija, ETA bez sata), S5 Defender, S6 .odt (L48), S7 T1/MRN, C3, C4 KP7-INFO samo INTERNO, V12, B5; /code-review lokalno (nema gh) – 7 ispravki; SQL F14/F15/F17 COMMIT; A5, A8, D1–D7, V4, V8–V11, B3 → 3.3.11 |
| 3.3.11 | `b2dc424` … `79c1e61` / cimprovera-3.3.11 | 12.12. 17:41 (1.), 2. posle merge-a | K1 razmak tranzita 60 dana (#154) + F19 2450/2451 razdvojeni, X1 prazna kola samo NHM 9922 (#151/#152, 4812 F20), pragovi T1–T4 (#155–#157, F21 4934 Bar), A5 nedeljni plan iza prekidača (A8: 0 duplikata), X2 Bulmarket, X3/X4/X6 događaji (deo dana bez sata), V4 FS distinta, V10 PRAHOVO (R-L414/R-L415), V12, #138 RID poslednjeg tereta, B3, D1–D3, D5 (K5b/K5c, r29 vraćen na T11), D7 pravac1/pravac2, R2 16 pravila sa testom, APP (NAJAVLJENO, pripojen, ETD sakriven); SQL F1–F3, F9, F10b, F12, F19–F21 COMMIT |
| 3.3.12 | `4bd798f` … `790ca39` / cimprovera-3.3.12 | 14.12. 03:22 | Y1 nova verzija lista sa OCR referencom (O/0, I/1, S/5 – R-L427), Y3 razlog predloga tranzita po razmaku (#154), K5e broj voza već vezan za posao (R-L432/R-L434), R-L433 pravilo reči ne bira drugu stanicu kada je tekst tačan naziv stanice van filtera (nalaz arhive na suvo), R-L437 testovi sa fiksnim datumom; SQL Y2/Y2b COMMIT (3702); NASTAVAK 3.3.11: arhiva na suvo 622 maila 3.3.11 = 3.3.10; R-L436 (referenca nove verzije), K6.2 (O7), O1–O10 → 3.3.13 |
| 3.3.13 | `c1c08ad` + `9dc1414` + `ebf602b` / cimprovera-3.3.13 | 15.12. 03:42 | A/Z1 2546 (spisak tranzita samo grupa 1 dok grupa 2 ne postoji, invarijanta ista kola dvaput / prazna preko natovarene, D4 log), B1 Excel list bez natpisa + spisak > list, B2 plombe nisu kola + rezervni izvor stanice, B3 kopije bez kola, B4 nacrt bez sadržaja nije drugi obrt, B5 CIM po grupi kola, C1 nacrt → konačni (O1), C2 RICS 2021 (`pravila\rics_2021.csv`), C3 45 dana + OdbijeniParovi, C4 @kprevoz bez događaja, C6 PRAZNO_KANDIDAT (OP_925 korisnik), C7 RIV D248, C12 predlog posla, D3 phishing po zaglavlju, D5 OCR varijanta, D6 sirova r8, D7, D8 lokomotiva i „ / “, APP1–APP3 (forma), code-review R-L450–R-L458; SQL A, B1, B2, B4, B5, C1, D2 COMMIT; D1 samo deo A (507) |
| 3.3.14 | `b20238b` + `d032616` + `e3dcb56` / cimprovera-3.3.14; `5d94e98` / cimprovera-3.3.14-r2 | 16.12. 03:05, r2 u 04:00 | A1 Word ugovor nije CIM (L57), A2 KP prvi prevoznik = KP list (r16 u Srbiji), A3 vozila kao roba u teretnici, A4 red veličine mase, A5 ista kola u više poslova → oznaka voza grupe, A6 dužina/zbir iz aktivnih stavki, B1 „X (u.m. Y)“ = X, B2 poslednji dokument (datum dolaska), C1 kola svih listova grupe, C3 Dokument ≠ NHM (L58), C6 test sa bazom, D1 strana stanica na putu = prolaz (odredište ostaje ETA, R-L491), D3/D4/D5/D6/D7/D8/D10, E K-200/KOL-65 na frmTmpTeretnica; SQL A, B1, B2, D9 COMMIT; drugi pregled koda R-L493–R-L496 (r2); R-L492 (Euro Gas spisak 24 kola) otvoreno; O1–O10 otvoreno |
| 3.3.14.1 | `c328c90` + `cbe8ee6` / cimprovera-3.3.14.1, -r2 | 16.12. 09:42 i 09:50 (-PreskociTestove po odluci korisnika) | HITNO za prezentaciju: utovarno mesto po pravcu – „X (u.m. Y)“ = stanica X + UtovarnoMesto1/2 (OP_932, ID ili tekst), forma tmpJobs (polja + kolone), X mora biti stanica posla; SQL B5 (1729, 1730, 1852, 2295, 3211, 6309) i R-L497 (DokumentID 6193) COMMIT |
| 3.4.0 | `cf3c252`…`e622d0c` (P) / rad-340-int `175af42` / cimprovera-3.4.0 | P: 16.12. 20:50; 3.4.0 (175af42): 17.12. 01:06 | P1 teretnica ranijeg obrta ostaje (6705/4934), P2 carinski obrazac nije spisak + prateći dokumenti u posao (6712), P3 CIT 7 po vozu iz imena fajla (3471/4835), P3a 6713 = 6315, P4 forma po pravcima; F0.6 privremena greška + `--cekaj-server`, F0.1 `--merenje` (M1–M11, MERENJE_osnova), A1 vraćen A2 3.3.14, A2/A4 SQL, A3 raniji obrt ne blokira par, A5–A16, F0.3 segmenti S1–S9, F0.4 registar po klasama, code-review 9 nalaza; SQL P i A COMMIT; OP_933 predlog |
| 3.3.4 | `898458f` / cimprovera-3.3.4 | 1.12. 23:47 | registar grešaka (RegistarRani/KasniTests), OceniPar u oba prolaza, ID najave neutralan, 279E posle 279F = nov posao, TabelaKola, API prvo na skenu (bez vrednosti druge rubrike), E3, RID, BrojPonude, samo CIT 23, 20 min; arhiva 927 mailova upoređena |

## 7. Poznate zamke
- **API prvo na skenu (3.3.4):** API ponekad pročita drugo polje obrasca (r7 = sadržaj r9, r4 = r7, r8 = adresa) – zato `LokalniCitac.TudjaRubrika` i provere u `CitanjeApi.Proveri`. Svaku promenu pravila API-ja proveri ponovnom obradom arhive (lažne GREŠKE KP7-PLATILAC).
- **Testovi koji zavise od API-ja** koriste `ApiSamoKes` (samo `%LOCALAPPDATA%\Saobracaj\CimProvera\api_kes`, bez slanja); bez zapisa – Inconclusive.
- **Snimci (Kalibracija/Primeri)** zavise od Syncfusion ključa (Word prilozi) – test ga učitava sam; bez toga rezultat zavisi od redosleda testova.
- **Python/heredoc pri izmeni C# koda** pretvara backslash-b, backslash-n i backslash-t u kontrolne znake – posle svake skripte proveri da u fajlu nema kontrolnih znakova (`grep -cP` sa klasom x00-x08, x0b, x0c, x0e-x1f); u 3.3.4 je jedan regex granice bio pokvaren. Za izmene koristi Edit ili skriptu iz fajla (raw string).
- **Promena logike čitanja** traži novu `LokalniCitac.VerzijaCitaca` (keš rezultata), inače provera na laptopu koristi stare rezultate.
- **Pun skup testova** traje ~30 min (sa paralelnom ponovnom obradom i duže); dok traje, ne build-ovati (DLL testova je zaključan).

- Log servera piše tek na kraju priloga – veliki sken (26 strana) može 10+ min da izgleda kao da agent stoji; gledaj vreme poslednjeg reda i UID u obradi.
- `Azuriraj-Agenta.ps1` čeka da tekući prolaz završi najviše 10 min, inače vraća zadatak bez kopiranja – ponovi kasnije.
- Brzina OCR-a na laptopu varira (isti mail 445 s ili 701 s); meri sa praznim i toplim kešom.
- `poslovi_agent.json` se osvežava sa zakašnjenjem; za najnovije stanje gledaj ANALIZA.md maila i log.
- **Nalog servera (svc) ne vidi definicije CHECK ograničenja** (`sys.check_constraints.definition` = NULL) – kod nikad ne sme da zaključi „sve je dozvoljeno“ (UID 1937, 3.3.5); liste tipova događaja / razloga istorije su u kodu (`TipoviOp926`, `RazloziOp925`) – nova vrednost u šemi traži i izmenu koda.
- **Laptop je u WORKGROUP-u:** Windows prijava na SQL Server nije moguća („untrusted domain“); `Konekcija.dpapi` na laptopu (i SSMS) radi pod `sa`. SQL ispravke 3.3.5 su izvršene preko nje (uz izričitu dozvolu u promptu) – vidi IZVESTAJ_v3.3.5 „Odluke“.
- **Bash alat i heredoc:** dvostruka kosa crta se sažima, a kontrolni znaci (backslash-b/n/t) se tumače – izmene C# koda praviti Python skriptom upisanom preko Write (raw stringovi), uz proveru kontrolnih znakova.
- **UID u ponovnoj obradi je redni broj** (`tmpDokument.UID` = 1, 2, … za Izvor Alat/Provera), ne UID sandučeta – SQL koji prepisuje iz ponovne obrade preslikava dokumente po imenu fajla i poslu (3.3.6, F4).
- **`--proveri-folder` piše samo Alat ili Provera**; `ponovna-obrada` piše Izvor Agent sa praznim dosijeom (rizik duplikata) – ispravke postojećih poslova raditi SQL-om iz rezultata ponovne obrade (Alat, `--zadrzi`).
- **origin/master se pomera i bez nas** (drugi commitovi) – merge `novi-izgled` u master raditi u privremenom `git worktree`, bez --force.
- **„Prebaci u najavu“ sa teretnicom (8.12., aplikacija, ne agent):** `Saobracaj.Common\NajavaIzTmpTeretnica*.cs` – aktivna tmp teretnica grupe → dbo.Teretnica/TeretnicaStavke procedurama forme (InsertTeretnica/InsertTeretnicaStavka) u istoj transakciji kao najava; veza `planiranje.tmpTeretnica.TeretnicaID` + `TeretnicaOtisak` (OP_930, pokreće korisnik); izveštaj `_Provera_3.3\IZVESTAJ_PrebaciUNajavu_teretnica.md` (otvorena pitanja 2–8: VRNP 6 cifara, Dokument, Prijemna kopija …). **Dopuna 1:** sve dbo stanice dugmeta biraju se iz `dbo.Stanice` (`Saobracaj.Common\NajavaIzTmpStanice.cs`): šifra sa dokumenta = Kod → naziv (gr./teretna/ranžirna = nije sigurno) → praksa (650 ručnih teretnica/najava) → prazno, bira korisnik u potvrdi (prazna stanica blokira grupu); OP_Stanice samo za naziv iz posla.
- **`azuriranje.log` (3.3.7):** do 3.3.6 red se upisivao samo uz `-PreskociTestove`; od 3.3.7 svako pravo postavljanje i vraćanje upisuje red.
- **Naknadno vezivanje spiska (`PoveziNepovezane`)** koristi „≥ 0,6 × manjeg skupa“ – posao jednih kola bi uzeo spisak od 27; od 3.3.7 zaštita `SpisakNijePosla` (spisak ≥ 3× veći, većina kola nije u poslu).
- **R24 / spisak bez NHM (3.3.6):** samo Excel/Word spisak je „pouzdano pročitan“; PDF/OCR spisak bez NHM = nepročitana kolona robe (INTERNO).
- **Ključ `ref:<r8>|otpravna|uputna` (3.3.8, R-L363):** referenca je često broj ugovora (KP 42/26) zajednički za sve vozove relacije – takva veza je slaba (prolazi proveru drugog obrta i drugih stanica); referenca koja je broj voza (284F) ostaje jaka.
- **SQL iz PowerShell-a (SqlClient):** `SET ARITHABORT ON` u istoj seriji sa UPDATE-om ne pomaže (serija se prevodi pre izvršavanja; indeksi na izračunatim kolonama) – SET izvršiti posebnom naredbom na istoj vezi pre skripte (3.3.8). Linije `GO` ukloniti pre slanja.
- **F ispravke iz ponovne obrade (3.3.8 F1/F2):** `--proveri-folder --zadrzi` (Izvor Provera), pa SQL kopira teretnicu posla Provera iste relacije na pravi posao i preslikava dokumente po imenu fajla – pre sledeće provere sa istim Izvor (ona briše Provera redove na početku).
- **Keš priloga ima `VerzijaCitaca` u ključu (3.3.9):** rezultat CELOG priloga („CIT 23.pdf: iz keša“) – i `TabelaKola` radi pre keša; svaka promena čitanja traži novu verziju (L46/L47), inače zlatni skup i ponovna obrada koriste stare rezultate.
- **Regresija – poređenje sa prethodnom verzijom:** `git worktree add ..\Saobracaj_wt<ver> <tag>`, build, isti mailovi `--proveri-folder --izvor Alat --zadrzi`, pa SELECT tmpTeretnica/Stavke/Istorija (3.3.9: VRNP 9922 ↔ 7019 našao uzrok R-L382 za 10 min).
- **Zlatni skup „trazi“** samo po OtpravnaID/UputnaID postaje dvoznačan („2 posla“) kad se doda nov mail iste relacije – koristiti KljucPosiljke.
- **Ceo skup testova i zlatni skup mogu paralelno** kada zlatni radi sa `-Izvor Alat` (testovi koriste Provera); `pgrep` ne postoji u Git Bash-u – proces proveravati preko PowerShell `Get-Process`.
- **Exe agenta bez poznate komande = običan prolaz agenta** (AgentRad): nikad ga ne pokretati „da se vidi verzija“ (`--verzija` nije komanda – 12.12. 01:40 na laptopu prekinut samo zato što nema lozinke sandučeta). Verziju čitati iz `(Get-Item exe).VersionInfo.ProductVersion`.
- **Nema `gh` na laptopu:** PR se ne može otvoriti iz alata; `/code-review` raditi lokalno nad commitom, a PR (compare link) ostaviti korisniku. Token iz git-a se ne izvlači.
- **Kolega push-uje na `novi-izgled` i `master`** (pantelija.petrov, 12.12. 01:31 merge c7830b1 u master) – pre push-a uvek `git fetch`; integracija u odvojenom worktree-u (`--detach <commit>`, merge origin/novi-izgled, push HEAD:novi-izgled HEAD:master), da se ne diraju necommitovane izmene korisnika.
- **Build aplikacije u worktree-u:** treba junction `packages` (New-Item -ItemType Junction) i kopija `Saobracaj\SqlServerTypes\x86|x64` (nisu u git-u). Junction pre brisanja worktree-a ukloniti sa `(Get-Item …\packages).Delete()` – `rm -rf` bi obrisao glavni `packages`.
- **Testovi sa fiksnim datumom (3.3.12, R-L437):** Ponavljanja/Dosije brišu zapise starije od 30 dana od DateTime.Now – test sa fiksnim datumom „ističe“ (V284 T6/T8 pali 14.12.); u novim testovima koristiti relativno vreme.
- **Arhiva na suvo traje** ~4–6 mailova/min po procesu (2479 mailova = 7–10 h); za noćni rad upoređivati zajednički deo, a Provera/Alat su tada zauzeti (testovi i zlatni skup ne mogu paralelno). Probne redove briše `--proveri-folder` istog izvora bez `--zadrzi` (i nad praznim folderom).
- **Ponovna obrada (--proveri-folder)** piše i `_Analiza\<verzija>\INDEKS.md` i `SAZETAK.md` (kao server) – tu se proveravaju „Nisu obrađeni“ i redovi INDEKS-a. Redovi upisa nose vreme obrade, ne vreme maila – pravila „istog obrta“ koriste `tmpDokument.Primljeno`.
- **Zlatni skup sa najavama (3.3.11):** posao iz najave iste relacije (Bulmarket Povelyanovo → Šabac) čini „trazi“ po Otpravna/Uputna dvoznačnim – nove stavke uvek po `KljucPosiljke`; nova vrsta stavke `dogadjaj` (polja događaja, `uz_dokument`, `nema`).
- **Dijagnostika OCR teksta (3.3.11):** `CIMPROVERA_DBG=1` piše tekst svake strane u `%TEMP%\cimdbg_tekst_<fajl>_<strana>.txt` (samo laptop, ne server) – OCR često stavlja broj kola i mase u dva reda (R-L415).
- **Config servera ne menja `Azuriraj-Agenta.ps1`** (ni Claude): prekidači kao `PosaoIzPlana` uključuje korisnik u `Saobracaj.Agent.CimProvera.exe.config` na serveru.
- **Test komandi servisa (`V32ServerTests`)** nabraja sve komande iz `KomandeKaoServis` – nova komanda traži i izmenu testa (3.3.11 D7).
- **Zlatni skup – ključ nove stavke (3.3.13):** KljucPosiljke iz produkcije (`sadrzaj:…`, `de11207f…`) ne mora da postoji u ponovnoj obradi (drugi redosled i drugi prvi list) – posle prvog kruga uzeti ključ iz `izlaz_*\poslovi_provera.json` (`{"poslovi": [...]}`, ne lista).
- **Mail dodat u ulaz zlatnog skupa utiče i na jedinične testove** koji čitaju ceo `_ZlatniSkup\ulaz` (V336 `C_obicni_mailovi_partnera_nisu_sumnjivi` – phishing 3518 mora biti u spisku poznatih).
- **Build testova zahteva i projekat agenta:** dok zlatni skup radi iz `bin` agenta, build testova pada (MSB3027, zaključan Jezgro.dll) – kopija ne uspe, pa build koji zlatni skup proverava ostaje netaknut; sačekati kraj.
- **Pun skup mora da prođe na build-u koji se postavlja:** 3.3.13 – c1c08ad i 9dc1414 nisu postavljeni (fiksni datum, D8 „ / “ sekao datum i sat).
- **Novi delilac rečenice (D8 „ / “)** menja i vreme ETA/ETD: deo bez sata ne sme da preuzme vreme rečenice sa satom (V31 5.1, V327 1388).
- **Python izmena .md fajla (3.3.14):** čitanje u tekst modu i upis sa `newline=""` posle `replace("\n", "\r\n")` udvostručio je prelome u `docs/ODLUKE.md` (+1780 redova u commitu b20238b) – posle svake izmene dokumenta proveri `git diff --stat` (broj redova mora odgovarati dodatom tekstu).
- **Pun skup testova se ne pokreće sa `CIMPROVERA_KONEKCIJA_TEST`** – `NajavaIzTmpTests` bi upisivao u dbo.Najava (uz ROLLBACK), a to je zabranjeno (granica 8); testovi sa bazom (V3314BazaTests) samo ciljano, Izvor Provera.
- **`Šid` u SQL-u:** poređenje `N'Šid'` na bazi compat 80 nije pouzdano – proveravati `UNICODE(Naziv) = 352` (B1 3.3.14).
- **ReportViewer (K-200/KOL-65) se ne može probati iz sandbox-a alata** – PDF za proveru pravi mali exe (`scratchpad\obrazac_exe\Obrazac.exe <ID> <rdlc folder> <izlaz>`), forma ga koristi isto (ReportPath = folder programa).
- **Rajac (286) ≠ Rajka (HU):** lista stranih mesta za D1 ide po celoj reči; srpsko mesto u padežu („u Šidu“) nije strano.
- **A2 menja izvoz iz Srbije:** nacrt lista sa KP prvim prevoznikom više ne ide pošiljaocu (interno) – u arhivi na suvo očekuj „interni izveštaj (KP tovarni list)“ (O1 otvoreno).
- **`bt.ps1` ponekad vrati exit 255 bez izlaza** – tada build (MSBuild) i vstest pozvati direktno.
- **D1 i odredište:** strano mesto koje mail navodi kao odredište („destination X“) nije prolaz – ETA ostaje ETA (zlatni 3322, R-L491).
- **`[IO.File]` i relativna putanja (3.3.14.1):** .NET metode koriste radni folder procesa, ne `cd` PowerShell-a – izmena verzije u worktree-u je završila u glavnom repou (vraćeno `git checkout`). Uvek apsolutna putanja (`Join-Path $w ...`).
- **OP_930 je zauzet** (TeretnicaVeza); utovarno mesto je OP_932. Pre nove OP skripte pogledati `Get-ChildItem OP_93*`.
- **Log servera ispisuje „Program 3.3.14“ i za 3.3.14.1** (tri dela verzije) – verziju potvrđuje `Azuriraj-Agenta.ps1` („verzija na serveru: 3.3.14.1+…“).
- **SQL iz ponovne obrade mora preslikati DokumentID stavki na dokument Izvor Agent** (R-L497: SQL A 3.3.14 ostavio probni dokument 40173 → brisanje Provera redova pada na FK_tmpTeretnicaStavke_Dokument).
- **DLL agenta je x86:** refleksija nad Jezgro.dll / Common.dll samo iz 32-bitnog PowerShell-a (`C:\Windows\SysWOW64\WindowsPowerShell\v1.0\powershell.exe`).
- **Utovarno mesto (3.3.14.1):** Y iz „X (u.m. Y)“ nikad nije Stanica2; spisak drugog voza vezan za pogrešan posao bi dao tuđe u.m. – zato X mora biti stanica posla (`UtovarnoMestoPravca(pk, staniceX, …)`).
- **Segmenti zlatnog skupa (3.4.0) i keš OCR-a:** osnova segmenata (izlaz 18:48) je delom računata iz keša starog čitača – stavka S8 3906 (pravilo A2) „prošla“ je iako je A1 (odluka O1) vratio A2; posle `VerzijaTeksta` u ključu keša pala je. Stavke segmenata koje je pisao podagent proveriti prema odlukama verzije, a osnovu ponovo oceniti sa `-SamoOceni <izlaz>`.
- **Zlatni skup traje ~47 min i pada na prekidu veze sa serverom** (Wi-Fi laptopa, 16.12. 19:33–20:03 i 21:31–23:40) – pre dugog kruga proveriti `Test-Connection 192.168.1.6`.
- **Veza laptop → server puca (16.12. 19:33–20:03 i od 21:31):** Wi-Fi radi (gateway odgovara), a 192.168.1.6 ne odgovara ni na ARP; agent na serveru radi normalno. Ponovna obrada / zlatni skup tada padaju („network-related … SQL Server“) – ponoviti posle povratka veze; mrežna podešavanja se ne diraju.
- **Snimak kalibracije je zajednički za sve worktree-e** (`_Sacuvano_iz_radionice\Kalibracija\_regresija`): ažuriranje na novom build-u (3.4.0 A1) obara isti test na starom build-u (P) – dokaz testova za stari build zabeležiti pre ažuriranja.
- **Zlatni skup `-SamoOceni <izlaz>` (3.4.0):** ponovna ocena postojećeg izlaza bez obrade (ključ stavke, segmenti) – piše `zlatni_skup_ocena.json`, dokaz za postavljanje (`zlatni_skup_poslednji.json`) ostaje.
- **Segmenti S1–S9 (`_ZlatniSkup\segmenti`)** ne odlučuju o postavljanju (merenje M11); „čeka potvrdu“ stavke potvrđuje korisnik.
- **PowerShell izmena izvornog fajla preko liste redova (3.5.0):** `RemoveAt`/`Insert` nad `Get-Content` listom ispraznio je Klasifikator.cs (vraćeno `git checkout`) – izmene koda samo alatom Edit.
- **„manufacturer“ sadrži „factur“ (3.5.0, R-L560):** reči za fakturu traže granicu (`(?<!manu)factur`); izjava proizvođača je SERTIFIKAT.
- **D3.4 menja vrednosti prve strane (R-L561):** svako poređenje primeraka i kopija (Primerak, `IstiListDrugiObrazac`, kopija po masama) mora da uzme u obzir da je OCR vrednost zamenjena API vrednošću – čuva se OCR otisak pre API-ja.
- **Arhiva na suvo je offline:** nalaz „ponuda-baza“ (baza nedostupna) stavlja list na ručnu proveru i status „privremena greška“ – isto u osnovi i u novoj verziji; M8 iz arhive je zato viši nego na serveru.
- **Pokreni-Arhivu.ps1 sa `-Osnova` dok osnova još radi:** kopija eml-a iz foldera osnove može biti zaključana (3.5.0: UID 2863, 3089 nedostaju u v350) – osnovu pustiti do kraja ili kopirati iz arhive.
- **Alati arhive 3.5.0:** `_Arhiva_350\alati\uporedi_arhive.py` (osnova ↔ nova), `m7m8_arhiva.py` (M7/M8 po pravilu `Merenje.RazlogRucne`), `razlike_nalaza.py` (nalazi po mailu), `spoji_segmente.py`.
- **Klasa strane je u kešu priloga (3.5.0):** svaka promena `Klasifikator` ili `UskladiKlase` traži novu `VerzijaCitaca` (L69), inače zlatni S1 i arhiva pokazuju stare klase.
- **`ZaRucnuProveru` u `Motor.NecitljivaPolja`/E3 (R-L572):** pravilo „samo prioritetne rubrike“ (R-L564) mora biti i na mestu gde se oznaka postavlja – jedan bezuslovni `= true` poništi celo pravilo; meri se M8 iz arhive (`m7m8_arhiva.py`).
- **p95 arhive na suvo nije p95 servera:** offline + keš daje ~1 s; p95/najduži mail meri se iz loga servera (redovi „UID n: trajanje obrade N s“) ili `--merenje`.
- **origin/master pomera i rad na `mobile`** (3197b01, 17.12.): novi-izgled ide fast-forward na radnu granu, a master dobija merge u odvojenom worktree-u (bez --force).
- **Git nalog (G0 3.5.0):** globalno je podešen GitHub nalog stefanObradovic (korisnik, 17.12. 08:25 – globalni config Claude ne menja); svaki fetch/push/ls-remote ide sa `git -c credential.interactive=never …` (više naloga u Credential Manager-u = prozor izbora i zastoj). Ako push traži prijavu: korisnik jednom `git credential-manager github login --username stefanObradovic`.
