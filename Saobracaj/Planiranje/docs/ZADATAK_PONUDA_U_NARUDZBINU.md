# Zadatak za izradu u VS Code (Claude Code): prenos stavki ponude u zadnju porudžbinu platioca

Projekat: `Saobracaj` (WinForms, .NET Framework), folder `Saobracaj\Saobracaj\Planiranje`. Nova forma ide u bočni meni **Prodaja**, u grupu **Ponude** (pored „Leadovi“ i „Cenovnik“).

Pre rada pročitaj, ovim redom:
1. `CLAUDE.md` u korenu repoa (pravila rada, baza, commit).
2. `docs/PRENOS_PONUDE_U_LARGO.md`: kako se već upisuje u Largo (šablon reda, probni upis, brojači, `sp_getapplock`).
3. Ovaj dokument do kraja.

Postojeći kod koji se koristi kao uzor (ne menja se, osim gde je navedeno):
- `Podaci/PonudeLargoRepo.cs`: `Upisi` (probni upis i `ROLLBACK`), `Ubaci` (INSERT po `sys.columns` i šablonu), `Najveci` (MAX + 1 sa arhivama), `UpisOmogucen` (parametar u `planiranje.OP_Parametri`).
- `Podaci/IzvestajPorudzbeniceRepo.cs`: spoj porudžbine i ponude (`NaPVrstDokRef = 'PON'`, `ps.PonPPonZap = p.NaPDokZap`).
- `Forme/frmOPCenovnik.cs` i `frmOPCenovnik.NoviIzgled.cs`: oblik forme (`BaseForm`, `IzgledForme`, `UredjivacReda`, `EkranOP.Ucitaj`, `PraviloPristupa`).
- `Forme/EkranOP.cs` (`NovaTabela`, `Ucitaj`, `Potvrdi`, `Izabran`), `Forme/MaliDijalog.cs`, `Agenti jobs/Db.cs`.
- `MainP.NoviIzgled.cs`, metoda `DodajPonude` (ovde se dodaje dugme).
- `SQL/OP_035_FormePonude.sql` (upis forme i prava) i `SQL/OP_042_PonudaLargoUpis.sql` (parametar).

Izvor pravila Larga su ekrani `ponudba.bdf` i `narocilo.bdf` (korisnik ih ima; analiza je u odeljku 3).

## 0. Pravila rada

- **Baza.** Konekcija preko `Db.Open()`. Lozinka se ne upisuje ni u kod, ni u dokumente, ni u komentare.
- **Upis u `dbo` – izuzetak za ovu funkciju.** Korisnik je 07.12.2026 odobrio da ova funkcija piše u Largo: `dbo.NarociloPostav` (nove stavke), `dbo.Narocilo` (samo `NaZnes`), `dbo.Povezave` (veza) i `dbo.PonudbaPostav` (samo polja veze). Ništa drugo u `dbo` se ne menja i ništa se ne briše.
- **Probni upis.** Svaki prenos se prvo izvrši kao PROBNI: ceo upis u transakciji, provera, pa `ROLLBACK`. Stvarni upis ide samo kad je parametar `NARUDZBINA_IZ_PONUDE_UPIS = 1` i korisnik potvrdi rezultat probe (isto kao Leadovi → Largo).
- **Ustaljena pravila Planiranja:**
  - `BaseForm`, izgled u `*.NoviIzgled.cs`, `PraviloPristupa.Proveri(code)`;
  - pristup bazi samo preko `Db.*` u repozitorijumu, čitanje van UI niti (`EkranOP.Ucitaj`);
  - SQL u novim idempotentnim skriptama (UTF-8 sa BOM, CRLF, zaglavlje kao `OP_035`);
  - nove `.cs` datoteke dodaj u `Saobracaj.csproj` (CRLF, kao postojeći unosi za `frmOPCenovnik`).
- **Baza je u nivou kompatibilnosti 80.** U upitima izbegavaj `APPLY`, `STRING_AGG` i slično; koristi `LEFT JOIN` na grupisan podupit.
- **Git.** Pre rada `git status` i `git diff`; tuđe izmene se ne diraju. Commit i push samo uz dozvolu korisnika.
- **Stvarni upis na radnoj bazi ne pokrećeš ti** – samo probni upis. Stvarni upis radi korisnik.

