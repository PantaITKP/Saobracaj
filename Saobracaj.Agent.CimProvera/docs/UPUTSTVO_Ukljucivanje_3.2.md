# CimProvera 3.2 – uputstvo za uključivanje (korak po korak)

Ovo uputstvo je za korisnika. Svaki korak se radi tačno kako piše, jedan po jedan. Analize (logovi, izlazi, paketi) radi Claude.

**Pravila za sve korake**

- Posle svakog koraka javi Claude-u: **„Uradio sam korak N“** i nalepi ili priloži ono što korak traži.
- Ako izlaz ne izgleda kao „uspeh“ iz uputstva, ili se pojavi crvena **GRESKA**: **stani i javi Claude-u**. Ne ponavljaj korak i ne idi dalje.
- Agent ne šalje nikome osim na agenti@kprevoz.co.rs (režim Test). Iz sandučeta agent ništa ne briše; sanduče prazni samo korisnik.
- Ključeve i lozinke unosiš samo kada skripta to traži (unos se ne vidi). Ne lepi ih u mail, chat ni u fajl.

**Gde je šta (server 192.168.1.6)**

| Šta | Putanja |
|---|---|
| Folder agenta (program, skripte, config) | `D:\Cloude\Agenti\CimProvera` = `\\192.168.1.6\Cloude\Agenti\CimProvera` |
| Log agenta | `…\CimProvera\logs\CimProvera-GGGGMMDD.log` (npr. `CimProvera-20261125.log`) |
| Analize mailova | `…\CimProvera\Analiza\GGGG-MM-DD\` (`INDEKS.md`, `SAZETAK.md`, `rezultati.jsonl`, folder po mailu `NNN_HHmm_<naslov>\ANALIZA.md`) |
| Arhiva sandučeta | `…\CimProvera\arhiva\` (`indeks.csv`, `izvestaj.txt`, `INBOX\<UID>.eml`) – samo za čitanje |
| Nulta tačka | `…\CimProvera\nulta_tacka.txt` |
| Paketi za Claude | `…\CimProvera\_Paket\Claude_Agent_<od>_<do>.zip` |
| Stanje agenta | `C:\ProgramData\Saobracaj\CimProvera\stanje\` (samo administrator i svc_cimprovera) |

**Kako se otvara „PowerShell kao administrator“ na serveru:** Start → upiši `PowerShell` → desni klik na „Windows PowerShell“ → „Run as administrator“ → Yes. Komandu nalepiš desnim klikom i pritisneš Enter.

**Slova sa kvačicama:** skripte pišu bez kvačica. Izlaz programa ima kvačice; na ekranu PowerShell-a mogu izgledati čudno (npr. `UKLJUÄŒIVANJE`). To nije greška – fajl sa izlazom je ispravan.

---

## Korak 1 – pravo čitanja stanica (OP_921_tmp_Prava_v31.sql)

- **Gde:** laptop, SQL Server Management Studio (SSMS).
- **Šta skripta radi:** daje nalogu agenta `svc_cimprovera` **samo pravo čitanja** tabele `planiranje.OP_Stanice` (agent 3.1+ iz nje čita otpravne/uputne stanice i granične prelaze). Ništa drugo se ne menja, podaci se ne diraju. Sme da se pokrene ponovo.
- **Postupak:**
  1. SSMS → Connect → Server name: `192.168.1.6\SQLEXPRESS2008K`, prijava kao administrator baze (isti nalog kao za OP_913/OP_920).
  2. File → Open → File… → `C:\Users\Stefan\source\repos\Saobracaj\Saobracaj\Planiranje\SQL\OP_921_tmp_Prava_v31.sql`.
  3. U padajućem spisku baza (gore levo, pored „Execute“) izaberi **`Perftech_Beograd`** (skripta nema `USE`).
  4. Execute (F5).
- **Uspeh:** kartica „Results“ ima tačno jedan red:

  | korisnik | pravo | objekat |
  |---|---|---|
  | svc_cimprovera | SELECT | planiranje.OP_Stanice |

  Kartica „Messages“ nema crvenih redova.
- **Ako nije:** crvena poruka „Korisnik baze svc_cimprovera ne postoji – prvo OP_913_tmp_Prava.sql. Ništa nije urađeno.“, prazni „Results“ ili bilo koja druga crvena poruka → **stani i javi Claude-u** (nalepi tekst iz „Messages“).
- **Fajl:** ne pravi se.
- **Claude-u:** „Uradio sam korak 1“ + red iz „Results“ (ili slika ekrana).

## Korak 1a – nove kolone za grupe posla (OP_922_tmp_Grupe_v32.sql)

- **Gde:** laptop, SSMS (ista prijava i baza kao u koraku 1).
- **Šta skripta radi:** dodaje kolone **samo u privremene tabele** `planiranje.tmp*`:
  - `VrstaPosla`, `StanjeGrupe1`, `StanjeGrupe2` u `tmpJobs`;
  - `Grupa` u `tmpDokument` i `tmpJobsDogadjaj`;
  - novi razlog istorije `PAR_GRUPA`.

  Podaci se ne diraju. Sme da se pokrene ponovo.
- **Postupak:** File → Open → File… → `C:\Users\Stefan\source\repos\Saobracaj\Saobracaj\Planiranje\SQL\OP_922_tmp_Grupe_v32.sql`, baza **`Perftech_Beograd`**, Execute (F5).
- **Uspeh:** „Results“ ima 5 redova (`tmpJobs.VrstaPosla 20`, `tmpJobs.StanjeGrupe1 20`, `tmpJobs.StanjeGrupe2 20`, `tmpDokument.Grupa 1`, `tmpJobsDogadjaj.Grupa 1`). Nijedna kolona „Duzina“ nije NULL.
- **Ako nije:** NULL u koloni „Duzina“ ili crvena poruka → **stani i javi Claude-u**.
- **Claude-u:** „Uradio sam korak 1a“ + 5 redova iz „Results“.

## Korak 2 – postavljanje 3.2 na server (sa rezervnom kopijom)

- **Rezervisano:** skriptu za postavljanje (rezervna kopija + kopiranje programa) Claude daje posebno, sa svojim uputstvom.
- Posle postavljanja **mora** da važi:
  - zadatak obrade `Saobracaj\Agent CimProvera` je i dalje **isključen** (Disabled);
  - u config-u `CitanjeApi` = **`Iskljuceno`** – ostaje tako do kraja koraka 4.
- **Ako nije:** stani i javi Claude-u.
- **Claude-u:** „Uradio sam korak 2“ + ceo izlaz skripte za postavljanje.

## Korak 3 – test veza pod nalogom agenta (`--test-veze`)

Program mora da radi pod nalogom `svc_cimprovera`, jer su lozinka sandučeta, konekcija i ključevi šifrovani za taj nalog. Lozinku tog naloga niko ne zna, zato komandu izvršava postojeći zadatak arhiviranja (on radi pod `svc_cimprovera`). To radi skripta `Pokreni-KaoServis.ps1`. Ništa se ne šalje (SMTP se samo prijavi i odjavi), pošta se ne obrađuje, zadatak obrade se ne dira.

- **Gde:** server, PowerShell kao administrator.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Pokreni-KaoServis.ps1" -Komanda test-veze
  ```

