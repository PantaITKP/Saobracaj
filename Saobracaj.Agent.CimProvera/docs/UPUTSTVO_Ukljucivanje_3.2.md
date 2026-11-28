# CimProvera 3.2.2 – uputstvo za uključivanje (korak po korak)

Ovo uputstvo je za korisnika. Svaki korak se radi tačno kako piše, jedan po jedan. Analize (logovi, izlazi, paketi) radi Claude.

**Stanje na dan 25.11.2026. u 10:40**
- Na serveru je **3.2.2** (`3.2.2+c6d2a7a`), a heš svih fajlova je proveren. Rezervna kopija 3.1: `D:\Cloude\Agenti\CimProvera\backup-pre-3.2.2-20261125-1040`.
- Zadatak obrade `Saobracaj\Agent CimProvera` je **isključen** (Disabled).
- Config servera nije menjan, a `CitanjeApi` je isključen (ključa u config-u nema, a podrazumevano je isključeno).
- Arhiviranje (07:10 i 15:10) radi dalje, od sada sa programom 3.2.2.
- Sanduče agenti@ je ispražnjeno 24.11. INBOX ima 0 poruka i arhiviran je do UID 899; INBOX.Sent je arhiviran do UID 6.

**Pravila za sve korake**

- Posle svakog koraka javi Claude-u: **„Uradio sam korak N“** i nalepi ili priloži ono što korak traži.
- Ako izlaz ne izgleda kao „uspeh“ iz uputstva, ili se pojavi crvena **GRESKA**: **stani i javi Claude-u**. Ne ponavljaj korak i ne idi dalje.
- Agent ne šalje nikome osim na agenti@kprevoz.co.rs (režim Test). Iz sandučeta agent ništa ne briše; sanduče prazni samo korisnik.
- Ključeve i lozinke unosiš samo kada skripta to traži (unos se ne vidi). Ne lepi ih u mail, chat ni u fajl.
- Koraci na serveru se ne rade u 07:10 i 15:10 (tada radi arhiviranje), osim ako korak kaže drugačije – sačekaj 5 minuta.

**Gde je šta (server 192.168.1.6)**