## 1. Šta korisnik radi

1. Otvori **Prodaja / Ponude / Ponude u porudžbinu**.
2. Izabere **platioca** (pretraga kucanjem). Lista sadrži samo partnere koji imaju bar jednu ponudu od 1.1. prethodne godine.
3. Forma odmah prikaže **zadnju porudžbinu** platioca (broj, oznaka/modul, datum, status, iznos, valuta) i tabelu **ponuda** platioca iz ove i prethodne godine (najnovije prve).
4. Izabere ponudu; ispod se prikažu njene **stavke**.
5. Čekira stavke, po potrebi promeni **količinu za prenos** i klikne **„Prenesi u porudžbinu“**.
6. Program upozori na već prenete stavke, traži kurs ako ponuda nije u EUR, uradi probni upis, prikaže rezultat i (ako je stvarni upis uključen) traži potvrdu.
7. Posle upisa osveži prikaz (kolona „Već preneto“ pokazuje nove količine).

## 2. Odluke korisnika (07.12.2026)

| Tema | Odluka |
|---|---|
| Koje ponude | **Sve** ponude platioca od 1.1. prethodne godine, bez filtera po statusu |
| Ciljna porudžbina | Uvek **zadnja** porudžbina platioca (`ORDER BY NaDatNar DESC, NaStNar DESC`), **bez blokade** po statusu; status se samo prikazuje |
| Valuta | Cene i iznosi se upisuju **u EUR**; ponuda u drugoj valuti se preračunava |
| Ponovni prenos iste stavke | Samo **upozorenje** (Da/Ne), ne zabrana |
| `NaPNarZap` | **Identity** kolona (ipak proveri u bazi, odeljak 4.2) |
| Veza | Upisuje se **i na porudžbini i na ponudi** (i u `dbo.Povezave`) |
| Iznosi | **Samo se prepisuju** iz ponude (srazmerno količini i kursu), bez sopstvenog preračuna PDV-a i popusta |
| Lozinka | Forma **ne traži** lozinku |
| Kurs | **Ručni unos** za ponudu koja nije u EUR (bez čitanja kursne liste) |
| Semafor Larga | Korisnik ne zna gde se čuva: odlučuje se po izlazu `OP_057`, tačka 5 (odeljak 10) |

## 3. Largo: tabele i veze (iz `ponudba.bdf` i `narocilo.bdf`)

**Zaglavlja**

| | Ponuda `dbo.Ponudba` | Porudžbina `dbo.Narocilo` |
|---|---|---|
| Ključ | `PonStPon` | `NaStNar` |
| Platilac / primalac | `PonPart` / `PonPartPrjm` | `NaPartPlac` / `NaPartPrjm` |
| Datum | `PonDatPon` (važi do `PonDatVelja`) | `NaDatNar` |
| Status / prikaz statusa | `PonStatus` / `PonAliasStatus` | `NaStatus` / `NaAliasStatus` |
| Modul / oznaka | `PonModul` / `PonOznPon` | `NaModul` / `NaStNarModul` |
| Valuta, vrsta kursa | `PonValutaCene`, `PonVrsteTec` | `NaValutaCene`, `NaVrsteTec` |
| Iznos | `PonZnes` | `NaZnes` |

**Stavke:** `dbo.PonudbaPostav` (ključ `PonPPonZap`, veza na zaglavlje `PonPStPon`) i `dbo.NarociloPostav` (ključ `NaPNarZap`, veza `NaPStNar`). Redni broj: `PonPStPos` / `NaPStPos`.

**Stablo stavki:** `Tree=PonPIntParent:PonPPonZap` i `Tree=NaPIntParent:NaPNarZap`. Glavna stavka je sama sebi roditelj (`IntParent = svoj ključ`, ili 0 u starim podacima). Podstavka (oznaka `M`) ima `IntParent` = ključ glavne stavke (oznaka `K` ili `O`).