- **Uspeh** (traje do 2 min; redovi su u fajlu sa kvačicama):

  ```
  Nalog: agenti@kprevoz.co.rs, režim Test, izveštaji (Test) na agenti@kprevoz.co.rs
  OK    pravila D:\Cloude\Agenti\CimProvera\pravila\cim_validation_rules.json
  OK    šablon …
        OCR probne slike: "FRACHTBRIEF CIM 3212"
  OK    OCR (Tesseract, …)
  OK    Syncfusion ključ (Word → PDF): učitan (D:\Cloude\Agenti\CimProvera\Syncfusion.dpapi)
        dolazni: INBOX (… poruka)
        odlazni: INBOX.Sent (… poruka)
  OK    IMAP mail.kprevoz.co.rs:993
  OK    SMTP mail.kprevoz.co.rs:465
  OK    upis u bazu: nalog …\svc_cimprovera, baza Perftech_Beograd, prava na tmp tabele i šifarnike postoje
  ```

  i na kraju zeleno „Gotovo (kod 0).“ Najvažniji red je **`OK    Syncfusion ključ (Word → PDF): učitan (…)`**.
- **Ako Syncfusion ključ NIJE učitan** – red počinje sa `PAŽNJA Syncfusion ključ (Word → PDF):` i nastavlja se sa „fajl … ne može da se dešifruje pod nalogom svc_cimprovera …“ ili „nije podešen (nema Syncfusion.dpapi …)“. Tada (i samo tada):
  1. Pripremi Syncfusion ključ (isti kao u aplikaciji Saobracaj).
  2. Server, PowerShell kao administrator:

     ```
     powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Instaliraj.ps1" -ObradaIskljucena -SaSyncfusion
     ```

  3. Skripta pita **lozinku sandučeta agenti@** (ne vidi se dok kucaš) i **Syncfusion ključ** (desni klik = nalepi; ne vidi se). Ključ može i iz fajla `C:\ProgramData\Saobracaj\CimProvera\syncfusion_kljuc.txt` – skripta ga pročita i odmah obriše.
  4. Skripta tada: daje nalogu `svc_cimprovera` novu nasumičnu lozinku, ponovo šifruje lozinku sandučeta, konekciju i Syncfusion ključ, radi test veza pod tim nalogom (prikaže iste redove kao gore), **ne obrađuje poštu**, pravi zadatak obrade sa novom lozinkom i odmah ga **isključuje**, ponovo pravi zadatak arhiviranja (07:10 i 15:10) i jednom ga pokrene.
  5. Uspeh: zeleni redovi `OK`, u testu `OK    Syncfusion ključ (Word → PDF): učitan (…)`, „zadatak 'Saobracaj\Agent CimProvera' napravljen sa novom lozinkom i ISKLJUCEN“ i na kraju „GOTOVO. Obrada poste je ISKLJUCENA; arhiviranje radi u 07:10 i 15:10.“
  6. Posle toga ponovi komandu iz ovog koraka (`Pokreni-KaoServis.ps1 -Komanda test-veze`).
  7. Važno: `Instaliraj.ps1 -ObradaIskljucena` menja lozinku naloga, pa ranije šifrovan API ključ više ne važi. Ako se ikad pokrene posle koraka 4, korak 4 se ponavlja.