| Šta | Putanja |
|---|---|
| Folder agenta (program, skripte, config) | `D:\Cloude\Agenti\CimProvera` = `\\192.168.1.6\Cloude\Agenti\CimProvera` |
| Log agenta | `…\CimProvera\logs\CimProvera-GGGGMMDD.log` (npr. `CimProvera-20261125.log`) |
| Analize mailova | `…\CimProvera\Analiza\GGGG-MM-DD\` (`INDEKS.md`, `SAZETAK.md`, `rezultati.jsonl`, folder po mailu `NNN_HHmm_<naslov>\ANALIZA.md`) |
| Arhiva sandučeta | `…\CimProvera\arhiva\` (`indeks.csv`, `izvestaj.txt`, `INBOX\<UID>.eml`) – samo za čitanje |
| Nulta tačka | `…\CimProvera\nulta_tacka.txt` |
| Paketi za Claude | `…\CimProvera\_Paket\Claude_Agent_<od>_<do>.zip` |
| Izlaz komandi pod nalogom agenta | `…\CimProvera\komanda.izlaz.txt` (prepisuje se pri svakoj komandi) |
| Stanje agenta | `C:\ProgramData\Saobracaj\CimProvera\stanje\` (samo administrator i svc_cimprovera) |

**Kao koji korisnik:**
- **Laptop, SSMS:** prijava kao administrator baze (isti nalog kao za OP_913/OP_920).
- **Server, „PowerShell kao administrator“:** tvoj administratorski nalog na serveru. Komande koje moraju da rade pod nalogom agenta `svc_cimprovera` same predaju posao zadatku arhiviranja, koji radi pod tim nalogom. Lozinku tog naloga niko ne zna i ne treba ti.

**Kako se otvara „PowerShell kao administrator“ na serveru:** Start → upiši `PowerShell` → desni klik na „Windows PowerShell“ → „Run as administrator“ → Yes. Komandu nalepiš desnim klikom i pritisneš Enter.

**Slova sa kvačicama:** skripte pišu bez kvačica. Izlaz programa ima kvačice; na ekranu PowerShell-a mogu izgledati čudno (npr. `UKLJUÄŒIVANJE`). To nije greška – fajl sa izlazom je ispravan.

---

## Korak 1 – SQL skripte

**Sve skripte koje 3.2.2 traži su već izvršene. U ovom koraku ne pokrećeš nijednu skriptu, samo (ako želiš) proveru.** Claude je 25.11. u 10:45 proverio bazu `Perftech_Beograd` na `KPSRV-NOVI\SQLEXPRESS2008K`:

| Skripta | Šta radi | Stanje |
|---|---|---|
| OP_918 | tabela događaja `tmpJobsDogadjaj` | izvršena |
| OP_919 | kolona `Izvor`, zamenjena teretnica | izvršena |
| OP_920 | `Izvor` = 'Provera', prevod stanica | izvršena |
| OP_921 | pravo čitanja `planiranje.OP_Stanice` za svc_cimprovera | izvršena |
| OP_922 | `VrstaPosla`, `StanjeGrupe1/2`, `Grupa` (samo tmp tabele) | izvršena |
| OP_923 | dopuna `OP_Stanice` (Hulín, ID 1712) – odobrena izuzetno 24.11. | izvršena |
| OP_924 | `Tara1/Tara2` u `tmpJobs` dozvoljavaju NULL | izvršena |

Prava naloga svc_cimprovera (OP_913 i OP_921) postoje za sve tabele koje 3.2.2 čita i piše.

**Provera (samo čitanje, nije obavezna):**
- **Gde i kao ko:** laptop, SSMS, administrator baze.
- **Postupak:**
  1. Connect → Server name: `192.168.1.6\SQLEXPRESS2008K`.
  2. File → Open → File… → `C:\Users\Stefan\Desktop\Claude outputs\Provera_SQL_3.2.2.sql`.
  3. U padajućem spisku baza izaberi **`Perftech_Beograd`**.
  4. Execute (F5). Skripta ništa ne menja.
- **Uspeh:** prva tabela ima 7 redova i u koloni „Izvrseno“ svuda piše **DA**; u drugoj tabeli je svuda **ImaSelect = 1**.
- **Ako nije:** bilo koje „NE“, 0 ili crvena poruka → **stani i javi Claude-u** (slika ekrana).
- **Claude-u:** „Uradio sam korak 1“ (ili „preskočio sam proveru“).

## Korak 2 – Claude API ključ, probni poziv, uključivanje

### 2a. API ključ pod svc_cimprovera (`Instaliraj.ps1 -PostaviApiKljuc`)

- **Gde i kao ko:** server, PowerShell kao administrator. Ključ (iz Claude Console) imaš spreman za lepljenje.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Instaliraj.ps1" -PostaviApiKljuc
  ```

- Kada skripta pita „API kljuc (desni klik = nalepi; ne prikazuje se)“, nalepi ključ desnim klikom i pritisni Enter. Na ekranu se ništa ne vidi, i tako treba.
- Šta skripta radi:
  - ključ preda zadatku arhiviranja, koji radi pod `svc_cimprovera`;
  - agent ga šifruje (DPAPI, samo za taj nalog) u `ApiKljuc.dpapi`;
  - privremeni fajl se odmah briše.
- Lozinka naloga i ostale tajne se ne menjaju. Traje 1–5 min, jer zadatak arhiviranja radi i svoje arhiviranje.
- **Uspeh:** `OK  kljuc sifrovan u ApiKljuc.dpapi (citaju ga samo administratori i servisni nalog); privremeni zahtev je obrisan`.
- **Ako nije:** „GRESKA Kljuc nije unet.“, „GRESKA agent nije preuzeo zahtev za 30 min …“ ili „GRESKA ApiKljuc.dpapi nije napravljen“ → **stani i javi Claude-u** (ključ ne šalji).
- **Fajl:** `ApiKljuc.dpapi` u folderu agenta – šifrovan; ne otvaraj ga i ne šalji ga nikome.
- **Claude-u:** „Uradio sam korak 2a“ + samo poslednji zeleni red (**nikad ključ**).