**Statusi:** `OD` otvoreno, `PO` potvrđeno, `ZA` zatvoreno, `ST` stornirano. Nova stavka porudžbine dobija `OD` (status i alias).

**Veza stavke porudžbine na izvorni dokument** (isto radi Largo pri uvozu ponude/predhodne porudžbine):
- `NaPVrstDokRef = 'PON'`
- `NaPStDokRef = PonStPon`
- `NaPDokZap = PonPPonZap`

**Polja `…VrstDokVez / …StDokVez / …DokVezZap`** (na ponudi `PonPVrstDokVez`, `PonPStDokVez`, `PonPDokVezZap`) Largo koristi za vezu na **radni nalog** (`RDN`, proizvodni DN). Zato se veza na porudžbinu u njih upisuje **samo kada su prazna ili već sadrže `NAR`**; postojeća veza na radni nalog se ne dira, a rezultat to prijavi.

**`dbo.Povezave`** (veza dokumenata): kolone koje Largo čita su `PovStZapisa`, `PovSifVrDokNad`, `PovStZapNad`, `PovSifVrDokPod`, `PovStZapPod`, `PovKolicina`. Za ovu vezu: nadređeni `PON` / `PonPPonZap`, podređeni `NAR` / `NaPNarZap`, `PovKolicina` = preneta količina. Ostale kolone i da li je `PovStZapisa` identity – proveri skriptom iz 4.2.

**Iznosi stavke:** `…ZnesPopusta`, `…ZnesDavka`, `…ZnesPost`, `…ZnesSk`. Largo ih računa sam (`CalculateDoc.lib.sam`); znak popusta i da li je PDV u ceni (`…ZDavkom`) zavise od podešavanja, zato se **skaliraju iz ponude**, ne računaju iznova (odeljak 5.3).

**Zaključavanje u Largu:** ekran porudžbine pri izmeni zaključava semafor `Prod30_NAR_<NaStNar>` (`Semaphore.lib.sam`, implementacija nije poznata). Ako je porudžbina otvorena za izmenu u Largu, čuvanje u Largu može da prepiše naše stavke. Do odgovora korisnika (odeljak 10) forma to samo jasno upozori u potvrdi.

## 4. SQL

### 4.1 `SQL/OP_056_PonudaUNarudzbinu.sql` (menja bazu, idempotentna)
- Upis forme `frmOPPonudaUNarudzbinu` (naziv „Prodaja - Ponude u porudžbinu“) u `dbo.Forme`, sa istim pravima grupa kao `frmOPPonude` – isti obrazac kao `OP_035` (zaključavanje `TABLOCKX`, samo dodavanje, poništavanje u komentaru na dnu).
- Parametar `NARUDZBINA_IZ_PONUDE_UPIS = 0` u `planiranje.OP_Parametri` (isti oblik kao `OP_042`): 0 = samo probni upis, 1 = stvarni upis posle potvrde.

### 4.2 `SQL/OP_057_NarudzbinaAnaliza.sql` (samo čitanje)
Izlaz se šalje korisniku i na osnovu njega se završava kod. Prikaže:
1. `COLUMNPROPERTY(..., 'IsIdentity')` za `NarociloPostav.NaPNarZap` i `Povezave.PovStZapisa`.
2. Kolone `dbo.NarociloPostav`, `dbo.Narocilo`, `dbo.Povezave`, `dbo.PonudbaPostav` (tip, dužina, NULL, podrazumevana vrednost).
3. Okidače nad `Narocilo`, `NarociloPostav`, `Povezave`, `PonudbaPostav`.
4. Da li postoje arhive (`Narocilo%` tabele sa kolonom `NaPNarZap`).
5. Kandidate za semafor Larga: tabele čije ime sadrži `Semaf` ili `Lock`.
6. Kako Largo puni vezu iz ponude: poslednjih 20 stavki porudžbine sa `NaPVrstDokRef = 'PON'` i odgovarajuće stavke ponude (oznaka, `IntParent`, iznosi), kao uzor za mapiranje.

## 5. Repozitorijum: `Podaci/PonudaUNarudzbinuRepo.cs`