- **Ako nije uspelo:** bilo koji red `GREŠKA` (IMAP, SMTP, OCR, pravila), `PAŽNJA upis u bazu`, ili „GRESKA Zadatak nije preuzeo komanda.zahtev za 10 min“ → **stani i javi Claude-u**.
- **Fajl:** `\\192.168.1.6\Cloude\Agenti\CimProvera\komanda.izlaz.txt` (prepisuje se pri svakoj komandi).
- **Claude-u:** „Uradio sam korak 3“ (Claude čita `komanda.izlaz.txt`; ako ga ne vidi, nalepi izlaz sa ekrana).

## Korak 4 – Claude API: mreža, ključ, probni poziv, uključivanje

### 4a. Provera mreže (`Proveri-MrezuApi.ps1`)

- **Gde:** server, PowerShell kao administrator.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Proveri-MrezuApi.ps1"
  ```

- Skripta sama pravi jednokratni zadatak pod `svc_cimprovera` (bez lozinke), šalje jedan HTTPS zahtev na `https://api.anthropic.com/v1/messages` **bez ikakvog ključa** (samo TLS 1.2) i odmah briše zadatak. Ključ se ne čita i ne troši se ništa.
- **Uspeh:**

  ```
  Nalog: <SERVER>\svc_cimprovera, racunar <SERVER>, …
  netsh winhttp show proxy: …
  WinHTTP proxy: nema (direktno)          (ili DA: <adresa>)
  .NET podrazumevani proxy za https://api.anthropic.com/v1/messages: nema (direktno)   (ili DA: <adresa>)
  HTTP kod: 401 ({"type":"error","error":{"type":"authentication_error", …})
  ZAKLJUCAK: MREZA I TLS 1.2 RADE: api.anthropic.com odgovara (401 bez kljuca je ocekivan).
  ```

  Kod **401 je dobar znak** (server je stigao do API-ja, a ključa namerno nema).
- **Ako nije:** red `ZAKLJUCAK: NE RADI …` ili `ZAKLJUCAK: NEOCEKIVAN ODGOVOR …` → **stani i javi Claude-u**. Ako piše žuto „PAZNJA jednokratni zadatak pod svc_cimprovera nije napravljen“ i „(NIJE svc_cimprovera …)“, provera je urađena pod tvojim nalogom – javi Claude-u, on odlučuje da li je dovoljno.
- **Fajl:** `\\192.168.1.6\Cloude\Agenti\CimProvera\mreza_api.txt`.
- **Claude-u:** „Uradio sam korak 4a“.

