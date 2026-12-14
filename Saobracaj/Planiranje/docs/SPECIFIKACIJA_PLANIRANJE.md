# Specifikacija: Planiranje (meni Transport)

**Za:** Claude Code · **Projekat:** `Saobracaj` (WinForms) · **Verzija:** 3, 3.11.2026

Ovo je **jedini ulazni dokument** za izradu. Pročitaj ga ceo pre prvog koraka. Detaljnija objašnjenja su u `PLAN_RAZVOJA_OP.md` i `PLAN_MIGRACIJE_OP.md` (isti folder). Kada se razlikuju, važi ova specifikacija.

---

## 1. Cilj

U postojećem programu `Saobracaj`, u meniju **Transport**, napraviti deo **Planiranje**. On vodi jedan posao od najave do predaje:

1. Planer bira lokomotive (nedeljni i operativni plan).
2. Mašinski dispečer bira osoblje i šalje zadatak.
3. Faze posla se prate do predaje.

Princip je **„Ponudi mi“**: sistem nudi kandidate, a čovek potvrđuje.

**Nije u obimu ove faze:** tablet, automatsko slanje na uređaje, izmene postojećih formi, upis u postojeće tabele (vidi faza 9).

## 2. Okruženje

| Stavka | Vrednost |
|---|---|
| Rešenje | `Saobracaj.sln` → projekat `Saobracaj/Saobracaj.csproj` |
| Platforma | WinForms, .NET Framework **4.6.1**, C# **7.3** (bez `record`, `switch` izraza, `using var`, nullable referenci) |
| Baza | SQL Server, baza `Perftech_Beograd`, konekcija `WindowsFormsApplication1.Properties.Settings.NedraConnectionString` |
| Nova šema | `planiranje`, sve tabele sa prefiksom `OP_` |
| Korisnik | `Saobracaj.Sifarnici.frmLogovanje.user` |
| Postojeći pomoćni kod (koristi, **ne menjaj**) | `Agenti jobs/Db.cs` (`Db.Open/Command/Table/Lock/Text`), `Agenti jobs/GridSupport.cs` (`GridColumnFilters`, `GridTitles`), `Agenti jobs/ExcelRoutes.cs`, `Agenti jobs/RouteRules.cs` (`StationNames`, `TrainText`), `Agenti jobs/StationGeography.cs`, `Tema/` (`BaseForm`, `IzgledForme`, `KarticaPolja`), `MailRepository.cs` |
| Ulazni podaci | `Registar.xlsx`, `mreza_stanice.json`, `mreza_pruga.html`, dizajn ekrana (`*.dc.html`, `kp.css`, `canvas.json`) |

## 3. Obavezna pravila

1. **Postojeće ostaje kakvo jeste.** Ne menjaju se forme, klase ni tabele trasa, lokomotiva, stanica i pruga, kao ni `Planer`, `DispMain`, `IskoriscenjeTrasa`, `Sifarnici/*` i `Dokumenta/*`. Jedine izmene postojećih fajlova su:
   - `MainP.Designer.cs` / `MainP.cs`: nove grupe i dugmad u tabu Transport (odeljak 6);
   - `Saobracaj.csproj`: dodavanje novih fajlova.
2. **Svoji šifarnici.** Planiranje ima sopstvene tabele stanica, serija, lokomotiva, pruga i Registra, i trasa. One se jednom pune skriptom `OP_002` iz postojećih tabela, a posle se menjaju samo u novim formama.
3. **Tabela koja se samo čita koristi se direktno, bez kopije:**
   - `Najava`, `Delavci`, `Bolovanje`, `Dopust` / `DopustStavke`;
   - `Telegrami`, `Teretnica` / `TeretnicaStavke`, `Partnerji`;
   - `LocoTechnodis`, `OperativniPlanVozovi`.
   
   Čitaju se kroz poglede iz odeljka 4.3.
4. **Upis samo u šemu `planiranje`.** Raniji izuzetak (dorada KP-26-11-03-Osoblje, upis uloga u `dbo.Delavci`) ukinut je doradom 2 (odeljak 35): uloge su u `OP_OsobljePlan`. Nijedan `INSERT/UPDATE/DELETE/MERGE` iz novog koda ne sme da ide na `dbo.`. Svaki repozitorijum piše samo u `planiranje.OP_*`. Pre svake predaje uradi proveru: `grep -rnE "(INSERT|UPDATE|DELETE|MERGE)[^;]*dbo\." Planiranje/` mora biti prazno.
5. **`dbo.PrugaStavke` se ne koristi** (ni čitanje ni upis), jer se menja u starom programu.
6. **Bez stranih ključeva prema `dbo`.** Veza ide preko kolona `Izvorni*` i `DeSifra` i proverava se u kodu.
7. **Bez SQL-a u formama.** Sav pristup bazi ide kroz klase u `Planiranje/Podaci/`, sa parametrima i bez lepljenja korisničkog unosa u upit.
8. **Konkurentnost:** svaki `UPDATE` tabele sa `RowVer` ima oblik `WHERE ID=@id AND RowVer=@rv`. Ako je promenjeno 0 redova, prikaži poruku „Podatke je u međuvremenu promenio drugi korisnik. Osvežite prikaz.“
9. **Evidencija:** svaka promena posla (faza, lokomotive, zadatak, odgovor, Teretnica) upisuje `OP_PosaoDogadjaj` u **istoj transakciji**.
10. **Interfejs se ne blokira:** čitanje ide kroz `Task.Run`, a forma se ne zatvara dok traje čuvanje (uzor je `DispMain.Start`).
11. **Izgled:**
    - forma nasleđuje `Saobracaj.Tema.BaseForm`;
    - ima partial `*.NoviIzgled.cs` sa `PrimeniNoviIzgled()` (uzor je `Sifarnici/frmLokomotive.NoviIzgled.cs`);
    - tabele koriste `GridColumnFilters` i `GridTitles`;
    - naslov forme počinje sa **„Planiranje · “**.
12. **Prava pristupa:** kao postojeće forme (`KorisnikGrupa`, `Forme`, `GrupeForme`), sa `public static string code = "frmOP…"`. Kodove upisuje administrator kroz `Administracija/frmForme`.
13. **Tekst:** srpski, latinica. Ćirilica iz Registra se čuva u `NazivCir` / `NazivOriginal`.
14. **SQL:** postojeće skripte `OP_001`–`OP_005` i `OP_900` se ne menjaju posle upotrebe. Svaka izmena šeme ide u novu skriptu `OP_0NN_Opis.sql`, idempotentnu i sa BOM UTF-8.
15. **Tablet se ne radi.** Zadatak se šalje mailom ili telefonom, a odgovor unosi dispečer.

## 4. Model podataka

Sve je u šemi `planiranje`. Tačne kolone su u `SQL/OP_001_Sema.sql` i u dodatku A.

### 4.1 Šifarnici planiranja (kopija + dopuna)

| Tabela | Svrha | Ključne kolone |
|---|---|---|
| `OP_Stanice` | stanice i službena mesta | `Naziv`, `NazivCir`, `UIC`, `VrstaMesta`, `Latitude/Longitude`, `Izvor` (STANICE/MREZA/REGISTAR/RUCNO), `IzvorniID` → `dbo.stanice.ID` |
| `OP_SerijeLokomotiva` | serije | `Oznaka`, `VrstaVuce` (E/D), `MasaT`, `SnagaKW`, `VmaxKmh`, `IzvorniID` |
| `OP_Lokomotive` | lokomotive | `Broj`, `SerijaID` → serija, `Vlasnistvo`, `TechnodisID`, `MaticnaStanicaID`, `IzvorniSmSifra` → `dbo.Mesta.SmSifra` |
| `OP_RegistarVerzija` | uvoz Registra | `Status` NACRT/VAZECA/ARHIVA/ODBACENA (jedna VAZECA) |
| `OP_Pruga` | pruga u verziji | `RedniBroj`, `IdentBroj`, `Naziv`, `Kategorija`, `Elektrificirana`, `IzvorniID` → `dbo.Pruga.ID` |
| `OP_PrugaMesto` | mesto na pruzi | `RB`, `StanicaID`, `Naziv`, `UIC`, `StacionazaM`, `MaxDuzinaVozaAB/BA`, `VmaxDesni/Levi`, `Klasa`, `Kategorija`, `PovezanoPo` |
| `OP_MrezaVeza` | graf mreže | `StanicaAID`, `StanicaBID`, `DuzinaKm`, `PrugaID`, `Izvor` (MREZA/REGISTAR) |
| `OP_TraseVerzija` | verzija trasa | `Godina`, `VaziOd/Do`, `Status` (jedna VAZECA po godini), `IzvorniDokumentID` |
| `OP_Trase` | trasa | `BrojVoza`, `PocetnaStanicaID/KrajnjaStanicaID`, `VremePolaska/Dolaska`, `DanPlus`, `MaxMasaT`, `MaxDuzinaM`, `AdHoc`, `AdHocStatus`, `StanjeRazlike`, `Greska` |
| `OP_TrasaStanice` | stanice trase | `TrasaID`, `RB`, `StanicaID`, `PrugaID` |

### 4.2 Tabele planiranja

| Tabela | Svrha |
|---|---|
| `OP_Parametri` | ključ/vrednost po opsegu (stanica, relacija, serija) i periodu `VaziOd/VaziDo` |
| `OP_TablicaMasa` | serija × pruga ili relacija × smer × **sloj** (RUCNA/FIZIKA/NAUCENA) → `MaxMasaT`, `BrojLokomotiva` |
| `OP_LokomotivaZauzetost` | SERVIS / NAMENSKA / PROJEKAT / OSTALO, `Od–Do`, `Projekat` |
| `OP_Posao` | posao za najavu: `NajavaID`, `RBDeonice`, `TrasaID`, prijem/predaja, planirana i stvarna vremena, `Faza` 1–7, `Status`, `OperativniVozID` |
| `OP_PosaoRuta` | deonice rute: `StanicaOdID/DoID`, `PrugaID`, `DuzinaKm`, `TrasaID`, `Stanje` (IMA_TRASU/NEMAMO_TRASU/ZAHTEV_ADHOC/ZATVOR) |
| `OP_PosaoLokomotiva` | `LokomotivaID`, `RB`, `Vucna`, `Od–Do`, `PraznaVoznjaMin` |
| `OP_PlanVerzija`, `OP_PlanVerzijaStavka` | snimak plana (NEDELJNI/OPERATIVNI) |
| `OP_OsobljePlan` | podaci radnika za planiranje (izvor istine od dorade 2, odeljak 35): `DeSifra` (PK), `Aktivan`, šest uloga, `MaticnaStanicaID`, `Teren`, `TerenStanicaID`, `Auto` (zna da vozi auto), `SamoDomicilna` (radi samo u polaznoj stanici), provere; `UPlaniranju` = `Aktivan` |
| `OP_OsobljeKvalifikacija` | `DeSifra`, `Vrsta` SERIJA/PRUGA, `SerijaID`/`PrugaID`, `VaziDo` |
| `OP_Turnus`, `OP_OsobljeTurnus` | turnus i ko ga radi od kog datuma |
| `OP_Smena` | `DeSifra`, `Datum`, `Vrsta` DNEVNA/NOCNA/SLOBODAN, `Izvor` TURNUS/RUCNO |
| `OP_Odsustvo` | **samo** ručna odsustva kojih nema u Bolovanje/Dopust |
| `OP_Zadatak` | `PosaoID`, `DeSifra`, `Uloga` (MASINOVODJA/PREGLEDAC_PRIJEM/PREGLEDAC_PREDAJA), `Status` (PREDLOZEN/POSLAT/PRIHVACEN/ODBIJEN/OTKAZAN) |
| `OP_PosaoDogadjaj` | `PosaoID`, `Vreme`, `Tip`, `Opis`, `Korisnik`, `PodaciJson` |

### 4.3 Pogledi (čitanje postojećih tabela)

| Pogled | Izvor | Najvažnije kolone |
|---|---|---|
| `OP_vNajava` | `dbo.Najava` + `stanice` | `NajavaID`, `BrojNajave`, **`PredvidjenoPrimanje`** (predviđeno vreme prijema), `PredvidjenaPredaja`, `StvarnoPrimanje`, `StvarnaPredaja`, `PlanOtpravnaID`/`PlanUputnaID` (granični prelaz ako postoji), `BrutoT`, `DuzinaM`, `BrojKola`, `RID` |
| `OP_vPosao` | `OP_Posao` + `OP_vNajava` | posao sa podacima najave |
| `OP_vOsoblje` | `dbo.Delavci` + `OP_OsobljePlan` | `DeSifra`, `Naziv`, `Telefon`, `Email`, uloge, `Aktivan`, `MaticnaStanicaID`, `UPlaniranju` |
| `OP_vOdsustvo` | `Bolovanje` + `Dopust/DopustStavke` + `OP_Odsustvo` | `DeSifra`, `Vrsta`, `Od`, `Do`, `Izvor` |
| `OP_vTelegram` | `dbo.Telegrami` | `IzvornaPrugaID`, `IzvornaStanicaOdID/DoID`, `Vrsta` (ZATVOR ako `Kolosek` sadrži „pruga“, inače UPOZORENJE), `VaziOd/Do`, `TrajeOd/Do` |
| `OP_vTeretnicaNajava` | `dbo.TeretnicaStavke` | `NajavaID`, `BrutoZbir` (Tara + Neto; jedinicu proveriti), `BrojKola` |
| `OP_vLokomotivaKalendar` | `OP_PosaoLokomotiva` + `OP_LokomotivaZauzetost` | kalendar lokomotive |
| `OP_vOsobljeDan` | `OP_Smena` + `OP_vOdsustvo` + `OP_Zadatak` | dan osobe |

Pogledi `OP_vOsoblje`, `OP_vOdsustvo`, `OP_vTelegram` i `OP_vTeretnicaNajava` prave se dinamički, posle provere kolona. Pročitaj poruke `OP_001` i dopuni pogled ako neka veza nije napravljena.

### 4.4 Parametri (ključevi u `OP_Parametri`)

`OBRADA_PRIJEM_MIN` (60), `OBRADA_PREDAJA_MIN` (60), `VOZNJA_MIN` (po relaciji, `Izvor` KNJIZICA), `BRZINA_PRAZNE_VOZNJE_KMH` (50), `GPS_STAROST_MAX_MIN` (60), `ODMOR_POSLE_SMENE_H` (12), `MAX_RAD_H` (12), `PLAN_HORIZONT_DANA` (7), `REZERVA_PRE_POLASKA_MIN` (30), `TEZINA_RAVNOMERNOST` (30), `TEZINA_SERVIS` (120), `MASA_LOK_U_VUCI` (0).

Vrednost se traži od najužeg ka najširem opsegu, i na svakom nivou važi samo red za koji je `VaziOd ≤ datum < VaziDo`:
1. stanica + stanica do + serija
2. stanica + stanica do
3. stanica
4. globalno

## 5. Struktura koda

```
Saobracaj/Saobracaj/Planiranje/
  docs/          SPECIFIKACIJA_PLANIRANJE.md (ovaj fajl), PLAN_RAZVOJA_OP.md, PLAN_MIGRACIJE_OP.md, README_plan_2026-11-01.md
  SQL/           OP_001_Sema … OP_005_Prava, OP_900_Ukloni
  Podaci/        PlaniranjeDb.cs, StaniceRepo.cs, LokomotiveRepo.cs, TraseRepo.cs, RegistarRepo.cs,
                 ParametriRepo.cs, NajaveRepo.cs, PosaoRepo.cs, OsobljeRepo.cs, OdsustvaRepo.cs,
                 TelegramiRepo.cs, DogadjajRepo.cs
  Modeli/        jednostavne klase (StanicaOP, LokomotivaOP, Posao, DeonicaRute, KandidatLokomotiva, ...)
  Pravila/       Latinica.cs, NaziviStanica.cs, ParametriPravila.cs, Ruta.cs, BrojLokomotiva.cs,
                 ProverePosla.cs, PredlogLokomotiva.cs, Turnusi.cs, PonudaOsoblja.cs,
                 RegistarCitac.cs, RegistarSifre.cs, RazlikeTrasa.cs
  Kontrole/      GanttPanel.cs (crtanje na OnPaint, prevlačenje)
  Forme/         frmOP*.cs + .Designer.cs + .NoviIzgled.cs
  Optimizator/   (faza 8, Python; nije deo .csproj)
```

Namespace: `Saobracaj.Planiranje`, `Saobracaj.Planiranje.Podaci`, `.Pravila`, `.Forme`.

### 5.1 Obrazac repozitorijuma

```csharp
namespace Saobracaj.Planiranje.Podaci
{
    internal static class PlaniranjeDb
    {
        internal const string Sema = "planiranje";
        internal static string Korisnik => string.IsNullOrWhiteSpace(Saobracaj.Sifarnici.frmLogovanje.user)
            ? System.Environment.UserName : Saobracaj.Sifarnici.frmLogovanje.user.Trim();
    }

    internal static class StaniceRepo
    {
        internal static DataTable Sve(bool samoAktivne)
        {
            using (var c = Saobracaj.Agenti_jobs.Db.Open())
                return Saobracaj.Agenti_jobs.Db.Table(c, null,
                    "SELECT ID, Naziv, NazivCir, UIC, VrstaMesta, Latitude, Longitude, Aktivna, Izvor, IzvorniID, RowVer " +
                    "FROM planiranje.OP_Stanice WHERE (@sve = 1 OR Aktivna = 1) ORDER BY Naziv",
                    "@sve", samoAktivne ? 0 : 1);
        }

        internal static void Sacuvaj(int id, byte[] rowVer, string naziv, string uic, double? lat, double? lon, bool aktivna)
        {
            using (var c = Saobracaj.Agenti_jobs.Db.Open())
            using (var cmd = Saobracaj.Agenti_jobs.Db.Command(c, null,
                "UPDATE planiranje.OP_Stanice SET Naziv=@n, UIC=@u, Latitude=@lat, Longitude=@lon, Aktivna=@a " +
                "WHERE ID=@id AND RowVer=@rv",
                "@n", naziv, "@u", (object)uic, "@lat", (object)lat, "@lon", (object)lon, "@a", aktivna, "@id", id, "@rv", rowVer))
                if (cmd.ExecuteNonQuery() == 0)
                    throw new DBConcurrencyException("Podatke je u međuvremenu promenio drugi korisnik. Osvežite prikaz.");
        }
    }
}
```

### 5.2 Obrazac transakcije posla (sa događajem)

```csharp
using (var c = Db.Open())
using (var tx = c.BeginTransaction())
{
    try
    {
        foreach (var lokId in izabrane) Db.Lock(c, tx, "OP_Lok_" + lokId);
        // ponovna provera preklapanja unutar transakcije (OP_vLokomotivaKalendar)
        // INSERT planiranje.OP_PosaoLokomotiva ...
        // UPDATE planiranje.OP_Posao SET Faza = 3, Izmenio = @k, Izmenjeno = SYSDATETIME() WHERE ID=@id AND RowVer=@rv
        DogadjajRepo.Upisi(c, tx, posaoId, "LOKOMOTIVE_POTVRDJENE", opis, json);
        tx.Commit();
    }
    catch { tx.Rollback(); throw; }
}
```

## 6. Meni Transport

U `MainP.Designer.cs`, tab `toolStripTabItem3` (Text = „Transport“), dodaj **dve** `Syncfusion.Windows.Forms.Tools.ToolStripEx` grupe po uzoru na `toolStripEx10`. Svojstva su `AutoSize = false`, `LayoutStyle = VerticalStackWithOverflow` i `Dock = None`. `Location.X` mora biti veći od desne ivice `toolStripEx26`, jer `MainP.NoviIzgled.UcitajStavkeIzRibona` ređa grupe po `Left`, a naziv kartice uzima iz `Text`. Dodaj ih u `toolStripTabItem3.Panel.Controls`.

```csharp
// MainP.cs (primer jednog dugmeta)
private void tsbOPNedeljniPlan_Click(object sender, EventArgs e)
{
    new Saobracaj.Planiranje.Forme.frmOPNedeljniPlan(Saobracaj.Planiranje.Forme.VrstaPlana.Nedeljni).Show();
}
```

| Grupa (`Text`) | Dugme (`Text`) | Otvara |
|---|---|---|
| **Planiranje** | Nedeljni plan | `frmOPNedeljniPlan(Nedeljni)` |
| | Operativni plan | `frmOPNedeljniPlan(Operativni)` |
| | Najave bez plana | `frmOPNedeljniPlan(Nedeljni, samoBezLokomotive: true)` |
| | Dostupnost osoblja | `frmOPDostupnost` |
| | Ponuda osoblja | `frmOPPonudaOsoblja` (bez posla: izbor iz liste poslova u fazi 3) |
| | Tok posla | `frmOPTokPosla` (izbor posla) |
| | Zahtevi za ad hoc trasu | `frmOPTrase(tab: AdHoc)` |
| **Šifarnici planiranja** | Trase: uvoz i pregled | `frmOPTrase` |
| | Registar pruga | `frmOPRegistar` |
| | Mreža i stanice | `frmOPStanice` |
| | Lokomotive i serije | `frmOPLokomotive` |
| | Osoblje i kvalifikacije | `frmOPOsoblje` |
| | Turnusi | `frmOPTurnusi` |
| | Tablica masa | `frmOPTablicaMasa` |
| | Parametri | `frmOPParametri` |