### 5.1 Čitanje
| Metoda | Upit (suština) |
|---|---|
| `Platioci()` | `PaSifra AS ID`, `RTRIM(PaNaziv) + ' (' + šifra + ')' AS Naziv` iz `dbo.Partnerji`, samo `PaSifra IN (SELECT PonPart FROM dbo.Ponudba WHERE PonDatPon >= @od)`, `@od` = 1.1. prethodne godine |
| `ZadnjaNarudzbina(platilac)` | `SELECT TOP 1 … FROM dbo.Narocilo WHERE NaPartPlac = @p ORDER BY NaDatNar DESC, NaStNar DESC` (null ako nema) |
| `Ponude(platilac)` | Ponuda, Oznaka, Modul, Datum, Važi do, Status (`PonAliasStatus`), Valuta, Iznos, broj stavki; `PonPart = @p AND PonDatPon >= @od`, najnovije prve |
| `Stavke(ponuda)` | `Izaberi` (bit 0), `Zap` = `PonPPonZap`, `Roditelj` = `PonPIntParent`, RB, Oznaka, Artikal, Naziv, JM, Kol. ponuda, **Kol. za prenos** (= Kol. ponuda), Cena, Rabat %, **Već preneto** i **Zadnja porudžbina** |

„Već preneto“: `LEFT JOIN` na podupit `SELECT NaPDokZap, SUM(NaPKolNar), MAX(NaPStNar) FROM dbo.NarociloPostav WHERE RTRIM(NaPVrstDokRef) = 'PON' AND NaPStDokRef = @ponuda AND RTRIM(ISNULL(NaPStatus,'')) <> 'ST' GROUP BY NaPDokZap`.

### 5.2 `Prenesi(platilac, narudzbina, ponuda, izabrane, kurs, probni)`
`izabrane` = lista (`PonPPonZap`, količina). `kurs` = broj jedinica valute ponude za 1 EUR (za EUR je 1). Sve u jednoj transakciji:

1. Provere: bar jedna stavka, količine > 0, kurs > 0; za stvarni upis `UpisOmogucen()`.
2. `Db.Lock("LARGO_NAR_" + narudzbina)`. Ponovo pročitaj zadnju porudžbinu platioca: ako to više nije `narudzbina`, odbij („nastala je novija porudžbina, osvežite“).
3. Pročitaj zaglavlje ponude (mora biti istog platioca) i sve njene stavke.
4. **Plan prenosa** (redosled kao u ponudi, po `PonPStPos`):
   - izabrana glavna stavka + sve njene podstavke; količina podstavke = količina u ponudi × (nova količina glavne / količina glavne u ponudi);
   - podstavka izabrana bez glavne ide kao samostalna stavka;
   - podstavka sa nultom količinom se preskače.
5. **Šablon reda:** zadnja stavka iste porudžbine (`ORDER BY NaPStPos DESC`), a ako je nema – zadnja stavka bilo koje porudžbine. Iz šablona se uzima `NaPStatPlan` i svaka obavezna kolona bez podrazumevane vrednosti (kao `Ubaci` u `PonudeLargoRepo`).
6. **Ključ stavke:** ako je `NaPNarZap` identity – `INSERT …; SELECT SCOPE_IDENTITY()`, pa glavnoj stavci `UPDATE … SET NaPIntParent = NaPNarZap`. Ako nije – `Db.Lock("LARGO_BROJACI_NAR")` i MAX + 1 sa arhivama (kao `PonudeLargoRepo.Najveci`). `NaPStPos` = MAX(`NaPStPos`) porudžbine + 1, redom.
7. **Za svaku stavku plana** – INSERT u `dbo.NarociloPostav` (odeljak 5.3), zatim:
   - red u `dbo.Povezave` (ako tabela postoji; ako `PovStZapisa` nije identity: `Db.Lock("LARGO_POVEZAVE")` i MAX + 1);
   - `UPDATE dbo.PonudbaPostav SET PonPVrstDokVez = 'NAR', PonPStDokVez = @nar, PonPDokVezZap = @noviZap WHERE PonPPonZap = @zap AND (prazno ili već 'NAR')`; broj preskočenih (veza na radni nalog) ide u rezultat.