### 4b. API ključ na server (`Instaliraj.ps1 -PostaviApiKljuc`)

- **Gde:** server, PowerShell kao administrator. Ključ (iz Claude Console) imaš spreman za lepljenje.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Instaliraj.ps1" -PostaviApiKljuc
  ```

- Na pitanje „API kljuc (desni klik = nalepi; ne prikazuje se)“ nalepi ključ desnim klikom i pritisni Enter (ništa se ne vidi – tako treba). Skripta ključ preda zadatku arhiviranja (radi pod `svc_cimprovera`), agent ga šifruje (DPAPI, samo za taj nalog) u `ApiKljuc.dpapi` i odmah briše privremeni fajl. Lozinka naloga i ostale tajne se ne menjaju. Traje 1–5 min (zadatak arhiviranja radi i svoje arhiviranje).
- **Uspeh:** `OK  kljuc sifrovan u ApiKljuc.dpapi (citaju ga samo administratori i servisni nalog); privremeni zahtev je obrisan`.
- **Ako nije:** „GRESKA Kljuc nije unet.“, „GRESKA agent nije preuzeo zahtev za 30 min …“ ili „GRESKA ApiKljuc.dpapi nije napravljen“ → **stani i javi Claude-u** (ključ ne šalji).
- **Fajl:** `ApiKljuc.dpapi` u folderu agenta – šifrovan; ne otvaraj ga i ne šalji ga nikome.
- **Claude-u:** „Uradio sam korak 4b“ (samo poslednji zeleni red; **nikad ključ**).

### 4c. Probni poziv pod nalogom agenta (`--proba-api`)

- **Gde:** server, PowerShell kao administrator.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Pokreni-KaoServis.ps1" -Komanda proba-api
  ```

- **Uspeh:** u izlazu `ključ učitan: da` i `probni poziv: uspešan`, na kraju „Gotovo (kod 0).“
- **Ako nije:** `ključ učitan: ne`, `probni poziv: greška <HTTP kod i poruka>`, ili „Komanda „--proba-api“ nije dozvoljena …“ (postavljena verzija nema tu komandu) → **stani i javi Claude-u**.
- **Fajl:** `komanda.izlaz.txt`.
- **Claude-u:** „Uradio sam korak 4c“.

### 4d. Uključivanje čitanja preko API-ja (`Instaliraj.ps1 -UkljuciApi`)

- **Gde:** server, PowerShell kao administrator. Tek posle uspešnog 4c.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Instaliraj.ps1" -UkljuciApi
  ```

- **Uspeh:** `OK  CitanjeApi = Ukljuceno (vazi od sledeceg prolaza agenta)`. Zadatak obrade je i dalje isključen, pa se ništa ne šalje na API dok se ne uradi korak 8.
- **Ako nije:** „GRESKA nema ApiKljuc.dpapi - prvo -PostaviApiKljuc.“ → stani i javi Claude-u.
- **Fajl:** menja se samo red `CitanjeApi` u `Saobracaj.Agent.CimProvera.exe.config`.
- **Claude-u:** „Uradio sam korak 4d“.

## Korak 5 – provera sandučeta (`Proveri-Sanduce.ps1`)

Proverava, **samo čitanjem**, da li je ispražnjeno sanduče spremno: folderi se otvaraju samo za čitanje, ništa se ne briše, ne označava i ne šalje.

- **Gde:** server, PowerShell kao administrator. Posle pražnjenja sandučeta agenti@ (prazniš ti), a pre uključivanja prosleđivanja.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Proveri-Sanduce.ps1"
  ```