### 2b. Probni poziv pod nalogom agenta (`--proba-api`)

- **Gde i kao ko:** server, PowerShell kao administrator.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Pokreni-KaoServis.ps1" -Komanda proba-api
  ```

- **Uspeh:** u izlazu stoje `ključ učitan: da` i `probni poziv: uspešan`, a na kraju „Gotovo (kod 0).“ Jedan probni poziv troši zanemarljivo malo.
- **Ako nije:**
  - `ključ učitan: ne`, ili „Komanda … nije dozvoljena …“ → **stani i javi Claude-u**;
  - `probni poziv: greška <HTTP kod i poruka>` → **stani i javi Claude-u**. Ako greška govori o mreži (timeout, „unable to connect“, proxy, TLS), Claude će tražiti da prvo uradiš korak 3.
- **Fajl:** `komanda.izlaz.txt`.
- **Claude-u:** „Uradio sam korak 2b“.

### 2c. Uključivanje čitanja preko API-ja (`Instaliraj.ps1 -UkljuciApi`)

- **Gde i kao ko:** server, PowerShell kao administrator. Radi se tek posle uspešnog 2b.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Instaliraj.ps1" -UkljuciApi
  ```

- **Uspeh:** `OK  CitanjeApi = Ukljuceno (vazi od sledeceg prolaza agenta)`. Zadatak obrade je i dalje isključen, pa se na API ništa ne šalje dok se ne uradi korak 8. Arhiviranje ne čita dokumente i ne koristi API.
- **Ako nije:** „GRESKA nema ApiKljuc.dpapi - prvo -PostaviApiKljuc.“ → **stani i javi Claude-u**.
- **Fajl:** u `Saobracaj.Agent.CimProvera.exe.config` se dodaje ili menja samo red `CitanjeApi`.
- **Claude-u:** „Uradio sam korak 2c“.

## Korak 3 – provera mreže do API-ja (`Proveri-MrezuApi.ps1`)

- **Gde i kao ko:** server, PowerShell kao administrator.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Proveri-MrezuApi.ps1"
  ```

- Šta skripta radi:
  - sama pravi jednokratni zadatak pod `svc_cimprovera` (bez lozinke);
  - šalje jedan HTTPS zahtev na `https://api.anthropic.com/v1/messages` **bez ikakvog ključa** (samo TLS 1.2);
  - odmah briše zadatak.

  Ključ se ne čita i ništa se ne troši.
- **Uspeh:**

  ```
  Nalog: <SERVER>\svc_cimprovera, racunar <SERVER>, …
  netsh winhttp show proxy: …
  WinHTTP proxy: nema (direktno)          (ili DA: <adresa>)
  .NET podrazumevani proxy za https://api.anthropic.com/v1/messages: nema (direktno)   (ili DA: <adresa>)
  HTTP kod: 401 ({"type":"error","error":{"type":"authentication_error", …})
  ZAKLJUCAK: MREZA I TLS 1.2 RADE: api.anthropic.com odgovara (401 bez kljuca je ocekivan).
  ```

  Kod **401 je dobar znak**: server je stigao do API-ja, a ključa u ovoj proveri namerno nema.
- **Ako nije:**
  - red `ZAKLJUCAK: NE RADI …` ili `ZAKLJUCAK: NEOCEKIVAN ODGOVOR …` → **stani i javi Claude-u**;
  - žuto „PAZNJA jednokratni zadatak pod svc_cimprovera nije napravljen“ i „(NIJE svc_cimprovera …)“: provera je urađena pod tvojim nalogom. Javi Claude-u, on odlučuje da li je to dovoljno.
- **Fajl:** `\\192.168.1.6\Cloude\Agenti\CimProvera\mreza_api.txt`.
- **Claude-u:** „Uradio sam korak 3“.

## Korak 4 – test veza pod nalogom agenta (`--test-veze`)

Program mora da radi pod nalogom `svc_cimprovera`, jer su lozinka sandučeta, konekcija i ključevi šifrovani za taj nalog. Komandu zato izvršava zadatak arhiviranja preko `Pokreni-KaoServis.ps1`.
- Ništa se ne šalje: SMTP se samo prijavi i odjavi.
- Pošta se ne obrađuje, a zadatak obrade se ne dira.