Postojeća dugmad (Planer, DispMain, Iskorišćenje trasa) se ne diraju.

## 7. Ekrani

Uzor za raspored su `*.dc.html` iz dizajna (ekrani 1–7). Podaci na njima su primer. Sve tabele imaju filtere po kolonama, sve liste se osvežavaju dugmetom „Osveži“, a forme 1, 3 i 5 i same, na 60 s, ako nema nesačuvanih izmena.

### 7.1 `frmOPNedeljniPlan` (ekran 1, Planer)
- **Zaglavlje:**
  - izbor nedelje (pon–ned) i prekidač Nedeljni/Operativni. Operativni plan je danas + sutra, po satima.
  - dugmad: „Uzmi najave“, „Sačuvaj verziju“, „Predloži plan“.
  - oznaka verzije, npr. „Verzija 3 · nacrt“.
- **Brojači:** poslova u planu · sa lokomotivom · bez lokomotive (crveno) · konflikata (crveno) · dvostruka vuča.
- **Gantt „Lokomotive po danima“** (`GanttPanel`):
  - red je aktivna lokomotiva (`OP_Lokomotive`), sa brojem i podnaslovom (vrsta vuče, GPS aktivan / zakup / „Nema GPS 7 h“);
  - trake:
    - posao je crvena traka (broj najave + relacija);
    - dvostruka vuča je tamna traka („1 od 2“);
    - zauzetost je šrafirana (servis, namenska + projekat);
    - konflikt ima žuti okvir;
  - poslednji red je „Bez lokomotive“, sa isprekidanim trakama;
  - dvoklik na traku otvara `frmOPPosao`;
  - prevlačenje trake na drugu lokomotivu radi kao izbor iz ponude (sve provere i potvrda).
- **Desno, „Konflikti i upozorenja“:** lista sa tačkom crveno/žuto/plavo, naslovom i objašnjenjem (odeljak 8.7).
- **Desno, „Poslovi bez lokomotive“:** najava, relacija, prijem i dugme „Ponudi“, koje otvara `frmOPPosao`.
- **„Uzmi najave“:** pravilo 8.1.
- **„Sačuvaj verziju“:** nova `OP_PlanVerzija` za period (`BrojVerzije` = max + 1) sa stavkama za sve poslove perioda.
- **„Predloži plan“:** pohlepni algoritam (8.6) bez upisa. Prikaže nacrt u Gantt-u (trake sa isprekidanim okvirom), a upisuje se posle „Prihvati predlog“. U fazi 8 radi optimizator.

### 7.2 `frmOPPosao` (ekran 2, Planer)
- **Zaglavlje:** „Najava {broj} · {otpravna} – {uputna}“, čip faze, dugme „Nazad na plan“.
- **Levo, „Podaci najave“ (samo čitanje):** otpravna, uputna, bruto, neto, dužina, broj kola, RID, prevoznik, izvor mase (čip „Čeka Teretnicu“ dok je masa iz najave).
- **Levo, „Vremenska linija“:** prijem → obrada → polazak (vožnja) → dolazak → predaja.
- **Levo, „Ruta“:** deonice iz `OP_PosaoRuta` sa stanjem (IMA_TRASU zeleno, NEMAMO_TRASU crveno sa dugmetom „Zatraži ad hoc“, ZATVOR crveno sa brojem telegrama).
- **Sredina, „Potreban broj lokomotiva“:** traka bruto prema najvećoj masi za seriju, i tekst predloga („Jedna lokomotiva nije dovoljna…“).
- **Sredina, „Ponuda lokomotiva“:** tri najbolja kandidata (8.5) sa kolonama #, lokomotive, lokacija (+ starost GPS-a), prazna vožnja, zauzetost, provere (čipovi) i „Izaberi“.
- **Desno, „Provere“:** 7 stavki (8.4) i brojač „6 od 7 u redu“.
- **Dno:** „Izabrano: …“, „Odbaci izbor“, „Potvrdi lokomotive i pošalji dispečeru“ (transakcija 5.2, faza 3).

### 7.3 `frmOPPonudaOsoblja` (ekran 3, mašinski dispečer)
- **Zaglavlje:** „Ponuda osoblja · Najava {broj}“, lokomotive, polazak, stanica, predaja.
- **Tabela „Mašinovođa“:** ime, turnus, lokacija (+ „posle smene“), serija (Da/Ne), pruga (Da/Ne), zauzetost i ocena (Preporučen / Nije na lokaciji / Zauzet / Nedostupan / Bez serije X / Bez pruge Y). Izbor je klikom na red (pravilo 8.9).
- **Tabele „Pregledač: prijem, {stanica}“ i „Pregledač: predaja, {stanica}“.**
- **Desno, „Zadatak za slanje“:** izabrane osobe, napomena za mašinovođu, „Pošalji zadatak“ (upis POSLAT i mail na `OP_vOsoblje.Email`; bez maila samo upis i poruka „Javiti telefonom“).
- **Desno, „Odgovori osoblja“:** za svaki poslat zadatak dugmad „Prihvatio“ i „Odbio“ (razlog). Posle odbijanja sistem odmah predlaže sledećeg kandidata iste uloge. Kad svi prihvate, posao prelazi u fazu 4 i upisuje se događaj.

### 7.4 `frmOPDostupnost` (ekran 4, mašinski dispečer)
- **Zaglavlje:** nedelja, filter Svi / Mašinovođe / Pregledači, dugmad „Generiši smene iz turnusa“ i „Dodaj odsustvo“.
- **Kalendar** (red = osoba iz `OP_vOsoblje` gde je `UPlaniranju = 1`, kolona = dan):
  - ćelija prikazuje dnevnu ili noćnu smenu, slobodan dan, godišnji, bolovanje, ili broj posla (zadatak POSLAT/PRIHVACEN);
  - legenda boja je kao na ekranu;
  - dvoklik na ćeliju menja smenu ručno (`Izvor = RUCNO`).
- **Desno, panel osobe:** uloga, matična lokacija, turnus, serije, pruge (čipovi), kvalifikacije važe do, „Izmeni turnus“, „Odsustva“.
- **Desno, „Zauzetost ove nedelje“:** zadaci i lokacija posle smene (stanica predaje poslednjeg zadatka).

### 7.5 `frmOPTokPosla` (ekran 5)
- **Koraci 1–7** (završeno zeleno, trenutno crveno, sledeće sivo), sa ulogom koja vodi korak.
- **„Evidencija događaja“:** `OP_PosaoDogadjaj` sa vremenom, naslovom i opisom.
- **„Sledeći koraci“:** šta se čeka (prihvatanje zadatka, Teretnica, potvrda prijema).
- **„Vreme po parametrima“:** obrada pri prijemu, vožnja, obrada pri predaji, očekivana predaja.
- **Dugmad:** „Prijem i pregled završen“ (faza 4 → 5 ako Dispečer još nije pokrenuo voz; inače čeka) i „Predaja u toku“ (faza 6).
- Faze 5 i 7 se ažuriraju čitanjem (8.10).

### 7.6 `frmOPTrase` (ekran 6), tabovi Uvoz iz Excela · Sve trase · Ad hoc
- **Uvoz:**
  - izbor `.xlsx`, godina važenja, izvor, period (postojeći dijalog `PeriodCenovnika`);
  - koraci: Datoteka → Pregled razlika → Potvrda → Objava;
  - brojači: redova, novih, izmenjenih, ukinutih, grešaka;
  - tabela razlika (pravilo 8.11), panel „Greške za ispravku“ i panel „Verzija i istorija“;
  - dugmad „Odbaci“ i „Potvrdi uvoz“.
- **Sve trase:** filter po verziji i godini, pregled i ručna ispravka stanice (izbor iz `OP_Stanice`).
- **Ad hoc:**
  - lista zahteva (`AdHocStatus = ZAHTEV`) sa poslom i deonicom;
  - unos trase (broj, stanice, vremena, max masa, važi od–do, napomena) → `ODOBRENA`;
  - odbijanje → `ODBIJENA`.
- **Ne piše u `OperativniPlanTrasa`.**

### 7.7 `frmOPRegistar` (ekran 7), tabovi Uvoz · Pregled pruga · Istorija verzija
- **Uvoz:**
  - datoteka i broj redova, pruga i pismo; ključ povezivanja je **naziv**;
  - koraci: Datoteka → Čišćenje i mapiranje → Pregled razlika → Potvrda;
  - brojači: redova, pruga, mesta bez stanice, novih mesta, izmenjenih vrednosti;
  - tabela mesta izabrane pruge (u Registru, u aplikaciji, UIC, klasa, kategorija, stanje);
  - tabela „Povezivanje brojeva pruga“ (redni broj, naziv, `dbo.Pruga`, stanje);
  - panel „Problemi pri čišćenju“, panel „Razlike prema trenutnom Registru“ i dugmad „Odbaci“ / „Potvrdi uvoz“.
- **Pregled pruga:** stablo pruga → mesta, sa svim kolonama.
- **Istorija:** verzije, ko je i kada potvrdio.

### 7.8 Šifarnici
| Forma | Sadržaj |
|---|---|
| `frmOPStanice` | Tabovi Stanice, Registar i Mapa (`WebBrowser`, Leaflet, natpis „© OpenStreetMap contributors“). Filteri „Samo SRB“, „Samo stanice“, „Za proveru“. Dugmad: „Spoji duplikate“ (reference na drugu stanicu se prebacuju na prvu, druga dobija `Aktivna = 0` i `DuplikatOd`), „Uvezi Registar“ i „Dopuni iz starog šifarnika“. Mapa: rutiranje, prevlačenje tačke (`KoordIzvor = RUCNO`), zatvor deonice klikom. Detalji su u odeljku 11. |
| `frmOPLokomotive` | Tabovi Lokomotive (serija, vlasništvo, zakupodavac, Technodis, matična stanica, aktivna), Serije, Zauzetost (sa proverom preklapanja sa poslovima) i „Dopuni iz starog šifarnika“. |
| `frmOPOsoblje` | Od dorade 2 (odeljak 35): tab Osobe – grid sa ulogama, aktivnošću, matičnom stanicom i terenom (`OP_OsobljePlan`; ime iz Delavci samo za čitanje); Kvalifikacije – matrice pruga (sa delom pruge) i serija; turnus; odsustva (prikaz `OP_vOdsustvo`, unos u `OP_Odsustvo`); zdravstveni pregledi. |
| `frmOPTurnusi` | Turnusi (sa obrascem, pravilo 8.8a), „Generiši smene“ (period, osobe; pravila 8.8 i 8.8a) i „Uvoz iz Excela“ (odeljak 36). |
| `frmOPTablicaMasa` | Serija × pruga ili relacija × smer × sloj → max masa, broj lokomotiva, važi od–do. Uvoz iz Excela sa kolonama Serija, Pruga ili Od/Do, Smer, Sloj, MaxMasa, BrojLok. |
| `frmOPParametri` | Ključ, opseg (stanica, stanica do, serija), vrednost, jedinica, važi od–do, izvor, opis. |

## 8. Pravila računanja (`Planiranje/Pravila/`)

**8.1 Najave → poslovi.** Za period čitaju se `OP_vNajava` gde je `PredvidjenoPrimanje` u periodu i ne postoji posao (`Status <> 'OTKAZAN'`). Za svaku najavu pravi se `OP_Posao`:
- `PrijemStanicaID` / `PredajaStanicaID` iz `PlanOtpravnaID` / `PlanUputnaID`, preko `OP_Stanice.IzvorniID`;
- `PlaniraniPrijem = PredvidjenoPrimanje`;
- `Faza = 1` i događaj NAJAVA.

**8.2 Ruta.** Dijkstra po `OP_MrezaVeza` (neusmeren graf, težina km), od prijema do predaje. Svaka deonica dobija stanje:
- IMA_TRASU: postoji važeća trasa (`OP_TraseVerzija` VAZECA za godinu, ili ad hoc ODOBRENA u periodu) čije su početna i krajnja stanica na ruti, u istom smeru, i pokrivaju deonicu;
- NEMAMO_TRASU: takve trase nema;
- ZATVOR: aktivan zapis u `OP_vTelegram` za prugu i stanice deonice, u vremenu posla (`VaziOd–VaziDo`; dnevni interval `TrajeOd–TrajeDo`, ako postoji). Tada se traži ruta bez te veze; ako je nema, nastaje konflikt.

Telegram sa `Vrsta = UPOZORENJE` samo ide na listu upozorenja.

**8.3 Vremena.** Ako trasa postoji, polazak i dolazak su iz trase (`DanPlus`). Inače:
- polazak = prijem + `OBRADA_PRIJEM_MIN`;
- dolazak = polazak + `VOZNJA_MIN`, a ako ga nema, km / 40 km/h uz upozorenje;
- predaja = dolazak + `OBRADA_PREDAJA_MIN`.

Ako je predaja kasnija od `PredvidjenaPredaja`, to je upozorenje.

**8.4 Provere posla (7):**
1. vuča: sve deonice elektrificirane, inače samo serije D;
2. masa;
3. dužina voza ≤ najmanja `MaxDuzinaVoza` po smeru na ruti;
4. osovinsko opterećenje u okviru klase pruge;
5. zauzetost lokomotiva (`OP_vLokomotivaKalendar`, namenska samo za isti `Projekat`);
6. trasa: sve deonice IMA_TRASU;
7. vreme obrade uračunato.

**8.5 Masa i broj lokomotiva.** Bruto je `OP_vTeretnicaNajava.BrutoZbir` (preračunat u t) ako postoji, inače `Najava.Tezina`. Ako je `MASA_LOK_U_VUCI = 1`, dodaje se masa lokomotiva.

`MaxMasa(serija, deonica)` se traži:
- po sloju: RUCNA → FIZIKA → NAUCENA;
- po opsegu: relacija + smer → pruga + smer → pruga.

Za rutu važi najmanja vrednost. Broj lokomotiva:
- 1, ako je bruto ≤ MaxMasa(1);
- 2, ako je bruto ≤ red sa `BrojLokomotiva = 2` (ako tog reda nema: 2 × MaxMasa(1) uz upozorenje „Nema tablice za dvostruku vuču“);
- inače konflikt.

**8.5a Ponuda lokomotiva.**
- **Kandidati:** aktivne lokomotive dozvoljene vrste vuče; za dve lokomotive, parovi iste serije.
- **Lokacija u trenutku prijema:** svež GPS → stanica predaje poslednjeg posla pre tog trenutka → matična stanica.
- **Prazna vožnja** = ruta po mreži / `BRZINA_PRAZNE_VOZNJE_KMH`.
- **Isključuje se kandidat koji:**
  - je zauzet ili na servisu;
  - je namenska za drugi projekat;
  - ne stiže do prijema.
- **Ocena** (manja je bolja) = prazna vožnja (min) + `TEZINA_RAVNOMERNOST` × (broj poslova u nedelji − prosek) + `TEZINA_SERVIS`, ako je servis ≤ 48 h posle posla.
- Prikazuju se prva tri, sa razlogom.

**8.6 Predlog plana (do faze 8).** Poslovi bez lokomotive se obrađuju po `PlaniraniPrijem`. Svaki dobija najboljeg kandidata iz 8.5a, uz privremenu zauzetost u memoriji. Rezultat je nacrt.

**8.7 Konflikti i upozorenja:**
- **Konflikti:** preklapanje lokomotive; nema mašinovođe sa kvalifikacijom u terminu; posao ulazi u namenski period; više od 2 lokomotive; zatvor bez alternativne rute.
- **Upozorenja:** masa iznad tablice za jednu lokomotivu (predložena dvostruka); GPS stariji od parametra; masa iz najave (čeka Teretnicu); NEMAMO_TRASU; predaja posle predviđene; zadatak nije prihvaćen `REZERVA_PRE_POLASKA_MIN` pre polaska.

**8.8 Smene iz turnusa.** Za osobu, turnus i period, dan d je radni ako je `(d − Od) mod (DanaRada + DanaOdmora) < DanaRada`. Radni dan dobija DNEVNA ili NOCNA (`Od` = d + `Pocetak`, `Do` = `Od` + `TrajanjeMin`), ostali dani SLOBODAN. `Izvor = RUCNO` se ne prepisuje.

**8.8a Obrazac turnusa** (OP_053, 4.12.2026). `OP_Turnus.Obrazac` su oznake dana odvojene zarezom: `D` dnevna, `N` noćna, `-` slobodan, najviše 31 dan (npr. `D,N,-,-`). Kad obrazac postoji, za dan d je n = broj oznaka i indeks = `((d − Od) mod n + n) mod n`, gde je `Od` = `OP_OsobljeTurnus.Od` (prvi dan obrasca, kod `D,N,-,-` prva dnevna):
- `D` → DNEVNA, `Od` = d + `Pocetak`, `Do` = `Od` + `TrajanjeMin`;
- `N` → NOCNA, `Od` = d + `Pocetak` + `TrajanjeMin` (07:00 + 12 h = 19:00), `Do` = `Od` + `TrajanjeMin`;
- `-` → SLOBODAN.

Bez obrasca važi 8.8 (`DanaRada` / `DanaOdmora`, `Nocna`). Turnus „Dan 07–19 / noć 19–07 / 2 slobodna“ (`D,N,-,-`, 07:00, 720 min) dodaje OP_053. Odsustvo ne menja fazu: radnik se posle odmora vraća u istu fazu, a smenu za vreme odsustva pokriva neko drugi. Pomoćnik mašinovođe ima svoje faze, nezavisno od mašinovođe.

**8.9 Ponuda osoblja.**
- **Mašinovođa** iz `OP_vOsoblje` prolazi ako ispunjava sve uslove:
  - `Masinovodja = 1`, `Aktivan = 1` (`OP_OsobljePlan`; od dorade 2 bez `UPlaniranju`);
  - poznaje seriju svake lokomotive posla (`OP_OsobljeLokomotiva` po seriji) i svaku deonicu rute (`OP_OsobljePruga`, deo pruge Od–Do; odeljak 35), a `VaziDo` je prazan ili ≥ datum;
  - ima smenu koja pokriva polazak–predaju;
  - trajanje je ≤ `MAX_RAD_H`;
  - nema odsustvo u `OP_vOdsustvo`;
  - nema preklapanje sa drugim zadatkom i ima odmor ≥ `ODMOR_POSLE_SMENE_H`.
- **Ocena mašinovođe:** Preporučen ako je na lokaciji polaska; inače „Nije na lokaciji (+ vreme)“.
- **Pregledač:** `PregledacKola = 1` ili `Manevrista = 1`, matična stanica = stanica prijema ili predaje, smena pokriva vreme ± obrada, nema odsustva ni preklapanja.

**8.10 Faze iz postojećih podataka (samo čitanje).** U `OperativniPlanVozovi` traži se red gde je `AnnouncementFullId = NajavaID`, i upisuje se `OP_Posao.OperativniVozID`:
- `Started = 1` → faza 5 i `StvarniPolazak`;
- `Completed = 1` → faza 7, `StvarniDolazak`, `Status = ZATVOREN`.

Ako voza nema, koriste se `Najava.StvarnoPrimanje` i `StvarnaPredaja`. Svaka promena faze upisuje događaj.

**8.11 Razlike trasa.** Ključ je normalizovan `BrojVoza` + početna + krajnja.
- NOVA: nema je u prethodnoj verziji.
- IZMENJENA: razlika u polasku, dolasku, max masi, dužini, rangu ili danima, sa tekstom „Polje staro → novo“.
- UKINUTA: postoji u prethodnoj, a nema je u novoj.
- GRESKA: 00:00/00:00 ili prazno vreme, nepoznata stanica (predlog iz `NaziviStanica.Pronadji`) ili duplikat.

**8.12 Registar pruga** (`RegistarCitac`, `Sheet1`; kolone po brojevima iz reda 4):
- **Kategorija:** red sa jednom vrednošću u B koja počinje sa `МАГИСТРАЛНЕ` / `РЕГИОНАЛНЕ` / `ЛОКАЛНЕ` / `МАНИПУЛАТИВНЕ`.
- **Pruga:** red `N. Naziv` u B.
- **Mesto:** red sa vrednošću u F.
- **Kraj:** legenda od reda `*) Пруге на територији Косова...`.
- **Spojene ćelije:** `<mergeCells>` u `xl/worksheets/sheet1.xml`; vrednost važi za ceo opseg.
- **Kolone:**
  - E = stacionaža (m);
  - F = naziv;
  - G = vrsta (šifre 1–16);
  - H = Ј/Д;
  - I = kategorija;
  - J = klasa;
  - K, L = Vmax desni/levi;
  - M, N = max dužina i koloseci A→B;
  - O, P = isto za B→A;
  - Q = način regulisanja;
  - R = način osiguranja (šifre 1–11);
  - S = UIC;
  - T–W = vaga, rampa, posednutost, otvoreno za;
  - X = poluprečnik;
  - Y = nagib stanice;
  - Z, AA = merodavni uspon/pad;
  - AB, AC = otpor ↓/↑;
  - AD = profil;
  - AE = nadmorska visina.