- **Uspeh** – prvi red izlaza je tačno `SPREMNO ZA UKLJUČIVANJE: DA`, na primer:

  ```
  SPREMNO ZA UKLJUČIVANJE: DA
  Provera sandučeta agenti@kprevoz.co.rs – 2026-11-25 09:05 +01:00 (samo čitanje: folderi otvoreni ReadOnly, flagovi se ne menjaju, ništa se ne briše i ne šalje)
  INBOX: poruka 0; UIDVALIDITY 1794489150 – u stanju agenta 1794489150 (isto), u arhivi 1794489150 (isto); UIDNEXT 900 – prvi novi mail dobija UID 900, treba ≥ 900 (poslednji arhiviran UID 899, obrađen 846): da
      u folderu: 0 poruka sa UID ≤ 899, 0 poruka sa UID ≥ 900
  INBOX.Sent: poruka 0; UIDVALIDITY 1794489155 – u stanju agenta 1794489155 (isto), u arhivi 1794489155 (isto); UIDNEXT 7
  ```

  i na kraju zeleno „SPREMNO: DA - sanduce je spremno za ukljucivanje.“ Broj poruka može biti i veći od 0 (ako još nisi sve obrisao) – to nije greška.
- **Ako nije:** prvi red `SPREMNO ZA UKLJUČIVANJE: NE` sa razlozima ispod („Razlozi:“ …), crveno „SPREMNO: NE“ ili „Provera nije uradjena“, ili bilo koji red sa **PAŽNJA** → **stani i javi Claude-u**. Najvažniji razlozi: promenjen UIDVALIDITY (folder obrisan i napravljen ponovo – folder se ne briše, prazne se samo poruke) i UIDNEXT manji od 900.
- **Fajl:** `komanda.izlaz.txt` i `provera_sanduceta.txt` u folderu agenta.
- **Claude-u:** „Uradio sam korak 5“.

## Korak 6 – suva provera uključivanja (`Ukljuci-TestRezim.ps1 -Suvo`)

Samo provera – ništa se ne menja, ništa se ne uključuje.

- **Gde:** server, PowerShell kao administrator.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Ukljuci-TestRezim.ps1" -Suvo
  ```

- **Uspeh** (redosled kao na ekranu):

  ```
  === Agent: D:\Cloude\Agenti\CimProvera (program 3.2…, jezgro 3.2…) - SUVO, nista se ne menja
  === 1. Config (Saobracaj.Agent.CimProvera.exe.config)
      OK  Rezim = Test (prekidac: slanje iskljucivo na agenti@, provera pri svakom slanju)
      OK  TestPrimalac / IzvestajAdresa = agenti@kprevoz.co.rs
      OK  IzvorUpisa = Agent (podaci alata, Izvor = 'Alat', se ne diraju)
      OK  UpisUBazu = true
      OK  Lozinka.dpapi i Konekcija.dpapi postoje (sadrzaj se ne prikazuje)
      OK  dnevni sazetak na agenti@kprevoz.co.rs u prvom prolazu posle 7:00 (za prethodni dan)
      OK  Syncfusion.dpapi je noviji od lozinke servisnog naloga
  === 2. Zadaci u Task Scheduler-u
      OK  'Saobracaj\Agent CimProvera' je iskljucen
      OK  'Saobracaj\Arhiva CimProvera' postoji (Ready)
      PAZNJA  CitanjeApi = Ukljuceno - strane se salju na Claude API (limit 300).
  === 2a. Baza: pravo citanja planiranje.OP_Stanice za svc_cimprovera (OP_921_tmp_Prava_v31.sql) - …
  === SUVO: nulta tacka iz poslednjeg arhiviranja (nista se ne upisuje)
      Prva prosleđena poruka od: 21.11.2026 00:00 (podrazumevano – posle poslednjeg arhiviranja 20.11.) → nulta tačka INBOX UID 899
      [SUVO – ništa nije upisano] … – nulta tačka Test režima: agenti@kprevoz.co.rs INBOX UID 899 (UIDVALIDITY 1794489150), INBOX.Sent UID 6; arhiva od … (D:\Cloude\Agenti\CimProvera\arhiva)
        INBOX: poslednji obrađen UID 846 → 899
        INBOX.Sent: poslednji obrađen UID 6 → 6
  SUVO - nista nije promenjeno. Za ukljucivanje pokrenuti skriptu bez -Suvo.
  ```

  Proveri tri stvari: **nulta tačka INBOX 899 / INBOX.Sent 6**, **Rezim = Test**, i žuti red **„CitanjeApi = Ukljuceno“** (ovde je žuto očekivano – API je uključen u koraku 4d).
- **Ako nije:** bilo koja crvena **GRESKA** (skripta tada piše i „Nista nije ukljuceno.“), nulta tačka koja nije 899 / 6, „Nulta tačka NIJE postavljena“, ili „CitanjeApi iskljuceno“ → **stani i javi Claude-u**.
- **Fajl:** ne pravi se.
- **Claude-u:** „Uradio sam korak 6“ + ceo izlaz sa ekrana (označi sve i kopiraj).

## Korak 7 – prosleđivanje priprema@ → agenti@

- **Gde:** tamo gde je prosleđivanje i ranije podešavano (podešavanja sandučeta priprema@).
- **Postupak:**
  1. Neposredno pre uključivanja **zapiši vreme** na minut, u obliku `GGGG-MM-DD SS:MM` (npr. `2026-11-25 09:30`). Ako nisi siguran, zapiši minut ranije, nikad kasnije.
  2. Ne uključuj prosleđivanje u 07:10 ni u 15:10 (tada radi arhiviranje) – sačekaj par minuta.
  3. Uključi prosleđivanje priprema@ → agenti@.
- **Uspeh:** prvi prosleđen mail se vidi u sandučetu agenti@ (Outlook).
- **Ako nije:** mailovi ne stižu na agenti@ ni posle 15 min → javi Claude-u.
- **Fajl:** ne pravi se.
- **Claude-u:** „Uradio sam korak 7, prosleđivanje uključeno u 2026-11-25 09:30“ (tvoje vreme).

## Korak 8 – uključivanje Test režima (`Ukljuci-TestRezim.ps1 -PrvaPorukaOd`)

- **Gde:** server, PowerShell kao administrator.
- **Komanda** (vreme iz koraka 7, tačno u obliku `GGGG-MM-DD SS:MM`, pod navodnicima):

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Ukljuci-TestRezim.ps1" -PrvaPorukaOd "2026-11-25 09:30"
  ```