- **Gde i kao ko:** server, PowerShell kao administrator.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Pokreni-KaoServis.ps1" -Komanda test-veze
  ```

- **Uspeh** (traje do 2 min; u fajlu su redovi sa kvačicama):

  ```
  Nalog: agenti@kprevoz.co.rs, režim Test, izveštaji (Test) na agenti@kprevoz.co.rs
  OK    pravila D:\Cloude\Agenti\CimProvera\pravila\cim_validation_rules.json
  OK    šablon …
        OCR probne slike: "FRACHTBRIEF CIM 3212"
  OK    OCR (Tesseract, …)
  OK    Syncfusion ključ (Word → PDF): učitan (D:\Cloude\Agenti\CimProvera\Syncfusion.dpapi)
        dolazni: INBOX (0 poruka)
        odlazni: INBOX.Sent (0 poruka)
  OK    IMAP mail.kprevoz.co.rs:993
  OK    SMTP mail.kprevoz.co.rs:465
  OK    upis u bazu: nalog …\svc_cimprovera, baza Perftech_Beograd, prava na tmp tabele i šifarnike postoje
  ```

  Na kraju piše zeleno „Gotovo (kod 0).“ Najvažniji red je **`OK    Syncfusion ključ (Word → PDF): učitan (…)`**.
- **Samo ako Syncfusion ključ NIJE učitan.** Red tada počinje sa `PAŽNJA Syncfusion ključ (Word → PDF):`, a nastavlja se sa „fajl … ne može da se dešifruje pod nalogom svc_cimprovera …“ ili „nije podešen …“. Postupak:
  1. Pripremi Syncfusion ključ (isti kao u aplikaciji Saobracaj).
  2. Server, PowerShell kao administrator:

     ```
     powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Instaliraj.ps1" -ObradaIskljucena -SaSyncfusion
     ```

  3. Skripta pita **lozinku sandučeta agenti@** i **Syncfusion ključ**; nijedno se ne vidi dok kucaš. Desni klik = nalepi.
  4. Uspeh se vidi po tri reda:
     - „zadatak 'Saobracaj\Agent CimProvera' napravljen sa novom lozinkom i ISKLJUCEN“;
     - u testu `OK    Syncfusion ključ (Word → PDF): učitan (…)`;
     - na kraju „GOTOVO. Obrada poste je ISKLJUCENA; arhiviranje radi u 07:10 i 15:10.“
  5. Ponovi komandu iz ovog koraka (`-Komanda test-veze`).
  6. **Važno:** `-ObradaIskljucena` daje nalogu svc_cimprovera novu lozinku, pa API ključ iz koraka 2a više ne važi. **Posle toga ponovi korake 2a, 2b i 2c.**
- **Ako nije uspelo:** bilo koji red `GREŠKA` (IMAP, SMTP, OCR, pravila), `PAŽNJA upis u bazu`, ili „GRESKA Zadatak nije preuzeo komanda.zahtev za 10 min“ → **stani i javi Claude-u**.
- **Fajl:** `komanda.izlaz.txt`.
- **Claude-u:** „Uradio sam korak 4“. Claude čita `komanda.izlaz.txt`; ako ga ne vidi, nalepi izlaz sa ekrana.

## Korak 5 – provera sandučeta (`Proveri-Sanduce.ps1`)

Proverava, **samo čitanjem**, da li je sanduče spremno: folderi se otvaraju samo za čitanje, ništa se ne briše, ne označava i ne šalje. Sanduče je ispražnjeno 24.11., a arhiviranje od 25.11. u 07:10 potvrđuje da ima 0 poruka.

- **Gde i kao ko:** server, PowerShell kao administrator. Radi se pre uključivanja prosleđivanja.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Proveri-Sanduce.ps1"
  ```