- `КРАЈ ПРУГЕ` i `87+000` imaju `VrstaMesta = 'oznaka'`.
- `ПРУГА ЗАТВОРЕНА ЗА САОБРАЋАЈ` daje `Aktivno = 0`.
- Decimalni zarez se pretvara u tačku.
- Za čitanje koristi `System.IO.Compression` + `System.Xml.Linq`, bez NuGet-a.

**8.13 Povezivanje naziva** (`NaziviStanica`):
- **Normalizacija:** latinica (`Latinica.IzCirilice`), mala slova, bez kvačica, bez „st.“ i „gr.“, crtica postaje razmak, jedan razmak.
- **Ocena kandidata:**
  - 1,0 za isti normalizovan naziv;
  - 0,8 kad jedan naziv sadrži drugi;
  - 0,6 kad je Levenshtein ≤ 2;
  - −0,3 kad je kandidat dalje od 5 km (ako su koordinate poznate).
- **Redosled kod Registra:** prvo naziv (kod više kandidata najbliža koordinata), zatim UIC (ako ga oba imaju), na kraju ručno. U `PovezanoPo` se upisuje kako je mesto povezano.

**8.14 Matična stanica na dan, premeštaj i teren po periodu** (OP_053, 4.12.2026; zadatak ga je zvao 8.10, a taj broj je zauzet). `OP_OsobljeStanica` čuva periode osobe: `PREMESTAJ` (premeštaj u drugu stanicu) ili `TEREN`, `Od`–`Do` (prazno `Do` = do daljeg).
- Matična stanica na dan d je stanica perioda koji pokriva d (kasniji početak ima prednost), inače `OP_OsobljePlan.MaticnaStanicaID` (`planiranje.OP_fMaticnaNaDan`, za period `OP_fMaticnaPeriod`; u C# `OsobaPlan.MaticnaNa`).
- Novi period skraćuje ili deli preklopljene periode iste osobe (osoba u jednom danu ima jednu stanicu).
- Polazna stanica za ponudu osoblja (blizina, prevoz) i „Samo domicilna“ je matična na dan posla: dok je radnik premešten, domicilna mu je nova stanica. Stari `Teren` / `TerenStanicaID` iz `OP_OsobljePlan` važe samo dok osoba nema nijedan TEREN period (OP_053 ih jednom prenosi kao TEREN od dana pokretanja, bez kraja).
- Filter „Stanica“: na tabu Osobe obuhvata osobu ako joj je stanica matična, stanica na terenu ili stanica perioda od danas nadalje; na gantogramu osoblja ako joj je matična na bilo koji dan prikazanog perioda jednaka izabranoj.

**8.15 Automatska radna mesta taska** (OP_054, 6.12.2026; `RadnaMestaTaska`). Vrsta taska (`OP_TaskVrsta`) određuje radna mesta iz tabele pravila `OP_TaskVrstaOsoblje` (uloga, broj, stanica početka rada POLAZNA / KRAJNJA, termin, uslov vuče, napomena).
- Vrsta vuče vozova se predlaže iz stanica: granična je samo granični prelaz (`GranicniPrelaz = 1`, stanice „… gr.“; stara oznaka `Granicna` važi samo na bazi bez te kolone – odluka 6.12.2026); granična → granična = Voz u tranzitu, granična → unutrašnja = Prijem GR / Predaja UN, unutrašnja → unutrašnja = Prijem UN / Predaja UN, unutrašnja → granična = Prijem UN / Predaja GR. Manevru, industrijski kolosek, vaganje, tehnički i komercijalni pregled bira korisnik. Sačuvana vrsta (`OP_Task.VrstaTaska`) ima prednost nad predlogom.
- Termin: polazak = ATD, inače ETD; kraj = kraj zauzetosti taska (`TaskOP.Do`). PRE_POLASKA = polazak − `TrajanjeMin` do polaska; VOZNJA i TRAJANJE_TASKA = polazak do kraja; POSLE_DOLASKA = ETA do ETA + `TrajanjeMin` (podrazumevano 60). Task bez polaska nema predloga.
- Uslov vuče (`Pogon` E / D) važi za vučnu lokomotivu taska (`OP_SerijeLokomotiva.VrstaVuce`); bez vučne lokomotive mesto se preskače i to se kaže.
- Na svaku lokomotivu taska ide jedan mašinovođa: za vučnu je u pravilima, a za svaku dodatnu (potisak) mesto Mašinovođa sa `LokomotivaID`, polazna stanica, vožnja, napomena „Lok … – potisak“.
- Popunjavanje samo dodaje. Postojeće mesto pokriva predlog iste uloge (prvo sa istom napomenom, pa bilo koje), a mašinovođa lokomotive samo po lokomotivi.
- Automatski (`Izvor = AUTO`): jednom po tasku, pri nastanku (izbor rute, split, spajanje: `Kreiraj`, `PromeniRutu`, `Zameni`), u istoj transakciji, samo otvorenom tasku aktivnom za planiranje sa polaskom; upisuju se vrsta i `OsobljePopunjeno`. Posle toga po pravilima dodaje samo korisnik (dugme „Popuni radna mesta“); mesta koja task nema su tada isključena (ranije uklonjena), osim mesta sa uslovom vuče.
- Lokomotive (`SacuvajLokomotive`): nova dodatna lokomotiva dobija mašinovođu; mesto skinute lokomotive (ili one koja je postala vučna) prelazi na dodatnu lokomotivu bez mašinovođe ili se briše, ako zadatak nije poslat (inače ostaje uz upozorenje). Mašinovođa koga je korisnik uklonio za lokomotivu koja ostaje ne vraća se (upozorenje „Lokomotiva … nema mašinovođu“). Dizel vučna bez pomoćnika daje upozorenje, pomoćnik se ne dodaje sam.
- Ručna izmena mesta postavlja `Izvor = RUCNO`. Rukovalac manevre je Manevrista sa napomenom „Rukovalac manevre“; Pomoćnik mašinovođe (`POMOCNIK_MASINOVODJE`) se u Ponudi osoblja nudi osobama sa oznakom `PomocnikMasinovodje`, kao ostalo radno mesto.
- Ponuda osoblja: mašinovođa dodatne lokomotive je ostalo radno mesto (lista „Ostala radna mesta“) sa svojom ponudom: mašinovođe sa smenom u terminu mesta, bez odsustva i drugog zadatka (i na istom tasku), sa serijom te lokomotive i prugama taska; ko nije u stanici dolazi sam sa AUTO. Glavni mašinovođa je mesto Mašinovođa bez lokomotive, poznaje serije lokomotiva koje nemaju svog mašinovođu, a zadaci ostalih mesta mu se ne računaju.

**8.16 Kašnjenje taska i gantogram taskova JOBS-a** (OP_070, 10.12.2026; `TaskRepo.UpisiKasnjenje`, `frmOPGantogramJobs`). Dopuna pravila vremena (3.12.2026):
- ETA = (ATD, a bez njega ETD) + `TrajanjeMin` + `KasnjenjeMin` (`TaskRepo.TrajanjeSaKasnjenjem`). Sledeći otvoren task pravca bez ATD-a polazi kad prethodni stigne (ATA, a bez nje ETA) + svoje čekanje `CekanjeMin`; završen task se ne menja.
- Čekanje u stanici (odluka 10.12.2026): kad se ETD otvorenog taska bez ATD-a postavi ručno (prevlačenje, Vremena, kasni polazak) kasnije od dolaska prethodnog taska pravca, razlika se pamti u `OP_Task.CekanjeMin` (`TaskRepo.ZapamtiCekanje`), pa je preračun niza od ranijeg taska ne briše. ETD jednak ili raniji od dolaska prethodnog daje čekanje 0.
- Kašnjenje polaska (`POLAZAK`): samo otvoren task bez ATD-a; ETD se pomera za uneti broj minuta. Kašnjenje u vožnji (`VOZNJA`): otvoren ili lansiran task sa polaskom; minuti se sabiraju u `OP_Task.KasnjenjeMin` (ukupno ≥ 0) i pomeraju ETA. Negativan broj ispravlja raniji unos.
- Svaki unos ide u `OP_TaskKasnjenje` (vrsta, minuta, stanica, razlog, ETD/ETA posle, ko i kada) i u Tok posla (`TASK_KASNJENJE`); posle upisa se niz pravca preračunava u istoj transakciji, a preklapanje lokomotiva odbija ceo upis.
- Prevučen otvoren task bez ATD-a na gantogramu dobija novi ETD (isto kao „Vremena“ na ekranu Taskovi). Lansiran i završen task se ne prevlače.
- Novi delovi posle splita i spajanja kreću sa kašnjenjem i čekanjem 0 (potvrđeno 10.12.2026; vrednosti ostaju na storniranom izvornom tasku).
- Radna mesta (odluka 10.12.2026): program ih ne pomera sam. Posle promene vremena (gantogram JOBS-a, Vremena i Završetak na ekranu Taskovi, kašnjenje) `DijalogRadnaMesta` javlja mesta otvorenih i lansiranih taskova koja više ne prate task, sa predlogom (`TaskPravila.PomeriTacku`: pre polaska kao polazak, posle kraja kao kraj, između srazmerno); korisnik čekira šta se pomera (`TaskRepo.PomeriMesta`, događaj TASK_OSOBLJE). Mesto sa poslatim ili prihvaćenim zadatkom nije unapred čekirano; ako se pomeri, pomera se i vreme zadatka, a radniku treba javiti.

**8.17 Rezi vožnja** (OP_071, 10.12.2026; `Pravila/RezijskaVoznja.cs`, `TaskRepo.SacuvajLokomotive`, `TaskRepo.PripremiReziVoznju`). Naziv je „Rezi vožnja“: lokomotiva ide prazna, bez bruta i NHM-a, samo pravac i vreme.
- Kad se tasku dodeli lokomotiva (vučna ili potisak) čija stanica iz Ponude lokomotiva nije polazna stanica taska, ispred taska se umeće task vrste REZI (`Nastanak` = `VrstaTaska` = `REZI`): lokomotiva sama vozi od svoje stanice do polazne stanice taska. Stanica lokomotive je ista kao u Ponudi (plan, ručno, GPS, matična).
- Ruta i trase: kao u izboru rute na tasku (alternative, najbolja kombinacija trasa bez bruta), bira se najkraća, pa ona sa manje km bez trase; električna lokomotiva traži elektrificiranu rutu ako postoji. Za delove bez trase odmah ide zahtev za ad hoc trasu na JOBS taska zbog koga se vozi. Bez rute lokomotiva se dodeli bez režijske vožnje, uz upozorenje.
- Vreme: trajanje = km / `BRZINA_PRAZNE_VOZNJE_KMH` (50), bez obrade. ETA = polazak taska, ETD = ETA − trajanje; REZI ne kreće pre kraja prethodnog taska ili posla lokomotive ni pre sadašnjeg trenutka; kad zato stiže posle polaska, **ETD taska se pomera na dolazak REZI** (pamti se čekanje u stanici, niz taskova pravca se preračunava), uz događaj na tasku i poruku. Lokomotiva je zauzeta na REZI tasku kao na svakom tasku; preklapanje REZI taska i taska zbog koga se vozi nije greška.
- Evidencija: `OP_RezijskaVoznja` (lokomotiva, REZI task, task zbog koga se vozi, od–do stanica, km, polazak, dolazak, izvor lokacije, ko i kada); km i vremena prate REZI task. Radna mesta po vrsti REZI: mašinovođa u polaznoj stanici za vreme vožnje.
- Otvorena REZI bez ATD-a stiže do novog polaska svog taska (izmena vremena, kašnjenje polaska, niz pravca), ali ne kreće pre kraja prethodnog taska lokomotive ni pre sadašnjeg trenutka; ako zato stiže kasnije, ETD taska se pomera na njen dolazak. Lokomotiva skinuta sa taska ili storniran task: otvorena REZI se stornira (krenula ostaje, uz upozorenje). Split i spajanje: REZI prelazi na novi task koji polazi iz njene krajnje stanice sa istom lokomotivom, inače se stornira. REZI se ne deli i ne spaja; brisanje taskova najave briše i njihove REZI.
- Ekran Taskovi: REZI je odmah ispred svog taska, Redosled „Rezi vožnja“, JOBS „… · rezi vožnja za task N“, Nastao „Rezi vožnja“; Bruto, EA i Dužina prazni. Gantogram lokomotiva: posebna narandžasta traka „T N Rezi vožnja – od – do“ / vreme i task zbog koga se vozi. Test-dodela lokomotiva (TestOkruzenje) pravi REZI isto kao ekran. Bez OP_071 lokomotiva se dodeli bez rezi vožnje.

**8.18 Preklapanje poslova osoblja** (10.12.2026; `PonudaOsoblja.Preklapanje`, `DeliSmenu`, `IstaSmena`; test okruženje `TestOkruzenje.Stize`).
- **Mašinovođa ne vozi dve lokomotive u isto vreme.** Zauzetost mašinovođe je svaki njegov zadatak mašinovođe koji se preklapa sa terminom (uz odmor posle smene), i kad je zadatak tek predložen (PREDLOZEN), ne samo poslat ili prihvaćen; važi i za vučnu i dodatnu lokomotivu istog taska.
- **Pregledač kola (prijem, predaja) i vozovođa:** kad je u istoj ili susednoj stanici (mrežom do 15 km, `SusednaStanicaKm`) i u okviru iste smene potreban isti posao, bira se ista osoba. Kod njih je preklapanje poslova u istoj smeni dozvoljeno: zadatak druge od ovih uloga u istoj ili susednoj stanici, kad jedna smena osobe pokriva oba termina, nije zauzetost. U ponudi je takva osoba prva među onima koji prolaze („Preporučen · ista smena, ista / susedna stanica“), i kad je u susednoj stanici ne traži AUTO ni prevoz (11.12.2026).
- Ostale uloge (manevrista, pomoćnik, mašinovođa manevre…) i dalje ne mogu imati poslove koji se preklapaju.

**8.19 Trenutna stanica lokomotive bez GPS-a** (OP_072, 10.12.2026; `OP_Lokomotive.TrenutnaStanicaID`, `LokomotiveRepo.BezGps` / `SacuvajTrenutne`, `DijalogTrenutnaStanica`, `PonudaLokomotivaTaska`).
- Lokomotiva ima polje „Trenutna stanica“ (šifarnik Lokomotive i serije), uz vreme i korisnika poslednje izmene.
- Pre planiranja (JOBS, „Test: izbor najava“) program čita GPS i prikazuje sve aktivne lokomotive u planiranju (`UPlaniranju`) čija se GPS pozicija ne može pročitati (oznaka nije uparena ili nema pozicije). Korisnik unosi ili menja stanicu i potvrđuje sa OK; Odustani prekida planiranje. Kad GPS ne odgovara, na spisku su sve aktivne lokomotive. Kad sve imaju GPS, prozor se ne prikazuje.
- Lokacija lokomotive u ponudi za task: kraj prethodnog taska ili posla → ručna lokacija (u putu, rasformirana, OP_047) → **GPS** → **trenutna stanica** → matična stanica. GPS ima prednost nad unetom stanicom.
- Bez OP_072 prozor se prikazuje, ali se stanica ne čuva, a planiranje ide bez nje.

**8.20 Jedan manevrista po stanici** (11.12.2026; `RadnaMestaTaska.Predlog`, `TaskRepo.Manevristi`).
- U stanici je potreban samo jedan manevrista. Pravila vrste taska koja traže više manevrista u istoj stanici daju jedno mesto (najraniji početak, najkasniji kraj).
- Kad je manevrista potreban u krajnjoj stanici jednog taska, a sledeća lokomotiva kreće iz te stanice, potreban je samo jedan: manevrista drugog (nestorniranog) taska u istoj stanici, u istoj smeni (oba posla od najranijeg početka do najkasnijeg kraja staju u 12 h, `SmenaManevristeH`), pokriva i ovaj task, pa se novo mesto ne dodaje (u predlogu „manevrista je na tasku N“, može se ručno čekirati).
- Važi za automatsko popunjavanje pri nastanku taska, dugme „Popuni radna mesta“ (manevristi se čitaju iz baze, ne samo sa ekrana) i test okruženje. Postojeća mesta se ne brišu.

## 9. Faze rada i prihvatanje

| Faza | Sadržaj | Prihvatanje |
|---|---|---|
| **0** | Na kopiji baze: `OP_001`, `OP_002`, `OP_003`, `OP_004`. Poruke i rezultate upiši u `docs/PROVERA_REZULTAT.md` | Drugi prolaz skripti ne dodaje redove; postojeće forme rade isto |
| **1** | `Podaci/`, `Pravila/` (Latinica, NaziviStanica, ParametriPravila), meni Transport sa praznim formama i pravima | Projekat se gradi; grupe su vidljive u meniju Transport; grep iz pravila 3.4 je prazan |
| **2** | Šifarnici 7.8 | Svaka forma čita i čuva; poruka o konkurentnosti radi; „Dopuni iz starog šifarnika“ dodaje samo nove redove |
| **3** | Trase 7.6, pravilo 8.11 | Dva uzastopna uvoza daju tačne razlike; Planer i Dispečer rade isto |
| **4** | Registar 7.7, pravila 8.12–8.13 | Pruga 1 je tačna od Beograda do granice; po nazivu je povezano ≥ 525 mesta |
| **5** | Plan i posao 7.1–7.2, pravila 8.1–8.7 | Najava sa 2.150 t na seriji 185 (tablica 1.600 t) daje predlog dvostruke vuče; posao bez trase dobija NEMAMO_TRASU; preklapanje se ne može potvrditi |
| **6** | Osoblje 7.3–7.4, pravila 8.8–8.9 | Smene iz turnusa su tačne; bolovanje iz `Bolovanje` isključuje osobu; odbijanje nudi sledećeg |
| **7** | Tok posla 7.5, pravilo 8.10 | Jedna najava prolazi faze 1–7; faze 5 i 7 dolaze iz Dispečera bez ručnog unosa |
| **8** | Optimizator (`Planiranje/Optimizator/`, Python 3.11, FastAPI, OR-Tools CP-SAT, nalog iz `OP_005`); `POST /plan/nedeljni` i `/plan/operativni` upisuju NACRT u `OP_PlanVerzija` | „Predloži plan“ vraća nacrt za ≤ 30 s; nema preklapanja ni kršenja kvalifikacija |
| **9** | Integracija, svaka stavka uz odobrenje: objava trasa u `OperativniPlanTrasa*`, „Prebaci u spisak vozova“ (`OperationsRepository.AddTrain/LinkNajava`) | Posle probnog rada od bar mesec dana |

Na kraju svake faze u `docs/PLAN_RAZVOJA_OP.md` upiši „Urađeno“, datum i otvorena pitanja.

## 10. Otvorena pitanja (pitaj korisnika kad dođeš do njih)

1. Masa lokomotive: samo u ukupnoj masi ili i u vuči (`MASA_LOK_U_VUCI`)?
2. Prve relacije i serije za ručnu tablicu masa; relacije za vreme iz knjižica.
3. Primer Excela trasa (provera `ExcelRoutes.Read`).
4. Vrednosti kolone `Kolosek` u `Telegrami`.
5. Jedinica `Tara` / `Neto` u `TeretnicaStavke` (t ili kg).
6. Kolona radnika i ključ u `dbo.Dopust`; koja vrednost `StatusGodmora` znači odobren odmor.
7. `Bolovanje.ZaposleniID` = `Delavci.DeSifra`? (proveriti)
8. OSM mapa: jednokratni uvoz ili stalno osvežavanje.

---

## 11. Dorada KP-26-11-03-Mreza i stanice (3.11.2026)

Ulaz: `05_Mreza_pruga/RAZVOJ_Mreza_i_stanice.md`. Kada se razlikuju, važi ovaj odeljak, jer dokument ne poznaje postojeći model.

**Odluke korisnika od 3.11.2026:**
- Podaci idu u postojeće OP_ tabele: `RegPruga` u `OP_Pruga`, `RegPrugaStavka` u `OP_PrugaMesto`, `MrezaGrana` u `OP_MrezaVeza`. Nema drugog grafa.
- „Dopuni iz starog šifarnika“ ostaje pored „Uvezi Registar“, jer Registar pokriva samo SRB.

**Skripte (redosled):** `OP_009_MrezaSema.sql`, zatim `OP_010_MrezaPodaci.sql` prvo sa `Potvrdi = 0`, pa sa `Potvrdi = 1`. Važeća verzija Registra mora da postoji. `OP_010` pravi `gen_OP_010.py` iz `mreza_srb.json`. Skripta briše `RegPruga`, `RegPrugaStavka` i `MrezaGrana`, ako postoje. Kopije `OP_Stanice_bak_20261103` i `OP_MrezaVeza_bak_20261103` ostaju, a `OP_900` ih ne briše: pre njega ih treba obrisati ručno, inače šema ostaje.

**Ključ mesta i uparivanje.** `RegKljuc` je `U:šifra`, `N:naziv` ili `GR:pruga:rb`. Uparivanje: ključ, Kod, šifra i naziv, šifra, naziv latinicom, naziv ćirilicom, alternativni naziv. Isti naziv sa drugom šifrom ili dalje od 30 km je drugo mesto. Šifra 16201 (Beograd ranžirna A i B) ne određuje mesto bez naziva.

**Duplikati.** Red ostaje sa `Aktivna = 0` i `DuplikatOd`, a sve reference prelaze na glavnu stanicu automatski u `OP_010`, a ručno kroz „Spoji duplikate“. Svako čitanje preko `IzvorniID` koristi `COALESCE(DuplikatOd, ID)`, jer `UX_OP_Stanice_IzvorniID` ne dozvoljava da glavna stanica preuzme više veza sa `dbo.stanice`.

**Graf.** `OP_MrezaVeza` je jedini graf. `DuzinaKm` ima tri decimale. Veza je jedinstvena po paru stanica: za par na dve pruge ostaje pruga višeg ranga. `Klasa` je D4, C3..., kao u `OP_PrugaMesto` (u `mreza_srb.json` se ta vrednost zove „kategorija“). Kategorija za raspodelu kilometara je `OP_Pruga.Kategorija`. Dužina deonice dodate iz naziva pruge koja je kraća od prave linije računa se iz koordinata.

**Zastoji na ekranu Mreža i stanice.** Po odluci korisnika, ruta se na ovom ekranu računa uvek: osovinsko, vuča, zatvor iz telegrama i pruga na KiM samo se prijavljuju, sa deonicama i kilometrima. Ako postoji i ruta bez zastoja, navodi se i nudi među kombinacijama. Ručni zatvor sa mape i dalje isključuje deonicu. Planer i ekran Trase isključuju zatvorenu deonicu kao i ranije.

**Rutiranje** (`Pravila/Rutiranje.cs`):
- Dijkstra, a za alternative Yen. Planer (`Ruta`) i ekran koriste isti graf; planer zaobilazi KiM.
- Vuča i osovinsko isključuju deonicu samo kad je podatak poznat i ne odgovara; deonica bez podatka ide na listu upozorenja. Osovinsko iz klase: A 16, B 18, C 20, D 22,5 t.
- Dužina voza daje upozorenje. Telegram ZATVOR isključuje deonicu, a levi ili desni kolosek na dvokolosečnoj pruzi daje upozorenje o smanjenom kapacitetu.
- Servis `GET /api/ruta` nije rađen: program računa u istom procesu, a drugog korisnika servisa nema.

**Trase.** „Izračunaj rutu“ u `frmOPTrase` puni `RastojanjeKm`, `KmMagistralno`, `KmRegionalno`, `KmLokalno`, `KmManipulativno`, `KmDizel`, `KmElektro`, `NajmanjiVmax`, `NajveciUspon`, `RutaIzracunata` i `OP_TrasaStanice`. Račun je za jednu izabranu trasu. Uvoz trasa prepoznaje i `NazivStari` i naziv ugašenog duplikata.

**Uvoz Registra.** „Uvezi Registar“ otvara `frmOPRegistar`, pa uvoz ima jedan put. Potvrda usklađuje stanice po ključu, a novo mesto dobija se bez koordinata i vidi se u filteru „Za proveru“. Koordinate, trasa, elektrifikacija i dužina iz koordinata se ne menjaju. Koordinate za novo mesto iz OSM-a daju samo skripte u `05_Mreza_pruga/skripte_v2`.

**Pravilo 3.1.** `Tema/IzgledForme` se ne menja: na tabu Mapa forma sama širi okvir tabova.

## 12. Dorada: AUTO, Samo domicilna i prevoz (4.11.2026)

Na tabu Osobe ekrana Osoblje i kvalifikacije su čekiranja „AUTO“ i „Samo domicilna“. Kolona `UPlaniranju` se na ekranu zove „Uključi u plan“. Čuvaju se u `OP_OsobljePlan`, skripta je `OP_011_OsobljeAutoDomicilna.sql`, a program ne radi bez nje. „Samo domicilna“ traži matičnu stanicu. Za matičnu stanicu se nude samo aktivne stanice sa `Drzava = SRB`. Skripte su `OP_011`, zatim `OP_012`.

**Samo domicilna** važi za pregledače: nudi se samo u matičnoj stanici. Pregledač bez oznake može i na drugu stanicu, sa vremenom puta po mreži.

**AUTO i par.** Važi za mašinovođe i pregledače koji nisu na lokaciji. Ko ima AUTO ide sam. Mašinovođa i pregledač za prijem idu u istu stanicu, pa se prvo traži par: ako polaze sa iste lokacije, oboje su slobodni do vremena prijema i jedno ima AUTO, drugo ide s njim, bez vozača. Par je ispred ostalih u ponudi i bira se sam uz izabranu osobu, a može da se promeni. Zadatak para počinje kad vožnja počne.

**Vozač iz osoblja.** Ako u paru niko nema AUTO, isti vozač vozi oboje do vremena prijema. Ko je sam bez AUTO (bez para ili sa druge lokacije) dobija svog vozača, a to važi i za pregledača na predaji. Vozač je najbliži slobodan mašinovođa, pregledač, vozovođa ili manevrista sa AUTO: aktivan, u planiranju, sa smenom i bez odsustva i drugog zadatka u vreme vožnje (do putnika, pa do cilja, po mreži, brzinom `BRZINA_PRAZNE_VOZNJE_KMH`). Ko nema ni par ni vozača ne može da se izabere.

**Vozač dobija zadatak** u `OP_Zadatak` sa ulogom `PREVOZ_MASINOVODJA`, `PREVOZ_PRIJEM` ili `PREVOZ_PREDAJA`, od početka vožnje do dolaska. Šalje se zajedno sa zadatkom osobe koju vozi i mora biti prihvaćen da bi posao prešao u fazu 4. Ako osoba odbije, prevoz se otkazuje. Ako vozač ili osoba iz para odbije, predlaže se novo rešenje za onoga ko je ostao. Povratak vozača se ne računa, po odluci korisnika.

## 13. Dorada: vremena turnusa (4.11.2026)

Dnevna smena je 07–19, a noćna 19–07. Skripta `OP_013_TurnusVremena.sql` menja postojeće turnuse i smene iz turnusa; dijalog za ručnu smenu nudi ista vremena.

## 14. Dorada: merodavne stanice najave i podaci za planera (4.11.2026)

Ovo menja pravilo 8.1 i opis `PlanOtpravnaID` / `PlanUputnaID`. Skripta je `OP_014_NajavaStanice.sql`, a program ne radi bez nje.

**Stanice.** Otpravna je stanica iz najave ako je u Srbiji, inače `OtpravnaGr`. Uputna je stanica iz najave ako je u Srbiji, inače `Uputnagr`. Granica „Nema“ znači da granica nije upisana. Strana stanica bez upisane granice ostaje kakva jeste, pa se za nju javlja „Nema rute“. Stanica je u Srbiji ako je tako vodi `OP_Stanice` ili `dbo.stanice`. Stanica sa praznom državom u obe tabele računa se kao strana.

**Podaci.** Planer vidi kilometre, bruto, BTTO, broj kola i tip kola u tabeli „Bez lokomotive“ i na ekranu Posao.
- **Km:** dužina rute po `OP_MrezaVeza`, a dužine su iz stacionaža Registra. Po odluci korisnika koristi se mreža iz Registra; `dbo.Daljinar` nije upotrebljiva (jedan red iz 2007). Kad zatvor iz telegrama traži obilazak, računa se ruta sa obilaskom.
- **Bruto:** iz Teretnice, a dok je nema iz najave, kao u pravilu računanja mase.
- **BTTO:** bruto (t) × km, po odluci korisnika.
- **Tip kola:** `dbo.Najava.SerijaVagona`.

## 15. Dorada: granična mesta (4.11.2026)

Državne granice iz Registra nose nazive koje planeri koriste (`Bogojevo gr.`, `Šid gr.`), a naziv iz Registra je u `NazivStari`. Skripta je `OP_015_GranicneStanice.sql`; pokreće se ponovo posle svakog `OP_010`, jer `OP_010` vraća nazive iz Registra. Ona spaja i stanice koje su isto mesto kao stavka Registra, a stanicu „Nema“ gasi. Polja Od i Do na mapi nude samo aktivne stanice sa `Drzava = SRB` koje su u mreži. Kad ruta ne postoji zbog osovinskog, mapa to kaže i navodi dužinu rute bez te provere. Planer proverava osovinsko samo na ekranu rute na mapi, a ne pri računu posla.

Trasa čiji naziv počinje stranim delom u zagradi, npr. „(Vinkovci) - Šid“ ili „(Dobova) - Šid“, kreće sa graničnog mesta istog naziva (Šid gr.), a ne iz stanice Šid. Isto važi za kraj „Šid - (Vinkovci)“. Ovo važi i kad sused iz zagrade nije granično mesto iz Registra (za Šid gr. je to Tovarnik). Trasa bez zagrade („Šid - Ruma“) ostaje u stanici. Dorada je od 7.11.2026.

**Spajanje van mreže.** `OP_016_SpajanjeStanica.sql` spaja stanice van mreže sa mestom iz Registra istog ili sličnog naziva, po proverenom spisku. Spaja se kad se naziv poklapa i stanica je blizu, ili kad nema koordinate, a naziv je jasno isti. Stanice na KiM i u inostranstvu bez takvog para se ne spajaju, jer bi dale pogrešnu rutu.

## 16. Dorada: kombinacije trasa na mapi (4.11.2026)

Uz rutu na mapi prikazuje se do 5 kombinacija trasa (`Pravila/KombinacijeTrasa.cs`): duž najkraće rute, duž dve alternativne i lanci trasa preko cele mreže, jer trase često idu preko čvorova koje najkraća ruta zaobilazi (Beograd ranžirna). Lanac može biti najviše 40% duži od najkraće rute. Izabrana kombinacija crta svoju rutu na mapi.
- Trasa ulazi ako važi na izabrani dan (važeća verzija ili odobrena ad hoc), ako su joj obe krajnje stanice na ruti u smeru vožnje i ako dozvoljava uneti bruto i dužinu voza. Podatak koji trasa nema ne isključuje je.
- Za isti deo rute ostaje trasa sa najvećom masom, a broj ostalih se ispisuje uz nju.
- Poredak: najmanje kilometara bez trase, najmanje trasa, najveća dozvoljena masa, najkraća ruta.
- Ekran Posao prikazuje istu ponudu za najavu, sa brutom i dužinom iz najave. Račun je zajednički (`KombinacijeTrasa.SaZastojima`).
- Trase su u bazi bez vremena polaska i dolaska, pa se presedanje i dani saobraćaja ne proveravaju. Knjižice reda vožnje se za sada ne uključuju, po odluci korisnika.
- Trasa bez povezane stanice vezuje se po nazivu, a strana krajnja stanica po graničnom mestu sa tim susedom (`Vršac – Stamora Moravita` ide do `Vršac gr.`). Iz naziva `(Stamora Moravita) - Vršac` uzima se granica, iz početnog naziva `Kraljevo - Stalać` prva stanica, a iz krajnjeg `Novi Sad ranžirna - Subotica teretna` poslednja. To važi samo pri računu i ne upisuje se u `OP_Trase`.

## 17. Dorada: pregled plana (4.11.2026)

Skripta je `OP_017_PosaoStanice.sql`, a program ne radi bez nje. Ona ispravlja poslove napravljene pre `OP_014` koji kao stanicu imaju „Nema“.
- **Red lokomotive** je u jednom redu: broj, `EL` ili `DZ`, i `GPS` ako ga ima. Podatak koji lokomotiva nema se ne piše.
- **Kolona Najava** je `ID iz Najave / status` (`dbo.StatusVoza`). Traka i poruke koriste `BrojNajave`, a ID kad broja nema.
- **Telegram.** Plava zastavica sa brojem znači da na rutu utiče telegram: aktivan zatvor koji se obilazi ili prolazi, ili upozorenje na ruti. Desni klik u tabeli ili na traci daje spisak telegrama, izbor prikazuje telegram, a odatle se otvara ekran Telegrami na tom redu.

## 18. Dorada: šta ulazi u plan (4.11.2026)

Skripta je `OP_018_NajavaDatumi.sql`.
- **Ne ulazi:** najava u statusu 7 (Predato) i najava sa stvarnom predajom. Ne pravi se posao pri „Uzmi najave“ i ne prikazuje se u planu. Posao koji već ima lokomotivu ostaje u kalendaru.
- **Ulazi i status 4** (Nije pokrenuto – U Srbiji, dorada 6.11.2026): najava u statusu 4 ulazi u plan i kad joj je predviđeno primanje pre perioda ili prazno; tada se gleda stvarno primanje. Posao se planira od početka perioda, a aktivan posao takve najave ostaje u svakom planu dok voz ne bude predat. Uslovi su `NajaveRepo.UslovPerioda` i `PlanRepo.UPeriodu`. Skripta nije potrebna.
- **Prazan datum** u `dbo.Najava` je `1900-01-01`. `OP_vNajava` umesto datuma pre 1950. daje NULL. To ispravlja pogrešno zatvaranje poslova i poruku „Predaja posle predviđene“.

## 19. Dorada: tab Pruge na ekranu Mreža i stanice (4.11.2026)

Bez nove skripte. Račun je u `Pravila/PregledPruga.cs`.
- Tab **Pruge** daje za svaku prugu kilometre, elektrifikaciju (Da, Ne, Delimično, Nepoznato) i broj trasa i najava koje je koriste; ispod su deonice izabrane pruge. Podrazumevano su prikazane samo pruge koje se koriste.
- **Koristi se** znači da je pruga na ruti važeće trase ili najave iz poslednjih 90 dana. Ni trase ni najave nemaju upisan put, pa je to najkraća ruta po mreži.
- **Elektrifikacija** se čita samo sa deonice (`OP_MrezaVeza.Elektrificirana`), a prazno je „Nepoznato“.
- Izračunata ruta na mapi dodatno navodi pruge kojima prolazi.

## 20. Dorada: elektrifikacija po zvaničnom spisku (4.11.2026)

Skripta je `OP_019_Elektrifikacija.sql`, a izvor Prilog 3.4 Elektrificirane pruge. Spisak važi i preko OSM podatka.
- **Cele pruge:** M1–M4, M7, M11–M20, M24–M31, R1, R13, R14 i L18. Sve ostale pruge nisu elektrificirane. Jagodina – Ćuprija – Paraćin je u važećem Registru deo pruge M2.
- **Delimično:** M5 Dimitrovgrad – granica, M6 Beograd Centar – Pančevo varoš, R5 Novi Sad – Sajlovo, R11 Kraljevo – Požega, R15 Mala Krsna – Požarevac. Na ovim prugama je `OP_Pruga.Elektrificirana` NULL, a o svakoj deonici odlučuje `OP_MrezaVeza`.
- Posle novog uvoza Registra skripta se pokreće ponovo: nova deonica uzima vrednost sa pruge, a skripta prekida rad bez izmena ako se broj deonica delimičnih pruga promeni.

## 21. Dorada: aktivne lokomotive (4.11.2026)

Skripta je `OP_020_AktivneLokomotive.sql`. Aktivne su 28 lokomotiva sa spiska korisnika i sve lokomotive serija 186 i 193; ostale postaju neaktivne, bez brisanja. Dodate su serije 186 i 383. Lokomotiva serije 186 još nema u bazi.

## 22. Dorada: Taskovi (6.11.2026)

Ekran `frmOPTaskovi` (Transport / Planiranje / Taskovi, posle „Najave bez plana“). Skripta šeme je `OP_022_Taskovi.sql`, a prava `OP_023_FormaTaskovi.sql` (dbo.Forme, iste grupe kao `frmOPPosao`). Program ne radi bez `OP_022`. Obe skripte pokreće korisnik na radnoj bazi, posle `OP_021`, a posle njih `OP_024_TaskTrajanje.sql` (trajanje taska) `OP_025_TaskOsoblje.sql` (osoblje taska) i `OP_027_TaskOsobljeUloge.sql` (ostale uloge; posle `OP_026` se pokreće ponovo). Program ne radi bez njih.

**Tok.**
1. Ekran prikazuje samo taskove perioda (zahtev 03.12.2026): lista JOBS, „Uzmi JOBS“, „Svi taskovi perioda“ i „Obriši taskove JOBS-a (proba)“ su izbačeni, a JOBS se pri osvežavanju ne čitaju. Taskovi se biraju po prikazu (Svi / Otvoreni / Otvoreni danas / Kasne) i po statusu (Otvoren / Lansiran / Završen / Storniran; „Storniran“ uključuje „Prikaži stornirane“). Jedan red je jedan task; kolona JOBS daje oznake JOBS-a taska. Ponuda trasa (podrazumevano isključena) računa se za posao izabranog taska. Na ekranu nema naziva „najava“ (zahtev 02.12.2026).
2. Izbor najave nudi rute kojima se posao može završiti: isti račun kao „Ponuda trasa“ na ekranu Posao (`frmOPPosao.KombinacijeZa`). Deo bez trase se ovde piše samo kao prva – poslednja stanica, bez čvorova „preko …“. Kolona Elektrifikacija (na svim ekranima sa ponudom trasa) daje Da, Ne ili Delimično, uz km bez kontaktne mreže, po deonicama mreže (`OP_MrezaVeza.Elektrificirana`).
3. „Napravi task“ na izabranoj ruti pravi task. Task prepisuje podatke najave (broj najave, bruto, broj kola, dužina, tip kola) i dobija jedinstven broj (`OP_Task.ID`, identity). Status je Otvoren, a lokomotiva nema.
4. ETD je planirani polazak iz računa posla, a ETA je ETD plus vreme vožnje iz računa posla, srazmerno km izabrane rute. ATD i ATA se upisuju ručno.
5. Ako najava već ima otvorene taskove, uz potvrdu se storniraju. Ako ima lansiran ili završen task, nova ruta se ne bira.

**Model.**
- `OP_Task`: stanice, km, bruto, EA, dužina, tip kola, ETD, ATD, ETA, ATA, `Status` (OTVOREN, LANSIRAN, ZAVRSEN, STORNIRAN), `Nastanak` (RUTA, SPLIT_RUTE, SPLIT_BRUTO, SPAJANJE), `RazlogStorna`, `OpisRute`, `RowVer`.
- `OP_TaskNajava`: najave taska. Posle spajanja ih može biti više. Za svaku najavu se čuvaju bruto i kola koje task nosi, `KmOd`/`KmDo` (gde je task na ruti najave) i `RBDela`.
- `OP_TaskStanica`: stanice rute taska, sa km od početka taska, prugom i trasom deonice.
- `OP_TaskLokomotiva`: tačno jedna `VUCNA`, a ostale su `POTISAK` (filtrirani jedinstveni indeks).
- `OP_TaskVeza`: iz kog taska je nastao novi.

**Redosled** ne zavisi od broja taska. Po najavi se ređa po `KmOd` (deo rute), pa po `RBDela` (bruto deo na istom delu rute). Pogled `OP_vTaskNajava` daje `DeoRute` i `DelovaBruto`, a ekran prikazuje „2“ ili „2.1“, „2.2“. Posle svake promene `RBDela` se prenumeriše 1..n, a stornirani se ne broje.

**Split rute.** Samo otvoren task. Korisnik bira jednu međustanicu (oznaka „promena trase“ pomaže izboru), a dijalog pre potvrde prikazuje delove. Nastaju tačno dva taska (do te stanice i od nje), sa istim sastavom i istim lokomotivama. Svaki od njih se dalje deli po ruti ili po brutu. Vremena se dele srazmerno km, izvorni task se stornira (`RazlogStorna = SPLIT_RUTE`), a novi su otvoreni.

**Split bruto.** Samo otvoren task jedne najave. Korisnik unosi bruto (t) i broj kola (EA) prvog dela, a drugi deo je ostatak. Bruto je veći od 0 i manji od ukupnog; kola su od 1 do ukupno − 1 (0 ako task nema kola). Dužina se deli po kolima. Prvi deo zadržava vremena i lokomotive izvornog taska. Delovi ne moraju da voze u isto vreme: za drugi deo se unose ETD i ETA, a predlog je da polazi kad prvi stigne i vozi isto toliko. Korisnik bira da li drugi deo zadržava iste lokomotive. Ako se vremena tada preklapaju, upis odbija provera preklapanja lokomotiva. Split se može ponavljati.

**Spajanje** (dva ili više otvorenih taskova):
- **Ista ruta** (isti niz stanica): jedan sastav. Bruto, kola i dužina se sabiraju, a najave se spajaju. ETD je najraniji, a ETA najkasniji.
- **Nastavak** (krajnja stanica jednog je početna sledećeg): jedna duža ruta. Važi samo kad taskovi nose iste najave sa istim brutom i kolima.
- Inače se taskovi ne spajaju. Lokomotive svih taskova ostaju: prva vučna ostaje vučna, a ostale su potisak.

**Trajanje taska** (`OP_024_TaskTrajanje.sql`, program ne radi bez nje): `OP_Task.TrajanjeMin` = `TASK_OBRADA_MIN` (180 min = 3 h) + km rute taska / `BRZINA_VOZA_KMH` (40 km/h). Računa se pri svakom novom tasku (izbor rute, split, spajanje), a tabela taskova ga prikazuje uz „Zauzeta do“. Lokomotiva je na tasku zauzeta od ATD (inače ETD) do ATA, a dok ATA nije upisan do kasnijeg od ETA i polaska + trajanje. Isto važi u proveri preklapanja (`TaskRepo.KrajTaska`). Posledica: posle splita rute drugi deo po ETD obično polazi pre kraja zauzetosti prvog dela, pa ista lokomotiva ne može na oba dela dok se ETD drugog dela ne pomeri.

**Ponuda lokomotiva za task** (`Pravila/PonudaLokomotivaTaska.cs`, dijalog na „+ Vučna“ i „+ Potisak“):
- Lokacija u vreme polaska je kraj poslednjeg taska ili posla te lokomotive pre polaska. Ako takvog nema ili se završio pre sada, uzima se GPS (učitava se u pozadini, kao na ekranu Posao), a na kraju matična stanica.
- Km do polazne stanice su po mreži, vreme dolaska je km / `BRZINA_PRAZNE_VOZNJE_KMH`, a „Stiže“ je kasnije od sada i kraja prethodnog posla, plus vreme dolaska. „Na vreme“ poredi „Stiže“ sa polaskom taska.
- Vuča: ako je cela ruta taska elektrificirana, prednost imaju električne. Ako ruta ima deo bez kontaktne mreže, prednost imaju dizel lokomotive. Druga vuča se nudi, uz napomenu i potvrdu.
- Zauzetost: drugi task sa tom lokomotivom (ETD/ATD – ETA/ATA i trajanje) i kalendar lokomotive (posao druge najave, servis, namenska) u vremenu taska. Zauzeta lokomotiva je na dnu i ne može da se izabere. Uz svaku piše i sledeći task.
- Redosled: slobodne, vuča prema ruti, poznata lokacija, stiže na vreme, vreme dolaska, km.

**Lokomotive.** Samo na otvorenom tasku i samo kad task ima ETD i ETA. U istoj transakciji, uz `OP_Lok_{id}`, proverava se:
- drugi task sa tom lokomotivom (stvarna vremena ATD/ATA kad postoje, inače ETD/ETA);
- `OP_vLokomotivaKalendar` (servis, namenska, posao druge najave), osim posla iste najave.

Preklapanje se ne može potvrditi. Promena vremena ponavlja proveru.

**Statusi.** Otvoren → Lansiran traži vučnu, ETD i ETA. Lansiran → Završen traži ATA, a ATD se nudi. Lansiran se vraća u Otvoren. Otvoren ili Lansiran se stornira ručno (`RUCNO`). Split, spajanje i lokomotive menjaju se samo na otvorenom tasku.

**Evidencija i konkurentnost.** Svaka promena upisuje događaj `TASK_*` na posao svake najave taska (vidi se u Toku posla), u istoj transakciji. Svaki upis proverava `RowVer`. Kolona Upozorenje na ekranu javlja task koji polazi pre dolaska prethodnog dela iste najave.

**Osoblje taska** (`OP_025_TaskOsoblje.sql`, program ne radi bez nje):
- Kad su lokomotive određene, uključuje se „Osoblje“ u traci Prikaži. Panel lokomotiva se tada gasi, a na istom mestu se pali panel osoblja (i obrnuto).
- Radna mesta taska (`OP_TaskOsoblje`) unose se ručno dugmetom „+ Radno mesto“: uloga, stanica sa rute taska, vreme od–do i napomena; mogu da se izmene i uklone. Uloge su Mašinovođa, Pregledač prijem, Pregledač predaja, a od `OP_027_TaskOsobljeUloge.sql` i Manevrista, Vozovođa, Mašinovođa na manevri i Ostali (napomena kaže koji posao). Predlog stanice i vremena menja se sa ulogom:
  - mašinovođa, vozovođa i ostali: polazna stanica, od ETD do kraja zauzetosti taska;
  - pregledač na prijemu, manevrista i mašinovođa na manevri: polazna stanica, sat pre ETD;
  - pregledač na predaji: krajnja stanica, sat posle ETA.
- **Ostala radna mesta** (manevrista, vozovođa, mašinovođa na manevri, ostali) imaju u Ponudi osoblja svoj odeljak: bira se radno mesto, a nude se osobe sa tom ulogom u `OP_vOsoblje` (za „Ostali“ svi iz planiranja). Proverava se smena od–do (uz vreme puta), odsustvo i drugi zadatak, i drugo radno mesto istog taska u isto vreme. Ko nije u stanici dolazi sam sa AUTO; vozač iz osoblja se za ova mesta ne traži, a ko nema AUTO ne može da se izabere. Svako radno mesto ima svoj zadatak (`TaskOsobljeID`), pa task može imati više manevrista. Odbijanje na ovim mestima ne otkazuje prevoz.
- Radno mesto kome je zadatak poslat ili prihvaćen ne menja se dok zadatak ne bude odbijen.
- „Odaberi osoblje“ otvara Ponudu osoblja za taj task. Ponuda nudi osobe za stanicu i vreme svakog radnog mesta, po pravilu 8.9 (lokomotive i pruge su sa taska). Za svaku ulogu nudi se prvo radno mesto taska.
- Zadatak se vezuje za task i radno mesto (`OP_Zadatak.TaskID`, `TaskOsobljeID`), a `PosaoID` je posao najave.
- Preklapanje, odbijanje i otkazivanje prevoza gledaju se po tasku: osoba sa zadatkom na jednom tasku je zauzeta za drugi task iste najave. Faza posla se ne menja za zadatke taska.
- Meni „Ponuda osoblja“ sada nudi taskove. Ponuda po najavi ostaje u kodu (`frmOPPonudaOsoblja(posaoId)`).
- Split i spajanje ne prenose radna mesta na nove taskove, jer su vezana za stanice i vremena izvornog taska.

**Prikaz delova.** Traka „Prikaži“ ispod perioda sakriva i vraća delove ekrana: Najave, Ponuda trasa, Taskovi i Lokomotive i stanice. Prostor sakrivenog dela preuzimaju ostali, a jedan deo uvek ostaje vidljiv.

**Brisanje za probni rad.** Dugme „Obriši taskove najave (proba)“ fizički briše sve taskove izabrane najave, i stornirane, sa vezama, stanicama i lokomotivama (`TaskRepo.ObrisiZaNajavu`). Spojen task nestaje i iz druge najave. Na posao se upisuje događaj `TASK_BRISANJE`, a najava se vraća na početak. Pre puštanja u rad dugme treba ukloniti ili ograničiti pravom.

**Nije u obimu:** osoblje na tasku, prenos taskova u plan lokomotiva (Gantt) i Dispečer.

## 23. Dorada: uloge zaposlenih prema radnom mestu (7.11.2026)

Skripta je `OP_026_DelavciUloge.sql`, a na radnoj bazi je pokreće korisnik. Po zahtevu korisnika menja `dbo.Delavci`, kao izuzetak od pravila 3.4 (kao kod dorade Osoblje). Program je ne zahteva.
- Dodaje kolonu `dbo.Delavci.MasinovodjaManevra` (tinyint, podrazumevano 0).
- Radno mesto je `Delavci.DeSifDelMes` = `DelovnaMesta.DmSifra`; kolona `DmSifra` u `Delavci` ne postoji.
- Za sve zaposlene, bez obzira na `DeSifStat` (odluka korisnika 7.11.2026):
  - 7 → `Manevrista`;
  - 8 → `Vozovodja`;
  - 9 i 19 → `Masinovodja`;
  - 10 → `MasinovodjaManevra`;
  - 22 → `Pregledac` i `PregledacKola` (planiranje čita `PregledacKola`).
- Podrazumevano (`@Potvrdi = 0`) skripta samo prikazuje promene, a `@Potvrdi = 1` upisuje.
- `@Prepisi = 0` samo postavlja 1 i ne dira ostale uloge (ni ručno unete na ekranu Osoblje). `@Prepisi = 1` postavlja sve uloge samo prema radnom mestu.
- `OP_027` dodaje `MasinovodjaManevra` u pogled `OP_vOsoblje` (bez ove kolone u `Delavci` vrednost je 0), a Ponuda osoblja je koristi za radno mesto „Mašinovođa na manevri“. Ekran Osoblje je još ne prikazuje.

## 24. Dorada: brojevi pruga u stotinama (7.11.2026)

Skripta je `OP_028_PrugaBrojevi.sql`, a na radnoj bazi je pokreće korisnik. Drugi prolaz ne menja ništa.
- `OP_Pruga.RedniBroj` = stotina po vrsti + broj iz Registra: magistralna 1xx (M1 → 101), regionalna 2xx, lokalna 3xx, manipulativna 4xx (MP3 → 403). Važi za sve verzije Registra.
- `Sifra` (M1, R5, L18, MP3) ostaje zvanična oznaka i ne menja se. Po njoj se vezuju mreža (`OP_010`), elektrifikacija (`OP_019`), deonice pri novoj verziji Registra i granična mesta.
- Uvoz Registra (`RegistarCitac.BrojPruge`) odmah daje nove brojeve. Ključ poređenja i oznake mesta ostaju po broju iz Registra (`PrugaRegistra.BrojRegistra`), a poređenje sa bazom svodi broj na broj iz Registra (`% 100`). Zato uvoz radi isto i pre i posle `OP_028`.
- `OP_010` računa `Sifra` iz `RedniBroj % 100`.
- Novi broj se prikazuje u stablu Registra i povezivanju pruga, u izboru pruge za kvalifikacije („101. Naziv (M1)“), na tabu Pruge ekrana Mreža i stanice (kolona Broj), u spisku pruga na ruti i u opisu deonice na mapi („101 M1“).

## 25. Dorada: provere osoblja i poznavanje serija (7.11.2026)

Skripta je `OP_029_OsobljeSerijeProvere.sql`, a program ne radi bez nje. Pokreće se posle `OP_028`.
- **Provere osobe.** Na tabu Osobe ekrana Osoblje i kvalifikacije su čekiranja „Lekarski pregled“, „Položio periodični ispit“ i „Prošao školovanje“ (`OP_OsobljePlan.LekarskiPregled`, `PeriodicniIspit`, `Skolovanje`). Čuvaju se dugmetom Sačuvaj, kao AUTO. Ponuda osoblja ih za sada ne proverava.
- **Poznavanje serija.** (Od dorade 2 serije su u `OP_OsobljeLokomotiva`, a `OP_OsobljeSerija` se ne čita – odeljak 35.) Matrica „Poznavanje lokomotiva“ je zamenjena matricom „Poznavanje serija“ (`OP_OsobljeSerija`: osoba, serija, važi do). Redovi su aktivne serije, sa vrstom vuče i brojem aktivnih lokomotiva. Radnici su mašinovođe, manevristi i mašinovođe na manevri.
- Skripta prenosi postojeća znanja iz `OP_OsobljeLokomotiva` na seriju lokomotive: rok je najkasniji, a bez roka ako je jedna od tih lokomotiva bez roka. `OP_OsobljeLokomotiva` ostaje, ali je program više ne koristi.
- **Ponuda osoblja** traži da mašinovođa poznaje seriju svake lokomotive posla ili taska (vučne i potiska). Kolona „Serija“ je Da ili Ne, a ocena „Bez serije 185, 193“. Lokomotiva bez serije se ne može proveriti („Lokomotiva bez serije: …“).
- **Optimizator** (`podaci.py`) dobija iste parove osoba–lokomotiva, izvedene iz serija (aktivne lokomotive serije koju osoba poznaje).

## 26. Dorada: JOBS umesto najave (Zadatak 14, 7.11.2026)

Skripte su `OP_030_Jobs.sql` (šema, program ne radi bez nje) i `OP_031_FormaJobs.sql` (prava, iste grupe kao `frmOPPosao`), posle `OP_029`. Ekran je `frmOPJobs` (Transport / Planiranje, prvo dugme „JOBS“). Forma Najava i `dbo.Najava` ostaju kakve jesu.

**Odluke korisnika od 7.11.2026:**
- U JOBS ulaze samo polja iz teksta zadatka. Pošiljalac, Primalac, Otpravna gr, Uputna gr i Faktura ne ulaze.
- Iz trake se sada prave Filtriraj po platiocu, Svi JOBS i LOG. Dokumenta, email, štampa, vagon, Excel i Teretnica dolaze kasnije.
- Planiranje odmah radi samo sa JOBS-om; najava ulazi u plan samo prenosom u JOBS.
- „Datum predviđanja“ je ETD.

**Tabela `planiranje.OP_Jobs`:**
- Šifra je `ID`. Posao prenet iz najave zadržava broj najave, a nov posao počinje od 1.000.000.
- Opšti podaci: platilac, organizator, tip prevoza (`dbo.TipSaobPrevoza`), otpravna, uputna, status (`dbo.StatusVoza`), napomena.
- Relacija: preuzima od operatera (partner prevoznik), predaje operateru, stanica preuzimanja (1), stanica istovara (2), stanica predaje (3), ETD.
- Roba po pravcu: NHM, bruto, broj kola, dužina, neto, RID broj, OM broj (pravac 1 i pravac 2).
- Stanice su iz `dbo.stanice`, a partneri iz `dbo.Partnerji`, sa istim izvorima kao na formi Najava.

**Serija kola (OP_032, 7.11.2026).** Uz broj kola svakog pravca je i serija kola, kao polje pored broja kola na formi Najava (`dbo.Najava.SerijaVagona`, izbor iz `dbo.VagoniSerije`).
- Kolone su `OP_Jobs.SerijaKola1` i `SerijaKola2`.
- Ako kolona nema, a to znači da `OP_032` nije puštena, ekran JOBS pri otvaranju to javlja, a Sačuvaj se odbija sa istom porukom umesto SQL greške „Invalid column name“ (B-09, 10.11.2026).
- Pogledi daju seriju pravca kao `SerijaVagona`, pa je plan, Posao i Taskovi prikazuju kao „Tip kola“.
- Prenos iz najave upisuje i seriju. `OP_032` je dopisuje i već prenetim poslovima, i pokreće se ponovo posle svakog ponovnog `OP_030`.
- Serija koje više nema u šifarniku ostaje na poslu i prikazuje se u izboru.

**Pravci.** Bez stanice 2 posao ima jedan pravac (1 → 3). Sa stanicom 2 ima dva (1 → 2 i 2 → 3), a roba drugog pravca se tada unosi.
- `OP_vJobPravac` daje red po pravcu, a svaki pravac je jedan `OP_Posao` (`RBDeonice` = pravac).
- `OP_vNajava` sada čita `OP_Jobs` (jedan red po poslu, stanica 1 → 3), pa postojeći upiti po `NajavaID` ostaju ispravni.
- `OP_vPosao` čita pravac posla. Plan, Taskovi, Ponuda osoblja i Tok posla time rade sa JOBS-om.
- Taskovi, redosled (`OP_vTaskNajava`), prenumeracija bruto delova i upozorenje o vremenu gledaju se po pravcu.

**Čuvanje.** Jedna transakcija upisuje posao, LOG (`OP_JobsLog`: nov, izmena sa poljima staro → novo, prenos, brisanje) i poslove pravaca.
- Posao pravca bez taska i lokomotiva dobija nove stanice i ETD. Posao koji je u radu se ne menja, uz napomenu.
- Uklonjen pravac 2 otkazuje svoj posao, ako on nema taskova.
- Posle čuvanja se za svaki pravac bez taska pravi task iz najbolje ponuđene rute. Pravac 2 kreće kad se završi zauzetost taska prvog pravca. Bez ETD-a ili rute task se ne pravi, uz poruku. Ruta se menja na ekranu Taskovi.

**Brisanje** je moguće samo dok posao nema taskova ni lokomotiva, a poslovi pravaca se otkazuju.

**Lista:** šifra, platilac, stanice 1–3, ETD, broj otvorenih taskova, status i broj najave iz koje je posao prenet. Podrazumevano su bez predatih (status 7), „Svi JOBS“ prikazuje sve, a filter po platiocu uzima platioca iz opštih podataka. Desno su taskovi izabranog posla po pravcu.

**Privremeno dugme „Prenesi najave u JOBS“.** Najava uneta ili predviđena od izabranog datuma, koja još nije preneta, postaje JOBS sa istim brojem i jednim pravcem: merodavna otpravna → uputna, kao u ranijem pogledu najave. Najava bez dve različite stanice se preskače. Postojeći posao najave ostaje, a nov se pravi samo ako ga nema.

## 27. Dorada: GRAF u Planeru i vagoni na stanicama (Zadatak 15, 7.11.2026)

> **Zamenjeno 12.11.2026.** Pri spajanju sa granom `novi-izgled` (commit 7f29ef2, „Mreza,Najave,Automobili nova mapa“) korisnik je izabrao novu `KontrolaMape`: slojevi su u traci na vrhu, a „Stanje na mreži“ i „Najave“ su njeni slojevi koji se čitaju iz baze (`PlanMrezeRepo`, osvežavanje na 2 min). Opcija „Prikaži vagone na stanicama“ opisana ispod je uklonjena, zajedno sa filterom i listom stavki. GRAF u Planeru i dugme Mapa u Dispečeru otvaraju Mreža i stanice na tabu Mapa (`frmOPStanice.NaMapi`), bez kopije tabele iz Planera, pa nesačuvane izmene nisu na mapi. Ostatak odeljka je istorija.

Bez SQL skripte. Na radnoj bazi se iz `dbo.OperativniPlanMreza` samo čita.

**Dugme GRAF** je u Planeru (Operativni plan), desno od „Sačuvaj plan“ (`Planer.NoviIzgled.cs`). Otvara Mreža i stanice u novom prozoru, odmah na tabu Mapa, uz ista prava kao iz menija (`frmOPStanice`).
- Forma dobija kopiju tabele „Stanje na mreži“ kakva je u Planeru u tom trenutku, sa nesačuvanim izmenama, a bez obrisanih redova.
- Kopija se posle ne osvežava; za novo stanje GRAF se pritisne ponovo.
- Kad se Mreža i stanice otvori iz menija, opcija čita `dbo.OperativniPlanMreza`. Ako tabele nema, lista je prazna.

**Opcija „Prikaži vagone na stanicama“** (`KontrolaMape`) je ispod „Lokomotive na mapi (GPS)“ i „Zatvori iz telegrama“, a podrazumevano je isključena.
- Prikaz ne zavisi od plana: ulaze sve stavke iz Stanja na mreži.
- Stavka bez trenutne stanice se preskače.
- Naziv stanice se poredi bez dvotačke i razmaka („PANČEVO VAROŠ:“ = „Pančevo varoš“), normalizovano kao u ostatku Planiranja (`NaziviStanica.Normalizuj`). Poredi se sa nazivom i starim nazivom stanice, a duplikat vodi na glavnu stanicu.
- Stanica koja nije u mreži, nije aktivna ili ima koordinate 0,0 navodi se u natpisu kao „Bez pozicije: …“.
- Na mapi je jedna žuta oznaka po stanici, sa brojem stavki. Oznaka je u svom sloju, gore-levo od tačke stanice, pa ne pokriva stanice, lokomotive ni zatvore. Prelaz mišem ili klik prikazuje stanicu i spisak „ID voza · Vagoni · Klijent“.
- Ispod opcije su filter (klijent ili stanica), „Uključi sve“, „Isključi sve“ (važe za stavke koje filter prikazuje) i lista stavki sa čekiranjem.
- Izbor se ne pamti: posle isključenja opcije, ili kad se forma ponovo otvori, sve stavke su uključene.

## 28. Test procesa: Osoblje i kvalifikacije (7.11.2026)

Ekran je proveren kroz formu na `Planiranje_RadnaKopija`, pre i posle `OP_026`/`OP_027`, a baza je posle vraćena. Skripte nisu potrebne.

**Provereno i radi:**
- uloge, sa upisom u `dbo.Delavci`;
- matična stanica (domicil) i njena promena;
- Uključi u plan, AUTO, Samo domicilna, Lekarski pregled, Periodični ispit, Školovanje, napomena i „ko je menjao“;
- provere bez matične stanice;
- poznavanje pruga (sa rokom važenja) i serija;
- turnus i promena turnusa (prethodni se zatvara dan ranije);
- odsustvo.

**Ispravljeno posle testa:**
- Promena uloge u tabeli se nije upisivala dok se ne pređe na drugi red. Red je ostajao u izmeni, a Sačuvaj je zatvarao samo ćeliju. Sada Sačuvaj zatvara i izmenu reda.
- Skidanje uloge pregledača nije uspevalo kad je u `Delavci` i stari `Pregledac` = 1, kako ga upisuje `OP_026` za radno mesto 22. Sada se nuluje i `Pregledac`.
- „Važi do“ kod dodele turnusa bilo je podrazumevano čekirano na današnji datum. Turnus od budućeg dana je padao na SQL proveri, a turnus od danas dobijao bi kraj danas. Polje sada počinje prazno, i važi za sva datumska polja koja smeju biti prazna. Ako je „Važi do“ pre prvog dana, ekran to javlja porukom.
- Uloga Mašinovođa manevre se sada menja na ekranu kad `dbo.Delavci` ima tu kolonu (`OP_026`); bez nje je samo za čitanje.
- Kolone tabele osoba imaju srpske nazive.

**Ne radi se na ovom ekranu:** radno mesto (`Delavci.DeSifDelMes`, naziv u `dbo.DelovnaMesta.DmNaziv`) menja se u kadrovskom delu programa. Uloge iz radnog mesta upisuje samo `OP_026`, jednom.

## 29. Ispravke posle testa JOBS → Taskovi (7.11.2026)
- **Dijalog lokomotiva (B-01).** Lista se preuređuje kad stigne GPS, pa je izbor zaključan dok traje učitavanje. Izbor napravljen pre toga vraća se po lokomotivi, a ne po mestu u listi.
- **Taskovi posle akcije (B-03, B-04).** Posle akcije čitaju se samo taskovi; poslovi se tada ne menjaju, a njihov račun je spor.
  - Dugmad akcija su zaključana dok traju upis i osvežavanje.
  - Posle splita i spajanja izabran je prvi novi task.
  - Kursor „čekam“ ostaje dok se ne završi i osvežavanje (`EkranOP.Ucitaj` broji učitavanja u toku).
- **Izbor posle Osveži (Z-04).** Posle povezivanja tabele ostajao je izabran i prvi red, pa je sledeće osvežavanje skakalo na njega. Sada se izbor briše pre vraćanja.
- **„Polazi pre dolaska“ (Z-02).** Upozorenje se poredilo sa „Zauzeta do“ prethodnog dela, koje uključuje obradu posle dolaska. Sada se poredi sa ATA, pa ETA.
- **Stara forma Šifarnici → Osoblje (B-02).** Poruka „Nije uspela selekcija stavki“ dolazila je od `ValueMember` postavljenog posle `DataSource`.
- **ETD taska je sat posle ETD-a JOBS-a (Z-01).** To je obrada prijema (`OBRADA_PRIJEM_MIN` = 60, pravilo 8.3), nije menjano.
- **Šifre JOBS od 1.000.000 (Z-03)** su namerne (odeljak 26).

## 30. Gantogrami zauzetosti na ekranu Taskovi (8.11.2026)

Bez SQL skripte. U zaglavlju ekrana Taskovi su dugmad „Gantogram lokomotiva“ i „Gantogram osoblja“ (`frmOPGanttTaskova`; osoblje crta `GanttPanel` kao nedeljni plan, a lokomotive od 22.11. kontrola iz odeljka 33). Gantogram je samo prikaz; dvoklik na traku taska bira taj task na ekranu Taskovi (po potrebi uključuje „Svi taskovi perioda“).

- **Period** je period ekrana Taskovi i menja se u gantogramu; „Po satima“ je uključeno za period do 3 dana. „Osveži“ čita plan i taskove iznova.
- **Lokomotive:**
  - jedan red po lokomotivi koja ima zauzetost u periodu, a uz „Sve aktivne lokomotive“ i sve ostale;
  - trake taskova traju od ETD/ATD do „Zauzeta do“ (puna traka je vučna, tamna potisak);
  - poslovi sa nedeljnog plana bez taska te lokomotive su isprekidani, a servis i namenska zauzetost iz kalendara šrafirani.
- **Osoblje:**
  - jedan red po osobi u planiranju koja u periodu ima zadatak, smenu ili odsustvo; uz „Sve osobe u planiranju“ prikazuju se sve aktivne;
  - zadaci su pune trake (poslat ili prihvaćen), a ostali su tamni; odbijeni i otkazani se ne prikazuju;
  - smene su zelene, a odsustva šrafirana;
  - radna mesta taskova bez osobe su u redu „Nepopunjena radna mesta“.
- **Preklapanje** zauzetosti u istom redu ima žut okvir; smena se ne računa jer je dostupnost.
- **Prelaz mišem** preko trake prikazuje opis: task, ulogu, relaciju, vreme i status.
- Red sa podnaslovom (serija ili uloge) ima visinu za oba reda teksta, pa je i nedeljni plan za to spreman.

## 31. Serije lokomotiva: pogon, masa po osovini, vlasništvo (10.11.2026)

Skripta `OP_033_SerijePogon.sql` se pokreće posle `OP_032`. Program ne radi bez nje.

- `OP_SerijeLokomotiva` dobija dve kolone:
  - `MasaPoOsovini`: decimal(5,2), u tonama;
  - `Vlasnistvo`: SOPSTVENA ili ZAKUP, a prazno znači da nije uneto.
- **Pogon** je postojeća kolona `VrstaVuce` (E električna, D dizel), pa nova kolona nije dodata. Na formi se to polje sada zove „Pogon (E električna, D dizel)“.
- Na ekranu Lokomotive i serije, tab Serije prikazuje nova polja i omogućava njihov unos.
- **Masa se vodi samo na seriji.** Polje Masa je skinuto sa taba Lokomotive. Plan i ponuda uzimaju masu serije (`PlanRepo`, ranije `COALESCE(l.MasaT, s.MasaT)`). „Dopuni iz starog šifarnika“ više ne upisuje masu lokomotive.
- Kolona `OP_Lokomotive.MasaT` ostaje u bazi, ali je program ne čita i ne menja. Skripta na kraju ispisuje lokomotive čija masa nije ista kao masa serije, pa se masa po potrebi ručno prepiše na seriju.
- Vlasništvo ostaje i na lokomotivi. Ponuda i dalje gleda vlasništvo lokomotive.
- Masa po osovini se za sada samo evidentira. Korisnik je odlučio da se kasnije koristi u rutiranju. Rutiranje već ume da proveri osovinsko opterećenje deonice (`ZahtevRute.OsovinskoT`), ali ga još ne puni iz serije.

## 32. Kartice stanja na ekranu Transport (10.11.2026)

Zadatak je u `RAZVOJ_Transport_kartice.md`. Skripta nije potrebna: brojevi se čitaju iz postojećih tabela, bez procedure `spTransportKartice`.

- Četiri kartice zamenjuju prečice Novi radni nalog, Centralna tabla, Najavljeni vozovi i Pronađi vagon. Te forme ostaju u grupama i u pretrazi (Ctrl+K). Kartice se vide samo na modulu Transport.
- Kod: `MainP.Kartice.cs`, kontrola `Tema/Controls/KarticaStanja.cs`, brojevi `Podaci/KarticeRepo.cs`, a pravila `Pravila/KarticeTransporta.cs`. Ista pravila koriste i filteri formi, pa broj na kartici odgovara broju redova na formi.
- Svaka kartica se učitava posebno. Kad jedan deo ne uspe, samo ta kartica prikazuje „–“. Prava se čitaju bez poruke, a kartica bez prava je zatamnjena.
- Osvežavanje: pri prikazu, na 60 s dok se Transport vidi, ručno (ikona ispod kartica) i pri povratku na glavni prozor (najviše jednom u 10 s).

| Kartica | Broj | Pravilo (stvarne tabele) | Klik otvara |
|---|---|---|---|
| Jobs | novih | `OP_Jobs.Status <> 7` (nije predat), bez taska koji nije storniran (`OP_TaskNajava.NajavaID = OP_Jobs.ID`) | JOBS, filter Taskovi = Bez taskova |
| | sa taskovima | isto, sa bar jednim takvim taskom | JOBS, Sa taskovima |
| Taskovi | danas | status OTVOREN ili LANSIRAN, ruta sa bar dve stanice, `ETD ≤ danas ≤ COALESCE(ETA, ETD)` (po datumu servera) | Taskovi, Prikaz = Otvoreni danas |
| | otvorenih | OTVOREN ili LANSIRAN, bez obzira na datum | Taskovi, Otvoreni (period se širi na sve otvorene) |
| | kasni (sitno) | otvoren task sa `COALESCE(ETA, ETD) < danas` | Taskovi, Kasne |
| Mapa mreže | zatvora danas | telegram koji je zatvor (`Ruta.JeZatvor`) i važi sada ili još danas (`ZatvoriMape.Nivo`, sa dnevnim prozorom) | Mreža i stanice, tab Mapa |
| Osoblje | raspoređeno | aktivna osoba u planiranju (mašinovođa, pregledač, manevrista, vozovođa ili mašinovođa manevre) sa zadatkom POSLAT/PRIHVACEN koji je sada u toku | Dostupnost osoblja, Status sada = Raspoređeni |
| | slobodno | bez odsustva i slobodnog dana danas, a sada nije raspoređena | Slobodni |
| | odsutno (sitno) | odsustvo danas (`OP_vOdsustvo`) ili smena SLOBODAN danas | Odsutni |

- Osoba se broji jednom: odsustvo, pa zadatak, pa slobodan dan. Zbir tri broja je broj osoba koje se broje.
- Ističu se: novi jobovi > 0, kasni > 0 i slobodno = 0. Broj zatvora se ne ističe.
- Izmene formi:
  - JOBS ima filter „Taskovi“ (Svi, Bez taskova, Sa taskovima).
  - Taskovi imaju filter „Prikaz“ (Svi, Otvoreni, Otvoreni danas, Kasne).
  - Dostupnost osoblja ima filter „Status sada“. Ne primenjuje se na nedelju dalju od dve nedelje od današnje.
  - Mreža i stanice se otvara na tabu Mapa (`frmOPStanice.NaMapi`).
- Taskovi za period (`TaskRepo.ZaPeriod`, i na gantogramu) sada obuhvataju i task koji je krenuo pre perioda, a još traje u njemu.

## 33. Raspored lokomotiva na biblioteci GanttChart (22.11.2026)

Bez SQL skripte. Gantogram lokomotiva sa ekrana Taskovi (odeljak 30) crta kontrola `Kontrole/RasporedLokomotiva.cs`, koja nasleđuje `Chart` iz biblioteke Braincase.GanttChart (github.com/jakesee/ganttchart, MIT). Biblioteka je poseban projekat `GanttChart` u rešenju, sa referencom iz `Saobracaj.csproj`. Izvor, licenca i pet malih izmena biblioteke opisani su u `GanttChart/README.md`. Podaci, period, „Sve aktivne lokomotive“, „Po satima“, „Osveži“ i preklapanja su isti kao u odeljku 30. Gantogram osoblja i nedeljni plan i dalje crta `GanttPanel`.

- **Red lokomotive** je grupa biblioteke: zbirna traka od prve do poslednje zauzetosti u periodu, a naziv (broj · serija · vuča) je desno od nje. Svaka traka (task, posao sa plana, servis ili namenska) je poseban red ispod lokomotive, sa nazivom desno od trake. Lokomotiva bez zauzetosti je samo red sa nazivom.
- **Dvoklik** na red lokomotive je skuplja ili širi (ostaje tako i posle „Osveži“). Dvoklik na traku taska bira taj task na ekranu Taskovi.
- **Boje** su kao na `GanttPanel`: puna traka je task (vučna), tamna potisak, isprekidana posao sa plana bez taska, šrafirana servis ili namenska. Žut okvir znači preklapanje. Lokomotiva sa preklapanjem ima žut okvir i na zbirnoj traci.
- **Osa:** po satima su časovi, a na ponoć dan i datum. Po danima su dan i datum, a na početku i prvog u mesecu mesec i godina. Vikend je šrafiran. Period staje u širinu prozora kad može (najmanje 16 px po satu, odnosno 64 px po danu), inače se pomera klizačem.
- **Pomeranje:** točkić pomera redove, a srednji taster ceo prikaz. Kad je naziv lokomotive van vidljivog dela, broj lokomotive se ispisuje uz levu ivicu. Posle „Osveži“ ili promene razmere prikaz ostaje na istom vremenu ako je ono u periodu.
- **Opis** na prelazu mišem: lokomotiva i opis trake (task, uloga, relacija, vreme, status). Na redu lokomotive: broj traka i preklapanja.
- Traka koja počinje pre perioda ili se završava posle njega seče se na granici perioda, jer biblioteka ne crta pre početka. Prava vremena su u opisu.
- Ugrađene komande biblioteke (pomeranje i produženje traka mišem, deljenje, spajanje, dodavanje i brisanje) su isključene. Ekran je samo prikaz.
- Brzina: 80 lokomotiva sa 960 traka složi se i iscrta za oko 0,4 s. Raspored u biblioteci posle svake trake preračunava ceo projekat, pa vreme raste brže od broja traka.

## 34. Zdravstveni pregledi na ekranu Osoblje i kvalifikacije (23.11.2026)

Bez SQL skripte. Zahtev je `Specifikacija_Zdravstveni_pregledi.md` (23.11.2026). Peti tab „Zdravstveni pregledi“ čita `dbo.ZdravPreg` (samo čitanje) i puni čekiranje „Lekarski pregled“ sa taba Osobe, odnosno `planiranje.OP_OsobljePlan.LekarskiPregled` (odeljak 25). U `dbo.Delavci` se ništa ne upisuje.

- **Važenje.** Za radnika se uzima najnoviji pregled (po `ZpDatPregleda`, pa po `ZpStZapisa`). Rok je datum pregleda plus `ZpObdobjPreglM` meseci. Pregled važi i na dan isteka, a „danas“ je datum servera. Pregled bez datuma ili sa periodom 0 (ili praznim) nema rok i ne važi. Zapis bez datuma ne smatra se najnovijim ako radnik ima pregled sa datumom.
- **Tabela** ima kolone Šifra, Radnik (ime i prezime), Datum pregleda, Važi (meseci), Datum isteka i Preostalo dana. Za radnika sa više pregleda prikazuje se samo najnoviji. Ako su dva pregleda na isti datum, prikazuje se poslednji upisani. Prikazani su samo aktivni mašinovođe, pregledači (i sa starom kolonom `Pregledac`), vozovođe i manevristi. Uloge i aktivnost se čitaju iz `OP_vOsoblje`, kao na tabu Osobe. Mašinovođa manevre bez neke od ovih uloga se ne prikazuje (zahtev korisnika 23.11.). Radnici bez pregleda su na dnu. Najhitniji su prvi. Crveno su radnici bez važećeg pregleda (istekao, nema ga ili nema rok), a žuto pregled koji ističe za 30 dana ili manje. Boje su iste kao za rokove u matrici kvalifikacija. Tabela je samo za čitanje i puni se pri svakom otvaranju taba i posle „Ažuriraj“.
- **Ažuriraj** u jednoj transakciji čekira „Lekarski pregled“ radnicima čiji pregled važi, a ostalima ga skida, i neaktivnima. Menjaju se samo redovi sa drugačijom vrednošću (uz `Izmenio`), pa drugi klik istog dana ne menja ništa. Radniku bez reda u `OP_OsobljePlan` red se pravi samo kad pregled važi, i to sa „Uključi u plan“ = 0. Ažuriraju se svi radnici, i neaktivni i oni bez ovih uloga, iako se ne vide u tabeli. Posle upisa osvežavaju se tabela i tab Osobe. Poruka daje broj radnika iz tabele sa važećim pregledom, broj onih bez njega i broj njihovih promenjenih čekiranja. Promene kod ostalih radnika navode se posebno. Ako na tabu Osobe ima nesačuvanih izmena uloga, program prvo pita, jer ih osvežavanje taba Osobe odbacuje. Pri grešci se ništa ne upisuje.
- Čekiranje i dalje može ručno da se menja na tabu Osobe, a sledeće „Ažuriraj“ ga ponovo postavlja po pregledu. Automatskog ažuriranja nema. Ponuda osoblja ga za sada ne proverava.
- Otvorena pitanja iz zahteva (8.1–8.4) rešena su predlozima iz zahteva, a korisnik ih nije potvrdio: polje je `OP_OsobljePlan.LekarskiPregled`; samo poslednji pregled; radnici bez pregleda se prikazuju na dnu; ažuriranje samo dugmetom.
- **Vrsta pregleda.** `ZdravPreg.ZpZdrPrSifra` je vrsta pregleda (`dbo.ZdrPregledi`: 1 REDOVNI, 2 VANREDNI). Po zahtevu se uzima najnoviji pregled bez obzira na vrstu, pa rok određuje i vanredni pregled. Čeka potvrdu korisnika.
- Kod: `OsobljeRepo.ZdravstveniPregledi` i `OsobljeRepo.AzurirajLekarske` koriste isti upit (`PoslednjiPregledi`), pa tabela i čekiranje uvek imaju isto važenje. Ekran je u `frmOPOsoblje`.
- Provera 23.11.2026 na `Planiranje_Proba`, sa probnom `dbo.ZdravPreg` od 13 zapisa (slučajevi iz poglavlja 6 i 7 zahteva): kriterijumi 1–9 su ispunjeni. Greška pri upisu (probni okidač na `OP_OsobljePlan`) vraća sve izmene. Baza je posle provere vraćena iz backup-a.

## 35. Dorada 2: Osoblje i kvalifikacije (KP-26-12-03, 4.12.2026)

Zahtev je `KP-26-12-03-Osoblje dorada 2.md`, a rezultat `KP-26-12-03-Osoblje dorada 2 rezultat.md` (mrežni disk, `03_Projektovanje\Moduli\Transport`). Skripte su `OP_041_Osoblje_Excel_sema.sql` (šema, bez podataka) i `OP_042_Osoblje_dorada2.sql` (podaci, u transakciji, `@Potvrdi`), zatim provera `OP_004_Provera.sql`. Program ne radi bez njih (čita nove kolone `OP_OsobljePlan` i `OP_OsobljePruga`).

- **Izvor istine.** Uloge i podaci radnika za planiranje su u `OP_OsobljePlan`: `Aktivan`, šest uloga (`Masinovodja`, `PregledacKola`, `Vozovodja`, `Manevrista`, `PomocnikMasinovodje`, `MasinovodjaManevre`), `MaticnaStanicaID`, `Teren`, `TerenStanicaID`, `Auto`, `SamoDomicilna`, `Lekarski`, `PeriodicniIspit`, `Skolovanje`, `Napomena`. Iz `dbo.Delavci` se samo čitaju ime, telefon, e-mail i status. **Upis u `dbo.Delavci` je ukinut** (izuzetak iz pravila 3.4 više ne važi; grep iz 3.4 je prazan).
- **Aktivan umesto UPlaniranju.** Svuda (ponuda, dostupnost, kartice, optimizator) uslov je samo `Aktivan = 1`. Kolona `UPlaniranju` ostaje; program pri svakom upisu u nju stavlja istu vrednost kao u `Aktivan` (OP_042 ih jednom usklađuje).
- **Tab Osobe.** Grid je jedini unos (nema polja ispod). Filteri: Aktivni/Svi, ime, uloge. Matična stanica i stanica na terenu su padajuće liste (aktivne stanice SRB, plus stanica koja je već upisana). „Dodaj radnika“ dodaje zaposlenog iz `dbo.Delavci` kojeg još nema u `OP_OsobljePlan` (Aktivan = 1). Matična stanica je obavezna za radnika sa ulogom i za „Samo domicilna“.
- **Teren.** Radnik zadržava matičnu stanicu. Čekiranje Terena ne upisuje ništa: ćelija „Stanica na terenu“ postaje aktivna i obavezna (bez nje se ne čuva). Ista stanica kao matična daje upozorenje, ne blokira. Odčekiranje briše stanicu na terenu (NULL); CHECK `CK_OP_OsobljePlan_TerenStanica` (`Teren = 1 OR TerenStanicaID IS NULL`). Dok je Teren = 1, **polazna stanica** (blizina, prevoz, „Samo domicilna“) je stanica na terenu.
- **Tab Kvalifikacije.** Dve matrice iste kontrole `MatricaPanel`: pruge i serije, filter uloga (mašinovođe, manevristi, mašinovođe manevre, svi). Čekiranje ćelije pruge upisuje celu prugu (prvo i poslednje mesto po RB); dvoklik otvara `DijalogPoznavanjePruge` (deo pruge Od–Do, rok sa „Trajno“, napomena), a `DijalogPoznavanjeSerije` rok i napomenu. Ćelija sa delom pruge ima oznaku „deo“. Odčekiranje ćelije (ili reda/kolone) koja ima deo pruge, rok ili napomenu traži potvrdu.
- **Deo pruge.** `OP_OsobljePruga.OdStanicaID` / `DoStanicaID` su stanice sa te pruge (`OP_PrugaMesto`). Od = Do je dozvoljeno uz upozorenje (industrijski kolosek), bez CHECK-a. Prazni Od/Do = cela pruga (OP_042 ih dopunjuje). Deonica posla je pokrivena ako su RB obe njene stanice unutar Od–Do radnika.
- **Stanica više puta na istoj pruzi** (petlje; isto pravilo u C# i u `model.py`): za deonicu A–B uzima se par RB-ova koji su susedni na pruzi (najmanja |RB_A − RB_B|); za Od/Do radnika par koji daje najširi opseg. Stanica koja nije mesto pruge (RB nepoznat) – deonicu pokriva samo znanje cele pruge.
- **Serije.** `OP_OsobljeLokomotiva` je jedina tabela poznavanja serija: `LokomotivaID` je ID serije (FK `FK_OP_OsobljeLokomotiva_Serija` prema `OP_SerijeLokomotiva`). OP_042 pretvara stare redove po lokomotivi u serije i prenosi `OP_OsobljeSerija` (tabela ostaje do potvrde brisanja, program je ne čita). Zamenjuje odeljak 25 i pravilo 8.9 („poznaje svaku lokomotivu“).
- **Ponuda osoblja.** Mašinovođa mora da zna seriju svake lokomotive posla i svaku deonicu rute (ocene „Bez serije 185, 193“ i „Bez pruge M1“ / „Bez pruge M1 (Resnik – Mala Krsna)“ kad ne zna samo deo). Istekao `VaziDo` se ne računa (važi na sam dan isteka). Izvor lokacije „teren“ ili „matična“.
- **Optimizator** (`podaci.py`, `model.py`): osobe iz `OP_OsobljePlan` (`Aktivan = 1 AND Masinovodja = 1`), serije i pruge sa rokom i delom pruge, deonice posla; lokaciju osoba ne zna, pa Teren na njega ne utiče. Testovi `test_model.py` (20). Verzije sa kojima su testovi prošli su u napomeni u `requirements.txt`.
- **Tab Odsustva.** Filter uloga dobio „Pomoćnici“ i „Mašinovođe manevre“; `OdsustvaRepo.Pregled(od, do, uloge)`.
- **Šifarnik serija** (`frmOPLokomotive`, tab Serije): oznaka obavezna, najviše 20 znakova i jedinstvena; opis do 100; masa, snaga, dužina, masa po osovini ≥ 0 (do 2 decimale), Vmax ceo broj; istovremena izmena (RowVer) daje poruku i ponovo učitava red.
- **Provera `OP_004`:** izmenjene stavke 12–13 (poznavanje serija, uloga bez matične) i nove 15–21 (Od/Do nije stanica pruge, Od = Do, neaktuelna verzija registra, neaktivna serija, stanica na terenu bez Terena, UPlaniranju ≠ Aktivan, aktivan sa statusom P u Delavci).
- **Za kasnije:** C# testovi (pravila ponude, `ParDeonice` / `OpsegRadnika`), `OP_049` (stanice trasa kojih nema na pruzi), brisanje `OP_OsobljeSerija` posle potvrde, rezervna kopija baze od DBA pre OP_042.

## 36. Turnus po obrascu, premeštaj po periodu i gantogram osoblja kao editor (4.12.2026)

Zadatak je `docs/ZADATAK_TURNUS_GANTOGRAM.md`. Skripta `OP_053_TurnusObrazacPremestaj.sql` (idempotentna; na radnoj bazi je pokreće korisnik): `OP_Turnus.Obrazac` (nvarchar(61): 31 oznaka i 30 zareza; zadatak je tražio 60, što ne staje), CHECK `CK_OP_Turnus_Obrazac`, turnus `D,N,-,-`, `OP_Smena.Razlog` i `UmestoDeSifra`, tabela `OP_OsobljeStanica` sa funkcijama `OP_fMaticnaNaDan` i `OP_fMaticnaPeriod`, prenos postojećeg terena i parametar `TURNUS_MIN_ODMOR_H` (12 h). Program posle ove verzije traži OP_053 (ekran Turnusi i gantogram osoblja čitaju nove kolone).

- **Turnus po obrascu:** pravilo 8.8a; polje „Obrazac“ na ekranu Turnusi sa proverom formata.
- **Uvoz iz Excela** (`TurnusExcel`, `DijalogUvozTurnusa`, dugme na ekranu Turnusi). Tabela ima blokove po stanicama (spojena ćelija sa nazivom stanice, desno mesec i godina), u bloku red uloge („Mašinovođe“, „Pomoćni(c)i mašinovođe“, „MAŠINOVOĐA“, i sa greškama u kucanju) sa brojevima dana i po dva reda za svakog radnika. Čita se poslednji mesec u listu. Ćelija: 12 gore = dnevna, 6 dole = noćna, 6 gore = kraj noćne; vrednost u donjem redu koja potiče samo od spojene ćelije se ne računa (`XlsxList.IzSpajanja`). Tekst (G.O., slava, L.P.) je odsustvo: navodi se u izveštaju, ne uvozi se; noćna koja se završava na dan odsustva pripada tom odsustvu. Faza: prva dnevna; `Od` dodele je isti dan ciklusa na 1. u mesecu ili ranije (npr. Jevtić Dragan: dnevna 2.11 → `Od` 29.10), da generisani mesec bude ceo. Odstupanja od obrasca se nabrajaju i ne upisuju. Ime se upoređuje sa `OP_vOsoblje` („Prezime Ime“; razmaci, velika i mala slova, ćirilica): tačno = Prepoznat, bez kvačica ili obrnut redosled ili više osoba istog imena = Nesiguran (predlog), red sa dva imena uvek traži ručni izbor. Položene serije i stanica bloka se porede sa kvalifikacijama i matičnom stanicom i samo prijavljuju. „Upiši izabrane“: `TurnusiRepo.Dodeli` (ista faza istog obrasca se preskače; ako postoji otvorena dodela koja počinje kasnije, nova počinje ceo broj ciklusa posle nje), pa `GenerisiSmene` za mesec iz tabele i sledeći.
- **Premeštaj po periodu:** pravilo 8.14; `OsobljeStanicaRepo` (`ZaOsobu`, `Dodaj`, `Izmeni`, `Obrisi`, `MaticnaZaPeriod`, `Stanje` / `Vrati` za poništavanje); tab Osobe ispod tabele radnika: periodi izabranog radnika, „Dodaj period“ i „Obriši period“; ekran Dostupnost prikazuje premeštaj ili teren na današnji dan.
- **`GanttPanel` editor** (sve uključuje `UrediSmene = true`; gantogram Taskova i nedeljni plan rade kao ranije). Traka ima `Pomerljiva`, `Razvlacljiva` i `Izvor` (T / R). Vučenje pomera vreme i red, ivica (6 px) menja početak ili kraj; lepljenje 15 min po satima, 1 h po danima, Alt bez lepljenja, Shift ceo dan; tokom vučenja senka i opis „dd.MM. HH:mm – dd.MM. HH:mm (n h)“ sa novim radnikom i proverom. Ctrl pri puštanju = kopija; prevlačenje po praznom ili dvoklik (07–19) = nova traka; Ctrl+klik izbor, strelice pomeraju izabrane, Delete ih ukida. Događaji: `IzmenjenaTraka`, `NovaTraka`, `ObrisaneTrake`, `DesniKlikPrazno`, `KlikTraka`. Nove vrste traka: `Period` (pozadina reda), `Ukinuta`, `Oznaka`; red `Zbirni`; podnaslov po delovima (crveno slovo).
- **Gantogram osoblja** (`frmOPGanttTaskova.Uredjivanje.cs`, upis `SmeneRepo` u transakciji, jedna smena po osobi po danu početka):
  - pomeranje ili promena trajanja kod istog radnika: novi `Od`/`Do`, `Datum = Od.Date`, `RUCNO`, razlog; stari dan postaje SLOBODAN/RUCNO; TURNUS ili SLOBODAN na novom danu se prepisuje, a ručna smena tek posle pitanja;
  - prebacivanje na drugog radnika (zamena): kod novog `RUCNO` sa `UmestoDeSifra`, kod starog SLOBODAN/RUCNO; razlog oba reda je „Zamena: smena … prelazi sa X na Y“ (dnevnik izmene je u `OP_Smena.Razlog`, jer `OP_PosaoDogadjaj` važi samo za posao);
  - kopija i nova traka: nova `RUCNO`, NOCNA ako počinje između 17:00 i 05:00; ukidanje: SLOBODAN/RUCNO;
  - desni klik na smenu: Ukini, Vrati na turnus (briše ručni zapis i generiše taj dan), Predloži zamenu; na prazno: dnevna 07–19, noćna 19–07, Premesti u stanicu od–do;
  - Ctrl+Z / Ctrl+Y: pre svakog upisa čuvaju se pogođeni redovi `OP_Smena` ili periodi osobe;
  - tvrda pravila (upis se odbija): preklapanje smena iste osobe, odsustvo (`OP_vOdsustvo`), bez važećeg lekarskog (čekiran `Lekarski`, a ako je poznat rok iz `dbo.ZdravPreg`, po datumu smene) ili bez periodičnog ispita (samo oznaka Da/Ne); meko pravilo: odmor kraći od `TURNUS_MIN_ODMOR_H` traži potvrdu, traka ostaje sa žutim okvirom;
  - smena iz turnusa koja počinje u odsustvu je ukinuta (isprekidan okvir) i ne broji se u pokrivenost;
  - pokrivenost: ispod svake grupe (matična stanica na prvi dan × MŠ / PM; dvojna uloga MŠ/PM se broji kao MŠ) red sa brojem dnevnih (pokrivaju 12:00) i noćnih (pokrivaju 23:00) po danu, po matičnoj na taj dan; ispod minimuma `TURNUS_POKRIVENOST_MIN` (odluka 5.12.: uvek 1 dnevna i 1 noćna po ulozi u svakoj stanici; parametar može da dobije red po stanici, ali se ne koristi) je traka „Nepopunjeno“; klik otvara predlog zamene (ista stanica na taj dan, uloga i dvojna uloga, lekarski i periodični, bez odsustva, preklapanja i smene istog dana, dovoljno odmora; po satima u mesecu rastuće, „ima auto“); izbor upisuje `RUCNO` sa razlogom „Zamena“;
  - kolona „Matična stanica“ je stanica na prvi dan, uz promenu („Zrenjanin → Ruma od 15.12.“); period stanice je svetla traka u redu radnika (pomera se i razvlači, Shift na ceo dan); grupisanje po matičnoj na prvi dan; ispod imena Z i I crveni kad fale.
- **Provereno 4.12.2026:** OP_053 dva puta zaredom na `Planiranje_Proba`; CHECK obrasca; generator (7.3); uvoz `NOVEMBAR 2026 OJ.xlsx` (4 stanice, 41 radnik, red sa dva imena na ručni izbor; generisani novembar se poklapa sa Excelom osim odstupanja i odsustava); upis smena, periodi i funkcije preko `SmeneRepo` / `OsobljeStanicaRepo` na probnoj bazi (privremeno dopunjena šema, posle vraćena iz rezervne kopije); `GanttPanel` simuliranim mišem. Ekran gantograma osoblja nije proban uživo: probne baze nemaju šemu dorade 2.

## 37. Automatska radna mesta taska (6.12.2026)

Rešenje „Rešenje automatska radna mesta taska“ (pravila iz `Tabela_za_Pantu.xlsx` i odgovori od 6.12.2026). Skripta `OP_054_TaskOsobljeAuto.sql` (idempotentna; pravila se upisuju samo za vrstu koja ih nema; na radnoj bazi je pokreće korisnik): `OP_TaskVrsta` (9 vrsta), `OP_TaskVrstaOsoblje` (39 pravila), `OP_Task.VrstaTaska` / `OsobljePopunjeno` / `OsobljePopunio`, `OP_TaskOsoblje.Izvor` / `LokomotivaID`, uloga `POMOCNIK_MASINOVODJE` u `CK_OP_TaskOsoblje_Uloga` i `CK_OP_Zadatak_Uloga`. Program radi i bez nje, ali bez automatskih mesta (dugme javlja da treba pustiti skriptu).

- **Pravila:** 8.15; `Pravila/RadnaMestaTaska.cs`, čitanje `Podaci/TaskVrsteRepo.cs`, upis `TaskRepo` (`PopuniAutomatski`, `PopuniOsoblje`, `UskladiMasinovodje`).
- **Ekran Taskovi, „Osoblje taska“:** kolone Radno mesto · Stanica početka rada · Od · Do · Osoba · Zadatak · Izvor (A / R) · Napomena; dugme „Popuni radna mesta“ (jedan ili više taskova; dijalog sa vrstom i listom mesta sa kvačicom); u natpisu izabranog taska vrsta (sa „(predlog)“ dok nije sačuvana). Ručno dodato mesto dobija stanicu i vreme po istom pravilu.
- **Odluke 6.12.2026 (posle prve verzije):** Manevra i Vaganje bez običnog Mašinovođe (ostaje Mašinovođa na manevri); granična stanica = samo granični prelaz; mašinovođa dodatne lokomotive se nudi u Ponudi osoblja. Nova vrsta „Industrijski kolosek“ (postavka i izvlačenje, 49% JOBS-ova po evidenciji rada; `T:\02_Analiza\2026-12-06_Analiza_aktivnosti_po_JOBS_i_stanici.md`): Mašinovođa na manevri + Manevrista, polazna stanica, trajanje taska. **Otvoreno:** vozovođa po evidenciji ide na granične stanice (komercijalni pregled, propratne i carinske isprave) i radi manevru; korisnik proverava da li ga skloniti sa vrste Prijem UN / Predaja UN.
- **Provereno 6.12.2026:** OP_054 dva puta zaredom na `Planiranje_Proba` (39 pravila, drugi prolaz ništa ne menja); predlog za task 9 iz rešenja (Šid gr. – Novi Sad ranžirna) daje tačno mesta i vremena iz primera, dizel + potisak dodaju pomoćnika i mašinovođu „Lok … – potisak“, postojeća i ranije uklonjena mesta su isključena. Ekran nije proban uživo (probna baza nema taskove ni OP_045).

## 38. Gantogram taskova JOBS-a i unos kašnjenja (10.12.2026)

Zahtev korisnika: prozor za unos kašnjenja i pomeranje ETD-a, poziv sa JOBS-a, pomeranje kao na gantogramu, vremena po pravilima taskova. Skripta `OP_070_TaskKasnjenje.sql` (idempotentna, `#Cfg` 0 = proba): `OP_Task.KasnjenjeMin` (default 0, CHECK ≥ 0) i `OP_TaskKasnjenje` (kaskadno brisanje sa taskom; dodata u `OP_990` i `TestOkruzenje` kao kaskadna). Program radi i bez nje: gantogram i pomeranje ETD-a rade, a unos kašnjenja javlja da treba pustiti skriptu.

- **Poziv:** JOBS, dugme „Gantogram taskova“ i desni klik na posao „Gantogram taskova i kašnjenja…“. Posle izmena JOBS ponovo čita posao; tabela taskova JOBS-a ima kolonu „Kašnjenje“.
- **Prozor `frmOPGantogramJobs`** (na `GanttPanel` u režimu uređivanja): red = task posla po pravcu i redosledu (Task · P pravac · redosled, Od – Do), kolone Status · ETD (ili ATD) · ETA (ili ATA) · Kašnjenje. Traka od polaska do kraja; boja po statusu, isprekidano = nije aktivan za planiranje, žut okvir = polazi pre dolaska prethodnog dela, šrafura na kraju = kašnjenje u vožnji. Po satima kad taskovi staju u 5 dana.
- **Pomeranje:** prevlačenje otvorenog taska bez ATD-a (lepljenje 15 min, Alt minut, Shift dan) ili strelice ←/→ za izabrane; tokom vučenja opis pokazuje novu ETA, upozorenje kad polazi pre dolaska prethodnog i broj sledećih taskova koji se pomeraju. Upis uz potvrdu („Potvrda pre upisa“), preko `TaskRepo.SacuvajVremena`.
- **Kašnjenje…** (dugme ili desni klik na traku): task (otvoren ili lansiran), vrsta (kasni polazak / kašnjenje u vožnji, predlog po statusu), minuta, stanica taska (nije obavezno), razlog; dijalog pokazuje ETD i ETA posle unosa. **Vremena…** (i dvoklik): ETD, ATD, ATA kao na ekranu Taskovi. Dole tabela unetih kašnjenja posla.
- **Provereno 10.12.2026:** build x64 i x86; prikaz i pravilo refleksijom bez baze (6 izmišljenih taskova, dva pravca: lansiran ATD 11:00 + 6 h + 45 min → ETA 17:45, sledeći polazi 17:45; upozorenje i opis vučenja). OP_070 nije puštena ni kao proba (sesija nema konekciju na bazu); prozor nije proban sa bazom.
- **Dopuna 10.12.2026 (odluke korisnika):** čekanje u stanici se pamti (`OP_Task.CekanjeMin`, u istoj skripti OP_070); radna mesta se ne pomeraju sama, nego posle svake promene vremena `DijalogRadnaMesta` nudi pomeranje (i na ekranu Taskovi: Vremena, Završetak); novi delovi posle splita kreću od 0. Provereno refleksijom: čekanje 30 min ostaje kad se prethodni task pomeri za sat; predlog mesta 07–10 / 10–16 / 16–19 za task 10:00–16:00 → 10:45–17:30 daje 07:45–10:45 / 10:45–17:30 / 17:30–20:30, mesta sa poslatim zadatkom nisu čekirana.

## 39. Tablice opterećenja lokomotiva (14.12.2026)

Skripta `OP_076_TabliceOpterecenja.sql` (idempotentna, `#Cfg` 0 = proba): tabela `planiranje.OP_TabliceOpterecenja` (serija, podserija, tip 7a/7b, uspon ‰, brzina, opterećenje t, status Original / Kopija / Procena / Privremeno, izvor), 2.746 vrednosti za 185, 187, 383, 441, 646, 647, 647-100, 648 i 667; serije koje fale u `OP_SerijeLokomotiva` se dodaju (postojeće se ne menjaju); forma u `dbo.Forme` i pravo grupi 1. Podserija se vezuje za posebnu seriju šifarnika „647-100“ kada postoji, inače za osnovnu seriju. Puštena na radnoj bazi 14.12.2026 (COMMIT, 2746 redova).
- **Ekran** `frmOPTabliceOpterecenja` (Transport / Šifarnici planiranja, posle „Lokomotive i serije“; i dugme „Tablica opterećenja“ na tabu Serije): serije levo sa statusom u boji i filterom Elektro/Dizel, zaglavlje serije (masa, Vmax, snaga, izvor, napomena; upozorenje za Procena/Privremeno), matrica uspon × brzina (prvi red „0 (7a)“, kolone po km/h, „V30min“ prva), kalkulator i izvoz matrice u CSV. Samo čitanje; bez skripte poruka „Pokrenuti OP_076“.
- **`TabliceOpterecenjaRepo.MaxOpterecenje(serijaId, podserija, uspon, brzina)`** (za Split bruto i izbor lokomotive): prvi jednak ili veći uspon iz tablice, 0 ‰ iz 7a kada postoji; linearna interpolacija po brzini (zaokruženo naniže); brzina ispod prve kolone = prva kolona; iznad poslednje popunjene kolone ili uspon van tablice = NULL; kolona bez brzine (V30min) se ne koristi.
- **Provereno 14.12.2026:** 647: 21 × 7, 10 ‰ / 30 km/h = 640, 10 ‰ / 40 = 460, 11 ‰ / 40 = 390 (uzima 12 ‰); 667 sa kolonom V30min; 185 = 187; 647-100 Privremeno (10 ‰ / 40 = 600).
- **Ograničenja podataka:** 441 i 648 su procena proračunom; 647-100 = 647 + 30 % do potvrde; 185/187 proizvođačka tablica za putnička kola (kat. R). Serija 193 nema tablicu.

## Dodatak A. Kolone tabela (iz `SQL/OP_001_Sema.sql`)

Izvučeno automatski iz skripte. Kad se razlikuje, važi skripta.

### `planiranje.OP_Stanice`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `Naziv` | nvarchar(100) | NOT NULL | latinica, kako se prikazuje |
| `NazivCir` | nvarchar(100) | NULL | original iz Registra / mreže |
| `UIC` | nvarchar(10) | NULL | šifra službenog mesta (UIC) |
| `Kod` | nvarchar(20) | NULL | dbo.stanice.Kod |
| `Drzava` | nvarchar(10) | NULL |  |
| `VrstaMesta` | nvarchar(40) | NULL | stanica, stajalište, rasputnica... |
| `Granicna` | bit | NOT NULL |  |
| `Latitude` | float | NULL |  |
| `Longitude` | float | NULL |  |
| `Aktivna` | bit | NOT NULL |  |
| `Izvor` | nvarchar(20) | NOT NULL | STANICE / REGISTAR / MREZA / RUCNO |
| `IzvorniID` | int | NULL | dbo.stanice.ID |
| `Kreirano` | datetime2(0) | NOT NULL |  |
| `Kreirao` | nvarchar(50) | NOT NULL |  |
| `RowVer` | rowversion | NOT NULL |  |

### `planiranje.OP_SerijeLokomotiva`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `Oznaka` | nvarchar(20) | NOT NULL | 185, 193, 187... |
| `Opis` | nvarchar(100) | NULL |  |
| `VrstaVuce` | char(1) | NULL | E električna, D dizel |
| `MasaT` | decimal(10,2) | NULL |  |
| `SnagaKW` | decimal(10,2) | NULL |  |
| `VmaxKmh` | int | NULL |  |
| `DuzinaM` | decimal(6,2) | NULL |  |
| `Aktivna` | bit | NOT NULL |  |
| `IzvorniID` | int | NULL | dbo.LokomotivaSerija.ID |
| `RowVer` | rowversion | NOT NULL |  |

### `planiranje.OP_Lokomotive`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `Broj` | nvarchar(20) | NOT NULL | 185 691 |
| `Naziv` | nvarchar(100) | NULL |  |
| `SerijaID` | int | NULL | → OP_SerijeLokomotiva.ID |
| `Vlasnistvo` | nvarchar(10) | NOT NULL |  |
| `Zakupodavac` | nvarchar(100) | NULL |  |
| `ImaGPS` | bit | NOT NULL |  |
| `TechnodisID` | nvarchar(50) | NULL | dbo.LocoTechnodis.IDLokomotive |
| `MaticnaStanicaID` | int | NULL | → OP_Stanice.ID |
| `MasaT` | decimal(10,2) | NULL | ako se razlikuje od serije |
| `Aktivna` | bit | NOT NULL |  |
| `IzvorniSmSifra` | nvarchar(20) | NULL | dbo.Mesta.SmSifra |
| `Kreirano` | datetime2(0) | NOT NULL |  |
| `RowVer` | rowversion | NOT NULL |  |

### `planiranje.OP_OsobljePlan`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `DeSifra` | int | NOT NULL | PK; dbo.Delavci.DeSifra |
| `MaticnaStanicaID` | int | NULL | → OP_Stanice.ID |
| `UPlaniranju` | bit | NOT NULL | od dorade 2 = `Aktivan`; ostale kolone dodale OP_011, OP_029, OP_041 (odeljak 35) |
| `Napomena` | nvarchar(300) | NULL |  |
| `Izmenio` | nvarchar(50) | NOT NULL |  |
| `RowVer` | rowversion | NOT NULL |  |

### `planiranje.OP_RegistarVerzija`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `Naziv` | nvarchar(200) | NOT NULL |  |
| `OriginalniNaziv` | nvarchar(260) | NULL |  |
| `Sha256` | char(64) | NULL |  |
| `Sadrzaj` | varbinary(max) | NULL | originalna datoteka |
| `Status` | nvarchar(10) | NOT NULL |  |
| `BrojRedova` | int | NULL |  |
| `Izvor` | nvarchar(20) | NOT NULL | EXCEL / MIGRACIJA |
| `Uvezao` | nvarchar(50) | NOT NULL |  |
| `Uvezeno` | datetime2(0) | NOT NULL |  |
| `Potvrdio` | nvarchar(50) | NULL |  |
| `Potvrdjeno` | datetime2(0) | NULL |  |
| `Napomena` | nvarchar(1000) | NULL |  |

### `planiranje.OP_Pruga`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `RegistarVerzijaID` | int | NOT NULL | → OP_RegistarVerzija.ID |
| `RedniBroj` | int | NULL | redni broj u Registru (1, 2, 29...) |
| `IdentBroj` | nvarchar(10) | NULL | identifikacioni broj iz knjižica (102, 125...) |
| `Naziv` | nvarchar(300) | NOT NULL |  |
| `NazivCir` | nvarchar(300) | NULL |  |
| `Kategorija` | nvarchar(20) | NULL | MAGISTRALNA / REGIONALNA / LOKALNA / MANIPULATIVNA |
| `Elektrificirana` | bit | NULL |  |
| `Aktivna` | bit | NOT NULL |  |
| `IzvorniID` | int | NULL | dbo.Pruga.ID |

### `planiranje.OP_PrugaMesto`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `PrugaID` | int | NOT NULL | → OP_Pruga.ID |
| `RB` | int | NOT NULL | redosled na pruzi |
| `StanicaID` | int | NULL | → OP_Stanice.ID |
| `NazivOriginal` | nvarchar(150) | NULL | kako piše u Registru (ćirilica) |
| `Naziv` | nvarchar(150) | NOT NULL | latinica |
| `UIC` | nvarchar(10) | NULL |  |
| `VrstaMesta` | nvarchar(40) | NULL |  |
| `StacionazaKM` | decimal(10,3) | NULL |  |
| `StacionazaM` | int | NULL |  |
| `RastojanjeDoSledecegM` | int | NULL | m do sledećeg mesta na pruzi |
| `Kolosecnost` | tinyint | NULL | 1 jednokolosečna, 2 dvokolosečna |
| `Klasa` | nvarchar(10) | NULL | D4, D3... |
| `Kategorija` | nvarchar(10) | NULL | M, R, L |
| `VmaxDesni` | int | NULL |  |
| `VmaxLevi` | int | NULL |  |
| `MaxDuzinaVozaAB` | int | NULL | m, smer A→B |
| `KoloseciAB` | nvarchar(30) | NULL |  |
| `MaxDuzinaVozaBA` | int | NULL | m, smer B→A |
| `KoloseciBA` | nvarchar(30) | NULL |  |
| `NacinRegulisanja` | nvarchar(50) | NULL |  |
| `NacinOsiguranja` | nvarchar(50) | NULL |  |
| `Vaga` | nvarchar(20) | NULL |  |
| `Rampa` | nvarchar(20) | NULL |  |
| `Posednutost` | nvarchar(10) | NULL |  |
| `OtvorenoZa` | nvarchar(10) | NULL | P / T / P/T |
| `MinPoluprecnikM` | int | NULL |  |
| `NagibStanice` | decimal(6,2) | NULL | ‰ |
| `MerodavniUspon` | decimal(6,2) | NULL |  |
| `MerodavniPad` | decimal(6,2) | NULL |  |
| `MerodavniOtporUspon` | decimal(8,2) | NULL | daN |
| `MerodavniOtporPad` | decimal(8,2) | NULL |  |
| `OsovinskoOpterecenjeT` | decimal(6,2) | NULL |  |
| `TovarniProfil` | nvarchar(20) | NULL |  |
| `NadmorskaVisina` | decimal(8,2) | NULL |  |
| `OsOtpor` | nvarchar(50) | NULL | kolona iz dbo.PrugaStavke, značenje proveriti |
| `Aktivno` | bit | NOT NULL |  |
| `Promena` | nvarchar(20) | NULL | NOVO / IZMENJENO / NEMA_U_DATOTECI (pregled razlika) |
| `OpisPromene` | nvarchar(400) | NULL |  |
| `PovezanoPo` | nvarchar(10) | NULL | NAZIV / KOORDINATA / RUCNO (veza sa OP_Stanice) |

### `planiranje.OP_MrezaVeza`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `StanicaAID` | int | NOT NULL | → OP_Stanice.ID |
| `StanicaBID` | int | NOT NULL | → OP_Stanice.ID |
| `DuzinaKm` | decimal(8,2) | NOT NULL |  |
| `PrugaID` | int | NULL | → OP_Pruga.ID |
| `Elektrificirana` | bit | NULL |  |
| `Izvor` | nvarchar(20) | NOT NULL | MREZA / REGISTAR / RUCNO |
| `Aktivna` | bit | NOT NULL |  |

### `planiranje.OP_TraseVerzija`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `Naziv` | nvarchar(200) | NOT NULL | "Trase 2027" |
| `Godina` | int | NOT NULL |  |
| `VaziOd` | date | NOT NULL |  |
| `VaziDo` | date | NOT NULL |  |
| `Status` | nvarchar(10) | NOT NULL |  |
| `Izvor` | nvarchar(30) | NOT NULL | EXCEL / MIGRACIJA / IZMENA |
| `PrethodnaVerzijaID` | int | NULL | → OP_TraseVerzija.ID |
| `OriginalniNaziv` | nvarchar(260) | NULL |  |
| `Sha256` | char(64) | NULL |  |
| `Sadrzaj` | varbinary(max) | NULL |  |
| `Uvezao` | nvarchar(50) | NOT NULL |  |
| `Uvezeno` | datetime2(0) | NOT NULL |  |
| `Objavio` | nvarchar(50) | NULL |  |
| `Objavljeno` | datetime2(0) | NULL |  |
| `IzvorniDokumentID` | bigint | NULL | dbo.OperativniPlanTraseDokument.ID |

### `planiranje.OP_Trase`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `VerzijaID` | int | NULL | → OP_TraseVerzija.ID; NULL samo za ad hoc |
| `BrojVoza` | nvarchar(20) | NOT NULL |  |
| `PocetnaStanicaID` | int | NULL | → OP_Stanice.ID |
| `KrajnjaStanicaID` | int | NULL | → OP_Stanice.ID |
| `PocetnaNaziv` | nvarchar(100) | NOT NULL | tekst iz datoteke |
| `KrajnjaNaziv` | nvarchar(100) | NOT NULL |  |
| `Relacija` | nvarchar(300) | NULL |  |
| `Rang` | nvarchar(10) | NULL |  |
| `VremePolaska` | time(0) | NULL |  |
| `VremeDolaska` | time(0) | NULL |  |
| `DanPlus` | tinyint | NOT NULL | dolazak sledećeg dana |
| `TrajanjeMin` | int | NULL |  |
| `DaniSaobracaja` | nvarchar(50) | NULL |  |
| `MaxMasaT` | decimal(10,2) | NULL |  |
| `MaxDuzinaM` | decimal(10,2) | NULL |  |
| `ProcenatKocenja` | decimal(6,2) | NULL |  |
| `Cena` | decimal(18,2) | NULL |  |
| `RastojanjeKm` | decimal(10,2) | NULL |  |
| `SerijaLokomotive` | nvarchar(50) | NULL | tekst iz datoteke |
| `Napomena` | nvarchar(1000) | NULL |  |
| `AdHoc` | bit | NOT NULL |  |
| `AdHocNajavaID` | int | NULL | dbo.Najava.ID za ad hoc trasu |
| `AdHocVaziOd` | date | NULL |  |
| `AdHocVaziDo` | date | NULL |  |
| `AdHocStatus` | nvarchar(10) | NULL | "Nemamo trasu" → zahtev |
| `StanjeRazlike` | nvarchar(10) | NULL |  |
| `OpisPromene` | nvarchar(400) | NULL |  |
| `Greska` | nvarchar(400) | NULL |  |
| `IzvornaTrasaID` | int | NULL | dbo.Trase.ID (godišnji šifarnik za obračun) |
| `IzvorniRouteID` | bigint | NULL | dbo.OperativniPlanTrasa.ID |
| `Kreirao` | nvarchar(50) | NOT NULL |  |
| `Kreirano` | datetime2(0) | NOT NULL |  |
| `RowVer` | rowversion | NOT NULL |  |

### `planiranje.OP_TrasaStanice`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `TrasaID` | int | NOT NULL | → OP_Trase.ID |
| `RB` | int | NOT NULL |  |
| `StanicaID` | int | NOT NULL | → OP_Stanice.ID |
| `PrugaID` | int | NULL | → OP_Pruga.ID |

### `planiranje.OP_Parametri`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `Kljuc` | nvarchar(50) | NOT NULL | OBRADA_PRIJEM_MIN, VOZNJA_MIN... |
| `StanicaID` | int | NULL | → OP_Stanice.ID |
| `StanicaDoID` | int | NULL | → OP_Stanice.ID |
| `SerijaID` | int | NULL | → OP_SerijeLokomotiva.ID |
| `Vrednost` | decimal(18,4) | NOT NULL |  |
| `Jedinica` | nvarchar(10) | NULL |  |
| `Opis` | nvarchar(300) | NULL |  |
| `Izvor` | nvarchar(20) | NULL | RUCNO / KNJIZICA (vreme po relaciji iz knjižica reda vožnje) |
| `VaziOd` | date | NOT NULL | verzije parametra |
| `VaziDo` | date | NULL |  |
| `Izmenio` | nvarchar(50) | NOT NULL |  |
| `Izmenjeno` | datetime2(0) | NOT NULL |  |
| `RowVer` | rowversion | NOT NULL |  |

### `planiranje.OP_TablicaMasa`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `SerijaID` | int | NOT NULL | → OP_SerijeLokomotiva.ID |
| `PrugaID` | int | NULL | → OP_Pruga.ID |
| `StanicaOdID` | int | NULL | → OP_Stanice.ID |
| `StanicaDoID` | int | NULL | → OP_Stanice.ID |
| `Smer` | char(2) | NULL |  |
| `BrojLokomotiva` | tinyint | NOT NULL |  |
| `Sloj` | nvarchar(10) | NOT NULL |  |
| `MaxMasaT` | decimal(10,2) | NOT NULL |  |
| `VaziOd` | date | NULL |  |
| `VaziDo` | date | NULL |  |
| `Napomena` | nvarchar(300) | NULL |  |
| `RowVer` | rowversion | NOT NULL |  |

### `planiranje.OP_LokomotivaZauzetost`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `LokomotivaID` | int | NOT NULL | → OP_Lokomotive.ID |
| `Vrsta` | nvarchar(10) | NOT NULL |  |
| `Od` | datetime2(0) | NOT NULL |  |
| `Do` | datetime2(0) | NOT NULL |  |
| `Projekat` | nvarchar(100) | NULL | za NAMENSKA/PROJEKAT: samo poslovi tog projekta |
| `Napomena` | nvarchar(300) | NULL |  |
| `Kreirao` | nvarchar(50) | NOT NULL |  |
| `Kreirano` | datetime2(0) | NOT NULL |  |
| `RowVer` | rowversion | NOT NULL |  |

### `planiranje.OP_Posao`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `NajavaID` | int | NOT NULL | dbo.Najava.ID (samo čitanje) |
| `RBDeonice` | tinyint | NOT NULL | ako se najava vozi u više delova |
| `TrasaID` | int | NULL | → OP_Trase.ID |
| `PrijemStanicaID` | int | NULL | → OP_Stanice.ID |
| `PredajaStanicaID` | int | NULL | → OP_Stanice.ID |
| `PlaniraniPrijem` | datetime2(0) | NULL |  |
| `PlaniraniPolazak` | datetime2(0) | NULL |  |
| `PlaniraniDolazak` | datetime2(0) | NULL |  |
| `PlaniranaPredaja` | datetime2(0) | NULL |  |
| `StvarniPolazak` | datetime2(0) | NULL |  |
| `StvarniDolazak` | datetime2(0) | NULL |  |
| `Faza` | tinyint | NOT NULL |  |
| `Status` | nvarchar(10) | NOT NULL |  |
| `PotrebnoLokomotiva` | tinyint | NULL | predlog iz tablice masa |
| `Projekat` | nvarchar(100) | NULL | za namenske lokomotive |
| `OperativniVozID` | bigint | NULL | dbo.OperativniPlanVozovi.ID (veza sa Dispečerom) |
| `Napomena` | nvarchar(1000) | NULL |  |
| `Kreirao` | nvarchar(50) | NOT NULL |  |
| `Kreirano` | datetime2(0) | NOT NULL |  |
| `Izmenio` | nvarchar(50) | NULL |  |
| `Izmenjeno` | datetime2(0) | NULL |  |
| `RowVer` | rowversion | NOT NULL |  |

### `planiranje.OP_PosaoLokomotiva`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `PosaoID` | int | NOT NULL | → OP_Posao.ID |
| `LokomotivaID` | int | NOT NULL | → OP_Lokomotive.ID |
| `RB` | tinyint | NOT NULL | "1 od 2" |
| `Vucna` | bit | NOT NULL |  |
| `Od` | datetime2(0) | NOT NULL | zauzetost sa obradom |
| `Do` | datetime2(0) | NOT NULL |  |
| `PraznaVoznjaMin` | int | NULL |  |
| `Potvrdio` | nvarchar(50) | NULL |  |
| `Potvrdjeno` | datetime2(0) | NULL |  |

### `planiranje.OP_PosaoRuta`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `PosaoID` | int | NOT NULL | → OP_Posao.ID |
| `RB` | int | NOT NULL |  |
| `StanicaOdID` | int | NOT NULL | → OP_Stanice.ID |
| `StanicaDoID` | int | NOT NULL | → OP_Stanice.ID |
| `PrugaID` | int | NULL | → OP_Pruga.ID |
| `DuzinaKm` | decimal(8,2) | NULL |  |
| `TrasaID` | int | NULL | → OP_Trase.ID |
| `Stanje` | nvarchar(15) | NOT NULL |  |
| `Napomena` | nvarchar(300) | NULL | npr. broj telegrama o zatvoru |

### `planiranje.OP_PlanVerzija`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `Vrsta` | nvarchar(10) | NOT NULL |  |
| `PeriodOd` | date | NOT NULL |  |
| `PeriodDo` | date | NOT NULL |  |
| `BrojVerzije` | int | NOT NULL |  |
| `Status` | nvarchar(10) | NOT NULL |  |
| `Napomena` | nvarchar(1000) | NULL |  |
| `Kreirao` | nvarchar(50) | NOT NULL |  |
| `Kreirano` | datetime2(0) | NOT NULL |  |
| `Potvrdio` | nvarchar(50) | NULL |  |
| `Potvrdjeno` | datetime2(0) | NULL |  |

### `planiranje.OP_PlanVerzijaStavka`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `PlanVerzijaID` | int | NOT NULL | → OP_PlanVerzija.ID |
| `PosaoID` | int | NOT NULL | → OP_Posao.ID |
| `LokomotivaID` | int | NULL | → OP_Lokomotive.ID; NULL = bez lokomotive |
| `RB` | tinyint | NULL |  |
| `Od` | datetime2(0) | NULL |  |
| `Do` | datetime2(0) | NULL |  |

### `planiranje.OP_OsobljeKvalifikacija`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `DeSifra` | int | NOT NULL | → OP_OsobljePlan.DeSifra |
| `Vrsta` | nvarchar(10) | NOT NULL |  |
| `SerijaID` | int | NULL | → OP_SerijeLokomotiva.ID |
| `PrugaID` | int | NULL | → OP_Pruga.ID |
| `VaziDo` | date | NULL |  |
| `Napomena` | nvarchar(300) | NULL |  |

### `planiranje.OP_Turnus`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `Naziv` | nvarchar(100) | NOT NULL | "Dnevna 07–19, 2 rada / 2 odmor" |
| `Pocetak` | time(0) | NOT NULL |  |
| `TrajanjeMin` | int | NOT NULL |  |
| `DanaRada` | tinyint | NOT NULL |  |
| `DanaOdmora` | tinyint | NOT NULL |  |
| `Nocna` | bit | NOT NULL |  |
| `Aktivan` | bit | NOT NULL |  |

### `planiranje.OP_OsobljeTurnus`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `DeSifra` | int | NOT NULL | → OP_OsobljePlan.DeSifra |
| `TurnusID` | int | NOT NULL | → OP_Turnus.ID |
| `Od` | date | NOT NULL | prvi radni dan ciklusa |
| `Do` | date | NULL |  |

### `planiranje.OP_Smena`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `DeSifra` | int | NOT NULL | → OP_OsobljePlan.DeSifra |
| `Datum` | date | NOT NULL |  |
| `Vrsta` | nvarchar(10) | NOT NULL |  |
| `Od` | datetime2(0) | NULL |  |
| `Do` | datetime2(0) | NULL |  |
| `Izvor` | nvarchar(10) | NOT NULL |  |
| `LokacijaPosleStanicaID` | int | NULL | → OP_Stanice.ID |
| `Izmenio` | nvarchar(50) | NULL |  |

### `planiranje.OP_Odsustvo`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `DeSifra` | int | NOT NULL | → OP_OsobljePlan.DeSifra |
| `Vrsta` | nvarchar(10) | NOT NULL |  |
| `Od` | date | NOT NULL |  |
| `Do` | date | NOT NULL |  |
| `Napomena` | nvarchar(300) | NULL |  |
| `Kreirao` | nvarchar(50) | NOT NULL |  |

### `planiranje.OP_Zadatak`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | int | NOT NULL | PK; identity |
| `PosaoID` | int | NOT NULL | → OP_Posao.ID |
| `DeSifra` | int | NOT NULL | → OP_OsobljePlan.DeSifra |
| `Uloga` | nvarchar(20) | NOT NULL |  |
| `StanicaID` | int | NULL | → OP_Stanice.ID |
| `Od` | datetime2(0) | NOT NULL |  |
| `Do` | datetime2(0) | NOT NULL |  |
| `Status` | nvarchar(10) | NOT NULL |  |
| `RazlogOdbijanja` | nvarchar(200) | NULL |  |
| `NapomenaZaOsobu` | nvarchar(1000) | NULL |  |
| `Poslao` | nvarchar(50) | NULL |  |
| `Poslato` | datetime2(0) | NULL |  |
| `Odgovoreno` | datetime2(0) | NULL |  |
| `UneoOdgovor` | nvarchar(50) | NULL |  |
| `RowVer` | rowversion | NOT NULL |  |

### `planiranje.OP_PosaoDogadjaj`

| Kolona | Tip | Null | Napomena |
|---|---|---|---|
| `ID` | bigint | NOT NULL | PK; identity |
| `PosaoID` | int | NOT NULL | → OP_Posao.ID |
| `Vreme` | datetime2(0) | NOT NULL |  |
| `Tip` | nvarchar(30) | NOT NULL | NAJAVA, LOKOMOTIVE_POTVRDJENE, ZADATAK_POSLAT, ODGOVOR, FAZA, TERETNICA... |
| `Opis` | nvarchar(500) | NOT NULL |  |
| `Korisnik` | nvarchar(50) | NOT NULL |  |
| `PodaciJson` | nvarchar(max) | NULL |  |