- Skripta prvo pokaže iste provere kao u koraku 6, pa pita: „Ukljuciti Test rezim (arhiviranje -> nulta tacka -> zadatak obrade UKLJUCEN)? Upisite DA“ → upiši `DA` (velikim slovima) i Enter.
- **Uspeh** (redom):
  - `=== 3. Arhiviranje sada …`, redovi `... HH:mm:ss Running` (do nekoliko minuta), sadržaj `arhiva\izvestaj.txt` i `OK  arhiviranje zavrseno`;
  - `=== 4. Nulta tacka …`: `Prva prosleđena poruka od: 25.11.2026 09:30 → nulta tačka INBOX UID 899`, red `… nulta tačka Test režima: agenti@kprevoz.co.rs INBOX UID 899 (UIDVALIDITY 1794489150), INBOX.Sent UID 6; …; rezervna kopija stanja: …`, `INBOX: poslednji obrađen UID 846 → 899` i `OK  nulta tacka upisana (nulta_tacka.txt)`;
  - `=== 5. …`: `OK  ne postoji` (ili `OK  SLANJE_ZAUSTAVLJENO uklonjen`);
  - `=== 6. …`: `OK  zadatak ukljucen i pokrenut`, „ceka se prvi prolaz (do 3 min) …“ i do 15 redova loga (npr. `Program 3.2…`, `Čitanje preko API-ja: uključeno …`, `Prekidač: režim Test – slanje isključivo na agenti@kprevoz.co.rs …`, `INBOX (dolazni): novih poruka N`, `Kraj: obrađeno N poruka …`);
  - zeleno `GOTOVO. Test rezim je UKLJUCEN …` i red „Nulta tacka (za ODLUKE 15): …“.
- **Kako se vidi da zadatak radi:**
  - Task Scheduler (Start → `taskschd.msc`) → Task Scheduler Library → Saobracaj → **Agent CimProvera**: Status „Ready“ ili „Running“, „Last Run Time“ se menja na svaka 2 minuta, „Last Run Result“ = „The operation completed successfully. (0x0)“.
  - ili u PowerShell-u:

    ```
    Get-ScheduledTaskInfo -TaskPath '\Saobracaj\' -TaskName 'Agent CimProvera' | Format-List LastRunTime, LastTaskResult, NextRunTime
    ```

    `LastTaskResult : 0` je dobro; `LastRunTime` mlađe od 3 minuta.