- **Uspeh** – prvi red izlaza je tačno `SPREMNO ZA UKLJUČIVANJE: DA`, na primer:

  ```
  SPREMNO ZA UKLJUČIVANJE: DA
  Provera sandučeta agenti@kprevoz.co.rs – 2026-11-25 … (samo čitanje: …)
  INBOX: poruka 0; UIDVALIDITY 1794489150 – u stanju agenta 1794489150 (isto), u arhivi 1794489150 (isto); UIDNEXT 900 – prvi novi mail dobija UID 900, treba ≥ 900 (poslednji arhiviran UID 899, obrađen 846): da
  INBOX.Sent: poruka 0; UIDVALIDITY 1794489155 – u stanju agenta 1794489155 (isto), u arhivi 1794489155 (isto); UIDNEXT 7
  ```

  Na kraju piše zeleno „SPREMNO: DA - sanduce je spremno za ukljucivanje.“ UIDNEXT može biti i veći od 900; to nije greška.
- **Ako nije:** prvi red `SPREMNO ZA UKLJUČIVANJE: NE` sa razlozima ispod, crveno „SPREMNO: NE“ ili „Provera nije uradjena“, ili bilo koji red sa **PAŽNJA** → **stani i javi Claude-u**. Najvažniji razlozi su:
  - promenjen UIDVALIDITY: folder je obrisan i napravljen ponovo, a folder se nikad ne briše, prazne se samo poruke;
  - UIDNEXT manji od 900.
- **Fajl:** `komanda.izlaz.txt` i `provera_sanduceta.txt` u folderu agenta.
- **Claude-u:** „Uradio sam korak 5“.

## Korak 6 – suva provera uključivanja (`Ukljuci-TestRezim.ps1 -Suvo`)

Samo provera – ništa se ne menja, ništa se ne uključuje.

- **Gde i kao ko:** server, PowerShell kao administrator.
- **Komanda:**

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Ukljuci-TestRezim.ps1" -Suvo
  ```

- **Uspeh** (redosled kao na ekranu):

  ```
  === Agent: D:\Cloude\Agenti\CimProvera (program 3.2.2…, jezgro 3.2.2…) - SUVO, nista se ne menja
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
      … → nulta tačka INBOX UID 899
      [SUVO – ništa nije upisano] … – nulta tačka Test režima: agenti@kprevoz.co.rs INBOX UID 899 (UIDVALIDITY 1794489150), INBOX.Sent UID 6; …
        INBOX: poslednji obrađen UID 846 → 899
        INBOX.Sent: poslednji obrađen UID 6 → 6
  SUVO - nista nije promenjeno. Za ukljucivanje pokrenuti skriptu bez -Suvo.
  ```

  Proveri četiri stvari:
  - **program i jezgro 3.2.2**;
  - **nulta tačka INBOX 899 / INBOX.Sent 6**;
  - **Rezim = Test**;
  - žuti red **„CitanjeApi = Ukljuceno“** – ovde je žuto očekivano, jer je API uključen u koraku 2c.
- **Ako nije:** bilo koja crvena **GRESKA** (skripta tada piše i „Nista nije ukljuceno.“), verzija koja nije 3.2.2, nulta tačka koja nije 899 / 6, „Nulta tačka NIJE postavljena“, ili „CitanjeApi iskljuceno“ → **stani i javi Claude-u**.
- **Fajl:** ne pravi se.
- **Claude-u:** „Uradio sam korak 6“ + ceo izlaz sa ekrana (označi sve i kopiraj).

## Korak 7 – prosleđivanje priprema@ → agenti@ (radiš ti)

- **Gde i kao ko:** tamo gde je prosleđivanje i ranije podešavano (podešavanja sandučeta priprema@), tvojim nalogom.
- **Postupak:**
  1. Neposredno pre uključivanja **zapiši vreme** na minut, u obliku `GGGG-MM-DD SS:MM` (npr. `2026-11-25 11:30`). Ako nisi siguran, zapiši minut ranije, nikad kasnije.
  2. Ne uključuj prosleđivanje oko 07:10 ni oko 15:10 (tada radi arhiviranje) – sačekaj par minuta.
  3. Uključi prosleđivanje priprema@ → agenti@.
- **Uspeh:** prvi prosleđen mail se vidi u sandučetu agenti@ (Outlook).
- **Ako nije:** mailovi ne stižu na agenti@ ni posle 15 min → javi Claude-u.
- **Fajl:** ne pravi se.
- **Claude-u:** „Uradio sam korak 7, prosleđivanje uključeno u 2026-11-25 11:30“ (tvoje vreme).

## Korak 8 – uključivanje Test režima (`Ukljuci-TestRezim.ps1 -PrvaPorukaOd`)

- **Gde i kao ko:** server, PowerShell kao administrator.
- **Komanda** – vreme iz koraka 7, tačno u obliku `GGGG-MM-DD SS:MM`, pod navodnicima:

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Ukljuci-TestRezim.ps1" -PrvaPorukaOd "2026-11-25 11:30"
  ```

