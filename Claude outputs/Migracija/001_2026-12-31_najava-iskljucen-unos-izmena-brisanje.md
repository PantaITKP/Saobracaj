# 001 – Najava: isključen unos, izmena i brisanje

Datum: 31.12.2026

## Odluka korisnika

Forma Najave (`frmNajava`) je staro rešenje i ide migracija. „Novi“, „Obriši“ i „Sačuvaj“ treba da budu `Enabled = false`.

## Urađeno

Fajl `Saobracaj\Dokumenta\frmNajava.NoviIzgled.cs`, kraj metode `PrimeniNoviIzgled()`:

```csharp
// Migracija: ovo je staro resenje, pa su unos, izmena i brisanje najave iskljuceni za sve korisnike.
tsNew.Enabled = false;
tsDelete.Enabled = false;
tsSave.Enabled = false;
btnUnesi.Enabled = false; // dodatne usluge
button11.Enabled = false; // deljenje voza
```

`PrimeniNoviIzgled()` zovu svi konstruktori forme. `PravoPristupa()` dugmad samo isključuje, pa ih posle ovoga ne vraća.

## Stanje

| Stavka | Stanje |
|---|---|
| Izmena u kodu | da |
| Build | **nije prošao**: za `Saobracaj.KpKlijent` fale NuGet paketi na računaru |
| Proba u aplikaciji | nije urađena |
| Commit | nije urađen |

## Zadatak za VS Code

1. Vrati NuGet pakete i uradi build (`Debug`, `x86`), izlaz u privremeni folder, ne u `bin`.
2. Ne menjaj `frmNajava.cs` ni `frmNajava.Designer.cs`.
3. Ne radi commit bez odobrenja korisnika.

## Provera u aplikaciji

- [ ] Najave iz menija: „Novi“, „Obriši“ i „Sačuvaj“ su sivi.
- [ ] Ista forma otvorena iz centralne table: dugmad su siva.
- [ ] „Refresh“, navigacija i pregled najava rade kao pre.

- [ ] Dugmad za dodatne usluge (`btnUnesi`) i deljenje voza (`button11`) su siva.

## Provera dijaloga i `frmNajava20` (31.12.2026, samo čitanje koda)

| Deo | Upisuje | Reagovati |
|---|---|---|
| Dokumenta prijem (`frmDokumentaNajava`) | dodaje dokumenta (`InsNajDokumenta`, kopira fajlove) i briše ih (`DelNajDokumenta`) | da |
| Prevoznici, dugme DP (`frmNajavaPrevoznik`) | dodaje prevoznika (`InsNajPrevoznik`) | da |
| Stavke porudžbine (`frmNajavaStavkePorudzbine`) | ne | ne |
| Najave tabla (`frmNajava20`) | ne, samo prikaz sa osvežavanjem | ne |

## Otvoreno

- Odluka korisnika: da li u dva dijaloga isključiti upis i brisanje, a ostaviti pregled. Otvaraju se samo iz `frmNajava`.
- `InsNajDokumenta` zovu i `frmDokumentaRadniNalog` i `frmEvidencijaRadaDokumenti`. Van su ovog zadatka.
- Najave i dalje nastaju iz `frmTmpJobs` (poslovi agenta, „Prebaci u najavu“, `NajavaIzTmpUpis.cs`). To nije forma JOBS (`frmOPJobs`). Nije menjano.
- Dijalozi na JOBS-u: vidi zadatak 002.