8. **Iznos zaglavlja (odluka korisnika: samo prepiši):** `NaZnes = NaZnes + zbir NaPZnesPost novih stavki`, tj. zbir iznosa prepisanih iz ponude. Bez sopstvene logike za PDV; tačan iznos Largo daje posle Alati / Preračun.
9. **Provera pre potvrde/poništavanja:** broj novih stavki porudžbine = broj stavki plana; sve nove stavke imaju vezu `PON` na ovu ponudu. Inače izuzetak (sve se poništava).
10. **Rezultat** (redovi teksta): koliko stavki, u koju porudžbinu i od kog rednog broja; kurs (ako je bio); upozorenje ako porudžbina nije u EUR; za koliko je uvećan `NaZnes`; broj veza u `Povezave` i na ponudi; novi ključevi; skraćeni tekstovi i nepostojeće kolone; napomena da porudžbinu treba otvoriti u Largu i uraditi Alati / Preračun.
11. `probni` → `ROLLBACK`, inače `COMMIT`.

### 5.3 Mapiranje stavke ponude → stavka porudžbine
**Prepisuje se** (ako kolona postoji u obe tabele):

| Ponuda | Porudžbina |
|---|---|
| `PonPOznaka`, `PonPSifra`, `PonPSifMpPopa`, `PonPNaziv` | `NaPOznaka`, `NaPSifra`, `NaPSifMpPopa`, `NaPNaziv` |
| `PonPEM`, `PonPEM2`, `PonPTipCen`, `PonPProcPopusta` | `NaPEM`, `NaPEM2`, `NaPTipCen`, `NaPProcPopusta` |
| `PonPZDavkom`, `PonPDavZapSt`, `PonPStIzjave` | `NaPZDavkom`, `NaPDavZapSt`, `NaPStIzjave` |
| `PonPVrstDokVez`, `PonPStDokVez`, `PonPDokVezZap` | isto `NaP…` (veza na radni nalog prelazi kao u Largu) |
| `PonPMeraA/B/C`, `PonPOpombaPlan`, `PonPOpomba`, `PonPOpomba2`, `PonPOpomba3`, `PonPNote` | `NaPMeraA/B/C`, `NaPOpombaPlan`, `NaPOpomba`, `NaPOpomba2`, `NaPOpomba3`, `NaPNote` |
| `PonPIsCenaEM1`, `PonPStatPlan1`, `PonPKoda`, `PonPSifSkl`, `PonPLokac`, `PonPSmSifra` | `NaPIsCenaEM1`, `NaPStatPlan1`, `NaPKoda`, `NaPSifSkl`, `NaPLokac`, `NaPSmSifra` |
| `PonPProjekt`, `PonPStRisbe`, `PonPStStandarda`, `PonPMaterial`, `PonPBarCode` | `NaPProjekt`, `NaPStRisbe`, `NaPStand`, `NaPMaterial`, `NaPBarCode` |
| `PonPNetoKgEM`, `PonPBrutoKgEM` | `NaPNetoKgEM`, `NaPBrutoKgEM` |
| `PonPDatDob` (ako nije prazno) | `NaPRokDobave` |

**Računa se:**
- `faktor` = nova količina / `PonPKol` (1 ako je `PonPKol` = 0);
- `NaPKolNar` = nova količina; `NaPKolNar2` = `PonPKol2` × faktor; `NaPKolOdpr` = 0;
- `NaPCenaEM` = `PonPCenaEM` / kurs (zaokruženo na 2 kad kurs ≠ 1); isto za `PonPCena2EM`, `PonPCena3EM`;
- `NaPZnesPost`, `NaPZnesSk`, `NaPZnesPopusta`, `NaPZnesDavka` = iznos iz ponude × faktor / kurs, zaokruženo na 2;
- ako je `PonPKol` = 0: `ZnesPost = ZnesSk` = količina × cena EUR × (1 − rabat/100), popust i PDV 0, uz upozorenje „preračunajte u Largu“;
- `NaPStatus` = `NaPAliasStatus` = `OD`; `NaPStNar`, `NaPStPos`, `NaPIntParent` (odeljak 5.2, tačka 6);
- veza: `NaPVrstDokRef = 'PON'`, `NaPStDokRef`, `NaPDokZap`;
- dnevnik: `NameOper`, `Datum`, `NaPVpisalIme`, `NaPVpisalDat` (korisnik `PlaniranjeDb.Korisnik`, skraćen na 16 znakova).