- Skripta prvo pokaže iste provere kao u koraku 6, pa pita: „Ukljuciti Test rezim (arhiviranje -> nulta tacka -> zadatak obrade UKLJUCEN)? Upisite DA“. Upiši `DA` (velikim slovima) i pritisni Enter.
- **Uspeh** (redom):
  - `=== 3. Arhiviranje sada …`: redovi `... HH:mm:ss Running` (do nekoliko minuta), sadržaj `arhiva\izvestaj.txt` i `OK  arhiviranje zavrseno`;
  - `=== 4. Nulta tacka …`:
    - `Prva prosleđena poruka od: 25.11.2026 11:30 → nulta tačka INBOX UID 899`;
    - red `… nulta tačka Test režima: agenti@kprevoz.co.rs INBOX UID 899 (UIDVALIDITY 1794489150), INBOX.Sent UID 6; …; rezervna kopija stanja: …`;
    - `INBOX: poslednji obrađen UID 846 → 899`;
    - `OK  nulta tacka upisana (nulta_tacka.txt)`;
  - `=== 5. …`: `OK  ne postoji` (ili `OK  SLANJE_ZAUSTAVLJENO uklonjen`);
  - `=== 6. …`: `OK  zadatak ukljucen i pokrenut`, zatim „ceka se prvi prolaz (do 3 min) …“ i do 15 redova loga, na primer:
    - `Program 3.2.2…`;
    - `Čitanje preko API-ja: uključeno …`;
    - `Prekidač: režim Test – slanje isključivo na agenti@kprevoz.co.rs …`;
    - `INBOX (dolazni): novih poruka N`;
    - `Kraj: obrađeno N poruka …`;
  - zeleno `GOTOVO. Test rezim je UKLJUCEN …` i red „Nulta tacka (za ODLUKE 15): …“.
- **Kako se vidi da zadatak radi** (bilo koji od dva načina):
  - Task Scheduler (Start → `taskschd.msc`) → Task Scheduler Library → Saobracaj → **Agent CimProvera**:
    - Status je „Ready“ ili „Running“;
    - „Last Run Time“ se menja na svaka 2 minuta;
    - „Last Run Result“ je „The operation completed successfully. (0x0)“.
  - PowerShell:

    ```
    Get-ScheduledTaskInfo -TaskPath '\Saobracaj\' -TaskName 'Agent CimProvera' | Format-List LastRunTime, LastTaskResult, NextRunTime
    ```

    Dobro je kada je `LastTaskResult : 0` i `LastRunTime` mlađe od 3 minuta.