- **Ako nije:** crvena GRESKA (skripta piše „Nista nije ukljuceno.“), nulta tačka INBOX koja nije 899, u logu `ERROR` ili `INTERNO`, ili `LastTaskResult` različit od 0 → **stani, pokreni Iskljuci-Hitno (korak 11) ako je zadatak uključen, i javi Claude-u**.
- **Fajl:** novi red u `nulta_tacka.txt`; rezervna kopija stanja u `C:\ProgramData\Saobracaj\CimProvera\stanje\arhiva\pre-nulte-tacke-<vreme>\`.
- **Claude-u:** „Uradio sam korak 8“ + ceo izlaz sa ekrana.

## Korak 9 – prvi log i analiza (radi Claude)

- Claude čita (sa laptopa, preko share-a):
  - log: `\\192.168.1.6\Cloude\Agenti\CimProvera\logs\CimProvera-GGGGMMDD.log` (današnji datum);
  - analize: `\\192.168.1.6\Cloude\Agenti\CimProvera\Analiza\GGGG-MM-DD\INDEKS.md`, `SAZETAK.md`, `rezultati.jsonl` i folderi `NNN_HHmm_<naslov>\` (ANALIZA.md, rezultat.json, PRIMER, odgovor.html);
  - `\\192.168.1.6\Cloude\Agenti\CimProvera\nulta_tacka.txt`.
- Ti: pogledaj u Outlook-u da odgovori agenta stižu **samo** na agenti@.
- **Ako Claude ne vidi share:** kopiraj današnji log na laptop i uradi korak 10 za današnji dan.
- **Claude-u:** „Prvi prolaz je prošao, pročitaj log i analizu za GGGG-MM-DD.“

## Korak 10 – paket za Claude, svaki dan (`Napravi-Paket.ps1`)

- **Gde:** server, PowerShell (administrator nije obavezan).
- **Komanda** (datum od kog se pakuje, u obliku `GGGG-MM-DD`; obično jučerašnji dan – paket ide do danas):

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Napravi-Paket.ps1" -Od 2026-11-25
  ```

  (po potrebi i `-Do 2026-11-26`).
- **Uspeh:** `Paket: D:\Cloude\Agenti\CimProvera\_Paket\Claude_Agent_2026-11-25_2026-11-26.zip (N mailova, X MB)`, eventualno i napomene ispod (npr. originali preko 300 MB nisu u paketu).
- **Ako nije:** „AnalizaFolder je isključen“, „Upotreba: paket-claude …“ (pogrešan oblik datuma) ili crvena greška → javi Claude-u.
- **Fajl:** zip iz reda „Paket:“ (bez lozinki, DPAPI fajlova i konekcije).
- **Claude-u:** „Paket za GGGG-MM-DD“ + priloži zip.

## Korak 11 – hitno isključivanje (`Iskljuci-Hitno.ps1`)

Kada god nešto izgleda pogrešno (npr. odgovor stigne bilo kome osim agenti@, ili Claude tako kaže).