INSERT radi kao `PonudeLargoRepo.Ubaci`: kolone iz `sys.columns` (bez identity, computed, timestamp), tekst duži od kolone se skraćuje i prijavljuje, `text`/`ntext` preko `CAST`.

## 6. Forma: `Forme/frmOPPonudaUNarudzbinu.cs` (+ `.Designer.cs`, `.NoviIzgled.cs`)

- `public static string code = "frmOPPonudaUNarudzbinu"`, `public bool Pravo`, `PraviloPristupa.Proveri(code)` u konstruktoru (kao `frmOPCenovnik`). Naslov forme „Planiranje · Ponude u porudžbinu“; `IzgledForme(this, "Prodaja / Ponude", "Ponude u porudžbinu", null)`.
- **Gore – kartica** (`UredjivacReda`):
  - `IzborSaPretragom("PlatilacID", "Platilac", siroko: true)`;
  - `Prikaz("Narudzbina", "Zadnja porudžbina")` – tekst iz `OpisNarudzbine` ili „platilac nema nijednu porudžbinu“;
  - `Prikaz("Period", "Ponude")` – „od 01.01.<prethodna godina> (ova i prethodna godina)“;
  - dugmad: „Osveži“, „Prenesi u porudžbinu“.
- **Ispod – podeljeno horizontalno** (`SplitContainer`): gore tabela ponuda (`EkranOP.NovaTabela()`), dole tabela stavki (`EkranOP.NovaTabela("Zap", "Roditelj")`). Kartica i podela se raspoređuju kao u `EkranOP.Strana` (visina kartice prati širinu).
- **Tabela stavki je izmenljiva** samo u kolonama „Izaberi“ i „Kol. za prenos“ (ostale `ReadOnly`); čekiranje se potvrđuje odmah (`CurrentCellDirtyStateChanged` → `CommitEdit`). Čekiranje glavne stavke čekira i njene podstavke. Redovi sa „Već preneto“ > 0 obojeni (npr. tamnonarandžasto slovo), oblačić: „preneto X u porudžbinu Y“.
- **Ponašanje:**
  - učitavanje platilaca u `Load`; izbor platioca → zadnja porudžbina + ponude (stavke se brišu); izbor ponude → stavke;
  - sva čitanja kroz `EkranOP.Ucitaj` (van UI niti); zaštita od zakasnelog odgovora (ako je u međuvremenu izabran drugi platilac ili ponuda, rezultat se odbacuje).
- **„Prenesi u porudžbinu“:**
  1. provere: izabran platilac i ponuda, platilac ima porudžbinu, bar jedna čekirana stavka, sve količine > 0;
  2. upozorenje za stavke sa „Već preneto“ > 0 (spisak: RB, naziv, količina, porudžbina) → Da/Ne;
  3. ako valuta ponude nije EUR: `MaliDijalog` „Koliko <valuta> vredi 1 EUR na dan <datum porudžbine>“ (odluka korisnika: kurs se uvek unosi ručno);
  4. potvrda sa opisom porudžbine i rečenicom „Porudžbina ne sme biti otvorena za izmenu u Largu. Prvo se radi probni upis.“;
  5. probni upis → ako je stvarni upis isključen, poruka sa rezultatom i imenom parametra; inače rezultat + „Upisati stvarno u porudžbinu N?“;
  6. stvarni upis → poruka sa rezultatom → osveži porudžbinu, ponude i stavke (izabrana ponuda ostaje izabrana).

## 7. Meni

U `MainP.NoviIzgled.cs`, metoda `DodajPonude`: treće dugme u grupi „Ponude“, posle „Cenovnik“:
- `new ToolStripButton("Ponude u porudžbinu") { DisplayStyle = Text, Name = "tsbOPPonudaUNarudzbinu" }`;
- klik: `var forma = new Saobracaj.Planiranje.Forme.frmOPPonudaUNarudzbinu(); if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();`
- **bez** lozinke `LozinkaPonuda` (odluka korisnika 07.12.2026; lozinka ostaje samo za Leadove i Cenovnik).

