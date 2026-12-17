# Mobile – Saobracaj (desktop strana mobilne aplikacije)

Dorade su u `Mobile/Claude/0nn_*.md` (zadatak, izmene, testiranje, otvorena pitanja). Server je kPrevozKP
(`C:\Users\Stefan\source\repos\kPrevozKP`, ugovor `Docs\integracija-saobracaj.md`).

## Podešavanja (`Lozinke.config` pored `Saobracaj.exe`, nije u git-u)

| Ključ | Značenje |
|---|---|
| `KpServer:Enabled` | `true` = nove funkcije (objava turnusa, zahtevi zaposlenih, odluka o slobodnim danima / GO sa obaveštenjem). Bez njega sve radi kao pre. |
| `KpServer:TestSamoZaposleni` | **Samo za razvoj i test.** Spisak DeSifra (npr. `298,131`): novi tok važi samo za te zaposlene, ostali idu starim putem. |

## Prelazak na produkciju – obavezno

1. **Obrisati `KpServer:TestSamoZaposleni`** iz `Lozinke.config` na svakom računaru, inače novi tok (obaveštenja zaposlenima,
   odsustvo u turnusu) radi samo za test naloge.
2. Pokrenuti SQL skripte planiranja koje dorade traže (npr. `OP_078_Odsustvo_iz_zahteva.sql`, dorada 010), ako već nisu.
3. Test obaveštenja (`dbo.Notifikacije` sa „[TEST]”) i test zahteve (napomena „[TEST]”) ukloniti po spisku iz odeljaka
   „Testiranje” dorada 009 i 010 – to radi korisnik, ne Claude.
