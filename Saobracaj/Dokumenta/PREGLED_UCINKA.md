# Pregled učinka radnika (`frmPregledUcinka`)

Dokument za dalji razvoj forme. Stanje na dan 12.12.2026.

## 1. Cilj

Pregled rada više radnika za period od–do, bez RDLC izveštaja `Zarada.rdlc`, koji se sporo otvara. Podaci dolaze iz evidencije rada.

## 2. Status

| Stavka | Stanje |
|---|---|
| Forma napisana | da |
| Kompajliranje (Debug, x86) | prolazi |
| Pokretanje u aplikaciji | **nije provereno** |
| Brzina u odnosu na stari izveštaj | nije izmerena |
| Commit | nije urađen |

## 3. Fajlovi

| Fajl | Šta sadrži |
|---|---|
| `Saobracaj\Dokumenta\frmPregledUcinka.cs` | cela forma, pisana u kodu (nema Designer) |
| `Saobracaj\MainP.NoviIzgled.cs` | `DodajPregledUcinka()`, dugme posle „Izvestaj zarade“ |
| `Saobracaj\Saobracaj.csproj` | `Compile Include` za novu formu |
| `Saobracaj\Dokumenta\UcinakPodaci.cs` | `UcinakRadnik` i jedan upit za sve čekirane: smene sa stavkama (red po stavci) |
| `Saobracaj\Dokumenta\frmUcinakGantogram.cs` | dugme **Gantogram** (12.12.2026): `GanttPanel` iz planiranja, red = radnik, traka = smena |
| `Saobracaj\Dokumenta\frmUcinakDashboard.cs`, `UcinakDashboard.cs` | dugme **Dashboard** (12.12.2026): GDI+ kao `NajaveDashboard`/`KvaroviDashboard` |

Meni: Evidencija rada → **Pregled ucinka**. Pristup ima samo `admin`, kao i stari izveštaj.

Napomena: `Saobracaj.csproj` je i pre ovog rada imao necommit-ovane izmene (obrisane reference i fajlovi). Pregledati pre commit-a.

Kompajliranje bez diranja `bin` foldera:

```powershell
& 'C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe' Saobracaj.csproj /p:Configuration=Debug /p:Platform=x86 /p:OutDir=$env:TEMP\kp_build_ucinak\
```

## 4. Raspored forme

- **Gore:** Vreme od, Vreme do, dugme Prikaži, status učitavanja.
- **Levo:** pretraga, „Samo radnici sa smenama u periodu“, check lista radnika sa brojem smena i oznakom „NEMA SATNICU“, dugmad Čekiraj sve / Poništi.
- **Desno gore:** zbir po radniku.
- **Desno u sredini:** smene izabranog radnika.
- **Desno dole:** stavke izabrane smene.

Podrazumevani period je od prvog u mesecu do sutra u 00:00.

Dopuna 12.12.2026 (kompajlira se, nije probano u aplikaciji):

- **Levo:** izbor radnog mesta (`Delavci.DeSifDelMes` → `DelovnaMesta.DmNaziv`) ispod pretrage; zbir po radniku ima kolonu „Radno mesto“.
- **Gantogram:** smene čekiranih radnika (isto pravilo kao Prikaži: skriveni bez smena se ne uzimaju). Boja trake = aktivnost sa najvećim iznosom u smeni, legenda dole; opis mišem daje stavke. Smena od = do dobija 15 min; prikaz se produžava do kraja najduže smene (npr. GO).
- **Dashboard:** mera Iznos / Sati / Stavke; kartice po radniku, načinu obračuna (prsten), radnom mestu, aktivnosti, ceni aktivnosti, danu (mesecu ako je period > 62 dana) i lista stavki; klik filtrira. Sati na karticama su sati stavki, a KPI „Sati smena“ je `Aktivnosti.Ukupno` jednom po smeni.
- Provera upita: Trivković Božidar 01.–13.12.2026 daje po stavkama 338,12, kao forma.

## 5. Izvor podataka

Veza: `Properties.Settings.Default.Perftech_BeogradConnectionString`. Forma samo čita.

Po čekiranom radniku ide 5 poziva bazi (u pozadinskoj niti):

| Poziv | Šta daje |
|---|---|
| upit u formi (`UcitajSmene`) | smene, iznos po satnici i po stavkama |
| `dbo.SelectAktPPK` | PPK |
| `dbo.SelectAktDISP` | DISP sati i umanjenje |
| `dbo.SelectObracunUkupnoUmanjen` | cena radnika, sati, PPK, DISP |
| `dbo.SelectAktivnostiTrosak` | trošak, računi, kartica |