Grupa „Ponude“ se već prebacuje u modul Prodaja (`IzdvojiProdajuIKontrolu`), pa ništa drugo ne treba menjati.

## 8. `Saobracaj.csproj`
- `Planiranje\Podaci\PonudaUNarudzbinuRepo.cs` (posle `PonudeLargoRepo.cs`);
- `Planiranje\Forme\frmOPPonudaUNarudzbinu.cs` (`SubType Form`), `.Designer.cs` i `.NoviIzgled.cs` (`DependentUpon`), posle unosa za `frmOPCenovnik`.

## 9. Provera i prihvatanje (na probnoj bazi)

Build Debug x86 bez grešaka i upozorenja u novim fajlovima. Zatim, sa `NARUDZBINA_IZ_PONUDE_UPIS = 0` na radnoj bazi (samo probni upis) i sa 1 na probnoj bazi:

| # | Slučaj | Očekivano |
|---|---|---|
| 1 | Platilac bez porudžbine | Poruka, ništa se ne upisuje |
| 2 | Ponuda u EUR, 2 obične stavke, količine iz ponude | 2 nove stavke na kraju zadnje porudžbine, veza PON, iznosi isti kao u ponudi, `NaZnes` uvećan za zbir |
| 3 | Promenjena količina (pola) | Količine i svi iznosi pola od ponude |
| 4 | Složena stavka K sa 3 podstavke M, čekirana samo glavna | 4 stavke; podstavke imaju `NaPIntParent` = novi ključ glavne; glavna sama sebi roditelj |
| 5 | Ponuda u drugoj valuti, kurs 117,2 | Cene i iznosi / 117,2, poruka sa kursom |
| 6 | Ista stavka drugi put | Upozorenje; posle „Da“ upis; „Već preneto“ = zbir |
| 7 | Zadnja porudžbina u statusu PO ili ZA | Upis prolazi (bez blokade), status u poruci |
| 8 | Stavka ponude sa vezom na radni nalog (`RDN`) | Veza na ponudi ostaje `RDN`, rezultat to prijavi; `Povezave` red postoji |
| 9 | Za vreme prenosa nastane nova porudžbina platioca | Odbijeno sa porukom „osvežite“, ništa upisano |
| 10 | Probni upis | Posle njega broj redova u `NarociloPostav`, `Povezave` i `NaZnes` isti kao pre |
| 11 | Korisnik bez prava | Poruka „Nemate prava…“, forma se ne otvara |
| 12 | Otvaranje porudžbine u Largu posle upisa | Nove stavke vidljive, Alati / Preračun ne menja iznose (ili menja samo zaokruživanje) |

Na kraju napiši kratak izveštaj (`docs/PRENOS_PONUDE_U_NARUDZBINU.md`): šta je urađeno, izlaz `OP_057`, rezultati tabele iznad i otvorena pitanja.

## 10. Odluke i šta preostaje

1. **Kurs:** uvek ručni unos (odluka korisnika 07.12.2026). Kursna lista se ne čita.
2. **Semafor Larga** (`Prod30_NAR_<broj>`): Largo ga postavlja kad korisnik klikne Popravi na porudžbini, a skida pri čuvanju ili odustajanju. Korisnik ne zna gde se čuva. Pogledaj izlaz `OP_057`, tačka 5 (tabele `Semaf…` / `Lock…`, i sadržaj takve tabele dok je neka porudžbina otvorena za izmenu u Largu, ako korisnik može to da namesti):
   - ako se oznaka nađe u bazi: prenos odbija zaključanu porudžbinu („porudžbinu N trenutno menja <korisnik> u Largu“);
   - ako se ne nađe: samo upozorenje u potvrdi; u izveštaju navedi da je ovo nerešen rizik.
3. **Uključenje stvarnog upisa** na radnoj bazi (`NARUDZBINA_IZ_PONUDE_UPIS = 1`) – posle probnog upisa i pisane potvrde korisnika.
