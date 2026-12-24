# Mobile – Saobracaj (desktop strana mobilne aplikacije)

Dorade su u `Mobile/Claude/0nn_*.md` (zadatak, izmene, testiranje, otvorena pitanja). Server je kPrevozKP
(`C:\Users\Stefan\source\repos\kPrevozKP`, ugovor `Docs\integracija-saobracaj.md`).

**Gde se radi (od 24.12.2026):** samo glavni folder `C:\Users\Stefan\source\repos\Saobracaj`, grana **`master`**. Folder `Saobracaj_mobile` i grana
`mobile` više ne postoje (pominju se samo u starim zadacima 007–015). Pre rada i pre push-a: `git pull --ff-only origin master`, push bez `--force`.
Dva Code razgovora ne rade istovremeno u istom folderu; ako je paralelni rad neophodan, jedan privremeni worktree koji se briše odmah posle spajanja.

## Podešavanja (`Lozinke.config` pored `Saobracaj.exe`, nije u git-u)

| Ključ | Značenje |
|---|---|
| `KpServer:Enabled` | `true` = nove funkcije (objava turnusa, zahtevi zaposlenih, odluka o slobodnim danima / GO sa obaveštenjem). Bez njega sve radi kao pre. |
| `KpServer:BaseUrl` | Adresa servera. Podrazumevano `http://localhost:5000` (razvoj); računari u firmi: `http://192.168.1.6:5000` (KPSRV-NOVI, samo mreža firme). |
| `KpServer:TestSamoZaposleni` | **Samo za razvoj i test.** Spisak DeSifra (npr. `298,131`): novi tok važi samo za te zaposlene, ostali idu starim putem. |

## Release računari sa četom (021)

Čet je za sve korisnike, a novi tok turnusa i zahteva samo za 298 i 131. Ceo postupak: `Claude/021_2026-12-24_release-racunari-cet.md`, „Uputstvo za Stefana”.

1. Računar: .NET Framework 4.8 i Microsoft Edge WebView2 Runtime; `http://192.168.1.6:5000/api/ping` mora da se otvori.
2. Kopirati ceo `Saobracaj\bin\x86\Release` (sa `runtimes` i `Saobracaj.exe.config`) **bez `Lozinke.config`**.
3. U `Lozinke.config` pored `Saobracaj.exe` dodati tri ključa iz `Lozinke.config.release-primer`: `KpServer:Enabled`, `KpServer:BaseUrl`,
   `KpServer:TestSamoZaposleni`. Bez trećeg novi tok važi za sve zaposlene.
4. Provera: posle prijave ikonice čet i zvonce nisu sive i poruka stiže u oba smera. Log: `%LOCALAPPDATA%\Saobracaj\Logs\KpServer-<datum>.log`.

Korisnik bez `DeSifra` u `Korisnici` nema čet. Bez servera Saobracaj radi normalno, sa sivim ikonicama.

## Prelazak na produkciju – obavezno

1. **Obrisati `KpServer:TestSamoZaposleni`** iz `Lozinke.config` na svakom računaru, inače novi tok (obaveštenja zaposlenima,
   odsustvo u turnusu) radi samo za test naloge.
2. Pokrenuti SQL skripte planiranja koje dorade traže, redom, ako već nisu: `OP_078_Odsustvo_iz_zahteva.sql` (010),
   `OP_079_Odsustvo_iz_zahteva_pun_DOPUST.sql` (011), `OP_080_Odluke_u_procedurama_i_zakljucavanje.sql` (015 – procedure odluke
   i zaključavanje dana; bez nje Saobracaj ne može da odluči o zahtevu). Ugovor za server: `Mobile/UGOVOR_odluke.md`.
   `OP_081_Turnus_vrste_i_parovi.sql` (017 – vrste turnusa „Na poziv” i „Dežurstvo 24h”, potvrđeni radni dani, parovi, pogled
   `OP_vTurnusZaposlenogDan`; izvršena na Perftech_Beograd 22.12.2026). Ugovor za server: `Mobile/UGOVOR_turnusi_vrste.md`.
3. Test obaveštenja (`dbo.Notifikacije` sa „[TEST]”) i test zahteve (napomena „[TEST]”) ukloniti po spisku iz odeljaka
   „Testiranje” dorada 009, 010, 011 i 012 – to radi korisnik, ne Claude. Posebno:
   - zahtevi za izmenu smene sa slobodnim danom (`planiranje.Mobile_TurnusZahtev` #1 – povučen, #2 – odobren, dan 27.01.2027
     u planu je „Slobodan” bez reda u `OP_Odsustvo`) – od 011 se slobodan dan traži samo kroz zahtev za odsustvo;
   - test odsustva iz zahteva (`planiranje.OP_Odsustvo` sa napomenom „Zahtev #6382 …”, „Zahtev #6386” i „Zahtev #6387” (012), 298) brišu se
     odlukom o zahtevu („Odbij” naknadno u „Mobilni obrada”), ne na Osoblju; od 015 su njihovi dani zaključani
     (`planiranje.OP_TurnusPlanDanZakljucan` ID 3–9, i za izmene smene #2 i #14) i otključavaju se samo tim naknadnim odbijanjem
     („Zahtevi zaposlenih” → „Odobreni – naknadno odbijanje” za #2 i #14);
   - dan plana 8992 (298, 18.01.2027, pravilo 15 „12h dan ili noć”): na Turnusima desni klik → „Vrati na plan”,
     kada kPrevozKP završi ručnu proveru forme sa varijantama.
   - 017: test turnusi 36–38 („[TEST] 017 …”), parovi #1 (PAR) i #2 (NASLEDNIK) – na Turnusima, kartica „Parovi”, „Zatvori”;
     potvrde radnog dana 3 i 4 (298); 131 je dodat u planiranje (napomena „[TEST] 017”) – vratiti 298 na stvarni turnus na Osoblju
     i zatvoriti/ukloniti 131 radi korisnik. Spisak: `Mobile/Claude/017_…md`, „Testiranje”.