- **Ako nije:** crvena GRESKA (skripta piše „Nista nije ukljuceno.“), nulta tačka INBOX koja nije 899, u logu `ERROR`, ili `LastTaskResult` različit od 0 → **stani, pokreni korak 11 ako je zadatak uključen, i javi Claude-u**.
- **Fajl:** novi red u `nulta_tacka.txt`; rezervna kopija stanja u `C:\ProgramData\Saobracaj\CimProvera\stanje\arhiva\pre-nulte-tacke-<vreme>\`.
- **Claude-u:** „Uradio sam korak 8“ + ceo izlaz sa ekrana.

## Korak 9 – prvi log i analiza (radi Claude)

- Claude čita sa laptopa, preko share-a:
  - **log:** `\\192.168.1.6\Cloude\Agenti\CimProvera\logs\CimProvera-GGGGMMDD.log` (današnji datum);
  - **analize:** `\\192.168.1.6\Cloude\Agenti\CimProvera\Analiza\GGGG-MM-DD\` – `INDEKS.md`, `SAZETAK.md`, `rezultati.jsonl` i folderi po mailu `NNN_HHmm_<naslov>\` (ANALIZA.md, rezultat.json, PRIMER, odgovor.html);
  - **nulta tačka:** `\\192.168.1.6\Cloude\Agenti\CimProvera\nulta_tacka.txt`;
  - **potrošnja API-ja:** `\\192.168.1.6\Cloude\Agenti\CimProvera\` → dnevnik API-ja (Claude ga nalazi; ključ se nigde ne upisuje).
- Poslovi koje agent otvori su u `planiranje.tmpJobs` sa **`Izvor = 'Agent'`**. Redovi `Izvor = 'Provera'` sa laptopa (ID 1623–1674) ostaju dok ne pregledaš forme.
- Ti u Outlook-u pogledaj da odgovori agenta stižu **samo** na agenti@.
- **Ako Claude ne vidi share:** kopiraj današnji log na laptop i uradi korak 10 za današnji dan.
- **Claude-u:** „Prvi prolaz je prošao, pročitaj log i analizu za GGGG-MM-DD.“

## Korak 10 – paket za Claude, svaki dan (`Napravi-Paket.ps1`)

- **Gde i kao ko:** server, PowerShell; administrator nije obavezan.
- **Komanda** – datum od kog se pakuje, u obliku `GGGG-MM-DD`, obično jučerašnji dan (paket ide do danas):

  ```
  powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Napravi-Paket.ps1" -Od 2026-11-25
  ```

  Po potrebi dodaj i `-Do 2026-11-26`.
- **Uspeh:** `Paket: D:\Cloude\Agenti\CimProvera\_Paket\Claude_Agent_2026-11-25_2026-11-26.zip (N mailova, X MB)`. Ispod mogu da stoje napomene, npr. da originali preko 300 MB nisu u paketu.
- **Ako nije:** „AnalizaFolder je isključen“, „Upotreba: paket-claude …“ (pogrešan oblik datuma) ili crvena greška → javi Claude-u.
- **Fajl:** zip iz reda „Paket:“ (bez lozinki, DPAPI fajlova i konekcije).
- **Claude-u:** „Paket za GGGG-MM-DD“ + priloži zip.

## Korak 11 – hitno isključivanje (`Iskljuci-Hitno.ps1`)

Pokreni ga kada god nešto izgleda pogrešno (npr. odgovor stigne bilo kome osim agenti@) ili kada Claude tako kaže.

- **Gde i kao ko:** server, PowerShell kao administrator.
- **Komanda** – radi odmah, bez pitanja:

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
- **Ako nije:**
  - `GRESKA` kod tačke 2: Task Scheduler → Saobracaj → Agent CimProvera → desni klik **End**, pa **Disable**;
  - `GRESKA` kod tačke 3: Task Manager → završi `Saobracaj.Agent.CimProvera.exe` (ne onaj koji radi „arhiviraj“).

  Zatim javi Claude-u.
- **Ponovno uključivanje** je samo po dogovoru sa Claude-om. Korak 8 daje novu nultu tačku, a mailovi koji su stigli dok je agent bio isključen se ne obrađuju.
- **Fajl:** `SLANJE_ZAUSTAVLJENO` u folderu agenta.
- **Claude-u:** „Uradio sam korak 11“ + izlaz sa ekrana.

---

## Vraćanje na 3.1 (samo po dogovoru sa Claude-om)

Rezervna kopija je `D:\Cloude\Agenti\CimProvera\backup-pre-3.2.2-20261125-1040`. U njoj su exe, pdb, Jezgro dll/pdb, IZMENE.md i kopija config-a. Postupak:
1. Prvo korak 11.
2. Zatim kopiraj fajlove iz tog foldera nazad u folder agenta. Config se ne vraća, jer nije menjan.
3. Skripte `Pokreni-KaoServis.ps1`, `Proveri-MrezuApi.ps1` i `Proveri-Sanduce.ps1` mogu da ostanu.

## Ako agent javi promenu UIDVALIDITY

Znaci su:
- na agenti@ stigne „[CimProvera] Upozorenje: uidvalidity-INBOX“ (ili `-INBOX.Sent`);
- ili u logu piše `INTERNO: UIDVALIDITY foldera … se promenio`.

To znači da je folder na serveru obrisan i napravljen ponovo. Agent taj folder tada **ne obrađuje** – ni ispočetka ni preskakanjem. Poruke ostaju u sandučetu, a arhiviranje ih i dalje čuva.

Šta radiš:
1. Uradi korak 11 i javi Claude-u.
2. Posle toga, po dogovoru, pokreni ponovo `Ukljuci-TestRezim.ps1` (korak 8). On postavlja novu nultu tačku za novi UIDVALIDITY.

## Ponovna obrada od nulte tačke

Radi se **samo kada Claude to traži**. Ponovna obrada samo upisuje u `planiranje.tmp*` – ne šalje nijedan mail i ne menja stanje agenta.

**Komanda** (`Saobracaj.Agent.CimProvera.exe`):

```
ponovna-obrada --od-uid N [--do-uid M] [--izvor arhiva] [--obrisi-podatke]
```

- **`--obrisi-podatke`:**
  - pre obrade, u jednoj transakciji, briše samo redove agenta (`Izvor = 'Agent'`) iz `tmpJobsDogadjaj`, `tmpJobsIstorija`, `tmpJobsPolje`, `tmpTeretnicaStavke`, `tmpTeretnica`, `tmpJobs` i `tmpDokument`;
  - u `tmpDokument` se prvo raskidaju veze;
  - redovi `Alat` i `Provera`, `tmpSinonimi` i `tmpNHM` ostaju.
- **`--izvor arhiva`:** poruke se čitaju iz arhive (`arhiva\indeks.csv` i `.eml`), ne iz sandučeta. Posle pražnjenja sandučeta to je jedini izvor. Bez ove opcije se čita sanduče (samo čitanje).
- **Šta se obrađuje:**
  - poruke INBOX-a od UID-a N (do M), i iz foldera poslatih poruke posle nulte tačke;
  - preskaču se sopstveni izveštaji agenta i mailovi bez priloga;
  - redosled je redosled slanja, u delovima od po 20 mailova (svaki deo u posebnom procesu), kao `validate --upis`, sa privremenim stanjem (dosije i ponavljanja od nule).
- **Pre obrade** proverava prava (`planiranje.tmpNHM`, `dbo.Ponudba`); bez njih vraća kod 2 i čeka.

**Kako se pokreće pod nalogom agenta:** u folderu agenta (`D:\Cloude\Agenti\CimProvera`) napravi fajl `ponovna_obrada.zahtev` sa jednim redom, npr.:

```
--od-uid 900 --izvor arhiva --obrisi-podatke
```

Fajl preuzima **zadatak obrade** (`Saobracaj\Agent CimProvera`) u svom sledećem prolazu, dakle samo dok je zadatak uključen (posle koraka 8). Posle ponovne obrade isti prolaz nastavlja sa običnom obradom pošte.

**Ishod:**
- fajl postaje `ponovna_obrada.gotovo`, sa redom `# <vreme> – završeno, kod N (detalji u logu)` (kod 0 = u redu);
- radni folder je `D:\Cloude\Agenti\CimProvera\ponovna_obrada\<GGGGMMDD-SSmmss>\` (`eml\`, `stanje\`, `izvestaji\`, `obradjeno.txt`);
- u logu stoje `Ponovna obrada (samo upis): UID 900+, radni folder …; mail se ne šalje, stanje agenta se ne menja.` i `Ponovna obrada: N mailova sa prilozima.`

**Važno:** `--obrisi-podatke` briše podatke agenta i kada nema šta da se obradi. Zato Claude **prvo** proverava arhivu: da li u `indeks.csv` ima poruka INBOX-a od UID 900 sa prilozima, koje nisu sopstveni izveštaji agenta. Ako tu nema ničega, ponovna obrada se **ne pokreće**, a Claude samo potvrđuje da nema šta da se obradi.