- **Gde:** server, PowerShell kao administrator.
- **Komanda** (bez pitanja – radi odmah):

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Iskljuci-Hitno.ps1"
  ```

- **Uspeh:**

  ```
  1. OK  SLANJE_ZAUSTAVLJENO: agent ne salje nista (…)
  2. OK  zadatak 'Saobracaj\Agent CimProvera' je iskljucen
  3. OK  proces obrade ne radi (prekinuto: N)
  4. Stanje: arhiviranje …, zadrzane (neposlate) poruke …, poslednje linije loga …
  Agent je ZAUSTAVLJEN. Ponovno ukljucivanje: Ukljuci-TestRezim.ps1 (nova nulta tacka iz arhive).
  ```

  Arhiviranje (07:10 i 15:10) radi i dalje; iz sandučeta i baze se ništa ne briše.
- **Ako nije:** red `GRESKA` kod tačke 2 → Task Scheduler → Saobracaj → Agent CimProvera → desni klik **End**, pa **Disable**; kod tačke 3 → Task Manager → završi `Saobracaj.Agent.CimProvera.exe` (ne onaj koji radi „arhiviraj“). Zatim javi Claude-u.
- **Ponovno uključivanje** samo po dogovoru sa Claude-om (korak 8 daje novu nultu tačku; mailovi stigli dok je agent bio isključen se ne obrađuju).
- **Fajl:** `SLANJE_ZAUSTAVLJENO` u folderu agenta.
- **Claude-u:** „Uradio sam korak 11“ + izlaz sa ekrana.

---

## Ako agent javi promenu UIDVALIDITY

Ako na agenti@ stigne „[CimProvera] Upozorenje: uidvalidity-INBOX“ (ili `-INBOX.Sent`), ili u logu piše `INTERNO: UIDVALIDITY foldera … se promenio`: folder je na serveru obrisan i napravljen ponovo. Agent tada taj folder **ne obrađuje** – ni ispočetka ni preskakanjem; poruke ostaju u sandučetu, a arhiviranje ih i dalje čuva. Uradi korak 11 i javi Claude-u. Posle toga, po dogovoru, ponovo `Ukljuci-TestRezim.ps1` (korak 8), koji postavlja novu nultu tačku za novi UIDVALIDITY.

## Ponovna obrada od nulte tačke

Radi se **samo kada Claude to traži**. Ponovna obrada samo upisuje u `planiranje.tmp*` – ne šalje nijedan mail i ne menja stanje agenta.

**Postojeća komanda** (`Saobracaj.Agent.CimProvera.exe`):

```
ponovna-obrada --od-uid N [--do-uid M] [--izvor arhiva] [--obrisi-podatke]
```

- `--obrisi-podatke`: **pre** obrade, u jednoj transakciji, briše samo redove agenta (`Izvor = 'Agent'`) iz `tmpJobsDogadjaj`, `tmpJobsIstorija`, `tmpJobsPolje`, `tmpTeretnicaStavke`, `tmpTeretnica`, `tmpJobs` i `tmpDokument` (u `tmpDokument` se prvo raskidaju veze). Redovi `Alat` i `Provera`, `tmpSinonimi` i `tmpNHM` ostaju.
- `--izvor arhiva`: poruke se čitaju iz arhive (`arhiva\indeks.csv` i `.eml`), ne iz sandučeta – posle pražnjenja sandučeta to je jedini izvor. Bez ovoga se čita sanduče (samo čitanje).
- Uzimaju se poruke INBOX-a od UID-a N (do M), i iz foldera poslatih poruke posle nulte tačke; preskaču se sopstveni izveštaji agenta i mailovi bez priloga. Obrađuju se redom slanja, u delovima od po 20 mailova (svaki deo u posebnom procesu), kao `validate --upis`, sa privremenim stanjem (dosije i ponavljanja od nule).
- Pre obrade proverava prava (`planiranje.tmpNHM`, `dbo.Ponudba`); bez njih vraća kod 2 i čeka.

**Kako se pokreće pod nalogom agenta:** fajl `ponovna_obrada.zahtev` u folderu agenta (`D:\Cloude\Agenti\CimProvera`), sa jednim redom, npr.:

```
--od-uid 900 --izvor arhiva --obrisi-podatke
```

Fajl preuzima **zadatak obrade** (`Saobracaj\Agent CimProvera`) u svom sledećem prolazu, dakle samo dok je uključen (posle koraka 8); posle ponovne obrade isti prolaz nastavlja sa običnom obradom pošte. Ishod:

- fajl postaje `ponovna_obrada.gotovo`, sa redom `# <vreme> – završeno, kod N (detalji u logu)` (kod 0 = u redu);
- radni folder `D:\Cloude\Agenti\CimProvera\ponovna_obrada\<GGGGMMDD-SSmmss>\` (`eml\`, `stanje\`, `izvestaji\`, `obradjeno.txt`);
- u logu: `Ponovna obrada (samo upis): UID 900+, radni folder …; mail se ne šalje, stanje agenta se ne menja.` i `Ponovna obrada: N mailova sa prilozima.`

**Važno:** `--obrisi-podatke` briše podatke agenta i kada nema šta da se obradi. Zato Claude **prvo** proverava arhivu (ima li u `indeks.csv` poruka INBOX-a od UID 900 sa prilozima, koje nisu sopstveni izveštaji agenta). Posle pražnjenja sandučeta tu verovatno nema ničega – tada se ponovna obrada **ne pokreće**, Claude samo potvrđuje da nema šta da se obradi.