Stavke se čitaju tek kada se izabere smena.

Procedure primaju `@Milsped`, ali ga **nijedna ne koristi**. Zato forma nema izbor Milšped / Lokomotiva / Van lokomotive.

## 6. Pravila obračuna

**Period:** `VremeOd >= od AND VremeOd <= do`. Gleda se samo početak smene.

**Po stavkama** (merodavno, odluka korisnika 12.12.2026: način zavisi od vrste aktivnosti):

| `VrstaAktivnosti.ObracunPoSatu` | Iznos stavke |
|---|---|
| 1 (po satu) | `Cena × Koeficijent/100 × Sati` |
| ostalo (po učinku) | `FisnaCena + BrojVagona × Cena × Koeficijent/100` |

**Po satnici** (kolona „Zarada“ u starom izveštaju): `Aktivnosti.Ukupno × EvidencijaCenaRadnik.Cena`.

**Obračun po satu:**

- PPK = `SUM(BrojVagona × Cena)` za vrstu aktivnosti ID 9, bez koeficijenta.
- DISP umanjenje = `SUM(Sati) × (satnica − 1)` za vrstu aktivnosti ID 19.
- Bodova = `Cena radnika × UK sati + PPK − DISP`.

## 7. Kontrolni primer

ŽIVKOVIĆ ŽELJKO (šifra 347), od 10.10.2026 00:00 do 11.11.2026 00:00. Vrednosti su dobijene upitom nad bazom, ne kroz formu.

| Provera | Očekivano |
|---|---|
| Broj smena | 15 |
| Po stavkama | 777,76 |
| Zbir `Aktivnosti.Zarada` za iste smene | 777,76 |
| Po satnici | 520,42 |

Isti radnik za 2027. godinu nema nijednu smenu. Zato je stari izveštaj bio prazan.

## 8. Poznati problemi u podacima

**Radnici bez satnice** (od 1.1.2026). Stari izveštaj im ne prikazuje smene. Nova forma prikazuje smene i iznos po stavkama, a iznos po satnici im je prazan.

| Radnik | Smena |
|---|---|
| Brujić Miladin | 84 |
| Radošev Dušan | 23 |
| Cvejić Boban | 13 |
| Jović Slobodan | 5 |
| Samardžić Krsto | 1 |
| Aleksić Dragan | 1 |
| Petrović Pantelija | 1 |

**Radnici bez banke** (Stamenić Milorad, Jović Slobodan): `SelectAktivnostiTrosak` im ne vraća troškove.

## 9. Zadaci (predlog, po redosledu)

| # | Zadatak | Gotovo kada |
|---|---|---|
| 1 | Probati formu u aplikaciji | kontrolni primer daje vrednosti iz tačke 7 |
| 2 | Uporediti sa starim izveštajem za 3–5 radnika | sati, PPK, DISP, bodovi i troškovi su isti |
| 3 | Red „UKUPNO“ za čekirane radnike | zbir se slaže sa redovima, ostaje na dnu i posle sortiranja |
| 4 | Izvoz u Excel (zbir, smene, stavke) | fajl se otvara i brojevi su brojevi, ne tekst |
| 5 | Pregled po danima (simulacija rada) | za svaki dan perioda vidi se smena ili da je nema |
| 6 | Jedan upit za sve čekirane umesto 5 poziva po radniku | isti rezultati kao pre, izmereno vreme pre i posle |

## 10. Otvorena pitanja

1. Da li su „Obračun po satu“ i bodovi još potrebni, ako se plaća po stavkama?
2. PPK ne uzima koeficijent, a obračun po stavkama ga uzima. Da li je to namerno?
3. Podizveštaj `frmZaradeStavke` dodaje fiksnu cenu i stavkama po satu, a procedura ne. Sada nema razlike jer nijedna takva vrsta nema fiksnu cenu. Koje pravilo važi?
4. Da li kolonu „Zarada“ u starom izveštaju treba prebaciti na obračun po stavkama?

## 11. Pravila za izmene

- Forma samo čita. Dugme „Potvrdi“ (`KontrolisaoAdmin`) ostaje u `frmZarade`.
- `frmZarade`, `Zarada.rdlc` i postojeće procedure ne menjati bez dogovora.
- Projekat je `net461`, C# 7.3.
- Baza je SQL Server 2008 R2.
- Izgled preko `Saobracaj.Tema` (`BaseForm`, `IzgledForme`, `ThemeApplier`).
