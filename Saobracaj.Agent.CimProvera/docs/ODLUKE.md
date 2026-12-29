# CimProvera – odluke i izuzeci od GLV-CIM

Glavni izvor poslovnih odluka za agenta CimProvera (alat CimRadionica je ukinut u 3.1 – odeljak 16.8). Ažurira se u svakom zadatku.
Za svaku stavku su navedeni datum (ako je poznat) i izvor u zagradi. Važi poslednja odluka; zamenjene stavke su označene „~~zamenjeno~~“ ili „(zamenjuje …)“.

**Izvori:**
- promptovi u `\\192.168.1.6\Cloude\Agenti\CimProvera\prompt\` (skraćenice niže);
- `Pravila\cim_validation_rules.json` (`meta.changelog`, `basis`, `popunjava_basis`, `ne_proverava_se`);
- odluke korisnika iz razgovora (označene „korisnik, datum“).

**Testovi, pravila i sinonimi se ne brišu.**

**Skraćenice izvora:**

| Oznaka | Fajl | Datum |
|---|---|---|
| v1 | `PROMPT_ispravke_agenta_v1.md` (v2 je identičan) | test 10.11. |
| v3 | `PROMPT_ispravke_agenta_v3.md` | 10.11. |
| NEZ | `PROMPT_provera_na_novim_dokumentima.md` | — |
| Vo1569 | `PROMPT_ispravke_Vo1569.md` | 11.11. |
| v2.7 | `PROMPT_izmena_pravila_v2.7.md` / `-1` | 12.11. |
| NA | `PROMPT_nova_adresa_i_pdf_primer.md` | — |
| SVE | `PROMPT_v2.7.1_agenti_pdf_SVE.md` | 12.11. |
| 13-11 | `PROMPT_ispravke_13-11_testni_primeri.md` | 13.11. |
| HER-SAD79 | `PROMPT_ispravka_Excel_CIM_HER-SAD79.md` | 13.11. |
| Word-CUV | `PROMPT_ispravka_Word_CIM_CUV.md` | 13.11. |
| Syncfusion | `PROMPT_Word_preko_Syncfusion.md` | — |
| Hitno | `PROMPT_hitno_zaglavljeno_sanduce.md` | 13.11. |
| v2.8.1 / v2.8.2 / v2.8.3 | odgovarajući `PROMPT_v2.8.x_…` | 13.–14.11. |
| v2.8.4 | `PROMPT_v2.8.4.md` = `PROMPT_v2.8.4_pravi_saobracaj.md` | 14.11. |
| UPIS | `PROMPT_automatski_upis_tmpJobs.md` | v2.9.0, 14.11. |
| ANALIZA | `ANALIZA_automatski_upis_poslova.md` | 13.11.; predlog, zamenjen UPIS-om gde se razlikuje |
| IZV13-14 / IZV15-16 / IZV16-17 | izveštaji iz foldera prompt | 13.–17.11. |
| v2.9.1 / v2.9.2 / v2.9.3 / v3.0 | odgovarajući `PROMPT_v…` | 16.–17.11. |
| v3.0.6 / v3.1 | `PROMPT_v3.0.6.md` (tačke 1–5), `PROMPT_v3.1.md`, `DOPUNA_v3.1_OP_Stanice.md`, `DOPUNA_v3.1_2_forma_tmpJobs.md` | 21.–23.11. |
| JSON x.y | `meta.changelog` u `cim_validation_rules.json` | — |

---

## 1. Opšta pravila rada i bezbednost

**Tajne i pristup**
- Tajne (lozinka sandučeta, konekcija baze, Syncfusion ključ) samo u DPAPI fajlovima. Nikad u kodu, config-u u otvorenom tekstu, logu, testovima, dokumentaciji ni git-u. Lozinku za agenti@ unosi korisnik (NA, SVE, UPIS, Syncfusion, v2.9.1).
- Connection string iz `app.config` aplikacije Saobracaj ne kopira se nigde. Na serveru je samo `Konekcija.dpapi` (UPIS, v2.9.1).
- Agent radi pod nalogom `KPSRV-NOVI\svc_cimprovera`. Prava daje `OP_913_tmp_Prava.sql`, koji pokreće korisnik (v2.9.0–v2.9.2).

**Git, postavljanje, alati**
- Commit samo lokalno, **nikad push** dok korisnik ne kaže. Delovi zadatka mogu u posebne commit-e (svi promptovi, v2.8.1, SVE, v3.0).
- Pre postavljanja na server: rezervna kopija (`backup-pre-<verzija>-<datum>`, ranije `istorija\<datum>\`). Verzija na serveru se ne menja dok svi testovi ne prođu (NA, SVE, v2.9.x, v3.0).
- Ništa se ne instalira bez potvrde. Za novu biblioteku prvo se pita.
  - Licenca mora dozvoljavati komercijalnu upotrebu: iText 5+ (AGPL) i EPPlus 5+ su zabranjeni.
  - Word → PDF ide preko Syncfusion DocIO (ključ iz `Syncfusion.dpapi`), LibreOffice se ne instalira.
  
  (NA, HER-SAD79, Syncfusion)
- Agent radi lokalno, bez API-ja i interneta (OCR Tesseract). Pravila su u JSON-u i menjaju se bez builda (v1).
- Fajl pravila: `cim_validation_rules.json`, verzija samo u fajlu; stare verzije u `pravila\istorija\`. Izmena težine ili pravila podiže verziju pravila (v1, v3, Vo1569, 13-11).
- Pravila i težine koje zadatak ne pominje se ne menjaju (v1, v3, DOP, SVE, v2.9.1).
- Originali na Desktopu se ne menjaju; testni fajlovi se kopiraju u `testovi\nezavisni\...` (13-11, v2.8.4).

**Testovi**
- Testovi posle svake tačke. Svi postojeći testovi moraju da prođu, a svaka promena očekivanja se obrazlaže (13-11, v2.8.4).
- Očekivani rezultati iz promptova su referenca: razlike se prijavljuju, agent se ne prilagođava na silu (NEZ, 13-11, HER-SAD79).
- Šablon obrasca se proverava na drugom dokumentu istog obrasca, ne na onom od kog je napravljen (NEZ).
- Prilog `<ime>.strane.json` važi samo u testovima; u obradi maila se ignoriše („nedozvoljen tip priloga“) (v2.8.1).
- Neispravan Unicode u naslovu i telu ne sme da obori obradu (zamena U+FFFD, upozorenje u logu) (Hitno).

**Odgovornost i stanje**
- Rubrike se proveravaju po pravilima bez obzira ko je napravio dokument (i KP) (v2.8.4).
- `popunjava` (pošiljalac/prevoznik) se upisuje po GLV-CIM, bez pogađanja (v2.8.4).
- **Ništa se ne briše iz sandučeta**: IMAP samo čita, ne briše i ne premešta. Brisanje radi korisnik, posle potvrde arhive (NA, SVE, v2.9.3, v3.0).
- `reset-stanje` i potpuni reset pokreće korisnik (skripta `Reset-CimProvera.ps1` kao administrator). Pre brisanja agent šalje spisak i čeka potvrdu (DOP, v2.8.2).
  - Reset briše: stanje, keš, rezultate, logove, kopije priloga.
  - Reset ne briše: config, DPAPI fajlove, pravila i istoriju, exe, zakazani zadatak, testove.

## 2. Test / Live režim, slanje i primaoci

**Test režim i sanduče**
- Režim ostaje **Test**: sva pošta ide samo na agenti@kprevoz.co.rs. Guard u `Slanje.Posalji` uklanja svakog drugog primaoca (To/Cc/Bcc) i beleži „TEST: uklonjen primalac …“ (v2.8.4, JSON 2.8.4, v2.9.x).
- Sanduče: agent čita agenti@kprevoz.co.rs; From, Reply-To i To su agenti@ (NA, SVE).
  - ~~stefan.obradovic@ kao test primalac~~ (v1, v3) – zamenjeno.
  - Adrese su podešavanja, ne konstante (NA).
- Iz razvojnog okruženja se ne šalje; probni mailovi se prave kao .eml/.html (SVE).

**Zaštita od petlje**
- Odgovor nosi `X-CimProvera` i `Auto-Submitted: auto-replied`.
- Sopstveni odgovori se preskaču („sopstveni odgovor – preskočeno“), i po naslovu „Tovarni list CIM … – potrebne ispravke / – napomene“ (NA, SVE, 13-11).

**Live režim (pripremljen, nije uključen)**
- Primaoci (v2.8.4): „Odgovori svima“ = From + To + Cc bez duplikata.
  - Uklanja se agenti@ i adrese samo zbog prosleđivanja.
  - KP adrese ostaju; Bcc se ne koristi.
  - Više od 25 primalaca → samo interno.
- Nit: naslov „RE: <orig.> – CIM provera: potrebne ispravke“ / „– CIM check: corrections required“, uz In-Reply-To i References (v2.8.4).
- Test mail u zaglavlju navodi „U Live režimu išlo bi na: To: …; Cc: …“ (v2.8.4).
- Interni izveštaji (ručna provera, KP tovarni list, odeljak INTERNO) nikad ne idu spoljnim adresama (v2.8.4).
- U Test režimu interni nalazi su u odeljku „INTERNO (ne ide pošiljaocu)“ na dnu maila. U Live režimu ih nema ni u mailu ni u PRIMER-u pošiljaocu (v2.8.3).
- Isti tovarni list (iste verzije) šalje se svima najviše jednom (v2.8.4).
- Uslov za Live: nijedna lažna greška na nezavisnim dokumentima, ≥ 90 % očekivanih grešaka pronađeno, ručna provera sa jasnim razlogom (NEZ, 13-11). Pre Live-a kratak test na stvarnom sandučetu: reply-all, zaglavlja, guard, više mailova (v3.0).
- Predlozi korisniku, **nisu odlučeni**:
  - odgovor pošiljaocu samo kada je izdavalac/špediter, a ARR/Aviso i tuđe niti samo interno (IZV13-14);
  - ~~blokada slanja preko SMTP filtera~~ (v1) – v3 je više ne pominje.

## 3. Sanduče, stanje, ponavljanja, dosije

**Obrada sandučeta**
- Svaka poruka ima svoj try/catch. Posle 3 neuspeha: „greška – ručna provera“ i jedno interno obaveštenje. Pošiljaocu ništa (Hitno).
- Pad celog kruga → interno obaveštenje najviše jednom na sat (Hitno).
- Nulta tačka: najveći UID u trenutku reseta (13.11.2026 23:41:27, UID 191). Poruke ≤ tog UID-a se ne obrađuju. Stanje se vodi po sandučetu (v2.8.2, NA).
- U log se upisuje trajanje svakog maila. Mail sa mnogo skenova ide posle ostalih; poslednji UID se ne pomera preko neobrađene poruke (v2.8.3).

**Ponavljanja i dosije**
- **Ponavljanja** (`stanje\ponavljanja.json`, v2.8.4):
  - isti prilog (heš) se ne proverava ponovo;
  - isti tovarni list (ista r62, ili pošiljalac + r8 + relacija) sa nepromenjenim rubrikama se ne prijavljuje ponovo;
  - najviše jedna interna poruka po mailu.
- **Ponovljeni mail** (isti prilozi): odgovor se ne šalje, ali se prijem beleži (`tmpDokument.BrojPrijema`, `PoslednjePrimljeno`) i tekst maila ide u Napomenu posla (v2.9.1 5.7).
- **Dosije pošiljke** (`stanje\posiljke.json`, 7 dana; v2.8.4):
  - veza po In-Reply-To/References, naslovu bez RE/FW/Fwd/Odg/AW, r62, r8, relaciji, kolima;
  - priloženost (X22, X26/X27, R18-SPISAK) se gleda na celom dosijeu;
  - nova verzija lista: „Ovo je nova verzija tovarnog lista od … Ispravljeno: … Ostalo neispravljeno: …“, navode se samo greške;
  - skenirana i overena verzija proverenog digitalnog lista: samo pečat, r58a, r62, r29.
- Isti CIM sa novim prilogom (nova verzija spiska): pošiljaocu ništa, posao se ažurira (istorija). U Test režimu ide kratka interna poruka šta je ažurirano (v2.9.2 3.3).
- **Arhiva sandučeta** (v2.9.3, v3.0):
  - pre brisanja sve poruke od UID 191 (INBOX i INBOX.Sent) idu u `\\…\CimProvera\arhiva\<folder>\<UID>.eml`, uz `indeks.csv`; arhiva je samo za čitanje;
  - ponovna obrada može iz arhive (`--izvor arhiva`);
  - brisanje poruka ni promena UIDVALIDITY ne smeju da pokvare poslednji UID, dosije, tmpDokument ni ponavljanja (Message-ID + heš priloga).
- **Ponovna obrada** (`ponovna-obrada --od-uid N --obrisi-podatke`): samo upis, bez slanja; stanje agenta se ne menja; delovi od po 20 mailova u posebnim procesima (v2.9.1, v2.9.2).

## 4. Klasifikacija dokumenata i strana

**Tovarni list**
- Klasifikacija ide strana po strana, po sadržaju (natpisi obrasca na svim jezicima, brojevi rubrika, mreža rubrika). **Ime fajla nikad ne određuje tip** kada sadržaj daje jasan rezultat (v1, 13-11).
- Strana je tovarni list CIM/CUV kada ima:
  - natpis obrasca i brojeve rubrika (v2.8.4); ili
  - bez natpisa, **mrežu rubrika** (poravnat šablon), a ne samo reči koje liče na natpise – opšti uslovi prodaje (Imerys) nisu CIM (v2.9.2 3.1b; „liči na obrazac“ samo uz natpis, mrežu ili 40+ natpisa).
- Ime fajla „CIM …“ + sadržaj tovarnog lista (platilac, „CIM 6“, 13.3, CIT 23, Tara) → tovarni list, ne faktura. Sken čiji natpisi nisu pročitani ide na ručnu proveru (v2.9.2 3a.8, voz 262).
- Ako je obrazac neprepoznat ili poravnanje nepouzdano: rubrike se ne proveravaju nasumično, ide ručna provera (v3).
- Sken strane ispod 0,75 pouzdanosti: nikad „nema tovarnog lista“, nego interna ručna provera (13-11).
- Orijentacija (OSD, 90/180/270°) i obrada crno-belog skena pre OCR-a (v2.8.4).

**Spisak kola i ostali dokumenti**
- Spisak kola (CIT 23, Wagenliste, Wagen Liste, Lista de vagoane, vykaz, Spisak kola, СПИСАК КОЛА) je spisak, i kada naslov pominje Frachtbrief (v2.9.2 3.1a).
- Strana 2/2 CIT 23 (zaglavlje kolona, red Σ) je nastavak spiska, nikad tovarni list (v2.8.4).
- Kopije istog lista (Original, Duplikat, list 2/3, Feuille…) i poleđina nisu novi list ni prilog u r9 (v1, v3, 13-11). Provera i izveštaj idu jednom po tovarnom listu (v2.9.1 4.1).
- CUV (X u r30) je CUV; za njega važe pravila za prazna kola (v1, v3, Word-CUV).
- Poseban tip, ne proverava se po rubrikama: CIT 7 (naknadni zahtev), najava/otkaz voza, sastav voza (MÁV VTK, Zugvorbereitung, „Натурен лист на влак“) (13-11, v2.8.3).
- Spisak tovarnih jedinica (loadlist) je izvor podataka kao spisak kola (HER-SAD79).
- T1/T2 i EUR.1 priznaju se samo uz natpis obrasca (+ MRN). Invoice/Total je faktura. Dodatni tipovi: `dozvola_otpad`, `izvestaj_radioloski` (Vo1569).
- Sopstveni PRIMER (naslov PDF-a „Primer ispravnog tovarnog lista“, proizvođač CimProvera, traka „Primer ispravnog popunjavanja – Kombinovani prevoz“) se preskače: ne proverava se i ne upisuje (v2.9.2 3.1c).

**Odgovor kada nema tovarnog lista**
- Mail bez tovarnog lista (samo spisak, carinski dokumenti, najava, sastav voza) **ne dobija nikakav odgovor, ni interni**. Samo red u logu „nema CIM/CUV – bez odgovora; dokumenti: …“ (v2.8.4, IZV13-14; zamenjuje ~~„spisak kola bez tovarnog lista“~~ iz NEZ i HER-SAD79).
- Nepročitan ili neprepoznat prilog: interna poruka „nije moglo da se pročita“ samo ako strana liči na CIM/CUV ili naslov/tekst maila pominje CIM, CUV, tovarni list, teretnicu ili Frachtbrief. Inače samo log i tmpDokument (v2.9.2 3.2; zamenjuje strože pravilo iz v1/HER-SAD79).

**Excel, Word, AcroForm**
- Excel je tovarni list ako ima naslov obrasca i desetak brojeva rubrika u ćelijama. Vrednosti se čitaju iz ćelija bez OCR-a; „X“ je označeno polje (HER-SAD79).
- Isti list u PDF-u i Excelu proverava se jednom: PDF ako je potpisan/pečatiran, inače Excel (HER-SAD79).
- Word (.docx/.doc/.rtf) → PDF (Syncfusion DocIO, najviše 60 s), pa kao PDF. Vrednosti iz tekstualnog sloja; blok teksta pripada rubrici sa većim delom površine. Neuspeh → ručna provera (Word-CUV, Syncfusion).
- AcroForm polja i FreeText anotacije (pisaća mašina u Acrobat-u) su podatak na svom položaju (13-11, v2.8.4).

## 5. Rubrike

**Nečitljivo i nepouzdano**
- Nečitljiv ili nepouzdan OCR nikad ne daje grešku ni upozorenje o sadržaju. Samo interno „rubrika nije pouzdano čitljiva – proveriti ručno“ (jedan red sa spiskom rubrika) i ručna provera (13-11, v2.8, v2.8.4; zamenjuje ~~upozorenje~~ iz Vo1569).
- Stanja rubrike: prazno → greška ako je obavezna; placeholder → „upisane su samo oznake“; nečitljivo → ručna provera.
- Polja za označavanje (r20, r22, r23, r30, r52, r58b) i kućice r16 čitaju se po gustini piksela (v1, v3).

### r1 / r4 – pošiljalac i primalac
- Zemlja nedostaje → greška R1/R4. Zemlja rečima umesto ISO šifre → upozorenje „Italy → IT“ (R1-ISO/R4-ISO) (v1, v3, JSON 2.3, v2.8.4).
- Zemlja se traži samo u adresi, ne u nazivu firme („Louis Dreyfus Company Hungary Kft.“ nije zemlja). Naziv zemlje **posle** mesta ili poštanskog broja je zemlja (JSON 2.8.2, v2.8.4).
- Zemlja za dopunu se određuje redom:
  1. iz adrese: naziv zemlje, poštanski broj sa oznakom („D-44653“, poljski „41-800“), PDV sa oznakom („PL6292…“), poznato mesto;
  2. iz stanice iste strane (r1 → r16/r17, r4 → r10/r12).

  Nikad iz r62, prevoznika ni druge strane; nepoznato = „XX“ (v2.8.3, v2.9.2 3.4).
- Adresa: „nedostaje adresa“ samo kada nema ni ulice ni mesta (13-11, JSON 2.8).
- Kontakt (telefon, e-mail) i korisničke šifre r2/r3/r5/r6 su samo interno (REC8) (13-11, JSON 2.8).

### r7 – izjave, platilac, ponuda
- ~~KP7 (KP mora biti u r7)~~ obrisano. Zamenjuju ga (v2.7, interna odluka KP 2026-11-12):
  - **KP7-PLATILAC** (greška): mora biti naveden platilac za deonicu kroz Srbiju (SRB, RS, Srbija, Serbia, Serbien, IŽS, ŽS, „Serbian part/section/route“, „auf/für KP“). Platilac za ceo put pokriva i Srbiju.
  - **KP7-NIJE-PLATILAC** (greška): KP je platilac za srpsku deonicu ili ceo put, i to samo kada je KP sa desne strane („… ist KP“). KP kao platilac van Srbije je dozvoljen; KP kao prevoznik nije greška.
  - **KP7-NEJASNO** (upozorenje): „SRB: KP 3212“ bez reči za platioca – nejasno da li je KP platilac ili prevoznik.
  - **KP7-INFO**: „Platilac za deonicu kroz Srbiju: <naziv>“.
- Prepoznavanje platioca:
  - reči za platioca: platilac, Frachtzahler, Zahler, payer (fo/on), freight payer, payeur, Költségviselő, plaćanje/plaća, Zahlung, payment, paid by, „platilac za prugu“ (v2.7, 13-11, v2.8.4);
  - tolerancija 1 slova za veznike und/ist/für (v2.8.4);
  - naziv do kraja reda ili rečenice (v2.8.4);
  - „FREIGHT PAYER FOR X AND KP3212 – Y“ (i u r15) → Y (v2.8.3);
  - „for KP firma“, „za KP firma“, „KP-firma“, „KP: firma“ → firma plaća deonicu KP (v2.9.1 5.3).
- G5 (oblik „šifra + tekst“) nikad nije greška, samo upozorenje sa primerom „16. Platilac za deonicu SRB: <naziv>“ (13-11, JSON 2.8).
- **Platilac preko broja ponude** (v2.9.2 deo 1, korisnik 17.11.):
  - broj ponude se traži u r7, pa r13, pa r14: „Ponuda 8957“, „Ponuda8957“, „Ponuda br.“, „KP Ponuda“, „po ponudi“, „prema ponudi“, „Offer“, „offer nr“, „according/acc. to offer no.“, „Angebot (Nr.)“, „Ajánlat“; najbliži oznaci SRB/KP/3212;
  - samo ceo broj (1–6 cifara) se traži u `dbo.Ponudba` (samo `PonStPon` → `PonPart`, parametrizovano, samo čitanje); važenje se ne proverava;
  - oznake sa crticama („42-0003-26“) idu u BrojPonude, ali se ne traže.

  | Slučaj | Provera | Upis |
  |---|---|---|
  | Ponuda nađena, za SRB KP / nejasno / ništa | bez KP7 grešaka, r7 se ne označava u PRIMER-u | PlatilacID = PonPart, pouzdanost 100 |
  | Ponuda nije nađena | greška kao do sada + „Ponuda N nije pronađena u sistemu KP“ | — |
  | Firma X u r7, ponuda glasi na istu firmu | ništa | — |
  | Firma X u r7, ponuda glasi na Y | samo INTERNO „r7 navodi X, ponuda N glasi na Y“ | Y |
  | Baza nedostupna | pošiljaocu ništa, interno, ponavlja se u sledećem prolazu | — |

  - Preporuka R14 („upišite broj ponude“) se ne daje kada je broj ponude u r7/r13.
- Naročita pošiljka: R22 i X5 (nema šifre 11 sa odobrenjem) su upozorenja (v2.7). Za prazne RID cisterne se preporučuje šifra 5 (hitni telefon) (v1, NEZ).

### r9 – prilozi
- Prilog je u mailu (ili dosijeu), a nije u r9 (izvozna/VDD, T1, spisak, ENS – X22, X26) → greška. Naveden u r9, a nije priložen (X27: faktura, EUR.1, Annex VII…) → upozorenje (v1, v3, Vo1569, JSON 2.3).
- r9 prazna, a r18 upućuje na spisak (G3) → greška (JSON 2.6).
- Prilozi rečima bez UN/EDIFACT 1001 šifre (G6) → upozorenje. Šifra 271 za spisak kola nije potvrđena u GLV-CIM, pa se piše „<šifra> Spisak kola“ (JSON 2.3, 13-11, JSON 2.8).
- „CIT 23“ u r9 = spisak kola; „Invoice“ = faktura; „JCI i specifikacija vagona uz JCI“ je ispravno (13-11, Vo1569).
- Kod otpada X27 kao greška: predlog, nije odobreno (Vo1569).

### r13 / r14
- r13: R13 se ne proverava (šifre i tačke nisu obavezne) (v2.7).
- **KP3** (greška): KP mora biti naveden kao prevoznik u r13, u bilo kom obliku i bilo kom delu (i dodatni list) (v2.7).
- r14: provera prefiksa 1/2 je obrisana. Prazna r14 → upozorenje „preporučujemo broj ponude KP“, osim kada je sporazum ili tarifa u r13.5 ili je broj ponude naveden (v2.7, Vo1569, v2.9.2).
- G2/G11 se ne proveravaju (v2.7).

### r16 / r29 – mesto i datum
- r16 bez datuma i časa → greška. Prazne kućice (bez mastila) su prazne, ne „nečitljivo“ (v1, v3).
- r29: mesto i datum ispostavljanja su obavezni. Mesto mora imati bar dva slova. „2026.10.26“, „13.11.2026.“ i kućice „mesec-dan-čas“ su datumi. Redosled r16/r29 samo kroz X14 (upozorenje) (JSON 2.1, 2.8, v2.8.3, v2.8.4).
- r50 popunjava prevoznik: samo interno (13-11, JSON 2.8).
- Rukom pisane vrednosti koje OCR ne pročita → interna napomena (13-11).

### r18 / r21 – roba i kola
- R18, R21-WAGON i X10 se ne proveravaju. Jedini nalaz je **R18-SPISAK** (upozorenje: r18 upućuje na spisak, a spisak nije priložen) (v2.7).
- R21-MRN → upozorenje (odluka KP, JSON 2.3), sa stvarnim MRN-om iz T1/deklaracije. Kod izvozne JCI bez MRN-a traži se broj JCI. MRN samo u r99 → R21-MRN99 (upozorenje) (v1, Vo1569, JSON 2.4, 2.5).
- Otpad (NHM 7204, 4707, 3915, 7602, 7404; reči otpad/scrap/Abfall/rifiuti/waste; Annex VII; dozvola u mailu) bez EWC šifre → greška R21-EWC/X6, sa predlogom iz dozvole (Vo1569, JSON 2.4).
- X30 (upozorenje): broj kola u r21 razlikuje se od broja u imenu fajla (JSON 2.6).
- Interno: broj kola u r21/r18 ≠ broj na spisku (v2.9.0).

### r20 – Incoterms
- Čita se cela r20, sa kolonom „jusqu'à / bis“. Na skenu je R20-INCO upozorenje (13-11, JSON 2.8).
- r20 ≠ uslov isporuke iz fakture/JCI (X28) → upozorenje (Vo1569, JSON 2.3).
- R20-RUTA i R20-INCO-ZASTARELO (DAF/DDU) su upozorenja (JSON 2.1, 2.5).

### r22 / r23 – naročita pošiljka i RID
- R22 i X5 su upozorenja (v2.7).
- **r23 (RID), od v2.9.3/v3.0** – RID podaci idu u r21; kolona RID na spisku je potrebna samo kada RID podataka nema u r21 ili kada kola nose različitu opasnu robu (v2.9.3 deo 1):

  | Slučaj | Ocena |
  |---|---|
  | X u r23 i UN broj u r21 ili na spisku | ispravno |
  | X u r23, UN broja nema nigde | greška „nedostaju RID podaci (UN broj, naziv, klasa)“ |
  | Nema X u r23, a UN broj postoji | greška „treba X u r23“ |
  | Ni X ni UN | ništa |
  | Različita opasna roba po kolima, a spisak bez RID podataka po kolima | greška |

  - UN broj = „UN“/„UN-Nr.“/„ООН“/„UN No.“ + 4 cifre.
  - Prazna RID kolona na spisku nije greška kada je roba ista.

### r24 – NHM
- Greška samo kada NHM ima manje od 4 cifre ili je prazan. 4–5 cifara → preporuka R24-NHM6, sa šifrom iz JCI/T1/spiska ako postoji. Isto važi za spisak (X29/X29-NHM6) i za prazna kola (9922) (v2.7, interna odluka KP 2026-11-12).
- „9922.00“ = 992200, bez preporuke (HER-SAD79). Nepoznat NHM u primeru = „XXXXXX“ (v2.8.3).

### r25 – mase (provera)
- **R25-MASA** (zamenjuje R25; v2.7-1, JSON 2.7.1):
  - tovarena kola bez mase → greška;
  - prazna kola (NHM 9921/9922, CUV, „prazna kola / empty / Leer / üres…“) → preporuka „poželjno je upisati taru“;
  - upućivanje na priloženi spisak sa masama → bez nalaza;
  - spisak naveden, a nije priložen → greška;
  - nečitljivo → upozorenje o čitljivosti;
  - samo oznake („T= ……“, „Netto:“) → „masa nije upisana kao broj“ (JSON 2.8.2).
- Priložen spisak sa masama, a r25 prazna → preporuka (13-11, JSON 2.8).

### r57 – ostali prevoznici
- R57 i R57-DEONICA su obrisani: status i deonica nisu obavezni (v2.7, v2.8.3: REC4 obrisana).
- **KP57**, ocena od 17.11. (v2.9.2 deo 2):
  - KP se prepoznaje u bilo kom obliku: „3212“, „3212 KP“, „KP 3212“, „RS: 3212 KP“, „SRB: KP UIC 3212“, „3212 Kombinovani Prevoz“, „Kombinovani prevoz d.o.o.“;
  - naziv i UIC → ispravno;
  - samo naziv → upozorenje „dopisati UIC 3212“;
  - samo UIC → upozorenje „dopisati naziv“;
  - ni jedno ni drugo → greška (osim kada je KP ugovorni prevoznik u r58a).
- KP vozi samo unutar Srbije: dopuna „3212 KP“ u PRIMER-u ide samo uz srpsku deonicu, u novom redu, nikad pored strane deonice (v2.9.2).
- Redovi koji na skenu prelaze donju liniju r57 pripadaju r57 (v2.9.2).
- **Sken**, odluka 17.11. (v2.9.2 napomena, v3.0 0a.6): kada OCR ne može da pročita gust red, a postoji srpska deonica sa delom šifre ili KP 3212 u r13 → samo INTERNO „proveriti ručno“, ne greška.
- KP5 (drugi naziv uz 3212) → upozorenje; oznake mreže (SRB:, HR:…) se uklanjaju pre provere (v1, Vo1569).
- Ne proverava se da li su navedeni svi ostali prevoznici (v2.7).

### r58a – ugovorni prevoznik
- Pošiljalac popunjava r57 i r58a (GLV-CIM Prilog 2, str. 25 – „ukoliko ne postoji poseban ugovor“; interna odluka KP 2026-11-14).
- R58A: dovoljna je UIC šifra ili prepoznatljiv naziv; naziv, adresa i potpis nisu obavezni (v2.7).
- „UIC: 3212“, „UIC 3212“, pečat „UIC CODE KP 3212“ i „KP(3212)“ znače popunjenu rubriku (v2.8.4).
- Nečitljiv pečat → upozorenje „OCR čitanje pečata nije pouzdano – proveriti ručno“ (v2.7, v3.0 0a.6).
- **Zavisno od izdavaoca** (od v2.9.3/v3.0):

  | r62 preduzeće | r58a prazna | r58a popunjena |
  |---|---|---|
  | 3212 (izdao KP) | **greška**, predlog „3212“ (KP2) | ispravno ako ima 3212 ili naziv KP |
  | drugi prevoznik (npr. 3154) | **upozorenje**, predlog = šifra i naziv iz r62 („3154 Unicom Tranzit“), **nikad 3212** | ispravno ako ima šifru ili naziv bilo kog prevoznika |
  | r62 nečitljiv/prazan | upozorenje „r58a prazna – proveriti“ | ispravno |

### r62 – identifikacija pošiljke
- r62 pošiljalac upisuje ako ga zna. Prazan ili nepotpun r62 je napomena za spoljnog pošiljaoca; kod KP tovarnog lista (r62 = 3212) je interni nalaz (GLV-CIM Prilog 2, str. 34; interna odluka KP 2026-11-14).
- **KP tovarni list** (r62 preduzeće 3212): ceo izveštaj je interni („[INTERNO] KP tovarni list – …“), na srpskom, nikad pošiljaocu (13-11, JSON 2.8).
- r62 na skenu sa nepouzdanim ciframa ne koristi se za odluke (KP list, ponavljanje, dosije, ključ) → „r62 nečitljiva – ručna provera“ (v2.8.1, v2.8.4).
- X19: greška samo kada je identifikacija upisana i na spisku i u r62 i razlikuju se. Ako je nema na spisku → napomena (v2.8.4).
- r62 kao ključ posla samo kada je ispravna: važeći UIC kod zemlje i kontrolna cifra stanice (v2.9.2 3a.1).

### r49 / r50
- Popunjava ih prevoznik: samo interno („popunjava prevoznik (KP pri prijemu)“), nikad greška pošiljaocu (JSON 2.4, 2.8, 2.8.4).

## 6. Izveštaj (mail) i jezik

**Jezik**
- Mail sa @kprevoz.co.rs uvek dobija srpski.
- Spoljni pošiljaoci: po domenu (.rs, .ba, .me, .hr, .si → srpski, ostalo engleski). Opšti domeni (gmail, yahoo, outlook, live…) se gledaju po tekstu koji je pošiljalac sam napisao.
- Engleski izveštaj je ceo na engleskom.

(13-11, v2.8.1)

**Sadržaj maila**
- Naslov pošiljaocu: „Tovarni list CIM <r62> (<referenca>) – potrebne ispravke / – napomene“ (v2.7).
- Format: multipart/alternative, UTF-8, HTML tabele sa inline stilovima (v2.7).
- Uvod: zahvalnica sa relacijom, brojem kola, robom i referencom, samo ono što je pouzdano pročitano (v2.7).
- Tabele:
  - „POTREBNE ISPRAVKE“ (greške);
  - „NAPOMENE (molimo proverite)“ (upozorenja i preporuke);
  - kolone Rb. | Rubrika | Šta nije u redu | Kako treba da izgleda (primer);
  - jedan nalaz = jedan red; nalazi različite težine nikad u istom redu (v2.7, JSON 2.7.1).
- Informacije (platilac) idu ispod tabela (v2.7).
- „Kako treba da izgleda“ dolazi iz iste dopune kao PRIMER („+ DE (posle „44653 Herne“)“). Opis formata samo kada dopune nema (v2.8.3).
- Nalazi se grupišu po tovarnom listu; isti nalaz na kopijama ide jednom (13-11, v2.8.3).
- Za spoljnog pošiljaoca samo rubrike koje popunjava pošiljalac; ostalo u INTERNO (v2.8.4).
- Potpis: „Priprema saobraćaja, Kombinovani prevoz d.o.o., Jug Bogdanova 28, 18400 Prokuplje, priprema@kprevoz.co.rs“ (v2.7).
- Iz izveštaja je uklonjen šum: REC3, KP6, REC6; r8 samo interno (13-11, JSON 2.8).

**Interni izveštaj**
- Bez „Poštovani“, zahvalnice i potpisa, sa kratkim uvodom („INTERNO – ručna provera. Mail … Uradite ručnu proveru pre odgovora pošiljaocu.“) (v2.8.3).
- KP tovarni list: „Primer ispravke je u prilogu.“ (v2.8.4).

## 7. PDF primer (PRIMER)

**Kada se pravi**
- Pravi se kada postoje greške ili upozorenja. Ne pravi se kada je list na ručnoj proveri ili obrazac nije prepoznat; tada u mailu piše „Primer … nije priložen jer obrazac nije automatski prepoznat“ (NA, SVE).
- Bez strane sa legendom (zamenjuje 13-11 i NA). Samo strane tovarnog lista, i spisak kada na njemu ima nalaza. Strana je A4 (v2.8.1, v2.8.2).

**Izgled**
- Podloga je originalna strana. Upisano ostaje vidljivo. Crvenom se dopisuje samo ono što nedostaje, u prvi slobodan red ispod ili desno, Arial 9 → 6 pt. Ono što ne staje ide na donju marginu, sa brojem. Dopuna nikad ne ide preko druge rubrike ni u red natpisa (v2.8.1, v2.8.2).
- Pogrešan deo se precrtava tankom linijom, a ispravka se piše pored (npr. NHM „2520“ → „252010“) (v2.8.1).
- Oznaka nalaza: krug sa brojem iz tabele (ispravke crveno, napomene narandžasto), u gornjem desnom uglu iste rubrike. Napomene imaju dopunu samo kada je predlog siguran (v2.8.1, v2.8.2).
- Vodeni žig „PRIMER – NIJE VAŽEĆI TOVARNI LIST“ / „SAMPLE – NOT A VALID CONSIGNMENT NOTE“, traka na vrhu, bez pečata i potpisa (NA, v2.8.1).
- r62 po poljima (62.1–62.4). Mase sa hiljadama odvojenim razmakom („703 000 kg“) (v2.8.2).

**Vrednosti u dopuni**
- **Vrednosti se ne izmišljaju.**
  - Brojevi propisanog oblika: šablon sa X („XXXXX-X“, „XX XXXXX-X“, „XX XX XXXX XXX-X“, „26RSXXXXXXXXXXXXX“, „XXXX“) (v2.8.2).
  - Naziv, adresa, platilac, primalac: „XXXXX, ulica i broj, poštanski broj mesto, XX“, „Platilac za deonicu SRB: XXXXX“ (v2.8.3).
  - Kontakt osoba: **„XXXX“**. ~~„Marko Marković“ / „John Smith“~~ je zamenjeno (v2.9.2 3.5).
  - Datum samo iz dokumenta, nikad datum maila („XXXX-XX-XX“, „MM-DD-XX“) (v2.8.2).
- **Kontrola pre slanja:** svaka reč koju PRIMER dodaje mora biti iz dokumenta, X šablon ili iz rečnika primera (RS, DE…, „Spisak kola“, kodovi dokumenata). Inače se dopuna ne upisuje, a izveštaj ide samo INTERNO (PRIMER-KONTROLA) (v2.9.2 3.5).
- Nepouzdano pročitana rubrika: bez dopune i bez sidra „posle …“. Dopuna ne sme da ima mešano pismo, „jj“ ni kratke nepoznate reči (v2.8.3, v2.8.4).

**Poravnanje i naziv fajla**
- **Poravnanje po strani** (v2.9.3 deo 2, v3.0):
  - obrazac se poravnava posebno za svaku stranu;
  - nijedna oznaka ni tekst ne sme da izađe van strane – ako izlazi, ponovi se poravnanje, a ako ni tada ne uspe, oznaka ide uz ivicu uz INTERNO „poravnanje strane N nepouzdano“;
  - markeri se numerišu od 1 na svakom tovarnom listu.
- Ime fajla: `PRIMER_<r62 bez razmaka>.pdf`, inače `PRIMER_<ime>.pdf`. Greška pri izradi ne zaustavlja slanje (NA).

## 8. Upis poslova (planiranje.tmp*)

**Baza i prava**
- Piše se **samo u `planiranje.tmp*`**.
  - Samo čitanje: šifarnici `dbo.stanice`, `dbo.Partnerji`, `dbo.NHM`, `planiranje.tmpNHM`, iz `dbo.Ponudba` samo `PonStPon` i `PonPart`.
  - Samo čitanje: `planiranje.OP_Jobs`, `dbo.Teretnica`, `dbo.TeretnicaStavke`, `dbo.Najava`.
  - **Ništa vezano za Najavu se ne upisuje** (UPIS, v2.9.1, v2.9.2).
- Izmene šeme tmp tabela smeju se izvršiti pod `sa`, ali samo nad `planiranje.tmp*`. Prava (`OP_913`) daje korisnik (v2.9.1).
- Tmp tabele služe samo za testiranje automatizacije. U `OP_Jobs` se ne piše dok tačnost nije dokazana i planer ne potvrdi (UPIS, ANALIZA).
- Upis je poseban korak posle provere. Greška upisa ne menja proveru ni izveštaj. Jedan mail = jedna transakcija (rollback, log, jedno interno obaveštenje na 6 h) (UPIS).
- Upis radi i kada CIM ima greške (ImaGreske) (ANALIZA, UPIS).
- SQL Server 2008 R2 (compat 80): bez JSON, STRING_AGG, TRY_CONVERT, IIF; `SET ARITHABORT ON` (UPIS).

**Posao = voz, grupe**
- **Posao = jedan voz.** Pun dolazak i prazan povratak su jedan posao (task 1 – prevoz punog, task 2 – predaja praznog; taskovi se sada ne prave) (v2.9.1, korisnik 16.11.).
- Grupe:
  - grupa 1 = natovarena kola (najviše kola);
  - grupa 2 = prazna kola (9922/CUV) ili druga roba;
  - više od dve → Napomena;
  - zaglavlje posla iz grupe 1 (v2.9.1 4.2).
- **NHM, mase i broj kola grupe samo iz dokumenata te grupe.** NHM grupe nije pročitan → NULL + kandidati, nikad iz druge grupe (v3.0 0a.3). Grupa bez kola sa masama grupe 1 se ne pravi (v2.9.2 3a.2).
- Prazna kola: grupa „prazna“ samo ako je NHM 9921/9922, dokument CUV ili piše prazna/leer/empty/üres. Inače su kola natovarena (v2.9.2 3a.2).
- Povratak praznih: prazna kola u suprotnom smeru postaju grupa 2 istog posla, zaglavlje se ne menja. Dva nezavisna načina vezivanja:
  1. ≥ 80 % istih kola u 30 dana (v2.9.1 4.3);
  2. **ista oznaka voza ili referenca (r8, naslov) + suprotan smer + prazna kola, i kada se kola ne poklapaju** – poreklo „povratak praznih po oznaci voza X, kola se ne poklapaju“ (v3.0 0a.2, Zmajevo SBGT26_SRB04).
- Listovi istog maila ili prepiske sa istom deonicom KP (Stanica1, Stanica3) su isti posao. Primer: ID 1602 i ID 1496 su dva posla (različita Stanica1) (v2.9.1 4.2).
- List bez obe tačke deonice ide u voz istog maila sa istom stanicom ili robom. CUV bez kola sa masama CIM-a istog maila je isti voz (v2.9.2).
- Konačni CIM ažurira posao iz drafta, ne pravi novi (LDC8, gips) (v2.9.2 3.6).

**Ključ posla i duplikati**
- `KljucPosiljke`:
  - r62 samo kada je ispravna;
  - inače `ref:<r8>|<OtpravnaID>|<UputnaID>`;
  - inače ključ lista – nikad OCR tekst (v2.9.1 5.8, v2.9.2 3a.1).
- Posao se, kada r62 nije pouzdana, traži po zbiru znakova (v2.9.2 3a.1):
  - znaci: „ID nnnn“ iz naslova ili ista prepiska, r8, ista Otpravna i Uputna, isti NHM, kola ≥ 50 % (kontrolna cifra UIC), mase ± 1 %, datum ± 5 dana;
  - dovoljno je: (ID ili r8) + relacija, ili kola ≥ 50 % + relacija;
  - dodatno (implementacija 2.9.2): r62 ista osim oznake zemlje; ista prepiska + NHM + mase; ista ponuda + NHM + broj kola;
  - različite r8 (Coal 16/17) nisu isti voz.
- Kopija istog lista (ista kola ≥ 80 % ili iste mase, i jedna masa uz istu grupu i broj kola) zamenjuje raniji zapis; mase se ne sabiraju (v2.9.1, v2.9.2).

**Mase u poslu**
- Tone sa 3 decimale; nije navedeno = 0. Sve što postoji se upisuje (neto, tara, bruto). Dve od tri → treća se računa („izračunato“) (v2.9.1 odluka 4, 5.1).
- **Zbirovi se računaju u kilogramima kao celi brojevi**, pa se tek na kraju dele sa 1000 (SAD-HER 80: 1 361,640 / 694,940) (v3.0 0a.4).
- r25 bez oznaka = masa robe = **Neto** (GLV-CIM). Vrednost označena kao Tara nikad ne ide u Bruto („Tare: 643.420“ → Tara 643,420, Neto 0, Bruto 0). Šablon „x.xxx“ = nije navedeno. „1.848,150“ (hiljade + 3 decimale) uz oznaku = tone (v2.9.1, v2.9.2).
- **Spisak kola ima prednost** nad CIM-om (zbir; red „Ukupno“ ± 0,5 %). Razlika r25 ↔ spisak > 1 % → napomena (v2.9.1 odluka 4).
  - **Izuzetak (v3.0 0a.1, LDC8)**: spisak sa **manje kola** od tovarnog lista, ili sa kolima kojih nema u tovarnom listu, ne menja broj kola ni mase posla. Stavke se čuvaju kao posebna verzija, uz INTERNO „spisak (N kola) ≠ tovarni list (M kola) – proveriti“ i oznaku u Excel-u/ANALIZA.md. Spisak sa istim skupom kola i dalje ima prednost.
- Spisak samo sa tarom (kola se tek tovare – Coal 17) → Tara = zbir, Neto 0, Bruto 0 (v2.9.1).
- Kolone spiska:
  - mapiranje po zaglavlju;
  - dve kolone sa istim zbirom kod natovarenih kola, ili masa spiska jednaka drugoj masi iz tovarnog lista → ta vrednost se ne upisuje + „proveriti kolone spiska“;
  - nelogične mase (bruto < neto, tara = neto) se ne upisuju (v2.9.1, v2.9.2 3a.2).
- Natovaren spisak ne ide uz posao ni teretnicu praznih istih kola (exLDC7 → LDC8) (v2.9.2).
- Spisak kome fali tara za neka kola → napomena „nedostaje tara: kola …“ (v2.9.2 3.3).

**NHM**
- NHM se čita iz `planiranje.tmpNHM` (tarifa Srbija Kargo, Deo 2), redom:
  1. 8 cifara → Kod8;
  2. jedan red sa istim Kod6 → taj red;
  3. inače grupa Kod4;
  4. inače NULL + kandidati.
- Bez šifre: po nazivu (NazivNorm, sinonimi tip NHM). Strani nazivi idu preko sinonima posle potvrde.
- Intermodal: NHM1 = najčešća grupa po jedinicama, ostali u Napomenu. VRNP stavke = 4 cifre.

(v2.9.1 odluka 2, 3.1; zamenjuje „najmanji ID“ iz UPIS-a)

**Stanice**
- Po nazivu (normalizacija, OCR tolerancija), pa po kodu iz r62/r12/r16/spiska. Šifra sa kosom crtom („72/12601“) se normalizuje (v2.9.1 5.4, v2.9.2 3a.5).
- Duplikati u šifarniku: stanica koja se najviše koristi u OP_Jobs/TeretnicaStavke. Ista šifra kod više stanica: pravilo upotrebe, a ako nijedna nije korišćena → NULL + kandidati (korisnik 16.11.).
- Stanica1 (ulaz u Srbiju) / Stanica3 (izlaz):
  - prednost ima „gr.“ stanica; voz koji polazi iz Srbije → Stanica1 = otpravna; voz koji se završava u Srbiji → Stanica3 = uputna (UPIS);
  - deonica KP iz šifara u r57 („3212 KP 72 0711 210013“) (korisnik 16.11.);
  - Stanica1 i Stanica3 se ne pogađaju: ista stanica na oba kraja → NULL + kandidati (korisnik 16.11.).
- Stanica2 = utovarno mesto („Beograd Ranžirna (Ostružnica)“ → 240) (odluka 14.11., v2.9.1).
- Granični prelazi (`tmpSinonimi` tip GRANICA, OP_914; samo po zemlji pouzdanost 60):

  | Prelaz / oznaka | Stanica | Izvor |
  |---|---|---|
  | Kelebia / 0711 / HU | 328 Subotica gr. | v2.9.1 |
  | Tovarnik | 381 Šid gr. | v2.9.1 |
  | Stamora Moravita / RO | 93 Vršac gr. | v2.9.1 |
  | Dragoman, Kalotina, Kapikule, Svilengrad / BG | 118 Dimitrovgrad gr. | v2.9.1 |
  | Tabanovci / MK | 273 Preševo gr. | v2.9.1 |
  | BA / Zvornik | 417 Brasina gr. | korisnik 16.11. |
  | MNE / Bijelo Polje | 1365 Prijepolje gr. | korisnik 16.11. |
  | Erdut / Dalj | 51 Bogojevo gr. | korisnik 16.11. |

  - **HR samo po zemlji se ne pogađa** → NULL + kandidati (korisnik 16.11.).
- Šifarnik stanica se ne menja. SRB kodovi bez šifre idu u `sifarnici\predlog_kodova_stanica.csv`. Stanica 404 Pančevo Varoš nema Kod 210013 i ostaje primer „stanica nije nađena“ (korisnik 16.11., Drenik).

**Partneri, prevoznici, platilac**
- Partner po nazivu (PaNaziv, PaDoNaziv; bez pravnih oblika, zagrada, grada; nazivi zemalja samo ako ostanu 2+ reči). Prag 0,85. Ispod praga → NULL + 3 kandidata. **Pogrešan partner je gori od praznog** (UPIS, v2.9.1).
- Prevoznik redom:
  1. tačan UIC među Prevoznik = 1;
  2. tačan UIC među svima (napomena);
  3. skraćenica (CRW, RCH…) kao posebna reč – samo kada je naziv samo skraćenica ili kao rezervni put; kandidat sa drugim UIC-om nije pogodak; bez UIC-a u šifarniku pouzdanost ≤ 70 + „proveriti“;
  4. naziv.

  (v2.9.1 5.3, korisnik 16.11.)
- Bliski kandidati (razlika < 0,05):
  - prvo pravna forma kao znak zemlje: s.r.o./a.s. → SK/CZ; d.o.o. → SRB/HR/SI/BA; Kft./Zrt. → HU; GmbH → DE/AT; Sp. z o.o./S.A. → PL; S.R.L. → RO/IT; A.Ş. → TR;
  - zatim zemlja iz adrese ili uloga;
  - inače NULL + kandidati.

  (v2.9.2 3a.3, korisnik 17.11.)
- **Sinonimi** (`tmpSinonimi`, tip PARTNER) imaju prednost; najduži sinonim ima prednost; pravna forma ostaje u sinonimu:

  | Naziv u dokumentu | PaSifra | Izvor |
  |---|---|---|
  | Panšped | 1969 | korisnik 14.11. |
  | CINKOTURK LOJISTIK | 2531 | korisnik 16.11. |
  | Budamar South s.r.o. | 3355 | korisnik 17.11. |
  | Budamar South (bez pravne forme) | 3143 | korisnik 17.11. |
  | Budamar Logistics (a.s.) | 1580 | korisnik 17.11. |
  | samo Budamar | 3143 | korisnik 17.11. |

- PlatilacID: platilac za deonicu KP iz r7 ili preko ponude (ponuda ima prednost). Nikad iz najave ili ugovora (odluka 14.11.).
- PreuzimaOd / PredajeOperateru = susedni prevoznici. Kada voz polazi ili se završava u Srbiji:
  - polazi iz Srbije, KP nije u r57 → PredajeOperateru = prvi prevoznik susedne deonice;
  - završava se u Srbiji → PreuzimaOd = poslednji susedni prevoznik, pa prevoznik sa spiska, pa pošiljalac maila (Prevoznik = 1), pouzdanost ≤ 60.

  (v2.9.1 5.3)
- `PredajePartneruID` = primalac iz r4 kada je KP poslednji (v2.9.1 odluka 5). Simetrična kolona se ne pravi.
- Dnevna interna lista „nije nađen u Partnerji / nema UIC / nema oznaku Prevoznik“ – šifarnik dopunjuje korisnik (v2.9.1).

**Teretnica i stavke**
- Iz spiska nastaju teretnica i stavke (jedna stavka = jedna kola) (UPIS):
  - broj kola „33839338201-9“;
  - tara i neto u t, dužina u m (kao `dbo.TeretnicaStavke`);
  - VRNP = NHM sa 4 cifre;
  - Dokument = broj otpravljanja iz r62.
- Spisak pre tovarnog lista: teretnica bez posla, vezuje se kada list stigne (UPIS).
- Nova verzija spiska (isti ključ ili ista kola): dodata, uklonjena i izmenjena kola u istoriju. Novija verzija ima prednost (osim izuzetka 0a.1). Isto stanje kola (prazna/natovarena) je uslov da se koristi ista teretnica (v2.9.2).
- CIT 7 povezan sa poslom (r62, kola, dosije) (v2.9.1 5.6):
  - Box 25 → neto (spisak ima prednost);
  - „wagon … detached“ → Otkacena = 1, samo za proverenu kontrolnu cifru i ne sa skena;
  - Box 4/10/12 → primalac i uputna;
  - istorija + jedan red u Napomeni.

**Napomena, istorija, poreklo**
- `tmpJobs.Napomena`:
  - tekst maila (zaglavlje „datum pošiljalac: naslov“ + telo bez citata, potpisa, odricanja, linkova i telefona);
  - svaki mail tačno jednom, najnoviji gore, najviše 2000 znakova.

  (UPIS, v2.9.1 5.8)
- Referenca (r8) i BrojPonude (r14) samo kada liče na oznaku (v2.9.1 5.8).
- `tmpJobsPolje`: poreklo svake vrednosti (rubrika, tekst, dokument, pouzdanost, kandidati). Polja sa RucnoIzmenjeno = 1 se ne menjaju. `tmpJobsIstorija`: svaka promena, ništa se ne briše (UPIS).
- `tmpDokument`:
  - svaki prilog, isti heš = isti red;
  - ponovni prijem **ne prepisuje JobID** (v2.9.2 3a.7);
  - sopstveni PRIMER se ne upisuje.
- Forme `frmTmpJobs` i `frmTmpTeretnica` su samo za prikaz: nazivi umesto ID-eva, poreklo, istorija (UPIS, v2.9.1).

**Tekst maila (od v3.0, faza 1)**
- Iz novog dela poruke (bez citata i potpisa) izvlače se događaji (ETA, ETD, DOLAZAK, POLAZAK, KASNJENJE, OTKACENA_KOLA, BROJ_KOLA, ID_NAJAVE, BROJ_VOZA, MRN, OSTALO_VAZNO) u `planiranje.tmpJobsDogadjaj`.
- Polja posla se iz teksta **ne menjaju** i ništa se ne šalje; ide samo jedan red u Napomenu i istorija. Ažuriranje posla iz događaja je faza 2, posle potvrde tačnosti (v3.0 2.10).

## 9. Platforma, keš, alati

**Platforma i keš**
- Platforma ostaje **32-bitna**. 64-bitni Tesseract lošije čita neke skenove (Drenik). x64 se uvodi tek kada na celom regresionom skupu da identične rezultate (korisnik 17.11., v3.0).
- Obrada u delovima od po 20 mailova u posebnim procesima, i za agenta i za alat (v2.9.1, v3.0).
- Keš strana i rezultata mora da sačuva sve što obrada koristi. Obrada iz keša i bez keša daje **identičan** rezultat (test na celom regresionom skupu) (v3.0 0a.5).
- Verzija čitača se podiže kada se promeni čitanje (keš se obnavlja).

**Agent i CimRadionica (od v3.0)**
- Jedno jezgro (`Saobracaj.Agent.CimProvera.Jezgro`) i dve ljuske: agent i CimRadionica. Nijedno pravilo, parser ni generator ne postoji u dve kopije.
- Agent se ne pokreće dok korisnik ne odluči; zakazani zadatak i prosleđivanje gasi korisnik.
- CimRadionica:
  - nikad ne šalje mail (bez SMTP-a u svim režimima);
  - odgovor priprema kao da je Live;
  - stanje drži po radnom prostoru i nikad ne dira `stanje\posiljke.json` agenta;
  - upisuje samo u tmp (online), ili u `rezultat.json` (offline);
  - paket za analizu ne sadrži lozinke, DPAPI ni connection string.

## 10. Tumačenja u implementaciji v3.0 (17.–18.11.)

Ovo su rešenja koja promptovi nisu izričito odredili. Svako se može promeniti odlukom korisnika.

**Upis poslova**
- „EMPTY“ uz kontejner ili prikolicu u redu kola opisuje praznu tovarnu jedinicu, ne prazna kola. Takva kola ostaju u grupi natovarenih (SAD-HER 80: 19 kola u jednoj grupi).
- Spisak sa „empty wagons“ ili šifrom 9921/9922 u zaglavlju, bez NHM-a i mase robe po kolima, je spisak praznih kola (NHM 9922) – Zmajevo – Kelebia.
- Spisak priložen uz natovaren tovarni list u istom mailu je spisak natovarenih kola i kada ima samo taru. Ne postaje nova verzija spiska praznih istih kola (Zmajevo soy, UID 660).
- Oznaka voza sa donjom crtom („SBGT26_SRB04“) je ispravna referenca (r8).
- Povratak praznih: poreklo grupe 2 je „povratak praznih po oznaci voza X, kola se ne poklapaju“, odnosno „…, N od M kola ista“.
- Spisak sa jednom grupom ne briše grupu 2 posla kada posao već ima teretnicu grupe 2 (povratak praznih). Primer: Zmajevo, UID 763, „Wagon list CIM.pdf“.
- NHM za kola spiska bez sopstvenog NHM-a uzima se iz grupe tovarnog lista sa istim kolima, a ne iz NHM1 posla. Kada se kola ne poklapaju ni sa jednom grupom, NHM ostaje NULL.
- Ako spisak ima samo zaglavlje „NHM KODU 392390000000“ (12 cifara), koristi se prvih 6 cifara.
- Spisak sa manje kola ili tuđim kolima (0a.1):
  - teretnica ostaje kao zapis;
  - posao se ne menja;
  - INTERNO napomena ide u `IshodUpisa.Interno`, u Test režimu u kratku internu poruku, u Excel i u ANALIZA.md.
- Turske kolone spiska: V.DARA = tara kola, NET TON = neto, TOPLAM = bruto, SIRA = redni broj.

**Pravila i PRIMER**
- r58a: naziv izdavaoca se uzima samo iz samog dokumenta (r57, r13, r7). Oznaka mreže („BDŽ:“, „SRB:“) nije naziv. Bez pouzdanog naziva predlog je samo šifra („3057“).
- r26–r28 (X12, R26–R28), odluka korisnika 18.11.: upozorenje za valutu ide samo ako je u rubrici pouzdano pročitan iznos. Pouzdano znači:
  - pouzdanost je iznad praga;
  - tekst liči na iznos: cifre, opciono decimale i oznaka valute.

  OCR šum („56: 0128“, „0128“, „6. 2% 81“, „78 nnarj“) ne pokreće pravilo. Daje samo INTERNO „r26 nečitljiva – proveriti ručno“, jednom po rubrici.
- r9: „wagonlist“ (bez razmaka) i slovački „výkaz vozňov“ su spisak kola (X9/X20).
- Mail sa više od 25 primalaca i izveštajem sa internim nalazima: ide jedna, puna interna kopija. Odluka u rezultatu glasi „izveštaj samo interno (više od 25 primalaca)“.
- RID: UN broj na spisku (kolona ili Kemler/UN po kolima) računa se i kada r21 ne upućuje na spisak. Različita opasna roba = više UN brojeva u r21 ili različit NHM natovarenih kola na spisku.
- PRIMER:
  - zajednički nalazi („Svi tovarni listovi“) dobijaju brojeve 1…s, a nalazi svakog lista nastavljaju od s+1; tabela maila i krugovi koriste iste brojeve;
  - obrazac čiji okviri izlaze više od 1,5 % van strane zamenjuje se sledećim pouzdanim obrascem;
  - ako takvog nema, okviri se uklapaju u stranu, uz INTERNO „poravnanje strane N nepouzdano“.

**Događaji (faza 1)**
- Kratka rečenica (manje od 4 reči) dobija jezik celog novog dela poruke.
- Vremenska zona redom: izričito u tekstu, pa domen pošiljaoca (.ro/.bg/.ua/.md/.gr = EET, .tr = TRT), pa jezik rečenice, inače CET.
- Samo dan i deo dana („18/morning“) znači mesec maila u 08:00.

**CimRadionica**
- Odgovor se priprema kao u Live režimu: KopijaNa = priprema@kprevoz.co.rs, UpozorenjaNa = agenti@kprevoz.co.rs, transport je prazan.
- Rezultati se čuvaju po verzijama. Nova verzija za poređenje obrađuje se „ispočetka“ (dosije i ponavljanja radnog prostora se brišu, keš ostaje).
- Keš čitanja je zajednički za sve radne prostore (`C:\CimRadionica\kes`). Kopija šifarnika je zajednička (`C:\CimRadionica\sifarnici`).

**Gde radi CimRadionica (odluka korisnika i IT-ja 18.11.)**
- Smart App Control je na laptopu isključen (odluka korisnika i IT-ja). CimRadionica radi na laptopu: `C:\CimRadionica`, folder za praćenje je `C:\Users\Stefan\Desktop\Testiranje`.
- Režim je **online**: upis u `planiranje.tmp*`. Dozvoljen je dok je agent ugašen, jer su to test podaci.
- Varijanta sa serverom (CimRadionica na 192.168.1.6, Testiranje na share-u) se ne radi. Merenje OCR-a na serveru nije potrebno.
- **Pre Live-a se podaci alata odvajaju od podataka agenta** (poseban prefiks tabela ili posebna baza). Dok se to ne uradi, alat i agent ne smeju istovremeno da pišu u `planiranje.tmp*`.

**Ispravke iz pregleda probnog _Analiza (18.11.)**
- (a) r57: OCR na skenu pročita deo šifre uz KP („212 KP“), a u r13 je UIC 3212. Nalaz je samo INTERNO „proveriti ručno“, ne upozorenje (mail 782).
- (b) Primer za r14 je ceo broj ponude („npr. 8957“).
- (c) Događaji:
  - vreme se čita i iz mađarskog „2026.11.15.-én / 11:57“ i iz naziva meseca („15 November 2026 at 11:57“, „November 15“);
  - ID_NAJAVE se uzima samo iz oblika „ID nnnn“. „Aviso 46836/15“ je broj avize/voza.
- (d) r20: mesto upisano u koloni „jusqu'à / bis“ („Franko … Dragoman / FCA“) je mesto uz Incoterms, pa nema upozorenja.
- (e) r62 na skenu: svaki deo (zemlja, stanica, preduzeće, broj otpravljanja) ima svoju pouzdanost.
  - Deo ispod praga 0,85 je nesiguran, označava se u ANALIZA.md, a r62 tada nije siguran ključ (ponavljanje, posao, KP).
  - Čitanje opšteg OCR-a u kućici koje nijedan isečak ciljanog OCR-a ne potvrđuje više se ne podiže na 0,85. Primer: rukom pisano „001784“ pročitano kao „007777“. Verzija čitača je zato L23.
- (f) Adrese bez viška navodnika i apostrofa („&lt;x@gmail.com'&gt;“, „'priprema@…'“). Važi za Live primaoce, rezultat, ANALIZA.md, arhivu i uvoz.

**Događaji – ispravke posle obrade „Osnovni“ (odluka korisnika 18.11.)**
- „12:00/15.11.2026“: datum je posle kose crte (15.11.). „00/15“ (deo vremena) nije datum. Uzima se prvi važeći datum.
- „17/12:30“ znači dan 17. tekućeg meseca u 12:30. Broj ispred „hh:mm“ nikad nije mesec.
- Srpski bez dijakritika nije turski. Turski se prepoznaje samo po turskim slovima ili rečima („vagon“ i „tren“ ne važe). Pošiljalac `.rs` ili KP daje prednost srpskom.
- `[cid:…]`, `[image…]` i nazivi slika (`image001.png@…`) se izbacuju pre analize.
- „Arrival station of train: Prahovo“: mesto je reč posle dvotačke.
- „4,5 vagona“ / „3-4 wagons“ je raspon ili razlomak. BROJ_KOLA tada nije broj kola posla: vrednost je tekst, pouzdanost 40, oznaka `raspon`.
- Broj iz oznake voza („HER-SAD 81“, „LDC8“) nikad nije kašnjenje. „24 delay“ daje 24.
- Disclaimeri iz potpisa (poverljivost, pogrešan primalac, na en/hu/de/sr/ro) se ne analiziraju, pa nisu OSTALO_VAZNO.

**X12 r26–r28 (odluka korisnika 18.11., TCDD)**
- Iznos postoji samo ako je ispunjeno nešto od sledećeg: ima valutu, ima bar 3 cifre ili ima decimale.
- Dvocifren broj bez valute („77“, „78“ ↔ brojevi rubrika 27/28 sa obrasca, „23“) je najviše INTERNO „nečitljiva“.
- Pravilo važi isto za r26, r27 i r28.

**Opterećenje laptopa (odluka korisnika 18.11., posle Kernel-Power 41 pod punim opterećenjem)**
- Najviše `BrojRadnika` (podešavanje, podrazumevano 2) procesa radi istovremeno.
- Prvo ide pred-čitanje: OCR u keš, sa N radnika istovremeno. Zatim hronološka obrada jednim radnikom iz keša, pa redosled i dosije ostaju isti.
- Radnici rade sa nižim prioritetom (`PrioritetRadnika`, podrazumevano BelowNormal). Tesseract u radniku koristi jednu nit (`OMP_THREAD_LIMIT=1`).
- Upis u keš je atomičan (privremeni fajl, pa premeštanje), jer dva radnika mogu da pročitaju isti prilog.

**Paket za Claude (odluka korisnika 18.11.)**
- Paket sadrži samo `_Analiza\<verzija>` (slike strana u sivoj skali, 80 dpi), Zbirno, Poređenje, Rečnik i PROCITAJ. Bez originalnih mailova i bez `rezultati\`.
- Cilj je manje od 100 MB. Veći paket se deli na delove do 100 MB, a mail se nikad ne deli između delova. Isti filter tajni kao za običan paket.
- Pravi se dugmetom „Paket za Claude…“ ili sa `--paket-claude <prostor> <verzija> <folder> [dodatni fajlovi]`.
- „Osnovni“ se ne obrađuje ponovo dok Claude ne završi analizu postojećih rezultata.

**Nijedan mail ne ispada tiho (odluka korisnika 18.11.)**
- CimRadionica: ako radnik padne (npr. Smart App Control blokira DLL, HRESULT 0x800711C7), svaki mail tog dela bez ishoda dobija rezultat:
  - status `NijeObradjen`;
  - odluka „nije obrađen – greška okruženja (blokiran DLL)“;
  - stari rezultat iste verzije se zamenjuje, da ne izgleda kao nov.

  Takav mail se vidi u Zbirnom Excel-u, u INDEKS.md, u SAZETAK.md (odeljak „Nisu obrađeni“) i na spisku na kraju obrade.

  Ponovna obrada samo njih: dugme **Obradi ponovo neuspele** ili `--neuspele`. Obrada ostalih delova se nastavlja.
- Ako radnik padne pre prve poruke, deo se pokreće ponovo, najviše 3 puta. To je bezbedno, jer ništa nije obrađeno.
- Agent: oznaka „u toku“ se upisuje u stanje pre obrade. Ako proces padne usred maila, sledeće pokretanje računa pokušaj. Posle MaxPokusaja mail ide na ručnu proveru uz interno obaveštenje, sa razlogom („obrada prekinuta … blokiran DLL“).
- Agent koji uopšte ne može da se pokrene (blokiran .exe) ne može sam da javi grešku. To mora da prati Task Scheduler ili IT.
- Blokade se ne zaobilaze (bez preimenovanja, spajanja ili premeštanja DLL-ova). Odluku o politici donose korisnik i IT.

**Arhiva**
- Arhiva se puni samo dopisivanjem; fajlovi su samo za čitanje. Posle promene UIDVALIDITY nove poruke idu u `<folder>@<uidvalidity>`.
- Arhiviranje se pokreće fajlom `arhiviranje.zahtev` („--od-uid 191“) i zakazanim zadatkom pod svc nalogom. Posle arhiviranja agent izlazi bez obrade pošte.
- Agent u redovnom radu upisuje svaku novu poruku i u arhivu (`ArhivaFolder`, podrazumevano `arhiva` pored exe-a).
- Promena UIDVALIDITY šalje INTERNO upozorenje (najviše jednom dnevno).

## 11. v3.0.1 – ispravke posle analize obrade „Osnovni“ (18.11.)

Osnova: PROMPT_v3.0.1 i analiza Claude-a `IZVESTAJ_Osnovni_3.0.0.md`.

### 11.1 Odluke korisnika (18.11.)

**R16 – datum i vreme preuzimanja**
- Dok list nema pečat ili potpis prevoznika (radna verzija), nedostatak datuma i vremena je **upozorenje**, sa napomenom: „Posle overe (pečat prevoznika) nedostatak datuma i vremena smatraće se greškom.“
- Kada pečat ili potpis prevoznika postoji – **greška**, kao do sada.
- Kada agent ne može pouzdano da utvrdi da li pečat postoji – upozorenje sa istom napomenom i INTERNO „pečat nije pouzdano prepoznat“.
- Nedostatak mesta/stanice u r16 ostaje greška i u radnoj verziji.
- Tumačenje (agent): pečat postoji kod ispisa elektronskog lista i kod skena čija r58a ima prevoznika (šifra ili naziv) i mastilo pečata (≥ 0,03 površine). Pečata nema kod digitalnog dokumenta (tekst PDF-a, Word, Excel), kod „draft / nacrt / radna verzija“ i kod skena sa praznom r58a. Sve ostalo je „nije pouzdano prepoznat“.

**R1 i R4 – zemlja**
- Zemlja ne postoji ni u kom obliku → **greška** (kao do sada), i kada je grad jednoznačan („11030 Belgrade“).
- Zemlja postoji u bilo kom obliku, ali nije po ISO 3166 → samo **upozorenje** R1-ISO / R4-ISO „zemlju upisati po ISO 3166: RS“ (DE, HU, CZ…). Primeri: Srbija, Serbia, Serbien, Szerbia, Србија, SRB, SR, Srbia, Deutchland, Hungary, Česká republika.
- Rečnik oblika (`Model/Zemlje.cs`) je zajednički za čitanje, pravila i dopune. Sadrži susedne i česte zemlje na latinici, ćirilici, engleskom, nemačkom, mađarskom, rumunskom, bugarskom, turskom, češkom i slovačkom, kao i skraćenice od 2–3 slova.
- Tumačenje (agent): skraćenica se priznaje samo velikim slovima, kao posebna reč na kraju reda ili ispred poštanskog broja („SRB-11000“, „…, Novi Sad, SRB“). „Bul.“ i slično u adresi nisu zemlja. Slovačko „SR“ uz slovačku adresu (Bratislava, SK PDV) nije Srbija. Pokvaren naziv (jedno slovo razlike, bar 7 slova, „Srbijja“) priznaje se samo kao posebna reč na kraju reda.

### 11.2 Provera dokumenata – nema lažnih grešaka prema pošiljaocu

- **R30**: kod CUV-a (X u polju CUV, „CUV“ u nazivu fajla, prazna kola NHM 9922; zaglavlje „Wagenbrief CUV“ nije dokaz – štampano je na svakom obrascu) polje CIM je s pravom prazno – nema greške. CIT 18 (prateći list) nije CIM – R30 se ne primenjuje. X u polju CIM na CUV-u (izričit znak: X u polju CUV ili ime fajla) – upozorenje „označen CIM, a dokument je CUV – proveriti“.
- **Nema dokaza – nema tvrdnje**: nalaz (greška ili upozorenje) u rubrici čiji je tekst nečitljiv ne ide pošiljaocu. Umesto njega ide samo INTERNO „rN nečitljiva – ručna provera“, a list je na ručnoj proveri. Važi za sva pravila tipa „X nije naveden / nedostaje“ (UID 62, KP7-PLATILAC).
- **Mera čitljivosti po polju** (sken, popunjena rubrika). Ima tri dela; polje je nečitljivo kada je bilo koji deo ispod praga:
  - OCR – pouzdanost rubrike, prag 0,6;
  - pokrivenost – deo mastila podataka rubrike koji pokrivaju pročitane reči, prag 0,35 („malo prepoznatih reči“; ispravno pročitane rubrike sa natpisima i kućicama imaju 0,42–0,51, izgubljen tekst 0,13–0,31);
  - smisao – udeo znakova u smislenim rečima i brojevima, prag 0,55 („većina znakova bez smisla“).

  Mera je u rezultat.json (`citljivost`) i u ANALIZA.md (kolona „Čitljivost“). Tekst PDF-a, Word i Excel se ne mere.
- **Samoprovera pre slanja**: svaka greška ili upozorenje za pošiljaoca mora imati pouzdan dokaz – rubrika pouzdano prazna, ili popunjena i čitljiva. Inače list ide na ručnu proveru (interni izveštaj).
  - SAŽETAK: „izveštaji pošiljaocu: N; od toga sa nalazom bez pouzdanog dokaza: M (spisak)“. M se računa nezavisno, iz rezultat.json, i mora biti 0.
  - Rezultat lista: `bez_dokaza`.

### 11.3 Upis poslova

- **Kopije** (3.1): bez pouzdane r62 kopije su samo listovi sa istim masama (± 0,1 %), istim kolima i istim ili kompatibilnim brojem otpravljanja. Kompatibilan znači da je jedan nepročitan ili da se razlikuje najviše jedna cifra. Nesiguran r62 nikad nije razlog za spajanje (amonijak: 001784 i 001792 su dva lista, 24 kola). Spiskovi različitih kola iste robe u istom poslu (spisak uz svaki od dva lista) se sabiraju u grupu – drugi spisak ne gazi prvi; „12 Z-wagons“ u r18 je broj kola.
- **Spisak ima prednost samo ako je usklađen sam sa sobom** (3.2):
  - bruto = neto + tara (± 0,5 %);
  - bruto nije manji od neta ili tare;
  - nema dve kolone sa istim zbirom;
  - vrednosti po kolima su u opsegu: neto ≤ 110 t, tara 7–45 t, bruto ≤ 140 t, natovarena kola ≥ 1 t neta.

  Inače se mase sa spiska ne upisuju i važe mase iz r25, uz napomenu i INTERNO „Spisak kola – proveriti kolone: …“.
- **Radna → konačna verzija** (3.3): radna verzija (bez r62) i konačna (sa r62) istog lista zamenjuju se, ne sabiraju – i za CUV. Uslovi: ista grupa robe, isti broj kola (više kola), reference iste ili jedna nije upisana, mase bez većih razlika (± 5 %). Bor ID 1657 → 37 kola.
- **Spisak praznih kola** (3.4): kada su sva kola prazna (NHM 9921/9922, oznaka „prazna“, ili „prazno / leer / empty“ u nazivu fajla, a kola bez NHM-a robe), jedina masa je tara. Vrednost upisana kao „neto“ je tara, neto je 0 – i u stavkama teretnice.
- **Veza iz dosijea** (3.5): kada dosije prepozna isti tovarni list (skenirana i overena verzija ili nova verzija), mail ide u posao ranijeg maila i kada je r62 nesiguran. Overena verzija dopunjuje postojeći zapis lista – ne dodaje kola ni mase.
- **Različit broj voza ili referenca = različit posao** (3.6): to važi za vozove istog maila, za traženje posla po znacima i za listove iste deonice (Eurolog: 268F, 269F, 270F, 272F → 4 posla).
- **Provera smisla** (3.8):
  - natovarena kola sa neto < 1 t po kolima, ili neto spiska < 1 % ili > 300 % od r25 → vrednost se ne upisuje (0), uz napomenu (proverava se po listu i po grupi posla); prazna kola (CUV, 9921/9922) – neto grupe je uvek 0 (Lukavac02: OCR „1@4 945“);
  - tačka predaje (Stanica1/Stanica3) iz teksta r57/r13/r20 koja nije granična stanica upisuje se samo uz pouzdanost ≥ 95; inače NULL i kandidati („Kostolac“ iz „Franko prevoznina (X) Kost…“).
- **BrojPonude i Referenca** (3.9):
  - BrojPonude je ceo broj (ponuda KP) ili obrazac stranog ugovora sa crticama („42-0003-26“). Ništa drugo: „Kuty br/Lanzhot br“, „KP2026“ i „0362.03“ → NULL.
  - Referenca nije PIB ili matični broj stranke (iste cifre u r1–r6, ili uz PIB/MB/IČO/VAT), natpis obrasca („Рефернним“), broj bez slova sa 8+ cifara (PIB/matični broj iz susedne rubrike, UID 62 „"600 7205003/“) ni OCR šum.
- **3.7 (HER-SAD, značenje „neto“ kod intermodalnih spiskova)** čeka odluku korisnika – predlog je u izveštaju za v3.0.1.
- Greška čitanja HSL spiska (nezavisna od odluke 3.7): red zaglavlja sa brojem prvih kola („1_2 | 3_4 | … | 35 80 4956 491 - 9“) zaklanjao je red tih kola, pa su prva kola bila „bez tare“, a zbir tare i bruta bio delimičan. Sada se za kola u više redova uzima red sa više brojčanih ćelija.

### 11.4 Klasifikacija priloga

- Slike iz potpisa (logo, baner – i one veće od 10 KB, image001.png od 190 KB) ne učestvuju u prepoznavanju ponavljanja.
- Mail koji ima samo slike iz potpisa dobija odluku „nema dokumenata (samo slike iz potpisa) – bez odgovora“ (status `SamoPotpis`), a ne „isti prilog kao ranije“.
- **Fotografija nije logo.** Logo je samo mala slika iz potpisa (malo piksela, traka/baner, ime logo/ikona). Klasifikaciju strane, kao sken, prolazi:
  - slika iz ZIP-a;
  - slika sa imenom dokumenta (broj kola, CIM, CUV, scan, foto, viber/whatsapp);
  - slika veća od 1000 px koja nije baner.

  Primer: UID 171, fotografije iz ZIP-a.
- **Word u alatu**: `Instaliraj-CimRadionica.ps1` traži Syncfusion ključ (skriveni unos) i preko `CimRadionica.exe --podesi-syncfusion` ga čuva samo šifrovanog (DPAPI, trenutni korisnik) u `%LOCALAPPDATA%\Saobracaj\CimProvera\Syncfusion.dpapi`. Ključ ne ide u repo, log ni na ekran.
- Bez ključa alat to jasno javlja na početku obrade: dijalog u GUI-ju, odnosno upozorenje u komandnoj liniji.
- Uzrok u „Osnovni“: na laptopu je `Syncfusion.dpapi` postojao (13.11.), ali ga alat nije ni učitavao („nije učitan (nije učitavan)“). Sada ga učitavaju i radni procesi (`--radnik`), kao agent.

### 11.5 Događaji – vezivanje za posao

- Mail bez svog posla (bez dokumenata) vezuje događaje redom:
  1. nit – In-Reply-To / References, pa isti naslov bez RE/FW/AW/WG/Odg u poslednjih 14 dana;
  2. ID najave („ID nnnn“ u naslovu, telu ili događaju ID_NAJAVE);
  3. broj voza ili referenca posla;
  4. relacija iz naslova (dve stanice) + datum ± 5 dana.

  Veza je sigurna samo kada korak daje jedan posao. Bez sigurne veze događaj ostaje bez posla, sa kandidatima u rezultat.json i ANALIZA.md, i INTERNO.
- Događaji iz mailova bez priloga i iz mailova sa samo slikama iz potpisa se sada upisuju (ranije se mail preskakao pre upisa).
- SAŽETAK: „događaji: N; vezani za posao: X; nevezani: Y (od toga sa kandidatima: Z)“.
- Kandidati se u bazi ne čuvaju posebno. `planiranje.tmpJobsDogadjaj` nema kolonu za njih, pa šema tmp tabela ostaje ista.

## 12. v3.0.2 – kućice sa X, KP3, radne verzije, mase (19.11.)

Osnova: PROMPT_v3.0.2 i analiza Claude-a `IZVESTAJ_Osnovni_3.0.1.md`.

### 12.1 Odluke korisnika (19.11.)

**3.7 – „neto“ kod intermodalnih spiskova (prihvaćeno)**
- Neto = masa tovarnih jedinica sa robom (Wg.Ladung / Gewicht der Ladung). Bruto = Neto + Tara kola.
- Čista roba (Trainlist „Netto“) ide samo u napomenu i poreklo, ne u Neto.
- Tara tovarne jedinice (UTI) se ne upisuje kao tara kola.
- Kada kola nemaju taru, bruto spiska je „bruto bez tare za N kola“ (opis i napomena).
- HER-SAD 80 (UID 2, 143): problem je bio u čitanju spiska, ne u koloni. Red se zamenjuje samo kada raniji red istih kola ima najviše dve brojčane ćelije (red zaglavlja); drugi listovi radne sveske (SAD-HER 80: list sa nulama) ne zamenjuju pravi red kola. Red zaglavlja nosi broj prvih kola i male brojeve („427“, „12“), a kolona 26 ponavlja broj poslednjih kola („35 80 4956 824-1“) u svakom redu. Zato su poslednja kola dobijala vrednosti prvog reda, a prva kola red zaglavlja (bez tare). Sada se broj kola koji se javlja u više od 3 reda ne računa kao broj kola tog reda, a red kola se menja samo redom sa bar 3 brojčane ćelije više. HER80: neto 995,1 + tara 630,6 = bruto 1 625,7 (r25 995,039); HER81: neto 886,9.

**KP3 – KP u rubrici 13**
- KP (3212 ili naziv) naveden u r57, r58a ili r7, a nije u r13 → **upozorenje** „Rubrika 13: navesti KP i u rubrici 13 (tačka 3).“
- KP nije naveden nigde → **greška**, kao do sada.
- Tumačenje (agent): kao „naveden“ se računa i izdavalac 3212 u r62 (KP je izdao list), jer je r62 među susednim rubrikama samoprovere (tačka 3).

**R29 i R62 – radna verzija (kao R16)**
- Bez pečata prevoznika → upozorenje uz „Posle overe (pečat prevoznika) nedostatak će se smatrati greškom.“
- Sa pečatom → greška.
- Pečat nije pouzdano prepoznat → upozorenje + INTERNO „pečat nije pouzdano prepoznat“.
- R62: nedostatak („fali“) se proverava samo kada postoje zemlja i stanica; prazna r62 ide po pravilu iznad.

### 12.2 Kućice sa X i vrsta dokumenta

- Kućice 20, 22, 23, 30, 52 i 58 čitaju se **sa slike**, i kod tekstualnog PDF-a i kod skena. Tekstualno „X“ je samo dodatni znak.
- Tumačenje (agent): kućica je nacrtan kvadrat najbliži šablonu (± 0,035 širine, ± 0,015 visine strane; univerzalni obrazac ± 0,008), veličine 0,6–1,8 šablona, i bliži ovom nego bilo kom drugom polju. Kvadrat sa sadržajem: bar 45 % mastila uz ivicu, sva 4 ugla, sredina nije puna (> 60 % → nije kućica). Polje je označeno kada je gustina ≥ 0,30 ili je u njemu X; Unicom i TCDD obrasci imaju kućice pomerene u odnosu na šablon, pa se ne čita mesto šablona nego nađeni kvadrat.
- Redosled znakova za vrstu dokumenta: X u kućici → naziv obrasca → NHM 9922 / prazna kola (CUV) ili NHM robe (CIM) → naziv fajla. Važi prvi znak koji postoji.
- Naziv obrasca je znak samo kada naziv druge vrste nije nigde u zaglavlju strane. Zajednički obrazac štampa oba naslova („Frachtbrief CIM / Wagenbrief CUV“, „Teretni list CIM / Vagonski list CUV“, „CIM fuvarlevél / CUV üres kocsi kísérőlevél“), a OCR često pokvari jedan od njih („Frachtbriet“).
- Kada se neki drugi znak ne slaže sa prvim → INTERNO „vrsta dokumenta nesigurna“ i ne primenjuju se R30, KP7-PLATILAC, KP3, KP57.
- CUV: nema provere platioca (KP7-*) ni KP3.
- KP57 se ne primenjuje kada je KP prvi prevozilac (polazna stanica u Srbiji) ili izdavalac (3212 u r62).
- R30 je samo INTERNO dok prepoznavanje kućice sa slike nije pokriveno testom (V302Tests ga sada pokriva za dva CUV-a i CIM UID 114; R30 ostaje INTERNO do odluke korisnika).

### 12.3 KP uz OCR toleranciju (UID 67)

- KP je naveden ako tekst sadrži „Kombinovan…“ (i ćirilicom, i „Kombinovi Prevoz“), ili u istom redu „KP“ / „kombinov“ uz broj od 3–4 cifre koji se od 3212 razlikuje najviše jednom cifrom (I/l/| → 1, Z → 2).
- Važi za KP3, KP57 i KP7.
- Samoprovera pre slanja traži KP i u susednim rubrikama (r7, r13, r57, r58a, r62). Kada ga nađe, greška postaje upozorenje sa oznakom „ublaženo“ (rezultat.json `ublazeno`).
- SAŽETAK: „- ublaženo samoproverom: N“.

### 12.4 CIT 18 (UID 184)

- Prepoznaje se po „CIT 18“, „Accompanying document“, „Feuille d'accompagnement“, „Begleitschein“, „prateći list“ (zaglavlje ili naziv fajla).
- Ne proverava se kao CIM i ne ide pošiljaocu. INTERNO: „CIT 18 – otkačena kola N, pošiljka r62“.
- Upis: posao originalne pošiljke (po ključu ili po broju otpravljanja r62) dobija napomenu i Istoriju „CIT18“. Bez originala – novi posao + INTERNO „CIT 18 bez originalnog lista“.

### 12.5 Upis poslova – regresije u masama

- **Spisak istog lista** (5.1): drugi spisak sa ≥ 80 % istih kola zamenjuje raniji; sabiraju se samo spiskovi različitih kola. Ista kola: isti broj, ili iste dužine uz pogrešnu UIC kontrolnu cifru i najviše dve različite cifre (OCR).
  - Spisak zamenjuje raniji i kada su kola različita, ako je ista pošiljka:
    - dosije je prepoznao isti tovarni list (nova, skenirana ili overena verzija) iz ranijeg maila – Coal 17: UID 260 zamenjuje spisak UID 140;
    - isti fajl je ponovo poslat (ispravljen spisak u odgovoru) – Zmajevo: „CIT 23 Zmajevo-CR.xlsx“ UID 176 zamenjuje UID 175.
  - Napomena: „spisak kola zamenjuje raniji spisak istog posla (…) – ne sabira se“.
- **r25** (5.2): razume „1.845,680“, „2.447,150 kg“, „1.824.000 kg“, „955 450“, „41 050“, jedinice i oznake N/T/B, Netto/Tara/Brutto, i OCR oblike (Nelio, Netio, Nelto, Bruio, Brulo, Taro, Tera).
- **Smisao** (5.3): za sve izvore – neto < 1 t ili > 100 t po kolima se ne upisuje. Pobeđuje izvor usklađen sam sa sobom (bruto = neto + tara). Kada se r25 i spisak razlikuju, napomena „r25 i spisak se razlikuju: …“.
- **OCR varijanta** (5.4): nova vrednost koja se od postojeće razlikuje samo zamenama 0/O, 1/I/l, 5/S, 8/B, 2/Z ne gazi tačan tekst (Istorija „OCR varijanta iste vrednosti – zadržan tačan tekst“).
- **Referenca bez natpisa** (5.5): „Train no. 256F“ → „256F“; isto za Zug Nr., Voz br., Vlak č.
  - Broj voza posla se čita i iz reference bez natpisa („256F“ → 256). Bez toga je u prvoj obradi 3.0.2 spisak voza 256 (UID 57) preko iste prepiske otišao u posao voza 258 (56 kola).
  - Veza iz dosijea (ista prepiska) ne spaja spisak sa poslom drugog broja voza (3.6).

### 12.6 Arhiva i sanduče (19.11.) – stanje i nulta tačka

- **Arhiva ne postoji.** `\192.168.1.6\Cloude\Agenti\CimProvera\arhiva\` nije napravljena: na serveru je agent 2.9.2 (arhiviranje je uvedeno u 3.0), a zadatak je isključen od 18.11. u 14:08.
- Lozinka sandučeta je DPAPI (CurrentUser) naloga svc_cimprovera, pa sanduče ne može da se čita iz drugog naloga. Broj i veličina poruka i prostor PRIMER fajlova zato nisu izmereni.
- Stanje agenta (`stanje.json` na serveru), koje važi kao poslednja potvrđena tačka:
  - INBOX: UIDVALIDITY 1794489150, nulta tačka UID 191 (13.11. 23:41), poslednji obrađen UID 846;
  - INBOX.Sent: UIDVALIDITY 1794489155, poslednji UID 6;
  - poslednja obrada 18.11. u 11:32; u stanju je 655 poruka.
- **Nova nulta tačka (predlog):** poslednji UID koji pokrije arhiva. Do prvog arhiviranja važi: INBOX UID 191–846 je obrađen, ali nije arhiviran; poruke posle UID 846 nisu ni obrađene ni arhivirane. Ništa iz sandučeta se ne briše dok arhiva ne potvrdi ceo opseg 191…poslednji UID bez rupa.
- **Predlog svakodnevnog arhiviranja bez obrade** (čeka odobrenje):
  - jednokratno: na serveru postaviti 3.0.2 (uz rezervnu kopiju), staviti `arhiviranje.zahtev` sa „--od-uid 191“ i jednom ručno pokrenuti zadatak pod svc_cimprovera. Agent tada samo arhivira i izlazi, bez obrade pošte (v3.0, tačka 5);
  - svakodnevno (opcija A): zakazani zadatak pod svc_cimprovera (ne SYSTEM) „Saobracaj.Agent.CimProvera.exe arhiviraj“ jednom dnevno – samo IMAP čitanje, samo dopisivanje u arhivu;
  - svakodnevno (opcija B): komanda `CimRadionica --arhiviraj` koju korisnik pokreće ručno pod svojim nalogom; tada lozinka sandučeta mora biti zaštićena i za taj nalog (DPAPI, „zastiti“).
- **Tmp podaci alata i agenta** (predlog pre ponovnog uključivanja agenta): CimRadionica i agent pišu u iste `planiranje.tmp*` tabele. Predlog je kolona ili prefiks izvora (npr. `Izvor = 'Radionica' / 'Agent'`) ili posebna šema za alat; dok se to ne uradi, pre uključivanja agenta obrisati podatke alata (DELETE nad `planiranje.tmp*` osim tmpSinonimi i tmpNHM), da agent ne bi spajao nove mailove sa poslovima iz probnih obrada.

## 13. v3.0.3 – odgovori na pitanja iz 3.0.2, kućica CIM, CIT 18, arhiva, izvor tmp podataka (19.11.)

Osnova: PROMPT_v3.0.3.

### 13.1 Odluke korisnika (19.11.)

- **R30 ostaje samo INTERNO.** Nalaz „polje CIM nije označeno“ postoji samo kada su **obe** kućice (CIM i CUV) pouzdano prazne. Kada pošiljaocu bude išao, važiće isti uslov.
- **CUV i NHM robe u r24:** X u kućici CUV uz prazna kola (NHM 9922, „prazna kola / empty / leer / üres“ u r18, r21 ili r24, ili tara bez neta u r25) znači CUV. NHM robe u r24 je tada prethodni tovar. Ni on ni „CIM“ u nazivu fajla nisu suprotni znaci, pa nema „vrsta dokumenta nesigurna“.
- **KP3:** izdavalac 3212 u r62 znači da je KP naveden. Daje upozorenje, ne grešku.
- **Pečat:** merilo se ne menja dok korisnik ne pregleda slike u paketu (10 „pečat nije pouzdano prepoznat“, 5 „pečat prepoznat“).

### 13.2 Kućica CIM/CUV sa slike

- **Prozor za nacrtan kvadrat:**
  - ± 0,045 širine i ± 0,025 visine strane;
  - univerzalni obrazac: ± 0,04 i ± 0,012.
  - Uzrok: UID 114, treći primerak „CIM WAGON 020-1 stampa.pdf“, ima šablon pomeren 0,02 nadole, a CUV kućicu Unicom obrasca 0,037 udesno.
- **Pouzdano prazna kućica:**
  - cela je na strani (sken sa odsečenim vrhom, „ex docs.pdf“ UID 236/263, nije prazan nego nesiguran);
  - nacrtan kvadrat je pronađen ili u široj okolini (± 60 % veličine) nema mastila. Bled sken sa kvačicom preko ivice kućice („doc00429…pdf“, UID 48/52) je nesiguran.
- **Nesigurna kućica r30** je samo INTERNO „r30: kućica CIM/CUV nije pouzdano pročitana na skenu“. Ne ide pošiljaocu kao „pošaljite čitljiviji dokument“ i ne šalje list na ručnu proveru.

### 13.3 CIT 18

- **Mase:** uzrok gubitka neta i tare (3.0.2) je bio što je oznaka „T:“ iz sledećeg reda r25 („N: 41 050\nT: 21 900“) pročitana kao jedinica „t“. Jedinica mase sada mora biti u istom redu i ne sme biti oznaka (`T:`). Broj se ne nastavlja u sledeći red.
- **Original bez para po r62:** isti je kada se poklapa sve od sledećeg:
  - ista ponuda KP;
  - ista relacija (ista uputna stanica, isto mesto – „BOR TERETNA“ / „BOR“ – ili ista otpravna);
  - roba iste grupe NHM (kada su obe poznate);
  - prijem u razmaku do 10 dana.
- **Oba smera:**
  - CIT 18 posle originala → napomena na originalu;
  - CIT 18 pre originala (Osnovni: UID 184 pre UID 230) → posao CIT 18 dobija istoriju CIT18_BEZ_ORIGINALA. Nov posao sa jednim takvim kandidatom ga preuzima (dokumenti, događaji, istorija, napomena), a posao CIT 18 se briše.
- Više kandidata ili nijedan → posao ostaje poseban, kandidati su u poreklu (tmpJobsPolje, kolona CIT18).

### 13.4 Zamenjena teretnica

- Zamenjeni spisak ostaje kao teretnica, sa `Zamenjena = 1` i `ZamenjenaTeretnicaID` (nova teretnica), i sa istorijom SPISAK_KOLA.
- Spisak se zamenjuje kada:
  - ≥ 80 % kola je isto;
  - dosije prepozna isti tovarni list;
  - isti fajl je ponovo poslat.
- Zamenjene teretnice se ne koriste za traženje posla po kolima ni za sabiranje grupe.

### 13.5 Izvor tmp podataka (OP_919)

- Kolona `Izvor` ('Agent' / 'Alat') je u tmpJobs, tmpJobsPolje, tmpJobsIstorija, tmpJobsDogadjaj, tmpTeretnica, tmpTeretnicaStavke i tmpDokument. tmpSinonimi i tmpNHM su zajednički.
- **Kako se izvor upisuje:**
  - podrazumevana vrednost je 'Agent';
  - alat (CimRadionica, `IzvorUpisa = Alat`) posle otvaranja konekcije postavlja `SET CONTEXT_INFO 0x416C6174`, pa novi redovi dobijaju 'Alat' bez izmene INSERT naredbi. SQL Server 2008 R2 nema SESSION_CONTEXT.
- **Odvojenost:**
  - jedinstveni indeksi (heš fajla, ključ pošiljke, ključ spiska) važe po izvoru;
  - pretrage (ključ, dosije, ista kola, nepovezani spiskovi, nedavni poslovi, događaji) vide samo svoj izvor, pa se podaci alata i agenta nikad ne spajaju.
- **Brisanje:**
  - `--ispocetka` i dugme u alatu brišu samo `Izvor = 'Alat'`; bez kolone (OP_919 nije pokrenut) alat ne briše ništa;
  - `ponovna-obrada --obrisi-podatke` agenta briše samo `Izvor = 'Agent'`.
- Pregledi u alatu (Poslovi, Teretnice) imaju izbor izvora (Alat / Agent / Svi). Teretnice prikazuju i Zamenjena.
- Postojeći redovi 19.11. su označeni kao 'Alat': agent je isključen od 18.11., a tmp podaci su posle toga pisani samo iz alata.
- tmpJobsIstorija dobija razloge CIT18 i CIT18_BEZ_ORIGINALA. Bez toga bi veza CIT 18 iz 3.0.2 pala na CHECK ograničenju.

### 13.6 Arhiviranje – server

- **Komanda `arhiviraj`** ne inicijalizuje SMTP: transport ostaje „slanje nije podešeno“ (test). IMAP je samo za čitanje, poruke se samo dopisuju u arhivu, iz sandučeta se ništa ne briše.
- **Izveštaj** (`arhiva\izvestaj.txt`) daje po folderu:
  - na serveru: broj i veličinu svih poruka, UID opseg i prostor priloga PRIMER (BODYSTRUCTURE);
  - za arhivu: broj poruka od početne tačke i poslednji UID;
  - rupe: UID na serveru koji nije u arhivi.
- **Zadatak `Saobracaj\Arhiva CimProvera`:**
  - pod svc_cimprovera (ne SYSTEM), `arhiviraj`, svaki dan u 07:10 i 15:10;
  - bez DPAPI kopije lozinke na korisnikovom nalogu.
- **Postavljanje:** lozinku servisnog naloga ne zna niko (Instaliraj.ps1 je pravi nasumično). Zato zadatak pravi `Instaliraj.ps1 -ObradaIskljucena`, koji korisnik pokreće na serveru kao administrator. Skripta:
  - postavlja novu lozinku servisnog naloga i ponovo šifruje DPAPI vrednosti (lozinka sandučeta, konekcija, Syncfusion ključ);
  - radi test veza (SMTP samo prijava, bez slanja);
  - ne pokreće `--once`;
  - zadatak obrade pravi sa novom lozinkom i odmah ga **isključuje**;
  - pravi zadatak arhiviranja i jednom ga pokreće.
- Mehanizam `arhiviranje.zahtev` (v3.0) se ne koristi, jer bi tražio pokretanje zadatka obrade pošte. `arhiviraj` bez `--od-uid` počinje od nulte tačke (UID 191), kao „--od-uid 191“.

### 13.7 Prvo arhiviranje (19.11.2026. u 14:45–14:48) i nova nulta tačka

- Zadatak `Saobracaj\Arhiva CimProvera` je napravio `Instaliraj.ps1 -ObradaIskljucena`; korisnik ga je pokrenuo na serveru. Zadatak radi pod svc_cimprovera i završio je sa rezultatom 0. Zadatak obrade pošte je ostao Disabled.
- **INBOX** (UIDVALIDITY 1794489150):
  - na serveru: 899 poruka, 1 043,8 MB, UID 1–899 bez rupa;
  - arhivirano: UID 191–899, 709 poruka, 839,7 MB; od toga su 109 sopstveni odgovori agenta (80,7 MB);
  - rupa nema;
  - prilozi PRIMER: 98,0 MB u 80 poruka (odgovori agenta u režimu Test stižu u INBOX).
- **INBOX.Sent** (UIDVALIDITY 1794489155): 6 poruka (43,6 MB), sve pre nulte tačke, pa se ne arhiviraju. Agent šalje preko SMTP-a i ne upisuje kopiju u Sent.
- UID 1–190 (190 poruka, oko 204 MB) su pre nulte tačke (13.11. u 23:41) i nisu u arhivi. Arhiviraju se samo ako korisnik to zatraži (`arhiviraj --od-uid 1`).
- Agent je obradio do UID 846 (stanje.json, 18.11.). UID 847–899 (53 poruke) su arhivirani, ali nisu obrađeni.
- **Nova nulta tačka:** poslednji UID koji pokriva arhiva je **899** (19.11. u 14:48). Arhiva se dopunjuje u 07:10 i 15:10.
  - Pri ponovnom uključivanju agent nastavlja od svog stanja (UID 847), a ne od 899, da bi poruke 847+ bile obrađene.
  - Iz sandučeta se sme obrisati samo ono što je u arhivi, i to tek posle druge kopije arhive.

## 14. v3.0.4 – merilo pečata, NHM koje nema u tarifi (19.11.)

Osnova: odgovor korisnika posle 3.0.3 (pregled 15 slika pečata iz paketa).

### 14.1 Odluka korisnika – pečat prevoznika

- **Tri stanja:**
  - **pečat postoji** → greška (kao do sada);
  - **pečata nema** (r58a prazna ili samo kucan/štampan tekst) → radna verzija: upozorenje sa napomenom „Posle overe…“, bez INTERNO „pečat nije pouzdano prepoznat“;
  - **nesigurno** → upozorenje + INTERNO, odnosno greši se u korist upozorenja.
- **Dokaz pečata:** otisak – okvir (krug, pravougaonik), nagnut ili otisnut tekst, boja, potpis, datum otiska. KP pečat se prepoznaje po tekstu: „Kombinovani prevoz“, „UIC CODE KP 3212“, „Prokuplje“ i datum.
- **Nije dokaz pečata:** kucano „3212 KP“ ili „0072“ u r58a, popunjen broj otpravljanja u r62, datum u r29.
- Ista strana obrasca mora da daje isti rezultat.
- Znak odluke se upisuje u ANALIZA.md za svaki list.

### 14.2 Tumačenje (agent) – merilo iz čitača (`CimParser.Pecat58a`, sken)

Pravila se primenjuju redom; prvo koje važi odlučuje.

1. **Postoji – tekst KP pečata:** bar dva od: Kombinov…, Prokup…, Bogdanov…, UIC, PZ 009 (među svim rečima r58a, i nisko pouzdanim).
2. **Postoji – otisak:** mastilo r58a ≥ 0,02 i bar dve nisko pouzdane reči (OCR < 0,6) sa ukupno ≥ 6 slova. Zakrivljen ili nagnut tekst pečata OCR čita kao nisko pouzdan šum.
3. **Postoji – datum otiska:** datum u r58a (dd.mm.gggg ili „13 4 2026“) i mastilo ≥ 0,015.
4. **Nema:** mastilo r58a ≤ 0,0075.
5. **Nema – samo kucan tekst:** pouzdane reči, najviše jedna nisko pouzdana, bez teksta pečata i datuma.
6. **Nesigurno:** sve ostalo.

- Mastilo r58a ne uključuje odštampane natpise obrasca, a uključuje kucani tekst. Zato samo mastilo nije dovoljno: UID 174 ima 0,030 zbog kucanog „3212 KP“ i italijanskog natpisa koji šablon ne poznaje.
- Ispis elektronskog lista znači da pečat postoji. Draft, nacrt ili digitalni dokument znače da pečata nema (kao do sada).
- **Kalibracija:** svih 15 slika iz paketa 3.0.3 daje ishod koji je korisnik utvrdio (test `V304Tests.Pecat_15_slika_iz_paketa_303`).
  - Slike 11–15 iz 3.0.3 nisu birane po prepoznatom pečatu, nego po grešci R16/R29/R62. R62 je greška i bez pečata kad u r62 nedostaju zemlja ili stanica.
  - Zato je UID 3, str. 5 („r58a prazna“) bio pogrešno označen kao „prepoznat“; merilo je za str. 3 i 5 davalo isti R62.
  - Pravi lažni pečat bio je UID 174.

### 14.3 NHM koje nema u tarifi

- Šifra u r24 čije grupe (prve 4 cifre) nema u tarifi (`planiranje.tmpNHM`, 1 360 grupa) je OCR šum i ne računa se kao znak vrste dokumenta. Primer: „942290“, UID 45 – grupe 9422 nema; X u kućici CUV odlučuje → CUV.
- Grupe se pune iz učitanih šifarnika (online iz baze, offline iz kopije alata), pre prve provere. Bez tarife se šifra ne proverava. Mali šifarnici iz testova (manje od 200 grupa) se ne koriste.

### 14.4 Dopuna posle pregleda slika 3.0.4b (19.11.)

- **Ocena korisnika:**
  - UID 39 i 202: „postoji“ je tačno.
  - UID 62: „postoji“ je tačno, ali iz pogrešnog razloga. Pečat je elektronska overa ČD Cargo, kod „54-547893-50089-2154-20261108“; „a.s.“ i „ČD“ nisu fragmenti.
  - UID 230: treba „postoji“ (rukom pisano ime, potpis, datum, vreme).
  - UID 146: treba „nema“ (samo kucan naziv PKP Cargo).
  - UID 198 i 203: „nesigurno“ je u redu.
  - UID 6 i 72: „nesigurno“, uz INTERNO „strana pretamna – ručna provera“.
- **Izmene merila** (`CimParser.Pecat58a`, redom):
  1. **Strana pretamna** (mastilo r58a ≥ 0,5) → nesigurno, uz INTERNO `STRANA-TAMNA` „Strana pretamna – ručna provera“; list ide na ručnu proveru.
  2. **Elektronska overa** → postoji. To je kod u r58a od bar tri brojčane grupe odvojene sa „-“ ili „/“, sa datumom ggggmmdd i bar dva dela r62 (zemlja, stanica, preduzeće, broj otpravljanja).
  3. **Fragmenti** ne obuhvataju pravne forme (a.s., d.o.o., s.r.o., Sp. z o.o., S.A., Kft., Zrt., GmbH, AG, SRL, Ltd…) ni skraćenice velikim slovima (ČD, CD, KP).
  4. **Okvir otiska pod uglom ili okrugao** (`Raster.OkviriOtiska`) uz mastilo ≥ 0,015 → postoji. Okvir je velika šuplja grupa mastila bez linija obrasca:
     - bar 25 % širine i 45 % visine rubrike;
     - ≤ 30 % mastila;
     - dodiruje sve četiri strane, a uglovi su prazni.

     Uspravan pravougaonik obrasca i kucani tekst nisu okvir.
  5. **Potpis ili rukopis prevoznika** → postoji: mastilo ≥ 0,035, bar tri nečitljive reči ili fragmenta rukopisa i najviše dve pouzdane kucane reči.
     - Rukom pisan datum ili vreme se upisuje u znak kada ga OCR pročita.
     - Bez toga je dovoljan rukopis, jer OCR rukopisni datum obično ne čita (UID 230). Ovo je tumačenje agenta.
  6. **Bez ijednog znaka otiska, potpisa i koda overe** (najviše jedna nečitljiva reč i jedan fragment, mastilo < 0,035) → nema: kucani naziv prevoznika, i kada ga OCR ne pročita (UID 146).

## 15. v3.0.5 – Test režim na serveru (20.11.)

Korisnik je 20.11. pregledao paket 3.0.4c i potvrdio merilo pečata. `Jezgro.dll` 3.0.4 (commit eaf76f0) je postavljen na server; rezervna kopija je `backup-pre-3.0.4-20261120-0028`. Zadatak obrade ostaje isključen dok ga korisnik ne uključi skriptom.

### 15.1 Odluka korisnika (20.11.)

- Test režim se priprema, ali se **ne uključuje**. Uključuje ga korisnik skriptom `Ukljuci-TestRezim.ps1`, a hitno isključuje skriptom `Iskljuci-Hitno.ps1`.
- **Nulta tačka** = poslednji UID pokriven arhivom u trenutku uključivanja.
- Agent upisuje sa `Izvor = 'Agent'`. Podaci alata (`Izvor = 'Alat'`) ostaju netaknuti.
- **Prekidač:** u Test režimu sve ide isključivo na agenti@kprevoz.co.rs, i to se proverava pri svakom slanju. Ako režim nije Test, ni Live sa odobrenim spiskom pošiljalaca, ne šalje se ništa (INTERNO).
- **Dnevni sažetak** ide na agenti@ jednom dnevno: broj mailova, odluke, izveštaji, greške po pravilu, upis poslova.
- **Testiranje:** obrađuje se radni prostor `Testiranje` (nove .msg iz `Desktop\Testiranje`). Posle svake obrade pravi se paket `_Paket\Claude\Claude_Testiranje_<datum>.zip`.

### 15.2 Prekidač (`Mail\Prekidac.cs`, `Slanje.Posalji`)

- **Kada se proverava:**
  - pri svakom slanju (izveštaji, interne poruke, upozorenja, dnevni sažetak);
  - na početku svakog prolaza agenta. Ako prekidač ne pušta, prolaz se ne izvršava: pošta se ne čita, ništa se ne šalje i ne upisuje, a poruke čekaju sledeći ispravan prolaz.
- **Ključ `Rezim`** se pri svakom slanju čita ponovo iz `exe.config` na disku, pa izmena važi odmah.
  - Bez ključa važi podrazumevani **Test**.
  - **Test** → svaki primalac osim agenti@ se uklanja, kao od 2.8.4 (zaštita ostaje nepromenjena). Zatim se proverava da nije ostao nijedan drugi primalac.
  - **Live** → samo uz neprazan `OdobreniPosiljaoci` (adrese ili @domen). Spoljni primaoci su samo oni sa spiska; interni domen (`InterniDomeni`) ostaje.
  - Ako je proces pokrenut u Test režimu, ostaje Test i kada config u međuvremenu kaže Live.
  - **Bilo šta drugo** ne pušta ništa: prazna vrednost, pogrešno napisano („Tset“), Live bez spiska, config koji se ne može pročitati.
- **Hitno isključivanje:** dok u folderu agenta postoji fajl `SLANJE_ZAUSTAVLJENO`, ne šalje se ništa, ni na agenti@. Proces koji upravo radi vidi fajl pre sledećeg slanja.
- **Kada slanje nije pušteno, INTERNO:**
  - greška u logu „INTERNO: slanje blokirano – <razlog>“;
  - poruka se čuva u `stanje\neposlato\*.eml`;
  - red ide u dnevnik.

  Poruka se ne ponavlja automatski. Uz Live bez spiska ni pravila ni sanduče se ne dotiču, jer se prolaz uopšte ne izvršava.
- **CimRadionica** nikad ne šalje (prazan transport, `Slanje.SamoPriprema`), pa se prekidač na nju ne primenjuje.

### 15.3 Nulta tačka iz arhive (`NultaTackaArhive.cs`, komanda `nulta-tacka-arhiva`)

- **Redosled u `Ukljuci-TestRezim.ps1`:**
  1. Zadatak arhiviranja se pokreće odmah i čeka se kraj.
  2. Komanda (bez IMAP-a i lozinke) čita `arhiva\izvestaj.txt` i `indeks.csv`.
- **Komanda odbija ako:**
  - izveštaj arhive nije od ovog arhiviranja (≤ 30 min);
  - neki folder ima rupe;
  - poslednji UID INBOX-a na serveru nije u arhivi;
  - zadatak obrade je uključen;
  - agent upravo radi (muteks).
- **Nulta tačka po folderu:**
  - INBOX = ~~poslednji arhivirani UID (= poslednji na serveru)~~ (zamenjuje 16.6: poslednji UID PRE ponovnog uključivanja prosleđivanja);
  - INBOX.Sent = poslednji UID na serveru u trenutku arhiviranja. Sve do njega je ili u arhivi ili pre početne tačke; rupa nema.
- **Upis u `stanje.json`:**
  - pozicija čitanja (`poslednji_uid`) i `nulta_tacka_uid`;
  - vreme nulte tačke = vreme arhiviranja.

  Pozicija se nikad ne vraća unazad. Pre izmene se pravi kopija `stanje\arhiva\pre-nulte-tacke-<vreme>\stanje.json`, a red ide u `nulta_tacka.txt` pored exe-a.
- **Poruke do nulte tačke** agent ne obrađuje. Ostaju u arhivi ~~i po potrebi se obrađuju u CimRadionici~~ (zamenjuje 16.7–16.8: CimRadionica je ukinuta; provera na laptopu je `--proveri-folder`).
- **Stanje 20.11. (pre uključivanja):** agent je stao na INBOX UID 846 (18.11.), arhiva pokriva UID 191–899 (19.11. 15:10). Bez nove nulte tačke agent bi krenuo od 847.
- **Posle hitnog isključivanja** ponovno uključivanje daje novu nultu tačku: mailovi stigli dok je agent bio isključen su u arhivi, ali ih agent ne obrađuje.
- **Nulta tačka Test režima:** — *upisuje se pri uključivanju (red iz `nulta_tacka.txt`).*

### 15.4 Dnevni sažetak (`DnevniSazetak.cs`)

- **Dnevnik:** svaka obrađena poruka (i pokušaj koji je završio greškom) i svako slanje (poslato / blokirano) upisuju se u `stanje\dnevnik\yyyy-MM-dd.jsonl`. Upisuju se folder, UID, pošiljalac, naslov, status, pripremljene poruke, pravila sa težinom i brojevi upisa. Sadržaj dokumenata se ne upisuje.
- **Kada se šalje:** u prvom prolazu posle `DnevniSazetakSat` (podrazumevano 7), za svaki dan od poslednjeg poslatog do juče, najviše 7 dana.
  - Prvi sažetak obuhvata dan uključivanja.
  - Šalje se na agenti@, uz zaglavlje „sopstveni izveštaj“, pa ga agent ne obrađuje.
  - Neuspelo slanje se ponavlja posle 10 minuta.
- **Sadržaj:**
  - **mailovi:** dolazni i odlazni; sopstvene poruke agenta se broje posebno;
  - **odluke** po statusu maila (Ispravan, Greske, +RucnaProvera, NemaCim, IstiPrilog…);
  - **izveštaji:** pripremljeno po vrsti, poslato, blokirano prekidačem i zašto;
  - **greške po pravilu:** greška / upozorenje / INTERNO;
  - **upis poslova** (novi, izmenjeni, isti, teretnice, stavke) i greške upisa;
  - **greške obrade.**

### 15.5 Testiranje (CimRadionica) – ~~zamenjeno~~ (16.7, 16.8)

- Kartica **Testiranje** i komanda `CimRadionica.exe --testiranje [--neuspele]` rade isto (`TestiranjeObrada`):
  1. nove .msg/.eml iz foldera Testiranje → radni prostor „Testiranje“;
  2. obrada po datumu slanja;
  3. `_Analiza` u folderu Testiranje i Zbirni Excel;
  4. paket za Claude **samo sa mailovima ove obrade**: `<Testiranje>\_Paket\Claude\Claude_Testiranje_<yyyy-MM-dd>.zip`. Drugi paket istog dana dobija `_2`, `_3`; preko 100 MB se deli na delove.
- Paket ne sadrži originalne mailove, lozinke, DPAPI fajlove ni connection string.

### 15.6 Kontrola: podaci alata ostaju netaknuti

- **Polazno stanje 20.11. u 00:55** (pre uključivanja; samo čitanje, `CHECKSUM_AGG(CHECKSUM(*))` po izvoru):

| Tabela | Izvor | Redova | Max ID | Kontrolni zbir |
|---|---|---:|---:|---:|
| tmpJobs | Alat | 39 | 1026 | 604803696 |
| tmpTeretnica | Alat | 39 | 854 | -501307226 |
| tmpTeretnicaStavke | Alat | 997 | 21886 | 1549642821 |
| tmpDokument | Alat | 297 | 6300 | -807027546 |

  Redova sa `Izvor = 'Agent'` nema.
- **Posle uključivanja** isti upit mora da da iste brojeve za `Alat`; novi redovi su samo `Agent`:
  `SELECT Izvor, COUNT(*), MAX(ID), CHECKSUM_AGG(CHECKSUM(*)) FROM planiranje.tmpJobs GROUP BY Izvor` (isto za tmpTeretnica, tmpTeretnicaStavke, tmpDokument).
  Zbir alata se menja samo kada alat obrađuje online (CimRadionica `--ispocetka --online` briše i piše `Alat`).

### 15.7 Arhiva celog sandučeta pre pražnjenja (20.11.)

- **Odluka korisnika:** pre pražnjenja agenti@ arhivira se sve – INBOX od UID 1 (i poruke pre 191) i ceo INBOX.Sent. Briše korisnik, agent ništa.
- **Kako je urađeno:** zadatak arhiviranja uvek pokreće `arhiviraj` bez parametara, pa je dodato:
  - `arhiviraj --sve` (INBOX od UID 1 i ceo folder poslatih);
  - jednokratni fajl `arhiviranje.zahtev` u folderu agenta (ovde „--sve“). Arhiviranje ga čita i preimenuje u `.gotovo` sa ishodom.

  Zadatak se ne menja. Pokrenut je 20.11. u 08:50, a završen u 08:51 sa kodom 0.
- **Rezultat** (arhiva `D:\Cloude\Agenti\CimProvera\arhiva`, indeks `arhiva\indeks.csv`):

| Folder | UIDVALIDITY | Na serveru | U arhivi | UID | Rupe | Veličina |
|---|---|---:|---:|---|---|---:|
| INBOX | 1794489150 | 899 | 899 | 1–899 | nema | 1 043,8 MB |
| INBOX.Sent | 1794489155 | 6 | 6 | 1–6 | nema | 43,6 MB |

  Nezavisna provera indeksa i diska: svaki UID ima red u indeksu i neprazan `.eml`, bez duplikata; arhiva ukupno 1 087,6 MB.
- **Posle pražnjenja:**
  - UIDVALIDITY ostaje, a nove poruke dobijaju UID od 900.
  - Nulta tačka pri uključivanju je 899 za INBOX (prazan folder na serveru) i 6 za Sent (pozicija se ne vraća unazad).
  - Folderi se ne brišu ni ne prave ponovo: ako to ipak promeni UIDVALIDITY, arhiva otvara novi podfolder `<folder>@<uidvalidity>`.

## 16. v3.1 – ispravke posle prvog kruga testiranja, OP_Stanice, provera bez GUI-ja, ukidanje CimRadionice (21.–23.11.)

Izvori: v3.0.6 (tačke 1–5), v3.1, dopune OP_Stanice i forma tmpJobs. Tačke 6–8 iz 3.0.6 zamenjene su tačkama 2–6 iz 3.1 (korisnik, 23.11.).
**Model posla (grupa 1 = dolazak, grupa 2 = odlazak, Stanica1/2/3) nije deo 3.1** – dolazi kao 3.2; u 3.1 grupe ostaju kako jesu (korisnik, 23.11.).

### 16.1 Odluke korisnika 1.1–1.6 (21.11.)

1. **Upisano, ali ne po formatu → upozorenje sa predlogom**, nikad „nedostaje“ ni greška.
   - Za r62 je dodato novo pravilo **R62-OBLIK** (upozorenje): nedostaje deo (zemlja / stanica / preduzeće / broj) ili broj otpravljanja nije u obliku `12345-6`. Predlog se sastavlja iz pročitanog („3212 161400“ → „72 240036 3212 16140-0“; deo koji nije pročitan je `X`).
   - Šest cifara bez crtice prijavljuje se samo kada je r62 pročitana iz teksta (tekstualni PDF, Excel, Word), ne sa OCR-a (crtica se na skenu često gubi).
   - **R62** (greška) ostaje samo za **praznu** rubriku na overenom listu (3.0.2); prazna r62 bez overe ostaje upozorenje „Posle overe …“.
   - Pravila 3.1 (`cim_validation_rules.json`), regresija: „LDV Busca – Carpinis“ (r62 „83 007047 3832 951478“ sa tekstualnog PDF-a) dobija R62-OBLIK (snimak ažuriran).
2. **Zemlja punim nazivom** („Republic of Belarus“) → R1-ISO / R4-ISO upozorenje. Spisak naziva zemalja je dopunjen (BY, RU, LT, LV, EE, ES, PT, GB, DK, SE, NO, FI, LU, KZ, GE, CN i troslovne oznake).
3. **R24/R25 prazni kod intermodalnog voza** → greška, bez izmene.
4. **Radionička potvrda i CIM 6 sporazum** → ručna provera, bez izmene.
5. **KP-ov tovarni list poslat od KP-a** → interni izveštaj, bez izmene.
6. **Podrazumevane odluke:**
   - CUV praznih kola bez NHM u r24 → ništa;
   - izveštaj bez grešaka (samo napomene) → **ne ide pošiljaocu**, samo interna kopija „[INTERNO] Bez grešaka – …“;
   - povratak praznih → grupa 2 utovarenog voza: **odloženo za 3.2** (model posla), u 3.1 ostaje postojeće vezivanje povratka;
   - nova verzija lista sa drugom oznakom (Coal 17 → Coal 20) → Referenca = r8 poslednje verzije; ranija vrednost ostaje u `tmpJobsIstorija` i u oznakama za vezivanje (naslovi niti). Nova kolona „dodatne oznake“ nije uvedena (izmena šeme).

### 16.2 Prepoznavanje dokumenata (3.0.6 tačka 2)

- **Obrazac ima prednost nad rečima:** strana sa 40+ natpisa obrasca ili sa mrežom rubrika je CIM/CUV i kada r9 pominje fakturu ili spisak (UID 007 str. 2, 023 str. 6). Verzija čitača **L28** (keš OCR-a se obnavlja).
- **Spisak kola bez sidara obrasca:** < 8 natpisa i (≥ 3 broja kola uz „spisak / marcatura / distinta …“ ili ≥ 6 brojeva kola uz „tara / wagon / kola / peso …“) → spisak kola, ne „tovarni list nepoznatog obrasca“ (UID 027, str. 3–7).
- **Kopije istog lista:** r62 nepouzdana, iste tri mase iz r25 (±0,1 %) i isti obrazac → jedan list, jedan posao, jedan izveštaj; INTERNO „Isti list u N kopije – nalazi su prijavljeni jednom“ (UID 009, 044, Scan130104).
- **Pošiljka van Srbije** (UID 021): bez 72 / SRB / RS / KP / 3212 / srpske stanice ili prelaza na prevoznom putu → status **NijeKp**: bez KP pravila, bez izveštaja, bez posla i bez događaja.
- **Mail od KP-a** (interni pošiljalac) → samo interni izveštaj „[INTERNO] Mail od KP – …“.
- **Svaka poruka dobija ishod.** Uzrok dva preskočena maila iz kruga 1: adresa pošiljaoca u .msg u obliku „(disp@kprevoz.co.rs“ obarala je uvoz (MimeKit „Invalid addr-spec“), a greška je išla samo u spisak grešaka. Adresa se sada izdvaja iz teksta; neuspeh uvoza ili obrade → `NijeObradjen` + INTERNO.

### 16.3 Lažni nalazi (3.0.6 tačka 3)

- **r9 „Wagon list“ sa OCR greškom** („list“, „gon list“, „1. list“, „výkaz“, „CIT 23“): blaže prepoznavanje važi **samo** za proveru „spisak naveden u r9 / r18“ (G3, X9, X20). Opšte prepoznavanje priloga iz r9 ostaje strogo (inače lažni X26 / R18-SPISAK).
- **r29 = donji red r62** („3414, 092542“, UID 026) → premešta se u r62 (preduzeće / broj), r29 je nečitka (bez greške „mesto/datum“).
- **r10** pročitana samo delimično (samo zemlja ili samo stanica, pokrivenost < 0,6) → INTERNO „r10 nečitka“, ne greška pošiljaocu.
- **r7 „Platitelj / Platac / Plátce / Płatnik“** = platilac; „Platitelj u RS za KP 3212: X“ → platilac za SRB je X.
- **Ponuda „KP_9343“** se prepoznaje; „KP 2026“ (godina) i „3212“ (UIC) nisu broj ponude.
- **UN broj** posle cifre („50UN 1942“) se prepoznaje; „UN“ unutar reči nije oznaka. r21 sa X na skenu bez RID oznaka → INTERNO, ne greška.

### 16.4 Upis poslova (3.0.6 tačka 4)

- Kopije istog lista se ne sabiraju (2609,8 → 1304,9 t; UID 044). Kopija = iste tri mase i ista (ili nepoznata) otpravna/uputna.
- Excel: skriveni listovi (.xlsm „DB“, „Foglio1“) se ne čitaju – samo vidljiv list (28 kola, ne 1 823).
- **Spisak nepotpun** (kola bez tare ili neta, ili zbir ≠ „Ukupno“) → mase iz r25 (sve tri), broj kola sa spiska, napomena u poreklu (1037, 1022). Kada r25 nije pouzdano pročitana (sken, Coal 20), upisuje se samo ono što je na spisku, uz INTERNO „tara i bruto proveriti ručno“ (provera 23.11.).
- Spisak bez bruta, r25 dosledna, neto se razlikuje > 5 % → sve tri mase iz r25 (1011).
- **Prazna kola:** jedna masa = tara; bruto = tara, neto 0.
- BrojPonude: godine 1990–2039 i 3212 nisu ponuda. Referenca: oznaka voza ostaje cela („SAD-HER 81“), „O04…“ → „004…“, tekst izjave iz r7 nije referenca; zamena: r62 broj sa slovima, pa naslov maila.
- Otpravna / uputna čiji tekst nije u šifarniku → NULL + INTERNO (bez pogađanja).
- CIT 7: primalac = samo naziv i adresa (bez natpisa rubrike i ostataka okvira).
- Događaji iz maila se vezuju preko dokumenata maila i broja voza (10 dana) i kada spisak stigne pre CIM-a.

### 16.5 Događaji (3.0.6 tačka 5)

- Rečenice se ne seku posle datuma i skraćenica; red koji ima samo datum/vreme spaja se sa prethodnim.
- Opseg dana „19/20.11.“ → prvi dan. „late reply / response“ nije kašnjenje.
- Nazivi mesta na drugim jezicima (Szabadka → Subotica, Hidasnémeti, Rajka …).

### 16.6 Nulta tačka (zamenjuje 15.3, korisnik 23.11.)

- **Nulta tačka = poslednji UID pre ponovnog uključivanja prosleđivanja.** `Ukljuci-TestRezim.ps1 -PrvaPorukaOd "yyyy-MM-dd HH:mm"` (ili `-DoUid N`); bez parametra skripta sama traži prvu poruku stiglu posle 21.11. (vreme `.eml` u arhivi).
- Stanje 23.11.: arhiva INBOX 1–899, Sent 1–6, od 19.11. ništa nije stiglo → nulta tačka 899 / 6. Poruke 847–899 se ne obrađuju i ostaju samo u arhivi.

### 16.7 Provera bez GUI-ja (`--proveri-folder`) i izlaz agenta za pregled

- `CimProvera.exe --proveri-folder <folder|.msg|.eml>… --izlaz <folder> [--zadrzi] [--offline]`: poruke se obrađuju kao da stižu (po datumu slanja), ništa se ne šalje (prazan SMTP transport), upis u `planiranje.tmp*` sa **`Izvor = 'Provera'`** (CONTEXT_INFO „Prov“, OP_920); posle izveštaja se redovi `Provera` brišu (osim `--zadrzi`). Prethodni redovi `Provera` se brišu na početku.
- Svaki ulazni fajl dobija ishod (uvezen / nije uvezen i zašto / obrađen / nije obrađen). Isti Message-ID iz dva fajla se obrađuje jednom.
- **Isto ime ne gazi drugi mail:** folder analize je `<NNN>_<vreme>_<naslov>`; poruka u arhivi je po UID-u; uvezena poruka nosi deo hash-a.
- **Analiza agenta na serveru:** `Analiza\<yyyy-MM-dd>\<NNN>_<HHmm>_<naslov>\` (ANALIZA.md, rezultat.json, PRIMER, slike strana, odgovor.html) i dnevni `INDEKS.md`, `SAŽETAK.md`, `rezultati.jsonl`. Ključ `AnalizaFolder` (podrazumevano `Analiza` pored exe-a).
- **Paket:** `Napravi-Paket.ps1 -Od <datum> [-Do <datum>]` → `_Paket\Claude_Agent_<od>_<do>.zip`: analize, PRIMER-i, tekst odgovora i originalni prilozi (bez slika potpisa) do 300 MB; preko toga bez originala uz spisak `ORIGINALI_NISU_U_PAKETU.md`. Bez lozinki, DPAPI fajlova i connection string-a (filter `Zbirno.Tajna`).

### 16.8 Ukidanje CimRadionice (23.11.)

- Projekat `Saobracaj.Agent.CimRadionica` uklonjen iz rešenja i repoa; lokalni tag `pre-uklanjanja-radionice` (e605d85). GUI testovi alata uklonjeni; nevizuelni delovi (analiza, rezultat.json, PRIMER, slike strana, INDEKS, SAŽETAK, rezultati.jsonl, paket) ostaju u Jezgru (`Radionica\*`) i koristi ih agent.
- Radni prostori su pre brisanja kopirani u `Desktop\Testiranje\_Sacuvano_iz_radionice\<prostor>\` (Osnovni, Testiranje, Kalibracija, Primeri, `_sifarnici_kopija`).
- **Kalibracija i Primeri su regresioni skup** (`SacuvaniProstoriTests`): mailovi nisu u repou (lični i poslovni podaci); test ih čita iz sačuvanog foldera (bez foldera: Inconclusive), a snimak ishoda je u `<prostor>\_regresija\` (van repoa).
- Podaci alata u bazi: brišu se samo redovi `Izvor = 'Alat'` u `planiranje.tmp*`; `tmpSinonimi` i `tmpNHM` ostaju.

### 16.9 Stanice iz `planiranje.OP_Stanice` (dopuna OP_Stanice)

- Sve stanice (otpravna/uputna, Stanica1/2/3, granični prelazi, mesta događaja, sinonimi STANICA/GRANICA) se traže u `planiranje.OP_Stanice` (samo čitanje; pravo `OP_921_tmp_Prava_v31.sql`). `dbo.stanice` se više ne koristi.
- Duplikati (`DuplikatOd`) su sinonimi glavne stanice (ID = `COALESCE(DuplikatOd, ID)`). Neaktivni redovi koji nisu stanice (Nema, POČETAK/KRAJ PRUGE, km) se preskaču.
- Granični prelaz = `GranicniPrelaz = 1` („Šid gr.“); `Granicna = 1` je granična stanica („Subotica“).
- OP_Jobs i dalje nosi stare ID-jeve `dbo.stanice`: brojevi upotrebe se prevode preko `IzvorniID`.
- Prevod postojećih tmp redova (`Izvor = 'Agent'`) i sinonima: `OP_920_tmp_v31.sql` (tabela `tmpPrevodStanica`); stanica bez para → NULL + napomena, bez pogađanja.
- Nedoslednosti u OP_Stanice za proveru korisnika: `NazivStari` ne odgovara (324 Stara Pazova ← „Stari Popovac“, 307 Mršinci ← „Slatina“), Lovosice `Drzava = 'CH'`, „Prijepolje gr.“ spojeno sa „Prijepolje teretna“.

### 16.10 Čitanje preko API-ja (napravljeno, ISKLJUČENO)

- Prekidač `CitanjeApi` (podrazumevano isključeno). Šalje se samo strana sa OCR < 0,80 za CIM/CUV/spisak, nesigurnom vrstom strane ili nečitkim poljem. Keš po hash-u strane; dnevni limit `ApiDnevniLimitStrana` (300) → lokalni OCR + INTERNO; greška API-ja → lokalni OCR.
- Odgovor: vrsta strane + rubrike 1, 4, 7, 8, 9, 10, 13, 16, 18, 21, 23, 24, 25, 29, 57, 58a, 62 sa citatom i pouzdanošću. **Bez citata nije dokaz.** Provera: kontrolne cifre stanice i kola, zbir masa, poređenje sa lokalnim OCR-om → neslaganje ide u INTERNO.
- Model `claude-sonnet-5-5` (opciono `ApiModelVrsta` za vrstu strane), prompt caching. Ključ samo DPAPI za svc_cimprovera (`Instaliraj.ps1 -PostaviApiKljuc`, `Read-Host -AsSecureString`); u logu samo „ključ učitan: da/ne“ i broj poslatih strana. Dnevni sažetak: strane i procena troška.
- HTTP klijent (zvanični C# SDK, NuGet „Anthropic“) **nije dodat** – nova biblioteka čeka potvrdu korisnika (odeljak 1). Do tada `IApiKlijent` nema implementaciju i čitanje preko API-ja ne može da se uključi.

### 16.11 Forma tmpJobs (dopuna 2)

- `frmTmpJobs` prati formu JOBS (`Planiranje\Forme\frmOPJobs.cs`): ista polja, nazivi i redosled kartica (Opšte, Relacija, Roba 1, Roba 2), izbori sa nazivima, stanice iz OP_Stanice. Sve je samo za čitanje (bez snimanja, brisanja i prenosa).
- Podaci agenta su na posebnom delu „Agent“ (Agent, Dokumenti, Poreklo polja, Istorija, Napomena); prazno polje sa tekstom iz dokumenta koji nije nađen u šifarniku prikazuje se bojom. Filteri: period upisa, tekst, izvor (Agent / Provera / Alat), samo prazni; „Osveži“ i „Otvori teretnicu“.

## 17. v3.2 – čitanje preko Claude API-ja, model posla po grupama, ispravke upisa iz provere 3.1 (24.11.)

Izvor: `PROMPT_v3.2.md` (ažuriran 24.11.). `PROMPT_v3.1.1_ukljucivanje.md` se ne radi; ono što iz njega treba je u 3.2. Agent se ponovo uključuje i prosleđivanje se pušta tek kad 3.2 sa čitanjem preko API-ja prođe proveru (odluka korisnika 24.11.). Na server se ništa ne postavlja dok korisnik ne odobri.

### 17.0 API klijent i unos ključa (tačka 0)

- Klijent `ApiKlijentHttp` (`IApiKlijent`) radi preko `HttpClient`, **bez** NuGet paketa „Anthropic“ (vuče System.Text.Json 10 i Microsoft.Extensions.AI – previše za .NET 4.6.2 x86); zamenjuje 16.10 („klijent čeka odobrenje biblioteke“).
- POST `https://api.anthropic.com/v1/messages`, zaglavlja `x-api-key`, `anthropic-version: 2023-06-01`, `content-type: application/json`. Slika strane kao base64 `image` blok; system prompt sa `cache_control` (ephemeral).
- TLS 1.2 eksplicitno; timeout `ApiTimeoutSekundi` (120). Najviše 2 ponavljanja na 429/5xx, mrežnu grešku i isteklo vreme (poštuje `retry-after`, najviše 30 s), pa lokalni OCR. 400/401/403 se ne ponavljaju.
- Ključ se nikad ne loguje ni ne pojavljuje u izuzetku: greška nosi samo HTTP kod i poruku API-ja, a ključ (i sve oblika `sk-ant-…`) se maskira i kad ga server vrati.
- Model `claude-sonnet-5-5` u config-u (`ApiModel`); `CitanjeApi` je u config-u i dalje `Iskljuceno`.
- Ključ na laptopu: `Saobracaj.Agent.CimProvera.exe --postavi-api-kljuc`. Skriveni unos (ništa se ne prikazuje), DPAPI za trenutnog korisnika u `%LOCALAPPDATA%\Saobracaj\CimProvera\ApiKljuc.dpapi` (pored `Konekcija.dpapi`), pa jedan probni poziv sa malim tekstualnim upitom, bez dokumenta. Ispis je samo „ključ sačuvan: da/ne“ i „probni poziv: uspešan / greška <HTTP kod i poruka>“. Preusmeren ulaz se odbija.
- `--proba-api`: samo probni poziv sa već sačuvanim ključem.
- Ključ se traži pored exe-a (server, `Instaliraj.ps1 -PostaviApiKljuc`), pa u profilu korisnika (laptop).
- Brojač po danu pamti i tokene keša (`kes_upis`, `kes_citanje`) za procenu troška.

### 17.0a Čitanje preko API-ja u čitaču (proba na tri maila)

- Strana tovarnog lista (CIM/CUV, poravnata po šablonu) ide na API kada je OCR < 0,80 ili ima nečitljivu rubriku. Šalje se slika strane (JPEG, 200 dpi).
- Rubrika iz API-ja zamenjuje OCR samo kada su ispunjeni svi uslovi:
  - ima citat;
  - API pouzdanost je ≥ 0,80;
  - prolazi proveru (kontrolna cifra stanice u r62, kontrolne cifre kola u r18/r21, bruto = neto + tara u r25);
  - lokalno čitanje nije pouzdano (nečitljivo, OCR < 0,85, r62 sa nesigurnim ciframa).
- Pouzdan OCR se ne menja; kada se razlikuje od API-ja → INTERNO „API i lokalni OCR se razlikuju“.
- Prazna rubrika bez mastila se ne popunjava iz API-ja.
- Rubrike iz API-ja se raščlanjuju istim parserom kao OCR. Svaka je jedan red vrednosti, upisan preko širine rubrike.
- U izveštaju INFO-API (interno): koje su rubrike pročitane preko API-ja, neslaganja i odbijena čitanja.
- `PouzdanostStrane` ostaje OCR-ova: strana ispod 0,75 i dalje ide na ručnu proveru. Da li čitanje preko API-ja to menja, odlučuje se posle probe.
- Spisak kola i strana nesigurne vrste se u probi 0a ne šalju (samo se beleže u dnevnik); to dolazi u tački 3.
- Keš odgovora je po hešu slike + uputstva + modela (laptop: `%LOCALAPPDATA%\Saobracaj\CimProvera\api_kes`). Brojač i dnevnik strana (`api\dnevnik.jsonl`) su u `<izlaz>\_API`. Limit strana važi za celu proveru (`--api --api-limit N`).

### 17.0b Odluke posle probe 0a (Claude-ova analiza, 24.11.)

1. **Okretanje strane.** Kada OCR nije pouzdan (< 0,75), uvek se proba i 180°, ne samo kada je Tesseract OSD siguran. Okretanje se prihvata samo uz jasno bolje čitanje. API dobija sliku okrenutu kao OCR. Ugao okrenutih strana čuva se i u kešu rezultata (`RezultatPriloga.Uglovi`), pa su i slike u analizi i PRIMER-u uspravne (ranije je proces obrade iz keša crtao stranu naopako). `VerzijaTeksta` L19, `VerzijaCitaca` L29.
   - Ručno pročitano na 009: r25 tara 564,215 / neto 1 637,963 / bruto 2 202,178; r62 72 25550-5 3212 16480-0.
2. **Listovi CIM kompleta.** Broj lista (1–6) + ista potpuna r62 = drugi primerak istog tovarnog lista: jedan list, jedan posao.
   - Broj lista se čita po natpisu lista u dnu obrasca (1 Original, 2 Frachtkarte / Товарна карта / Feuille de route, 3 Empfangsschein / Bulletin d'arrivée, 4 Duplikat, 5 Versandschein), a ako ga nema, po velikoj cifri u dnu strane.
   - Velika cifra pri vrhu se ne koristi, jer je to često broj rubrike u krugu.
3. **API sa pouzdanošću 0,50–0,80** prihvata se samo uz nezavisnu potvrdu:
   - r25: bruto = neto + tara i (iste mase u OCR-u ili isti zbir na spisku kola istog maila). Spisak se poredi kada su pročitani svi prilozi (`Obrada.PotvrdiApiKandidate`).
   - r62: (ispravna kontrolna cifra ili iste cifre u OCR-u) i stanica postoji u OP_Stanice.
   - Ispod 0,50 nikad. U INTERNO: „API potvrđen (rXX, pouzdanost …): <čime>“.
4. **Nepotpun OCR.** API ≥ 0,85, citat sadrži OCR tekst (≥ 80 % reči), a OCR pokriva manje od 70 % citata → uzima se API, uz INTERNO „OCR nepotpun u rXX“. Kada se razlikuju po sadržaju (različite cifre ili manje od 50 % zajedničkih reči) → INTERNO, bez zamene. Cifre po kućicama („2 7 0 2“) se pre poređenja spajaju.
5. **Kontrolna cifra stanice u r62** (Luhn na 5 cifara) proverava se samo za zemlje iz `LuhnZemlje` (config; podrazumevano „72“). Za ostale (npr. 53 Rumunija, „24512-9“ tako piše na dokumentu) API r62 se prihvata samo kada se cifre poklapaju sa OCR-om. Za koje zemlje Luhn važi utvrđuje se na skupu Osnovni u proveri iz tačke 6.
6. **Otpravna iz r62.** Šifra stanice iz potvrđene r62 ima prednost nad tekstom r16, kada r16 nema svoju šifru, a šifra vodi na tačno jednu stanicu u OP_Stanice. PANC009 → Pančevo varoš, ne Pančevo glavna.
7. **Nepouzdana r25** (iz OCR-a, pouzdanost < 0,80 ili nečitljiva, a nisu upisane sve tri mase koje se slažu) nikad ne ide u posao: NULL + INTERNO „Mase iz r25 nisu upisane …“. Primer je posao 1068, tara 164,21. r25 iz API-ja (posle provere) je pouzdana.
8. **Citat** se vraća samo kada se razlikuje od vrednosti; inače `"citat":"="`.
9. **Coal 20:** neto 1 706,479 t iz r25 je tačan (slaže se sa 3.0.6). Vrednost 1 166,525 sa spiska je bila pogrešna.

### 17.0c Odluke posle ponovljene probe 0a (Claude, 24.11.)

1. **Spajanje lista kompleta po r62 ispod 0,50** – samo za spajanje, nikad za upis vrednosti, kada važi sve:
   - (a) strana je prepoznata kao list CIM kompleta (broj lista);
   - (b) u istom je fajlu;
   - (c) sve cifre r62 (18) su identične potvrđenoj r62 drugog lista;
   - (d) nijedna pouzdano pročitana ključna rubrika (r1, r4, r25) ne protivreči.
   - U INTERNO ide „list N spojen po identičnoj r62 (pouzdanost X)“.
2. **Referenca iz r7:** kada je r8 prazna, broj voza iz r7 („Train no:“, „Voz br.“, „Zug Nr.“, „Train No.“) ide u Referencu (009: 264F). Deo je tačke 1.
3. **Neslaganje OCR i API kod tekstualnih rubrika** (r1, r4, r13, r57) prijavljuje se samo kada se razlikuju cifre ili kada je sličnost normalizovanog teksta (bez razmaka, interpunkcije i dijakritika; normalizovano edit-rastojanje) ispod 0,70. Udeo zajedničkih reči se više ne koristi.

### 17.2 Model posla po grupama (tačka 2, odluke korisnika 23.11.)

- **Posao je jedan obrt kola oko stanice istovara/utovara u Srbiji (Stanica2).** Najviše dve grupe – kolone grupe 1 i 2 u OP_Jobs. Termin „noga“ se ne koristi.
  - **Grupa 1 = dolazak** (Stanica1 → Stanica2) – kasnije task 1;
  - **grupa 2 = odlazak** (Stanica2 → Stanica3) – kasnije task 2.
- **Grupa i stanice po smeru lista** (`PosaoIzDokumenata.PrimeniSmer`):

  | Smer | Grupa | Stanica1 | Stanica2 | Stanica3 |
  |---|---|---|---|---|
  | dolazak (otpravna van Srbije, uputna u Srbiji) | 1 | ulazna granica | uputna | NULL |
  | odlazak (otpravna u Srbiji, uputna van Srbije) | 2 | NULL | utovarno mesto, inače otpravna | izlazna granica |
  | tranzit (obe van Srbije) | 1 | ulazna | NULL | izlazna |
  | domaći (obe u Srbiji) | 1 | otpravna | NULL | uputna |

  - Prazna strana nije greška: popunjava je druga grupa.
  - Utovarno mesto iz dokumenta ima prednost za Stanicu2 (odluka 14.11.).
- **Grupe posla se računaju po smeru (zapis TL `sm`), ne po NHM-u.**
  - Mešovita roba u istoj grupi: najčešći NHM (po broju kola) ide u kolonu grupe, ostali u Napomenu.
  - Prazna kola u punom vozu ulaze u isti broj kola, uz napomenu „27 tov. + 1 praz.“.
  - Spisak kola je uvek jedna grupa. Grupa spiska se određuje ovim redom: po kolima iz zapisa TL, pa po grupi voza istog maila, pa kao jedina grupa posla.
- **Zaglavlje:**
  - Otpravna, Stanica1 i PreuzimaOd dolaze iz grupe 1; Uputna, Stanica3 i PredajeOperateru iz grupe 2.
  - Posao sa jednom grupom: sve iz nje.
  - Kada druga grupa već postoji, nova grupa upisuje samo svoje kolone; zajedničke (Stanica2, platilac, ponuda, referenca, ključ) samo kada su prazne.
  - **Jedan platilac i jedna ponuda za ceo posao:** druga grupa sa drugačijim platiocem ili ponudom → INTERNO, upisano se ne menja.
- **Nove kolone (OP_922, samo tmp):**
  - `tmpJobs.VrstaPosla` (CIM-CUV, CUV-CIM, CIM-CIM, CUV-CUV, TRANZIT, DOMACI, NEPOTPUN);
  - `StanjeGrupe1/2` (CEKA, STIGLA, NIJE_POTREBNA);
  - `Grupa` u `tmpDokument` i `tmpJobsDogadjaj` (`tmpTeretnica.Grupa` je postojala);
  - razlog istorije `PAR_GRUPA`.
  - Baza bez OP_922: kolone se ne upisuju, a par grupa se ne traži (agent ne pada).
- **Vezivanje:**
  - **Korak 1** – isti dokument ili ista grupa: postojeća pravila (ključ, dosije, isti voz, znaci).
  - **Korak 2** – par grupa (`ParGrupa`):
    - kandidati su samo poslovi kojima ova grupa nedostaje (`StanjeGrupe = CEKA`), bez vremenskog ograničenja;
    - **obavezna je ista Stanica2** (duplikati su već svedeni na glavnu stanicu);
    - uz to treba bar jedan znak: ≥ 80 % istih kola; uparena oznaka voza ili referenca (slovni delovi bez redosleda + broj: HER-SAD 82 ↔ SAD-HER 82; „ex…“ sama nije znak); ista ponuda ili „ID nnnn“; ista prepiska (dosije ili isti mail);
    - grupa 2 kreće posle grupe 1 (datum r29/r16, pa vreme maila; ±1 dan).
  - **Ishodi koraka 2:**
    - tačno jedan kandidat → grupa se dopisuje (istorija `PAR_GRUPA`: „grupa 2 vezana uz posao N: 26/27 kola, Stanica2 …“);
    - nijedan → nov posao, a druga grupa CEKA;
    - više kandidata ili znaci u sukobu (različit broj voza u istoj oznaci, delimično ista kola) → ne spaja, INTERNO;
    - ista kola, a druga Stanica2 → INTERNO „moguće premeštanje kola – potreban poseban posao“;
    - delimično ista kola bez drugih znakova → INTERNO „deljenje ili spajanje kola“.
  - Listovi različitog smera u istom mailu su različiti vozovi u mailu, a posao spajaju kroz korak 2 (znak: ista prepiska).
- **Ranije odluke koje se menjaju:**
  - „povratak praznih = grupa 2“ ostaje, jer je to sada odlazak; posebna pretraga povratka praznih (3.0) se ne koristi, zamenjuje je korak 2.
  - Zmajevo (ista oznaka voza + suprotan smer) je znak 2, ali samo uz istu Stanicu2.
  - Nije ugrađeno: ponovno traženje para kada spisak kola stigne kasnije – par se traži pri dolasku tovarnog lista grupe.

### 17.3 Čitanje preko API-ja u proveri (tačka 3)

- Na API idu:
  - strana CIM/CUV sa OCR < 0,80 ili sa nečitljivom rubrikom (17.0a–17.0c);
  - **strana spiska kola sa OCR < 0,80** (posebno uputstvo `SistemSpisak`: broj kola, mase po kolima, red „Ukupno“);
  - **strana nesigurne vrste** (liči na obrazac, OCR < 0,75).
- **Spisak:**
  - broj kola se prihvata samo sa ispravnom kontrolnom cifrom UIC i pouzdanošću ≥ 0,50;
  - mase se prihvataju uz pouzdanost ≥ 0,80;
  - kola koja OCR nije pročitao se dodaju, mase koje OCR nema se dopunjuju;
  - OCR broj sa neispravnom kontrolnom cifrom (≤ 2 razlike) zamenjuje se brojem iz API-ja.
- **Nesigurna vrsta:** ako API kaže CIM/CUV sa ≥ 0,90, dodaje se napomena „API prepoznaje tovarni list – ručna provera“. Strana se ne čita kao list, jer nije poravnata po šablonu.
- Keš je po hešu strane, uputstva i modela. Limit strana za celu proveru je `--api-limit` (600). Greška API-ja → lokalni OCR.
### 17.7 Priprema za server (tačka 7)

Pripremljeno, ništa nije pokrenuto: agent na serveru ostaje isključen, sanduče prazni korisnik. Uputstvo: `docs/UPUTSTVO_Ukljucivanje_3.2.md`.

- **Gde agent pamti UIDVALIDITY:**
  - `stanje.json` → `Folderi["agenti@kprevoz.co.rs|<folder>"].UidValidity` (uz `PoslednjiUid`) i `NultaTackaUidValidity` za INBOX – po tome agent odlučuje;
  - arhiva: kolona `uidvalidity` u `arhiva\indeks.csv` i `arhiva\<folder>\uidvalidity.txt` (prvi UIDVALIDITY; drugi ide u `<folder>@<uidvalidity>`);
  - samo kao zapis: `arhiva\izvestaj.txt` i `nulta_tacka.txt`.
  - Na serveru: INBOX 1794489150, INBOX.Sent 1794489155 (12.6, 15.7).
- **Promena UIDVALIDITY:** ranije je agent upisao novi UIDVALIDITY, vratio poziciju na 0 i čitao od nulte tačke / ImportOd (duplikate po Message-ID). Sada (`PromenaUidValidity.Odluci`, `AgentRad.ObradiFolder`):
  - zapisan 0 → zapisuje se (novo sanduče, posle reseta), kao do sada;
  - isti → obrada dalje;
  - drugi (i kada server ne da UIDVALIDITY) → folder se u tom prolazu **ne obrađuje**, stanje foldera se ne menja, `log.Greska("INTERNO: …")` i upozorenje `uidvalidity-<folder>` preko postojećeg `Upozori` (Slanje.Posalji, prekidač; najviše jednom u 24 h). Tekst traži Iskljuci-Hitno.ps1 pa ponovo Ukljuci-TestRezim.ps1; nova nulta tačka (`nulta-tacka-arhiva`) upisuje novi UIDVALIDITY i obrada se nastavlja. Drugi folder se obrađuje normalno.
- **`--proveri-sanduce`** (`ProveraSanduceta`, u `BezSlanja`): IMAP kao `arhiviraj` (`Sanduce.Povezi`), folderi `FolderAccess.ReadOnly`, samo SEARCH ALL (i STATUS UIDNEXT ako ga EXAMINE ne da). Spremno = INBOX i folder poslatih (ako `CitajOdlazne`) otvoreni; UIDVALIDITY jednak zapisanom u stanju i u arhivi (bar jedno postoji); INBOX: UIDNEXT ≥ prag = max(poslednji arhiviran UID istog UIDVALIDITY-ja, poslednji obrađen, nulta tačka) + 1 (na serveru 900). Broj poruka ≤ / ≥ praga je samo informacija; UID-ovi od praga do UIDNEXT−1 kojih nema ni na serveru ni u arhivi daju „PAŽNJA“ (stigli i obrisani pre arhiviranja). Izlaz i u `provera_sanduceta.txt`; kod 0 = provera urađena, 1 = sanduče nije pročitano.
- **Pod servisnim nalogom bez lozinke** (`KomandaKaoServis`, `komanda.zahtev`): lozinku `svc_cimprovera` niko ne zna, a DPAPI ne radi u S4U zadatku. Zato komandu izvršava postojeći zadatak arhiviranja: `ArhivirajSaZahtevom` vidi `komanda.zahtev` i umesto arhiviranja izvršava jednu komandu sa spiska `Program.KomandeKaoServis` (`--proveri-sanduce`, `--test-veze`). Izlaz ide u `komanda.izlaz.txt`, a zahtev se preimenuje u `komanda.gotovo`. Sve ostalo se odbija, pa obrada pošte ovim putem nikad ne može da se pokrene. `--proba-api` se dodaje na spisak tek kada je komanda ugrađena; do tada je `Pokreni-KaoServis.ps1 -Komanda proba-api` odbijen. Ostaje ograničenje: ako zahtev ostane neobrađen, sledeće arhiviranje ga izvrši umesto arhiviranja, pa `Ukljuci-TestRezim.ps1` staje na „izvestaj.txt nije osvežen“. Skripta zato briše zahtev posle 10 min.
- **Arhiviranje praznog sandučeta** (provera koda i testovi `V32ServerTests`):
  - nema UID-ova → ništa se ne preuzima ni dopisuje; postojeći `.eml` i redovi `indeks.csv` ostaju bajt-za-bajt isti, a poruka koja je već u arhivi se ne prepisuje;
  - red izveštaja „na serveru 0 poruka, 0.0 MB; … rupe: nema“ → `nulta-tacka-arhiva` daje INBOX 899 i INBOX.Sent 6 (pozicija se ne vraća unazad);
  - ispravka: `arhiva\` se pravi pre upisa `izvestaj.txt` (bez arhive i bez poruka bio bi DirectoryNotFoundException);
  - izdvojeno radi testa: `Program.ArhivirajPoruke`, `Program.OpisFoldera` (isti oblik reda).
- **`Proveri-MrezuApi.ps1`:** POST bez ključa, samo TLS 1.2, očekuje se 401. Ispisuje nalog, HTTP kod, `netsh winhttp show proxy` i .NET `DefaultWebProxy` za URL, i jedan red ZAKLJUCAK. Pod `svc_cimprovera` ide jednokratni S4U zadatak (lozinka i DPAPI nisu potrebni), koji se odmah briše. Ako Windows ne dozvoli S4U, provera radi pod administratorom, uz oznaku da je rezultat okviran.

### 17.8 Ispravke posle provere 3.2 (odluke korisnika 24.11., posle pregleda IZVESTAJ_v3.2)

- **0 – OP_Stanice dopuna** (izuzetak od „matični podaci samo za čitanje“, samo za ovo): stanice koje agent nije našao, a postoje u `dbo.stanice`, prepisuju se u `planiranje.OP_Stanice` – samo INSERT, posle provere duplikata po IzvorniID, Kod/UIC i nazivu; kolone koje `dbo.stanice` nema ostaju NULL. `OP_923_OP_Stanice_dopuna.sql` (transakcija) – upisan **1 red: Hulín (CZ, 54 33985-3), ID 1712**. Koordinate iz `dbo.stanice` nisu prenete (iste kao ZABRZE BISKUPICE – netačne). `dbo` 1505 Užice (duplikat 779) i 1072 (bez naziva) se ne upisuju.
- **9.1 GK30:** par 1146 (exGK33 dolazak praznih + GK30 odlazak) je ispravan. Nova verzija lista (nacrt → konačni CIM) traži se po zapisu GRUPE (referenca r8, roba, broj kola, Stanica2), ne po zaglavlju posla: `PosaoPoVerzijiLista`, `IstaVerzijaLista`. Raniji zapis se zamenjuje.
- **9.2** „TEST“, „FW“, „RE“, „STATUS“, „INFO“… nikad nisu oznaka voza (`NeOznaka`).
- **9.3 HER-SAD 80:** upis jedne grupe nikad ne menja drugu – teretnica zadržava grupu koju je dobila, osim kada postoji odlučujući razlog (ista kola, stanje prazna/natovarena, grupa voza ovog maila). Mail sa listovima obe grupe nema „grupu maila“ (0). Spisak bez odlučujućeg razloga u poslu sa obe grupe → grupa 1 + INTERNO.
- **9.4 270F:** u mailu 170 sam CIM 270 (prva verzija nacrta) navodi Poggio Rusco / Borsari; u mailu 291 ispravljena verzija – Venezia Marghera / Grandi Molini. Podatak nije iz reda drugog voza. Ista referenca + ista Stanica2 (otpravna) + 0 kola → isti posao (9.1); promena otpravne/uputne u novoj verziji → upisuje se nova + INTERNO.
- **9.5** „Frachtzahler auf …, und KP ist <firma>“ – firma plaća deonicu KP; naziv se završava i na „.CIM6:“ bez razmaka (inače „KP/26“ iz nastavka izgleda kao KP).
- **9.6** Znak para: broj voza iz naslova i teksta maila („voz br 4“ → VOZ#4, „PRAHOVO 05/06“); za prazna kola u odlasku i „ex <voz>“ („povratak praznih vagona ex Prahovo 4“). Tačno jedan kandidat sa istom oznakom voza (ili istim kolima) ima prednost nad kandidatima samo sa ponudom/prepiskom.
- **9.7** „najava za 19. voz“ = Budamar Coal 19 = PSP Coal 16 – nije greška, bez izmene.
- **9.8 Zmajevo:** spisak praznih kola uz natovaren voz u grupi 1 je grupa 2 (i kada su ista kola); spisak natovarenih uz prazna kola u grupi 1 (CUV-CIM) je grupa 2. Isti skup kola u istoj grupi → zamena (kao do sada).
- **10 Srem:** dva CUV-a sa različitim tovarnim listom (r62/ključ) nikad nisu ista grupa – dva posla. Spisak u mailu sa više poslova: ista kola, pa ista masa (tara/neto ± 0,5 %), pa jedini posao istog stanja bez spiska u tom mailu.
- **11 UMIAS:** „Placanje u RS za Prevoznik na HR,SI,IT: INRAIL“ – InRail plaća HR/SI/IT, ne KP; prazan platilac je ispravan.
- **12 KP tovarni list** i po r58a (ugovorni prevoznik 3212 / KP), pročitan pouzdano (≥ 0,85), kada r62 nije pouzdana; pouzdana r62 odlučuje sama. Poreklo „r58a“ + napomena.
- **13 Napomena** posla = samo kratke napomene agenta, jedan red po stavci (do 140 znakova, bez ponavljanja, najnovije gore). Tekst maila → istorija (Kolona „Mail“, jednom po mailu i poslu); događaji → `tmpJobsDogadjaj` + istorija DOGADJAJ.
- **14 Događaji:** BROJ_KOLA je samo ceo broj; razlomak, raspon i deo broja kola („4992 120-7 kocsi“) se ne upisuju. Mesto događaja dobija ID iz OP_Stanice i u radu sa bazom (ranije samo offline – MestoID je bio NULL i za Suboticu).
- **Dopune posle ponovljene provere (24.11., isti dan):**
  - tranzit i domaći posao imaju samo grupu 1 – spisak kola je uvek grupa 1 (ID 1650, Lukavac);
  - grupa koja je stigla samo sa spiskom kola (Zmajevo: spisak praznih = grupa 2) je STIGLA, a vrsta posla se računa po obe grupe (CIM-CUV);
  - „ista prepiska“ nije znak para kada poslovi te prepiske imaju dve ili više različitih referenci (Eurolog „RE: Status najave“ – 263E, 268F, 270F, 272F, ex256);
  - znak para iz naslova i mailova u istoriji posla (ponovljen mail sa istim prilogom nema svoj dokument – „Status najave_Prahovo 4“);
  - list bez ijedne mase (nepouzdana r25 → NULL) ne učestvuje u proveri „r25 usklađen“ ostalih listova grupe (Coal 20 ostaje 1 706,479 / 719,06 / 2 425,539);
  - „spisak nepotpun → mase iz r25“ samo kada bruto po kolima ima smisla (≤ 92 t, 4 osovine × 22,5 t); inače spisak + INTERNO (voz 258: r25 2 447,15 t za 25 kola).
  - UMIAS: r58a je prazna (OCR i API), r62 iz API-ja 0,40 i ne prolazi Luhn – pravilo 12 ne može da odluči, KP ostaje „ne“ (ručno).
  - dve različite pouzdane r62 nikad nisu isti list ni verzija istog lista; u istom mailu dva lista sa različitim masama (> 0,1 %) nisu isti list ni kada jednom r62 nije pročitana – pravilo „radna i konačna verzija“ (± 5 %) važi samo između mailova (amonijak UID 259: 001784 / 001792, 2 × 12 kola).
  - KP tovarni list važi za posao kada je bar jedan list posla KP-ov: grupa sa KP listom menja „ne“ u „da“, nikad obrnuto (GK30: CUV exGK33 nije KP, CIM GK30 jeste; SAD-HER 81).
  - NHM spiska u mešovitoj grupi (ugalj + IBC u istom vozu, ID 1654) – iz listova čija su to kola, ne iz cele grupe;
  - tranzit: ista granična stanica na oba kraja deonice KP se ne prepisuje i posle provere granica (Stanica3 NULL + kandidati).
- **Testovi usklađeni sa 17.2** (stari testovi su očekivali raspored pre 3.2): odlazak – Stanica1 NULL, Stanica2 = otpravna / utovarno mesto; dolazak – Stanica2 = uputna, Stanica3 NULL; grupe po smeru (prazna kola istog voza u istoj grupi). `UpisUBazuTests` (Stanica2_utovarno_mesto, Relacija_*, Voz256, V291_Ispravke, V291_Grupe), `V292Tests.Grupa_bez_kola…`.

### 17.9 v3.2.1 – dorade posle pregleda izveštaja (odluke korisnika 24.11.)

- **1 TIK:** vrsta posla po većini listova grupe; list čija vrsta odstupa od izrazite većine (≥ 3 lista, većina ≥ 2/3) ide u INTERNO, ne utiče na zaglavlje (otpravna, uputna, Stanica2) ni na vrstu. Broj kola: kola sa listova + listovi bez brojeva kola; kod listova po vagonu (većina za 1 kola) list bez pročitanog broja kola je 1 kola (TIK 17, ne 15).
- **2 Prazna kola:** neto 0; tara iz CUV-a ili spiska kola, bruto = tara; nema tare → NULL + INTERNO, nikad 0. `OP_924_tmp_Tara_NULL.sql` (Tara1/Tara2 u tmpJobs dozvoljavaju NULL); bez OP_924 ostaje 0 (stara šema).
- **3 Nepotpune grupe:** broj kola i mase koje nisu poznate su NULL (+ INTERNO na kraju maila „nije poznato – …“). Broj kola i iz „Počet vagónů / Rechnung des Waggons / Number of wagons: N“. Spisak koji nije usklađen sam sa sobom (red „Ukupno“) zadržava taru po kolima kada je ima za sva kola i u opsegu (SAD-HER 81: tara 595,6 t); neto i bruto važe iz r25.
- **4 Bor → Zabrze:** znak „ista ponuda + NHM + broj kola“ poredi broj kola grupe koja postoji (ranije samo BrojKola1) – 1479 i 1485 su isti posao.
- **5 Zmajevo:** povratak praznih kola samo sa spiskom – Stanica3 sa spiska (prelazni put, uputna), inače isti granični prelaz kao dolazak (Stanica1 grupe 1) uz INTERNO.
- **6 Platilac po UIC:** UIC iz naziva/zapisa platioca u r7 („INRAIL 3128“, „UIC 3154“, nikad 3212) – partner sa tom šifrom pre poređenja naziva. „Plaćanje u RS za prevoznike na HR, SI, IT: X“ – X plaća HR/SI/IT (tačka 11: UMIAS ostaje bez platioca).
- **7 API keš (odluka 24.11., druga poruka):** u keš ide SAMO odgovor ispravnog oblika (JSON sa „rubrike“/„vrsta“, za spisak „kola“). Odsečen odgovor (max_tokens 4 096) se odmah ponavlja jednom sa 8 192. Neuspeh se pamti posebno po hešu strane (`<heš>.neuspeh.json`), najviše 2 pokušaja ukupno (i kroz pokretanja) – posle toga lokalni OCR + INTERNO, strana se više ne šalje. Neispravni zapisi iz keša se brišu (`CitanjeApi.OcistiKes` na početku provere i prolaza agenta). Uzrok ponavljanja u krugovima 3.2: odgovori koji nisu bili ispravan JSON (odsečeni na 4 096 – gust CIM daje ~3 900 izlaznih tokena) nisu upisivani u keš, pa je ista strana slata u svakom krugu. Ključ keša (heš slike + uputstva + modela) je stabilan.
- **Prikaz NULL tare:** kartica „Agent“ (frmTmpJobs) prikazuje „–“; tabela poslova prazno; zbir stavki u frmTmpTeretnica ne sabira stavke bez podatka kao poznate („bez podatka za N kola“, bruto „delimičan“); rezultat.json i Zbirno izostavljaju NULL.

### 17.10 Opšte pravilo kasnijeg dokumenta (odluka korisnika 25.11.)

Uzrok: tri greške kruga 3.2.1 su iste vrste – kasniji dokument je brisao ili menjao raniji dobar podatak (Bor KP „da“ → „ne“, SAD-HER 81 tara, Zmajevo Stanica3). Pravilo važi za svaki upis u `tmpJobs` i sprovodi se na jednom mestu (`UpisUBazu.PrimeniPromene` → `PraviloKasnijegDokumenta`), kroz koji prolaze svi upisi podataka: nova verzija posla iz tovarnih listova (UpisVoza), spisak kola (mase grupe, Stanica2, Stanica1/3 sa prelaznog puta, Stanica3 povratka praznih, PreuzimaOd), CIT 7. Nov posao (INSERT) nema ranijih vrednosti.

- **Popunjavanje:** kasniji dokument sme da popuni prazno polje – osim polja druge grupe.
- **Izmena:** popunjenu vrednost menja samo **nova verzija istog dokumenta iste grupe** (isti ključ lista, kopija/verzija lista – `IstiZapis`/`IstaVerzijaLista` –, overena verzija iz dosijea; CIT 7 kao naknadna izmena istog tovarnog lista). Drugi dokument koji se razlikuje: postojeća vrednost ostaje, INTERNO „Posao X – razlika: <polje> staro → novo (dokument) – zadržana postojeća vrednost.“ i red u istoriji.
- **Druga grupa:** upis jedne grupe nikad ne dira polja druge grupe – kola, mase, NHM, dužina, OM/RID, serija (kolone sa sufiksom 1/2) i, kada posao ima obe grupe, kolone zaglavlja grupe (1: Otpravna, Stanica1, PreuzimaOd; 2: Uputna, Stanica3, PredajeOperateru) – i kada druga grupa postoji samo kao spisak kola.
- **Brisanje:** popunjena vrednost se nikad ne briše (ne postaje NULL); neto 0 praznih kola je popunjena vrednost.
- **KP:** „da“ ostaje „da“; dokument koji kaže „ne“ ide u INTERNO. „Ne“ → „da“ sme (KP važi kada je bar jedan list KP-ov, 17.8).
- **Šta nije „zamena kasnijim dokumentom“ (ostaje kao do sada):**
  - zbir grupe (broj kola, mase, NHM) se ponovo računa iz svih zapisa grupe kada u grupu stigne nov list ili nova verzija – ali ni tada ne briše popunjeno;
  - spisak kola ima prednost nad zbirom tovarnih listova **svoje** grupe (dosadašnje pravilo „spisak kola ima prednost“ – mase po kolima);
  - grupa koja stiže prvi put dok druga postoji preuzima svoje kolone zaglavlja (grupa 2: Uputna = uputna odlaska umesto uputne dolaska);
  - pretpostavljena vrednost (pouzdanost ≤ 60, npr. „povratak istim prelazom“) nije pročitan podatak – pročitana je zamenjuje;
  - izvedene kolone (VrstaPosla, StanjeGrupe1/2, ImaGreske, ključ) računaju se iz svih dokumenata; kolone koje dokumenti ne čitaju (Status, Organizator, TipPrevoza, ETD) se ne diraju kada su popunjene.
- Testovi: `V321PraviloKasnijegDokumentaTests` (svako pravilo za grupu 1 i grupu 2).

### 17.11 v3.2.2 – dopune pravila kasnijeg dokumenta (odluke korisnika 25.11., posle IZVESTAJ_v3.2.1)

- **Promena vrste novom verzijom istog dokumenta (1585 Bratislava → Prahovo):** nova verzija ISTOG lista sme da isprazni polje koje model grupa za novu vrstu propisuje kao prazno – dolazak: Stanica3; odlazak: Stanica1; tranzit/domaći: polja grupe 2 (kola, mase, NHM, dužina, OM/RID, serija) – **samo ako je to polje upisala ranija verzija tog lista** (dokument porekla polja u `tmpJobsPolje` = dokument zapisa ranije verzije). Polje koje je upisala druga grupa ili spisak kola ostaje. INTERNO: „Posao X – vrsta promenjena (staro → novo) novom verzijom dokumenta (…); ispražnjeno: <polje> (bilo <vrednost>).“
- **Potvrđena tumačenja 17.10:** zbir grupe se ponovo računa kada stigne nov list (kopije i verzije istog lista **zamenjuju** zapis, ne sabiraju se); spisak kola ima prednost nad zbirom listova svoje grupe, uz izuzetak kada r25 / red „Ukupno“ pobedi nepotpun spisak (3.0.6 tačka 4.5); grupa koja stiže prvi put preuzima svoje kolone zaglavlja; pročitana vrednost menja pretpostavljenu (pouzdanost ≤ 60); KP „ne“ → „da“ sme.
- **CIT 7 je izmena ugovora o prevozu, ne nova verzija tovarnog lista (v. i 17.12):** menja samo polja koja izričito navodi – otkačena kola (stavke), nova uputna (Box 10/12; bez izvedene Stanica3; kada posao ima obe grupe, uputna posla pripada grupi 2 – CIT 7 lista grupe 1 je ne menja), primalac (Box 4), Box 25 – svaka izmena uz INTERNO; ništa drugo ne menja ni ne briše. Masu (Box 25 → neto grupe) menja samo kada je CIT 7 pouzdano pročitan (nije OCR sa skena), grupa je poznata (zapis lista na koji se CIT 7 odnosi, inače jedina grupa posla), grupa ima jedan tovarni list i neto nije sa spiska kola; u suprotnom INTERNO, neto se ne menja (HER-SAD 80: neto ostaje sa spiska).

### 17.12 v3.2.3 – ispravke iz pregleda 51 posla, prilozi po poslu, forma tmpJobs (PROMPT_v3.2.3, 25.11.)

**A. Ispravke**
- **A1 domaći posao:** DOMACI samo kada su otpravna i uputna POUZDANO (pouzdanost ≥ 85) u Srbiji. Inače odlučuje prevozni put (r57/r13):
  - deonica KP počinje graničnim prelazom, postoji prevoznik pre KP-a ili prvi prevoznik nije srpski → dolazak;
  - deonica KP se završava graničnim prelazom, postoji prevoznik posle KP-a ili poslednji prevoznik nije srpski → odlazak;
  - oba → tranzit.

  Promena vrste ide u INTERNO. Nepouzdana stanica bez dokaza sa puta: domaći + INTERNO „proveriti vrstu posla“ (`DomaciIliSmer`).
- **A2 par grupa i Stanica2:** pravilo Stanice2 se ne menja. Par koji bi bio spojen da Stanica2 nije različita (oba posla imaju Stanicu2, postoji znak para) → INTERNO „par … odbijen samo zbog Stanice2 – A (ID) ≠ B (ID) … označiti duplikat u OP_Stanice (DuplikatOd)“. Korisnik odlučuje.
- **A3 broj ponude:**
  - BrojPonude se upisuje samo kada ponuda postoji u tabeli ponuda KP (`dbo.Ponudba`, samo čitanje);
  - oznaka koja nije ceo broj (broj ugovora PKP-a „42-0003-26“ iz r13) nikad nije ponuda;
  - nema je u tabeli → NULL + INTERNO;
  - tabela nedostupna → vrednost ostaje, uz napomenu u poreklu.
- **A4 masa po kolima:** tara (i bruto) praznih kola 10–35 t po kolima; bruto natovarenih najviše 92 t po kolima. Neverovatna vrednost se ne upisuje (ostaje NULL, odnosno ranija vrednost) + INTERNO – posle zbira tovarnih listova i pre upisa spiska kola.
- **A5 teretnica i broj kola:** tabela poslova u izveštaju 3.2.3 (aktivne stavke ≠ BrojKola).
- **A6 treća masa:**
  - kada su poznate dve od tri mase grupe iz dokumenata te grupe, treća se računa (bruto = neto + tara, neto = bruto − tara, tara = bruto − neto);
  - poreklo je „izračunato“, a razlog istorije IZRACUNATO (OP_925), bez nove verzije posla;
  - ne računa se iz ručnih ni iz ranije izračunatih vrednosti;
  - rezultat ≤ 0 → INTERNO „mase se ne slažu“; neverovatan rezultat (A4) → INTERNO.
  - Primer 1644 grupa 2: neto 502,189 iz CIM-a + tara 595,6 sa spiska iste grupe (17 kola).

**B. Prilozi po poslu**
- **Folder:** `<PriloziFolder>\<ID posla>\` (config `PriloziFolder`, podrazumevano `\\192.168.1.6\ai\Agent CIM`; „-“ = isključeno).
- **Šta ide u folder:**
  - samo dokumenti: PDF, Word, Excel, slike skenova (ukrasi iz potpisa se ne upisuju ni u tmpDokument);
  - dokument sa poslom ide u svoj folder;
  - dokument bez posla ide u folder svakog posla istog maila, a ako mail nema posao – u `_bez_posla` dok se ne veže.
- **Imena:**
  - isti heš se u folderu ne snima dvaput, ni pod drugim imenom;
  - isto ime sa drugim sadržajem dobija `_GGGG-MM-DD_SSmm` vremena PRIJEMA maila pre ekstenzije;
  - postojeći fajl se nikad ne menja;
  - nedozvoljeni znakovi → „_“.
- **Spajanje poslova i naknadno vezivanje:** prilog se prebacuje u folder posla koji ostaje (izvor se briše tek posle provere heša kopije), a u stari folder se dopisuje `PREBACENO_U_<ID>.txt`.
- **tmpDokument.PutanjaFajla** (OP_925; bez kolone se fajlovi snimaju, a putanje ne).
- **Provera** (`--proveri-folder`) koristi `<izlaz>\_Prilozi` i briše ga na početku. Provera i alat nikad ne pišu na share (`RadniProstor.Konfiguracija` uvek zadaje svoj folder).
- **Folder nedostupan:** obrada se ne prekida; INTERNO i red u dnevnom sažetku („PRILOZI PO POSLU: … folder nedostupan u N mailova“). Prilog ostaje u arhivi pošte.
- **`--popuni-priloge [--suvo]`** (i preko `Pokreni-KaoServis.ps1 -Komanda popuni-priloge[-suvo]`): za poslove Izvor = 'Agent' prilozi se uzimaju iz arhive pošte (samo čitanje) po istim pravilima.

**C. Forma tmpJobs**
- **C1:** ništa nepročitano se ne prikazuje kao podatak:
  - kartica „Agent“: KP i greške NULL → prazno (ne „ne“);
  - ETD bez vrednosti je prazan;
  - šifra koje nema u padajućoj listi (npr. stanica-duplikat) se prikazuje kao „ID n – nije u listi“, ne kao prazno polje.
- **C2 ručni unos:**
  - „Izmeni ručno“ → „Sačuvaj ručne izmene“ (samo promenjena polja, uz potvrdu; RowVer);
  - upis samo u planiranje.tmp*: tmpJobs, tmpJobsPolje (Rubrika „Ručno“, RucnoIzmenjeno = 1, Izmenio, Izmenjeno) i tmpJobsIstorija (razlog RUCNO);
  - traži OP_925;
  - agent ručnu vrednost nikad ne prepisuje; dokument koji kaže drugačije → INTERNO „razlika sa ručnim unosom“;
  - ručno uneta polja imaju okvir u boji i savet „Ručno uneto: ko, kada“, uz red ispod kartica.
- **C3 otvaranje dokumenta:** „Otvori dokument“ i dvoklik na kartici „Dokumenti“ (i na frmTmpTeretnica – izvorni dokument teretnice) otvaraju fajl iz foldera posla podrazumevanim programom Windows-a. Nedostupan fajl → jasna poruka, bez pada.

**Ostalo**
- **OP_925_tmp_Prilozi_Rucno.sql** (izvršen 25.11. uz odobrenje): samo tmp tabele; nove kolone dozvoljavaju NULL; ograničenje razloga istorije samo prošireno (RUCNO, IZRACUNATO). Posle izvršenja potvrđeno da program 3.2.2 (tačni fajlovi sa servera) i dalje upisuje (provera na 2 maila, redovi obrisani).
- **Ukljuci-TestRezim.ps1:** prikaz limita API-ja – prazan ključ = „300 strana dnevno – podrazumevano“ (agent i ranije koristi 300).

### 17.13 v3.2.4 – rani spisak bez neta, CIT 7 u istom mailu, kola odlučuju, prekid veze, API za strane „liči na CIM/CUV“, pečat odlučuje (PROMPT_v3.2.4, 26.11.)

**A. Rani spisak kola bez neto mase (ID 1650 Carpinis → Busca, posao 1725)**
- Puna ili prazna kola se ne zaključuju iz „bruto = tara“. Oznaka praznih kola je natpis u kratkoj ćeliji (≤ 40 znakova: „empty wagons“, „leere Wagen“, 9921/9922), ne reč u rečenici uputstva (list „Parametri“ u xlsm).
- Kolona „NHM“ / „NHM code“ (zaglavlje bez šifre) daje NHM po kolima (4–8 cifara).
- Bruto = tara sa spiska bez neta (pre utovara) nije bruto natovarenih kola: kada drugi spisak istog maila (K200, Bio1) daje neto po kolima, bruto = neto + tara.
- Spisak natovarenih kola bez ijedne neto mase (posao nije po tovarnom listu prazan, tara po kolima ≤ 35 t) → neto i bruto se ne upisuju (ostaju NULL, odnosno vrednost iz tovarnog lista), tara sa spiska, INTERNO „Spisak kola bez neto mase – verovatno poslat pre utovara“. Kasnija verzija spiska sa netom popunjava neto i bruto (pravilo kasnijeg dokumenta 17.10).
- NHM posla iz CIM r24 (spisak bez NHM-a ga ne menja).
- Broj voza („Train nr.“, „Train no“, „Train number“, „Voz br.“, „Zug Nr.“) iz bilo koje rubrike lista (r7, r21, r13, r18, r20, r9, r14), ne samo iz r7.
- Dokument bez brojeva kola nije spisak kola: nijedan broj kola sa ispravnom UIC kontrolnom cifrom → vrsta „ostalo“. Spisak jednih kola (CIM za jedan vagon) ostaje spisak. Obrasci železnice K-200 i KOL-65 i Bio1.pdf str. 2 imaju kola (i mase) i ostaju spiskovi kola.

**B. CIT 7 u istom mailu sa CIM/CUV (UID 904 „RE: Status najave“, poslovi 1729 i 1730)**
- Redosled u mailu: prvo listovi i spiskovi, pa CIT 7.
- Kada r62 nije popunjen ni na CIT 7 ni na listu: veza po starim vrednostima iz zaglavlja CIT 7 (uputna r10, šifra uputne r12, primalac r4) jednakim trenutnim vrednostima lista za sve rubrike koje CIT 7 menja, uz broj voza (3–4 cifre u imenu fajla CIT 7 i u imenu fajla / r8 lista) kada je poznat na obe strane. Tačno jedan kandidat → veza + INTERNO „vezan po starim vrednostima i broju voza“; inače nepovezan kao i do sada.
- CIT 7 vezan za list istog maila menja posao tog lista (po dokumentu u mailu) – pre traženja po ključu i kolima (CUV 264E ima ista kola kao raniji 264F).
- Nova uputna za grupu 1 (dolazak) menja i Stanica2 posla (stanica okretanja), uz INTERNO.
- Posle CIT 7 koji je promenio Stanica2 ponovo se traži par grupa za nove poslove istog maila (spajanje kao pri upisu lista).

**C. Kola odlučuju (odluka 25.11.)**
- Kada su kola poznata za obe grupe: ≥ 80 % istih kola → isti posao; 20–80 % → ne spaja se, INTERNO (deljenje/spajanje voza); < 20 % → različiti poslovi i kada ista prepiska, oznaka voza ili ponuda ukazuju na isti posao, INTERNO „znaci u sukobu … kola odlučuju“.
- Oznaka voza, ponuda, ID i prepiska spajaju samo kada kola jedne grupe nisu poznata.
- Kasniji spisak jedne grupe u već spojenom poslu sa < 20 % istih kola kao druga grupa → INTERNO „Posao X treba razdvojiti“; agent posao ne razdvaja sam.

**E. Prekid veze sa sandučetom (noć 26.11. 01:47–02:15, DNS 08:19)**
- Upozorenje „imap“ tek posle 3 uzastopna neuspela prolaza (≈ 6 min), jednom po prekidu.
- Kada veza proradi – jedno obaveštenje „veza ponovo radi, prekid od – do, obrađeno posle prekida N mailova“, samo ako je upozorenje poslato.
- Sva vremena u porukama i logu lokalna; u dnevnom sažetku red „PREKIDI VEZE SA SANDUČETOM“ (– kada ih nema). Stanje prekida se čuva u stanju agenta (prolaz je `--once`).

**F. Strane „liči na CIM/CUV“ i „nepročitana strana“ idu na API** i kada naslov maila ne pominje CIM (5 mailova „Zaduženje ID 1711“). List se gradi iz rubrika API-ja (samo rubrike sa citatom i pouzdanošću ≥ praga; potrebne strane r1/r4 i bar jedna od r62/r16/r29/r21), pouzdanost strane 0,5 – nalazi o sadržaju takvog lista su interni.
- I strana „kopija ili poleđina lista“ bez tovarnog lista ispred (postaje „ostalo“ uz ručnu proveru – UID 909 IMG_20261117_0026.pdf); poleđina koja se pripaja listu ispred ne ide na API.
- Za te strane API dobija posebno uputstvo (isto kao za list, uz „opis_vrste“ i „citat_vrste“) – poseban ključ keša, ostale strane se ne šalju ponovo.
- **API „ostalo“ (odluka korisnika 26.11., posle kruga J):** API ≥ 0,90 „ostalo“ skida ručnu proveru za tu stranu, uz uslove:
  - API mora da kaže i šta strana jeste (opis vrste), sa citatom iz strane (bar polovina reči citata postoji u tekstu strane); to ide u INTERNO napomenu „API: nije tovarni list – <vrsta> (0,97)“;
  - ručna provera ostaje ako naslov ili tekst maila pominje CIM/CUV/tovarni list/teretnicu, ili ako je u istom mailu već nađen tovarni list kome ova strana može biti kopija/poleđina;
  - ako posle toga u mailu nema nijednog tovarnog lista, ishod je „nema CIM/CUV – bez odgovora“, a ne ručna provera;
  - u dnevnom sažetku red „STRANE KOJE JE API ODBACIO KAO NE-TOVARNI LIST: N“ (sa spiskom), da se prati da li API nešto propušta.

**G. Pečat odlučuje o težini (odluka 26.11.)**
- Isto pravilo kao R16/R29/R62 i za: r29 datum u budućnosti (CUV 26X621), r25 masa nije upisana (Eurolog CIM 280) i X26 spisak naveden u r9 a nije priložen.
- Bez pečata prevoznika → upozorenje uz rečenicu „Posle overe (pečat prevoznika) ovo će se smatrati greškom.“; sa pečatom → greška; pečat nije pouzdano prepoznat → upozorenje + INTERNO.
- R29 i X25 su jedan nalaz: kada je R29 u pravilima, X25 se ne prijavlja posebno.

**H. Dnevni snimak poslova agenta:** `Analiza\<datum>\poslovi_agent.json` – poslovi Izvor = 'Agent' otvoreni ili menjani tog dana, isti format kao poslovi_provera.json; ide u dnevni paket.

**I. Isti spisak dvaput (1692):** dve aktivne teretnice sa istim kolima (≥ 80 %) i iste grupe, a NHM pročitan drugačije → starija se označava kao zamenjena (isti spisak). Ne važi kada je jedan spisak praznih, a drugi natovarenih kola (ista kola dolaze puna i vraćaju se prazna – Zmajevo).

**Ostaje kako jeste (odluke 25.11.):** `_bez_posla`, prava na „Agent CIM“, folder pri prenosu u OP_Jobs (kasnije), Bor 55/56.

**K. Postavljanje bez nove nulte tačke:** `Azuriraj-Agenta.ps1 -Build <bin> [-Suvo]` (i `-Vrati <backup>`, `-Sql <skripta>`), pokreće ga korisnik sa laptopa posle Claude-ove potvrde:
- pauzira samo zadatak obrade (Disable), bez SLANJE_ZAUSTAVLJENO; nulta tačka i stanje agenta se ne diraju;
- čeka kraj tekućeg prolaza do 10 min (exe/dll na serveru nije zaključan), inače vraća zadatak u Enabled i ne kopira ništa;
- rezervna kopija `backup-pre-<verzija>-<datum>` sa proverom heša; kopiraju se samo fajlovi koji se razlikuju (config, *.dpapi, stanje, nulta tačka, logovi, arhiva ne);
- SQL samo kompatibilan, pre ponovnog uključivanja;
- Enable + jedan prolaz odmah; provera prvog prolaza u logu (verzija, režim Test, API, nulta tačka ista, mailovi iz pauze, bez ERROR);
- odbija rad u 07:05–07:15 i 15:05–15:15 (arhiviranje); ista skripta i za buduće verzije.

### 17.14 v3.2.5 – događaji iz teksta maila, referenca, mase (PROMPT_v3.2.5, 27.11., posle prvog dana rada 3.2.4)

**A. Događaji iz teksta maila**
- **A1 predaja voza:** „We plan to hand over an empty train to you at Subotica station on 28.11.2026 at around 10 pm“ (UID 1134/1137) je ETA (mesto, vreme; 12-časovni zapis „10 pm“ → 22:00). Događaji se čitaju i u mailu koji ima tovarni list (posao maila).
- **A1 kola odbijena:** nov tip **KOLA_ISKLJUCENA** („we can't take over this wagon …“, „shunt out“, „ne možemo da preuzmemo kola“, „isključiti kola“) – jedan događaj po broju kola (UIC, ispravna kontrolna cifra), broj u obliku teretnice u `Vrednost` („33877929332-7“). Vezivanje po broju kola: posao čija aktivna teretnica (nije zamenjena, posao iz poslednjih 30 dana) ima ta kola, samo kada je takav posao tačno jedan. Traži **OP_926** (prošireno CK_tmpJobsDogadjaj_Tip); bez njega se upisuje kao OTKACENA_KOLA („isključiti: <broj>“).
- **A2 KP obrazac „Status najave“** (bar 3 polja „srpski / engleski: vrednost“): ID_NAJAVE (i 6 cifara, „261685“), BROJ_KOLA, ETA iz „Predviđeno primanje“ i nov tip **POZICIJA** (trenutna stanica, relacija „IZ → DO“ u `Vrednost`). „IZ / DO“ je relacija voza, ne POLAZAK/DOLAZAK; iz predviđenog vremena se ne pravi DOLAZAK; redovi obrasca se ne čitaju kao rečenice. Varijanta obrasca: „ETA / Estimated time of hand over train“ → ETA, „Stvarno primanje / Actual time of taked over train“ → DOLAZAK (stvarno vreme). Bez OP_926 POZICIJA ide kao OSTALO_VAZNO.
- **A3 broj voza** samo uz oznaku (Train no./nr., Zug Nr., voz br., vlak, najava) ili kao prepoznat obrazac oznake (264E, 26G605, 26X621, HER-SAD86, 26VISU005, SBGT26_SRB04, 006BARNIS26); nikad broj iza kog sledi datum ili vreme („27.11.2026.“, „10:00“, „46837/13“) ni godina; posle natpisa bez donje crte („voz br 4_ugalj_Subotica“ → 4). Reč bez oznake („Zug 49689“, „voz 45660“) daje broj voza samo za 3–6 cifara (tumačenje: „vlak“ je na spisku oznaka, pa su „train/Zug/voz“ ista vrsta reči; datum ih više ne može prevariti).
- **A4 pitanje ili molba nije događaj:** rečenica sa „?“ ili molba za podatak („please send us an ETA Subotica“, „molimo javite“) ne daje ETA/ETD/DOLAZAK/POLAZAK.
- **A5 vezivanje po referenci ili broju voza:** samo cela oznaka – reč ili niz od 2–3 susedne reči naslova (`CeleOznake`), nikad deo teksta; referenca posla koja ne prolazi pravilo B se ne koristi. U vezi se navodi vrednost („referenca = 26VISU005“, „broj voza = 264E“, „broj kola = …“).
- **A6 sopstvene poruke agenta** i automatske poruke (preskočene) nemaju događaje – ni u bazi ni u brojačima INDEKS-a i SAŽETKA.
- **A7 mail koji nije saobraćajni (phishing):** bar dva znaka (nalog/lozinka; deaktivacija/potvrda naloga; dugme ili link za potvrdu), a nijedna reč o vozu, kolima, stanici ni dokumentu → status `Sumnjiv` (osim kada je pošiljalac iz sopstvenog domena – `InterniDomeni`, npr. cpanel@kprevoz.co.rs „mailbox almost full“), odluka „nije saobraćajni mail – sumnjiv (phishing), bez odgovora“, bez događaja i upisa; u dnevnom sažetku red „SUMNJIVI MAILOVI (PHISHING): N“ sa naslovom i pošiljaocem. Agent nikad ne otvara linkove iz maila (jedini HTTP klijent je API – `ApiKlijentHttp`).

**B. Referenca** mora da ima bar jednu cifru; obična reč (empty, leer, prazna, wagon list, Wagenliste, siehe…) ili rečenica (više od 3 reči sa slovima) nije referenca – NULL + INTERNO „r8 nije referenca: <tekst>“ (`NijeOznakaReference`). Posledica (Lukavac02, odluka korisnika 27.11.): dva CIM-a istog maila koja su bila dva posla samo zbog različite „reference“ sada su **jedan posao** (jedan voz, 26 kola, mase zbir).

**C. Masa iz dva dokumenta (odluka korisnika 27.11.):** neto sa spiska i r25 se razlikuju za manje od 1 % (zaokruženje – 1858: Wagenliste 1 021,5 t, r25 1 021,627 t) → ostaje r25, bruto = neto r25 + tara sa spiska, INTERNO „spisak X t, r25 Y t“. Razlika veća od 1 % – kao do sada (spisak ima prednost, 17.10).

**D. Nepotpun spisak:** broj kola iz r21 i kada OCR nije pročitao reč „kola“ („13 … BELADENE …“); spisak sa manje kola od tovarnog lista ne menja broj kola (kao do sada); INTERNO za nepotpun spisak navodi šta je stvarno upisano (sa spiska / iz tovarnog lista / nije poznato). Sve tri mase poznate, a bruto ≠ neto + tara (> 0,5 %) → INTERNO „mase se ne slažu“ (agent ne bira sam).

**E. Sitno:** E1 – u r57 sa vrednošću iz polja PDF obrasca (AcroForm) važi samo vrednost polja; tekst strane koji posle natpisa ostane u r57 (stavke padajuće liste ispod polja) nije podatak. Samo r57: u drugim rubrikama ostaci natpisa utiču na pravila (regresija CIM SAD-HER 79, R1). Tekst FreeText anotacije nije polje obrasca (font „AcroFormFT“; i za strane iz starog keša). E2 – kod praznih kola masa iz r25 je tara, pa se tara spiska poredi sa njom (tara–tara), bez napomene „= neto iz tovarnog lista“ kada se slažu; razlika > 1 % → INTERNO. E3 – samo merenje i predlog (IZVESTAJ_v3.2.5), bez izmene.

**Dopune posle pregleda (odluke korisnika 27.11., druga runda):**
- **Broj avize** („Aviso: 45695/14“, „ARR - Aviso: 46837/13“, „ARR: 45695/14“) je posebna vrednost, nije broj voza: nov tip **BROJ_AVIZE** (OP_926; bez njega OSTALO_VAZNO „aviza: 45695/14“). Vezivanje događaja maila bez sopstvenog posla po avizi: posao za koji je ista aviza već vezana (poslednjih 30 dana), samo kada je takav posao tačno jedan („aviza = 45695/14“).
- **Reč bez oznake** („Zug 49689“, „voz 45660“) sa 3–6 cifara je broj voza – tumačenje prihvaćeno.
- **E3 tačka 1 (Excel):** red lista se čita samo do poslednje ćelije sa vrednošću (prazne formatirane ćelije do kolone XFD se ne prave) – UID 1111 sa 12,5 min na nekoliko sekundi. Tačke 2–5 predloga (primerci istog lista bez punog OCR-a, API paralelno, OCR paralelno, ograničenje po mailu) – 3.2.6.
- **Ključ pošiljke postojećih poslova (G4):** ključ „sadrzaj:“ je otisak teksta rubrika kako ga pročita čitač na toj mašini – verzija ga ne menja (laptop 3.2.4 = 3.2.5), pa se ključ 1734 ne menja; 1735 dobija ključ „list:“ koji 3.2.5 računa za voz Lukavac02 (i dokumenti oba lista svoje ključeve). Isti fajl koji ponovo stigne prepoznaje se i po hešu priloga.
- **Lukavac02 u bazi:** dokumenti, spisak, događaji i istorija posla 1736 se prevezuju na 1735 (spisak part2 je podskup Kol65 1710 → zamenjen), a 1736 se briše posebnim skriptom.
- **`--proveri-folder --nastavi`:** redovi Provera ranije provere se ne brišu na početku (provera nastavka na postojeće poslove – test G4).

**Ostaje kako jeste (čeka odluku):** HER-SAD/SAD-HER shuttle, Bor 55/56, `_bez_posla`, prava na „Agent CIM“, folder pri prenosu u OP_Jobs.

### 17.15 v3.2.6 – CMR nije CIM, minimum za posao, phishing sa lažnim domenom (PROMPT_v3.2.6, 28.11., posle prvog dana rada 3.2.5)

**A. CMR (drumski tovarni list)** je posebna vrsta strane `cmr` (u bazi OSTALO). Znaci: „CMR“ u zaglavlju strane ili u izrazu CMR-a („Destinataire du CMR“, „CMR Beförderungsdokument“, „International consignment note“) – ne sama reč u tekstu (carinske deklaracije navode „N730 CMR“ kao prethodni dokument), „Lettre de voiture internationale“, „Internationaler Frachtbrief“, Konvencija o međunarodnom drumskom prevozu robe, „Frachtführer“ (CIM kaže „Beförderer“); uslov – nijedna oznaka CIM-a (CIM/CUV u zaglavlju strane, „Frachtbrief CIM / Lettre de voiture CIM / Wagenbrief“, šifra stanice UIC sa kontrolnom cifrom). Prepoznaje se pre svih pravila CIM-a (natpis „Recipient of Consignment Note“ u zaglavlju CMR-a nije natpis obrasca CIM – UID 1305), ne proverava se, ne ide na API i nikad ne otvara posao. Strane istog fajla od kojih su neke „nije KP pošiljka“, a jedna daje posao ispod minimuma → INTERNO „nesigurno: delovi istog dokumenta se ne slažu“, bez posla.

**B. Minimum za otvaranje posla:** bar jedno od – otpravna I uputna iz OP_Stanice; r62 (potpuna, pouzdana); broj kola ili spisak kola (spisak iz istog maila samo kada je u mailu jedan tovarni list); šifra stanice r12/r17. Inače INTERNO „premalo podataka za posao – ručna provera“, bez posla (1936, 2001). **Stanica iz približnog imena** (ocena ispod 0,95, bez šifre stanice) se ne prihvata – kandidati u INTERNO („Gornji Milanovac“ → Milatovac). **Vezivanje događaja:** posao maila ili posao iz niti koji je ispod minimuma ne odlučuje kada mail ima referencu ili broj voza drugog posla (HER-SAD86 → 1858); u vezi piše „(prednost nad … – posao ispod minimuma podataka)“.

**C. Phishing:** izuzetak „pošiljalac iz našeg domena“ važi samo kada je i Return-Path iz našeg domena, ili za poznatu sistemsku adresu (cpanel@, mailer-daemon@, postmaster@) bez Return-Path-a. Lažni pošiljalac iz našeg domena (From kprevoz.co.rs, Return-Path tuđi – UID 663, 851, 1269) je sam po sebi znak: uz još jedan znak je sumnjiv i kada pominje voz/kola, a sam – kada ne pominje saobraćaj; uvek upozorenje u logu. Provera ide pre „bez priloga“ i pre preskakanja automatskih poruka (no-reply@…); ne proveravaju se samo sopstvene poruke agenta.

**D. KOLA_ISKLJUCENA** samo iz rečenice sa brojem kola (UIC, ispravna kontrolna cifra) koja nije pitanje; „shunt out the train“ (ceo voz) nije isključenje kola; nema više broja kola „iz celog maila“ ni događaja bez vrednosti.

**E. Ista vest dva puta:** u istom mailu vremenski događaji (ETA, ETD, DOLAZAK, POLAZAK) istog tipa, mesta i dana su jedan događaj – ostaje onaj sa vremenom i najvećom pouzdanošću; događaj bez vremena se spaja sa istim tipom i mestom koji ima vreme. Kada je za taj tip u mailu samo jedno mesto i ono je bez vremena, događaj sa vremenom bez mesta dobija to mesto – samo kada dve rečenice dele oznaku sa cifrom (broj avize/voza, „44288/26“), tj. kada su ista vest (UID 1270: mađarska i engleska rečenica preko dva reda).

**F. `Azuriraj-Agenta.ps1 -Sql`:** 3 pokušaja na 10 s, login timeout 60 s (`sqlcmd -l 60`); ako ne prođe – „SQL nije pokrenut – pokreni ručno u SSMS: <putanja>“, a zadatak se ipak vraća u Enabled (izmene baze su samo kompatibilne).

**G5 (posao 1935):** broj kola iz r18 tovarnog lista (UIC broj uz masu u istoj stavci, „3780 7923 340-9 37.200kg“) ima prednost nad brojem iz opisa robe u r21 („10 empty P wagon“). Gornja granica tare praznih kola je 45 t po kolima (bilo 35 – cisterne za TNG imaju ~37 t; odluka Claude-a, korisnik može da vrati).

### 17.16 v3.2.7 – udvostručen posao (isti list pod drugim ključem), događaji na srpskom, Word domaći tovarni list (PROMPT_v3.2.7, 29.11.)

**A. Posao 1963 (GIPS, 27 → 54 kola).** Uzrok: isti GIPS.pdf je u UID 1356 pročitan sa nepouzdanom r62 (ključ „list:…“ umesto „r62:…“), a tara i bruto bez jedinice (580,26 kg umesto t) – provera kopije zato nije prepoznala isti list, nastao je drugi zapis lista (TL) u istoj grupi i zbir grupe je sabrao oba. Ispravke:
- „isti tovarni list, sadržaj rubrika nepromenjen“ (IstiList) beleži samo prijem – dokumenti se vezuju za posao ranijeg maila, posao se ne menja – jedini izuzetak (odluka korisnika 29.11., 264F): „X (u.m. Y)“ u naslovu ili tekstu maila, Y u OP_Stanice (≥ 0,95 ili sinonim) i nije otpravna → Stanica2 = Y (osim ručno uneto), INTERNO „Stanica2 iz naslova: u.m. Y“;
- kopija istog lista prepoznaje i mase pročitane u pogrešnoj jedinici (×1000), a zapis zadržava ranije mase;
- pre upisa izmena u postojeći posao: broj kola grupe tačno 2× stari uz spisak sa starim brojem → kola i mase grupe se ne upisuju; bruto ≠ neto + tara (više od 0,5 t i 0,5 %) → mase grupe se ne upisuju; u oba slučaja INTERNO „… – izmena nije upisana, ostaje ranija vrednost“.

**B. Događaji:** molba na srpskom/hrvatskom („molim (vas) za“, „zamolio bih“, „javite“, „možete li“, „da li znate“), mađarskom („kérem/kérjük … ETA“), nemačkom („bitte um“) i najava da će podatak stići („we'll send an update“) nije događaj; vreme ETA/ETD iz dela rečenice sa izrazom (zarez, „and“, „however“…); „expected / estimated / várható / predviđeno / očekivano“ je ETA/ETD, nikad DOLAZAK/POLAZAK; „ready for departure / spreman za polazak“ nije POLAZAK; naslov maila sam ne daje DOLAZAK ni POLAZAK; broj voza se ne uzima iz adrese, telefona ni e-pošte. Pokvaren text/plain (redovi slepljeni, ostale oznake „<div>“) – čita se HTML deo; linija pozdrava do 60 znakova („S pozdravom | Srdačan pozdrav | Best regards“) završava tekst pošiljaoca.

**C. Word domaći ŽS tovarni list („ТОВАРНИ ЛИСТ – ЗУТП унутрашњи превоз робе“, slika obrasca + tekstualni okviri):** nov šablon **ZS-DOMACI** (polja domaćeg lista mapirana na rubrike CIM-a: pošiljalac → r1, primalac → r4, otpravna → r16, šifra → r17, uputna → r10, šifra → r12, kola → r18, roba → r21, NHM → r24, masa → r25). Šablon važi samo za Word stranu (`samo_word`; natpisi su samo na slici i OCR ih ne čita – poravnanje identitet + linije okvira) i bira se samo kada ima bar dvostruko više saglasnih sidara od drugog pouzdanog šablona. Brojevi kola i u rasporedu „3784 781 3852-2“. Pravila provere su i dalje pravila CIM-a (domaći list dobija nalaze CIM-a – za odluku).

**D. Uputstvo za prevoz** (nova vrsta `uputstvo_za_prevoz`, u bazi OSTALO): „Transport instructions / Instructions de transport / Transportanweisung / Uputstvo (upute) za prevoz“ u imenu fajla ili zaglavlju, a na strani nema r62 ni brojeva kola – i kada je na obrascu CIM/CUV (UID 1060: K-504 sa rutom u r16). Ne proverava se i ne otvara posao.

**E.** Dužina iz drugog dokumenta: razlika ispod 1 % ne menja upisanu vrednost, veća – spisak + INTERNO. INTERNO „Ažuriran posao“ se ne šalje kada je upis „istih N“ bez izmena (osim kada je izmena odbijena zaštitom iz A). Broj kola iz opisa robe: oznaka serije iza koje je „)“ ili „.“ nije serija kola (1854: OCR „# j 2 Lag)“ → „2 kola“).

### 17.17 v3.3.0 – dosije po sadržaju, CIT 7 posle lista i čekajući, parovi poslova, poljski spisak, K501 (PROMPT_v3.3.0, 30.11., prvi dan na pravom saobraćaju)

- **Naslov maila sam nikad ne spaja dokumente.** Opšti naslovi (najava voza, status najave, dokumentacija, instrukcije, slike, prazan, samo RE:/FW:, „voy …“) se ne koriste; ostali naslovi su samo kandidat (uz isti pošiljalac lista istog dana). Znaci iz sadržaja: ključ lista / r62, kola (≥ 3), ID najave, broj voza (ime fajla, r8, r15, naslov), r8 sa cifrom. Raniji dan – samo ključ, kola ili ID najave. Drugi broj voza je suprotan znak.
- **Ista / overena verzija lista** samo uz isti r62; bez čitljive r62 – iste otpravna, uputna, pošiljalac i primalac i bar jedno od: broj kola, ista kola, datum r29.
- **Invarijanta A4:** nova verzija lista (NOVA_VERZIJA_CIM) ne menja Otpravnu/Uputnu/Stanicu1/Stanicu2 grupe koja postoji – to sme samo CIT 7 ili ručni unos. Veza mimo ključa (dosije, verzija, znaci) koja nosi druge stanice: list se ne upisuje u taj posao, nego kao nov posao, uz INTERNO „drugi tovarni list?“ (odluka: nov posao umesto „nema upisa“ – Gdynia → Surčin je pravi nov posao).
- **CIT 7:** veza po r62 (i bez broja otpravljanja na jednoj strani), pošiljaocu i primaocu, broju voza iz imena fajla, kolima; nikad samo po stanici ili dosijeu. Nepovezan CIT 7 čeka u stanje\cit7_cekaju.json (30 dana) i primenjuje se kad stigne list sa jakim znakom (r62, kola, ili pošiljalac/primalac + voz).
- **Par poslova (dolazak + odlazak):** ista Stanica2 (i duplikat) i bar jedan znak (kola ≥ 80 %, primalac dolaska = pošiljalac odlaska, ponuda, ID, oznaka voza); kola < 20 % ili 20–80 % – ne spaja se; samo stanica → predlog para. Datum dokumenata nije uslov (granica 9). Posao sa najavom ili ručnim izmenama ostaje; oba – ne spaja se. Provera posle upisa svakog maila i jednom dnevno.
- **K501:** svoja pravila; K27 bez platioca je greška uvek; „KP UIC 3212“ je prevoznik, ne platilac; K501 i ZS-DOMACI se ne proveravaju po pravilima CIM-a.
- **Događaji:** ETA/ETD samo sa satom; zona samo izričita, inače CET.

### 17.18 v3.3.1 – ručna uputna i spajanje, suva provera SQL skripti, overeni sken i kopija, pošiljalac/primalac na formi (PROMPT_v3.3.1, 30.11.)

- **Ručna uputna i par (odluka korisnika 30.11., posao 2296):** ručna UputnaID = Stanica2ID znači da je korisnik ispravio samo odredište dolaska – spajanje sa odlaskom sme da postavi uputnu odlaska (Stanica2 ostaje ručna, INTERNO, istorija PAR_GRUPA). Ručna uputna ≠ Stanica2 se ne dira (INTERNO predlog). Isto za ručnu otpravnu = Stanica2 (posao samo sa odlaskom). Poreklo zamenjene kolone više nije „ručno“.
- **SQL skripte se ne predaju neprobane:** suva provera bez baze (stanje „pre“ iz rezervne kopije ili SELECT-a) mora da prođe sve uslove; neprepoznat uslov je greška. Pravilo spajanja u SQL-u mora biti isto kao `UpisUBazu.PlanSpajanja` (test).
- **Overeni sken / kopija bez r62 i stanica:** samo uz bar dva znaka (kola ≥ 80 %, r25 ±1 %, MRN, pošiljalac + primalac); jedan najbolji kandidat, inače INTERNO. Sama kola nisu dovoljna.
- **Forma tmpJobs:** pošiljalac i primalac grupe se prikazuju i ručno menjaju kao Platilac; ne ulaze u filter „Samo sa praznim partnerom ili stanicom“ (stari poslovi ih nemaju).

### 17.19 v3.3.2 – teretnica, više listova u PDF-u, K-200/KOL-65, tranzit, brzina (PROMPT_v3.3.2, 30.11. uveče – 1.12.)

- **Teretnica (odluka korisnika 30.11.):** RB se dodeljuje 1…N, kola tačno redom glavnog spiska (redom kojim su zakačena). Glavni spisak: pokriva kola (≥ 90 % ispravnih brojeva), pa prioritet izvora: tekst/Excel i teretnica prevoznika → K-200/KOL-65 PDF → OCR → API → fotografija.
- **Stavke:** otpravna = početak dela puta KP za grupu, uputna = uputna tovarnog lista; teretnica stanica od/do = deo puta (dolazak S1→S2, odlazak S2→S3, tranzit S1→S3).
- **Tranzit suprotnog smera (odluka korisnika 30.11.):** dva TRANZIT posla, bez spajanja i bez dosijea po kolima.
- **Platilac:** KP 3212 u r7 nije platilac; nalogodavac samo kada je jednoznačan u Partnerji, inače prazno + INTERNO.
- **Pečat na skenu (E3):** nije menjano u 3.3.2 – raster je crno-beli, plavi okrugli otisak ostaje ispod praga mastila; potrebno je čitanje boje strane (3.3.3).

### 17.20 v3.3.3 – lošiji spisak ne prepisuje bolji, CIT 23 sa skena, stanice i platilac KP, pečat po boji (PROMPT_v3.3.3, 1.12.)

- **Zamena teretnice:** nova verzija spiska zamenjuje postojeću samo kada je bar jednako dobra (prioritet izvora, broj kola, slaganje sa r25); inače samo popunjava prazna polja i ispravlja broj kola po kontrolnoj cifri na istom mestu. Prioritet postojeće teretnice: zapis u istoriji („prioritet spiska N“), pa ime izvornog dokumenta; nepoznat PDF = 3 (kao OCR).
- **Platilac (odluka korisnika 1.12.):** KP kao platilac za deonicu kroz Srbiju je greška dokumenta – PlatilacID NULL, ručni izbor na formi; nalogodavac se više ne upisuje automatski (menja 17.19 „nalogodavac samo kada je jednoznačan“).
- **Referenca:** deo za KP iz r7 („KP 42/26“) kada r8 nema referencu (potvrdio korisnik za 2546).
- **Stanice:** agent ne dodaje stanice u OP_Stanice (rizik: isti naziv u dve zemlje, pogrešna šifra iz OCR-a); kada stanica nije nađena – INTERNO sa kandidatima. Isti naziv u šifarniku: za otpravnu/uputnu prednost ima stanica koja nije „na granici“.
- **Pečat:** plavi/ljubičasti otisak u r58a ili tekst pečata koji je pročitao API = pečat; kucana šifra prevozioca („3212 KP“) nije pečat.
- **r62 (Italija):** kontrolna cifra stanice 83 nije Luhn (83 06774 → Luhn 4, dokument 9) – agent ne presuđuje; API r62 se za te zemlje prihvata samo uz poklapanje sa OCR-om (17.0c).
- **Lukavac02:** „nije KP“ samo kada nijedan drugi list ni primerak istog fajla nije KP pošiljka (sken).
- **KP7-NIJE-PLATILAC i na CUV-u** (primer korisnika Vt 0033 je CUV); KP7-PLATILAC, KP7-NEJASNO i KP3 ostaju samo za CIM.
- **Brzina (G2):** prepoznavanje primerka pre punog OCR-a po velikim brojevima brzog čitanja (110 dpi) nije dalo nijedan pogodak na Vp 0040 (brzo čitanje ne čita mase i r62 dovoljno tačno), a dodalo je ~5 min – nije uključeno. Sledeći korak bi bio poređenje rasporeda mastila (otisak strane), uz merenje na više PDF-ova.

### 17.21 v3.3.4 – registar grešaka, spajanje parova, tabele kola, API prvo na skenu, RID, samo CIT 23 (PROMPT_v3.3.4, 1.12.)

- **ID najave (odluka korisnika 1.12.):** „ID nnn“ u naslovu je ID najave u KP sistemu – isti ID je jak znak para, različit je neutralan (dolazak i odlazak imaju svaki svoju najavu).
- **Ista pravila u oba prolaza:** spajanje za vreme upisa i provera parova posle upisa / noćna provera koriste istu funkciju (`OceniPar`) – drugi prolaz ne sme da spoji ono što je prvi odbio zbog sukoba.
- **Redosled u vremenu (odluka korisnika 1.12. u 12:50):** dolazak istih kola posle odlaska je početak sledećeg obrta (nov posao). Dolazak „NNNE“ za koji već postoji odlazak „NNNF“ je povratak praznih (šatl): partner i prepiska nisu dovoljni, potreban je jak znak (ista kola, r15, ID najave, ista oznaka).
- **r15 „Vlak br. X / N vagona“:** jak znak para kada je X voz dolaska ili N = broj kola dolaska. Različit broj vagona ili voza NIJE sukob (natovaren voz se sastavlja od više praznih – zlatni skup 141F „vlak 202 / 30 vagona“ uz ex130 od 28 kola).
- **288F ↔ 1853:** u pravoj bazi 1853 ima 30 kola, pa „30 vagona“ iz r15 daje jak znak. U izolovanom skupu (bez broja kola dolaska) 288F ostaje sam – bolje nespajanje nego pogrešno spajanje.
- **Granica bruta po osovinama:** 2 osovine 50 t, 3 → 70 t, 4 → 90 t, 6 → 135 t, 8 i više 180 t, nepoznat broj osovina 135 t po kolima. Ranija provera „1726: 14 kola i bruto 25 kola“ (141 t po kolima) i dalje zaustavlja upis.
- **API prvo na skenu:** svaka skenirana strana tovarnog lista ide na API (keš odgovora i dnevni limit ostaju; spisak traženih rubrika nije menjan da keš ostane važeći – r12/r17/r50/r99 i dalje iz OCR-a i rezervnih izvora). Kod neslaganja važi API uz citat i proveru. Izuzetak: r62 zemalja bez provere kontrolne cifre (Italija) samo uz poklapanje sa OCR-om (17.0c).
- **GREŠKA pošiljaocu sa skena:** samo za rubriku pročitanu preko API-ja ili pouzdano (≥ 0,90); inače INTERNO i ručna provera (lažne KP7-PLATILAC kod 1772 i 1784). KP7-NIJE-PLATILAC ostaje GREŠKA i uz r7 ≥ 0,80 (3.3.3 D1).
- **Spisak bez kontrolne cifre:** kontrolna cifra UIC se izračunava (zapisano u opisu spiska); kada drugi izvor istog maila nosi pune brojeve (evidencija plombi), oni ih potvrđuju.
- **Lažna kola na skenu:** broj koji se od dominantne serije (≥ 80 % kola istih prve 4 cifre) razlikuje i u prve dve cifre i u šifri zemlje nije broj kola te pošiljke (UID 1764 „10337300000-1“). Spisak različitih vlasnika (HER-SAD) nema dominantnu seriju – ništa se ne izbacuje.
- **Spiskovi različitih r62 se ne sabiraju** ni u istom mailu (zlatni skup 947: Cit23 gg054 i GG056).
- **Otpravna = uputna:** pogrešno pročitan list (r16 sa mesta r10); otpravna iz šifre stanice r62 (i nepouzdane – vodi na tačno jednu stanicu) ili iz mesta r29.
- **Uputna iz r4:** kada r10/r12 ne daju stanicu – grad primaoca iz r4 ako je to stanica van Srbije (tačan naziv ≥ 0,95, nije granična); INTERNO.
- **Pečat van okvira – NE (odluka u 3.3.4):** rezervna provera otiska u donjoj desnoj četvrtini lista je uklonjena – tamo su žig stanice prijema (r61) i carinski žig (Lukavac02 bi dobio lažnu overu), a bled sivoplavi pečat KP iz UID 1784 (dole levo, r58a) ni tako nije prepoznat. Bez prepoznatog pečata nalazi R16/R25/R29/R62/X26 ostaju upozorenja – bezbedna strana (nema lažne GREŠKE).
- **Spiskovi sa različitom oznakom KP u imenu fajla** („Cit23 gg054.pdf“ i „GG056_empty.xls“ u istom mailu, zlatni skup 947) su različiti vozovi – ne sabiraju se ni kada r62 spiska nije pročitan.
- **Dva skena istog lista u istom mailu** (1703: „CIM JSW…pdf“ i „EXA COMPLETA…pdf“) sa istim masama natovarenih kola (neto > 0 i bruto, ± 0,1 %) i istim brojem kola su jedan list i kada su brojevi kola pročitani OCR-om različito (prazna kola – iste tare nisu dovoljne: šatl).
- **Sledeći obrt istih kola:** list sa drugim brojem voza u istom smeru (288F posle 279F, ista 25 kola) nikad nije nova verzija posla – broj voza posla se uzima i iz r8 zapisa TL, ne samo iz kolone Referenca.
- **Referenca sa skena < 0,90:** čist broj voza sa natpisom („Train no: 141F“, ≥ 0,80) ostaje referenca (zlatni skup 1633+1643); ostali OCR tekst r8 sa skena važi samo uz API ili ≥ 0,90.
- **RID:** RIDBroj grupe = „UN nnnn kl. k Kemler kk PG nn“ (≤ 50 znakova, kućica RID na najavi); OMBroj ostaje „Kemler/UN“. r23 označen bez UN broja → INTERNO. Broj odobrenja vanredne pošiljke ide u napomenu.
- **BrojPonude:** oznaka ponude KP sa slovima („RC 10/2026“) se upisuje kako piše, bez provere u dbo.Ponudba (tamo su samo celi brojevi).
- **Samo CIT 23 (odluka korisnika 1.12.):** grupa 2 posla kojim su kola ušla; uputna posla (koja je bila uputna dolaska = Stanica2) postaje uputna spiska – kao 3.3.1 A pri spajanju. Kola koja ne počinju sa 31 – isto vezivanje uz INTERNO „nedostaje CIM/CUV“.
- **Provera na laptopu – Izvor 'Alat':** CimRadionica je ukinuta u 3.1 (u bazi nema redova 'Alat'), CHECK dozvoljava vrednost – druga provera istovremeno sa ponovnom obradom arhive bez izmene šeme.
- **Ograničenje 20 min (odluka korisnika 1.12.):** proverava se pre svake strane i pre svakog poziva API-ja; nepotpun prilog se ne pamti u kešu (sledeće čitanje je potpuno).
- **API na skenu – granica (posle ponovne obrade arhive):** API ne zamenjuje OCR kada je njegova vrednost OCR tekst DRUGE rubrike iste strane (API je pročitao pogrešno polje – arhiva UID 94 r7 = r9, UID 285 r4 = r7), kada je r7 iz API-ja samo spisak priloga, ni kada je r8 iz API-ja dugačak tekst ili adresa, a OCR r8 kratka oznaka („EMU train 03“). Bez ovoga su nastale lažne GREŠKE KP7-PLATILAC i izgubljene reference.
- **GREŠKA sa skena (E3) važi za svaku OCR stranu**, i ispod praga skena (UID 657: r9 „19 H“ → lažne X9/X20).
- **Referenca r8 sa skena bez API-ja:** odbija se ispod 0,70 (osim čistog broja voza „264F“ ≥ 0,50 i „Train no: 141F“ ≥ 0,80) i kada počinje malom jednoslovnom rečju („j ex VIT/…“); prag 0,90 je bio prestrog (141F, 264F).
- **Lažna kola van serije** se izbacuju samo sa spiska pročitanog OCR-om/API-jem; Excel i tekst PDF-a se ne filtriraju (mešoviti vozovi – arhiva UID 197, 535, 919, 002).
- **Delimičan spisak** (manje od 60 % kola najpotpunijeg spiska iste grupe) ne određuje redosled teretnice ni kada je izvor višeg prioriteta (arhiva UID 316: T1 sa 3 kola uz spisak 12 kola).
- **Granični prelaz iz prevoznog puta:** za ulaz prvi, za izlaz poslednji prelaz u Srbiji redom puta; crtica bez razmaka deli delove puta („Gevelja-Tabanovce/Presevo-Subotica/Kelebia“ – arhiva UID 692/732).
- **Otpravna = uputna** se ne briše bez zamene (r62, r29) i ne primenjuje se na K501 (arhiva UID 53, Beograd ranž. → Beograd ranž.).
- **X21 (RID po kolima):** NHM praznih kola (9921/9922) nije roba; „različita opasna roba“ traži bar jedan UN broj u r21.
- **Isti list u istom mailu – sirove mase r25:** isti brojevi iz r25 (bar dva, ≥ 1000 kg) i isti broj kola = isti list i kada mase nisu upisane (1703); prazna referenca/broj ponude glavnog lista voza popunjavaju se iz drugog lista istog voza (1375: 279F).
- **Oznaka KP u imenu fajla** („gg55“ = „GG055“) – spiskovi sa različitim oznakama se ne sabiraju, osim kada posao ima tovarne listove sa obe oznake (1631 GG055 + GG057).
- **r15 drugog praznog voza nije sukob para** (1624+1628: 166F uz 144E); 288F ↔ 279E razdvaja pravilo povratka praznih (B3), kada posao 279F ima referencu.
- **Prazna kola „ex NNN“** (CUV „for train no. ex256“) imaju ključ para VOZ#NNNF (registar R-E299).
- **Testovi grešaka koje rešava API:** čitač sa API-jem samo iz keša odgovora (`ApiSamoKes`, interno polje – ne čita se iz config-a, bez ključa i bez slanja); bez zapisa u kešu test je „Inconclusive“, ne pada.

### 17.22 v3.3.5 – rad po praksi prijema i otpreme, greške iz rada 2.12. (PROMPT_v3.3.5, 2.12.)

- **Odluke korisnika 2.12. (deo B prompta) važe ispred ranijih pravila** koja im protivreče: primerci se čitaju jednom (B1), CIT 23 je merodavan za mase i kada je razlika prema r25 ≤ 1 % (B2, J2), prioritetne rubrike preko API-ja (B4), granice iz r13/r57 (B5), R62 uvek GREŠKA (B7), KP u r7, r13 i r57 (B8 – menja odluku 2.7), Bor 55 = Bor teretna 56 (B10), šatl – jedan posao po obrtu (B11), r15 – broj voza presuđuje (B12), najave se zanemaruju (B13).
- **Pravilo pečata za B8 (J6, konzervativno):** nova i pooštrena pravila (KP7 „r7 bez KP“, KP3 i KP57 kada je KP samo u drugoj rubrici) – radna verzija bez pečata = upozorenje. Postojeće GREŠKE (prazne r1, r16, r10/r12, prazna r57, KP kao platilac) ostaju GREŠKE kao i do sada – nisu ublažene.
- **R62 (B7):** GREŠKA za praznu ili nepotpunu r62 i za list drugog izdavaoca (`severity_spoljni` ukinut); oblik broja bez crtice ostaje upozorenje sa predlogom; nesiguran sken – INTERNO. Pogrešna kontrolna cifra broja otpravljanja se posebno ne računa (nema propisanog algoritma za sve uprave) – kontrolna cifra stanice (Luhn) i dalje šalje r62 na API.
- **r12 na API-ju (J1):** spisak traženih rubrika API-ja nije proširen (r12) – keš API odgovora bi postao nevažeći za ceo arhiv; r12 i dalje iz OCR-a i rezervnih izvora (šifra stanice). r25 se čita preko API-ja kao i do sada.
- **Prag API-ja za prioritetne rubrike: 0,70** (r7 „… ist EurologSystem doo Beograd“ 0,75 i r58a „Kombinovani prevoz … UIC CODE KP 3212“ 0,70 bili su odbijeni). Zaštita od pogrešnog polja (tekst druge rubrike, r7 spisak priloga, r8 adresa) ostaje; r13/r57/r58a nisu „tuđa rubrika“ jedna drugoj.
- **Primerci pre API-ja (B1):** strana se proglašava primerkom pre API-ja samo uz jak znak (isti broj otpravljanja i iste mase r25, ili ista r8 i iste mase r25, ili isti sadržaj sa istim masama); u sumnji ide na API kao i do sada. Prenose se samo rubrike koje su na prvom primerku nesigurne (< 0,80), a na primerku ≥ 0,80 i bolje.
- **Šatl (B11, C1):** natovaren spisak bez tovarnog lista ide uz posao samo istog obrta – posao ima list istih kola (≥ 80 %) iz poslednja 3 dana, ili je otvoren dolaskom praznih istih kola, a grupa 2 još nema kola. List istog broja voza čija grupa ima listove udaljene više od 4 dana je drugi obrt – nov posao. „Pun voz bez praznog dolaska u bazi = novi posao“ (beleška korisnika).
- **Tara po kolima (B6):** opseg smislenosti 8–45 t (prompt: ≈ 10–40 t, uz toleranciju za laka dvoosovinska i teška šestoosovinska kola); van opsega – ne upisuje se, INTERNO.
- **Tara kontejnerskih kola (J4, R-L230):** ostaje otvoreno – tabela „WAGON DARA“ (Cinkoturk) se ne čita pouzdano; tara grupe je ispravna (r25), tara stavki ostaje sa CIT 23 (kola + kontejneri) uz postojeće INTERNO. Nije dodata nova logika (zamrzavanje koda).
- **INTERNO u Live (B14, J7):** `KopijaNa = priprema@kprevoz.co.rs` samo u App.config repoa; config na serveru se pri postavljanju ne menja (Azuriraj-Agenta.ps1 ne kopira *.config) – upisuje se pri prelasku na Live, posle potvrde adrese.
- **Upis u bazu (A2):** nalog servera (svc) ne vidi definicije CHECK ograničenja – agent više ne zaključuje „sve je dozvoljeno“; poznate liste OP_926 / OP_925 su u kodu. Privremena greška upisa: 3 pokušaja, pa sledeći prolaz bez ponovnog slanja izveštaja.
- **2296 (H4):** SQL razdvajanja je samo pripremljen (`Razdvajanje_2296_3.3.5.sql`, @Potvrdi = 0) – čeka potvrdu korisnika; vraća ručnu uputnu = Stanica2 (Prigrevica).

### 17.23 v3.3.6 – pad procesa i memorija, dupli poslovi, broj kola, platilac, RID, izmene posle najave, napomena korisnika (PROMPT_v3.3.6, noć 6.–7.12.)

- **Pad procesa (A):** uzrok 1973 je AccessViolation nativnog Tesseract-a (ne memorija). Pad OCR-a jedne slike nikad ne obara proces – postaje greška te strane. Posle pada procesa sledeći pokušaj preskače prilog koji se čitao (bezbedni režim, stanje poruke). Stanje 1973 na serveru Claude ne dira – postupak za korisnika je u izveštaju.
- **Memorija (A2):** x86 ostaje (LargeAddressAware, 4 GB); prelazak na x64 je za 3.3.7 (traži proveru svih nativnih biblioteka – Tesseract, PDFium, Syncfusion). OOM prekida samo prilog (ručna provera).
- **Nesiguran dokaz nije GREŠKA pošiljaocu (E1, predlog korisnika 3.12.):** R21/R24 kada r18/r21 upućuje na spisak koji nije pouzdano pročitan (nema spiska iz Excela/Worda; spisak iz PDF-a ili OCR-a bez NHM se smatra nepročitanom kolonom robe – Excel spisak bez NHM ostaje GREŠKA R24), i KP7-PLATILAC sa r7 skena < 90 % bez API potvrde – samo INTERNO. Prazna r7 tekst-PDF-a PKP (1805) je greška čitača obrasca – ostaje „Otvoreno“ (3.3.7).
- **CIT 23 merodavan samo kada je zatvoren (E4):** dopuna odluke B2 – nepotpun spisak ne daje neto/bruto kada r25 ima neto (bez sukoba same r25); r25 u sukobu sama sa sobom – ostaje pravilo „upisano ono što je na spisku“ + INTERNO.
- **Zahtev za OM broj (E2, Q3):** nikad nije osnova (stara verzija) za pravi spisak i nikad izvor masa; popunjava samo prazne RIDBroj/OMBroj grupe i prazna polja stavki.
- **Kola druge serije (K1):** broj sa ispravnom kontrolnom cifrom se ne odbacuje kada je na spisku iz pouzdanog izvora (Excel, tekst PDF-a) istog maila ili kada spisak sa njim ima broj kola tovarnog lista; filter „van serije“ ostaje samo za OCR/API spisak bez potvrde.
- **Predlog para (K7b):** par samo po istoj Stanica2, bez ijednog znaka, nije predlog (ne broji se, nema INTERNO) – menja „samo ista stanica → INTERNO predlog para“ iz 3.3.0 (podesivo: `UpisUBazu.PrikaziPredlogeBezZnaka`).
- **Događaji:** budući dolazak / „after arrival“ nikad nije DOLAZAK; DOLAZAK sa mestom bez vremena = vreme maila (oznaka „(vreme maila)“, pouzdanost ≤ 70); mesto van naše mreže se upisuje kao tekst (Carpinis), događaj bez mesta se i dalje ne upisuje.
- **Otvorena pitanja J – rešeno konzervativno (do odluke korisnika):** J1 – bez promene (R62 GREŠKA po B7); J2 – KP7-INFO ostaje na listu koji izdaje KP; J3 – tip događaja se ne menja, samo vreme maila (D3); J4 – između 3 i 4 dana ne spajati, INTERNO (E7); J6 – teretnica bez posla kao sada (uz K6.1); J7 – upisuje se platilac iz r7 + INTERNO (K9.4); J8 – Vreoci 3480 + 3484 se ne spajaju; J11 – ručna napomena se ne prenosi u najavu (mesto bi bilo polje napomene na frmNajava); J9/J10 – za N (posao iz najave), koji je prebačen u 3.3.7.
- **Napomena korisnika (O):** `NapomenaKorisnika1/2` piše samo korisnik (forma); agent ih ne piše ni pri ponovnoj obradi, a pri spajanju para ih prenosi (obe → spojen tekst sa oznakom izvora + INTERNO).
- **Posle najave (M):** posao sa NajavaID se i dalje ažurira po istim pravilima (ručna polja se ne diraju); oznaka po grupi `IzmenjenoPosleNajave1/2` (zajednička polja – sve grupe sa najavom), briše je samo korisnik dugmetom „Najava usklađena“. dbo.Najava se nikad ne menja.
### 17.24 v3.3.7 – pravilo para 1.1.1, pripojen posao, mase 0,5 %, RID bez OM, ETA po pravcu, jedan CUV u dva šablona (PROMPT_v3.3.7, noć 8.–9.12.)

- **Pravilo para (1.1.1, korisnik 8.12.):** važi ispred svih ranijih pravila para – ista Stanica2 + ≥ 80 % istih kola + prvi sledeći = jedan posao; oznaka, referenca, ID najave i r15 su samo potvrda (B12 iz 2.12. ukinut). Dva posla samo uz evidenciju izlaska istih kola. Više kandidata na bilo kojoj strani – samo predlog + INTERNO.
- **Tranzit (1.1.1):** „svaki tranzitni prevoz je jedan job“ – isti prolaz istih kola u suprotnom smeru je jedan posao (menja odluku 30.11. „tranzitni parovi ostaju dva posla“). U 3.3.7 agent tranzitni par samo predlaže (INTERNO); postojeći parovi su spojeni SQL-om (F14); automatsko spajanje tranzita – 3.3.8 (odluka Claude-a: prenos grupe 1 u grupu 2 drugog posla traži više provere nego što je noć dozvoljavala).
- **Pripojen posao (A3):** ne briše se – stanje PRIPOJEN i `PripojenPoslu`.
- **Mase (1.1.2):** prag razlike CIT 23 / r25 je 0,5 % (ranije 1 %), INTERNO sa obe vrednosti; upisuje se CIT 23.
- **RID (1.1.6):** OMBroj unosi samo korisnik; RIDBroj „Kemler/UN“.
- **R62 (1.1.3):** država mora odgovarati šifri preduzeća (RICS).
- **Granica prema Crnoj Gori (7.12.):** Vrbnica gr. (802), ne 277 Prijepolje teretna (3.3.6 K2/Q2 povučeno).
- **Isti list u dva šablona (K14):** isti CUV pročitan po dva šablona u istom PDF-u je jedan list; merodavno čitanje je ono sa više sidara šablona.


### 17.25 v3.3.7.1 – noćna provera spaja samo ono što bi spojio upis (PROMPT_v3.3.8 A, 9.12.)

- Jedna odluka para (OceniPar + datum grupe + evidencija izlaska) za upis pri obradi, proveru posle upisa i noćnu proveru. Datum grupe: datum dokumenta, inače datum prijema (teretnica, list posla, mail). Bez datuma nema spajanja (predlog).
- Evidencija izlaska: list, teretnica ili posao sa ≥ 80 % istih kola, datum strogo između dolaska i odlaska. Posao bez zajedničkih kola nije evidencija.
- Noćna provera dodatno ne spaja šatl sa istim kolima u drugom obrtu i zaštićene poslove (najava, ručne izmene, ručna provera, sumnjiva teretnica) – predlog + INTERNO.
- Q1: neto = masa robe TJ ostaje i kada stigne spisak bez mase robe.

### 17.26 v3.3.8 – početna teretnica iz r18/r21, partner po najbližem nazivu, instrukcija za CIM (PROMPT_v3.3.8, noć 9.–10.12.)

- Početna teretnica iz r18/r21 (prioritet 7) postoji dok ne stigne spisak; CIT 23 je uvek zamenjuje, razlike idu u INTERNO. Upisuje se samo kada je pročitan tačan broj kola grupe.
- Partner po najbližem nazivu: donja granica 0,70 uz uslov iste strukture naziva (isti broj značajnih reči, svaka reč bliska); 0,70–0,85 se upisuje uz INTERNO; dva bliska kandidata – prazno (pogrešan partner je gori od praznog). SQL ispravka F5 samo ≥ 0,80 u prazna polja.
- Instrukcija za CIM je nalog KP-u, ne tovarni list: bez izveštaja pošiljaocu i bez posla (posao iz instrukcije/najave – N, 3.3.9).
- Spisak koji je drugi deo voza postojećeg posla dopunjuje njegovu teretnicu (zbir ≤ broj kola grupe); bez toga ostaje teretnica bez posla + INTERNO.
- r25 drugog reda veličine ne odbacuje usklađen CIT 23 (CIT 23 merodavan, 2.12.).
- Prekinuta obrada maila se javlja odmah (INTERNO), mail se ponavlja.
- Instrukcija za CIM po imenu fajla važi samo kada strana nije obrazac tovarnog lista (R-L364: „CUV_Instrukcie_…pdf“ je popunjen CUV).
- Ključ posla „ref:<r8>|otpravna|uputna“ (r62 nije sigurno pročitana) nije ključ istog lista: referenca je često broj ugovora/ponude zajednički za sve vozove relacije (KP 42/26 za ALRO vozove 06 i 07). Veza po njemu prolazi provere drugih stanica i drugog obrta kao ostale slabe veze (R-L363, UID 2863 → 2546); referenca koja je broj voza (284F) ostaje jaka veza (3.3.6 K8).


### 17.27 v3.3.9 – posao iz najave, jedna teretnica grupe, isti voz / isti list, instrukcija za utovar (PROMPT_v3.3.9, noć 10.–11.12.)

- **Najava otvara posao (A, N1–N5):** najava (prilog, Excel obrazac HŽ, tekst maila bez priloga, instrukcija za utovar) otvara posao NAJAVLJENO sa napomenom „iz najave – mail“; polja najave imaju pouzdanost 50 – dokument ih uvek prepisuje. Izmena najave menja posao iz najave; posao iz dokumenta dobija samo prazna polja. Otkaz → OTKAZANO (posao se ne briše). Prvi dokument istog voza (ista Stanica2, druga strana, broj voza, ±3 dana) dopunjuje posao NAJAVLJENO; više kandidata → INTERNO, bez izbora. Nedeljni plan se ne razlaže na vozove (3.3.10). Stare najave se ne obrađuju unazad (F5).
- **Isti voz u mailu (#139, #141):** različita Stanica2 nikad; prazan i pun list različite druge strane relacije nikad; isti broj voza (i sa spiska istih kola) – uvek, i za dva CUV-a različitog ključa. Jaka veza na postojeći posao je samo pun r62.
- **Isti list (#140, V1):** bez pouzdane r62 – kopija bez kola (obrazac, roba, broj kola, stranke) ili isti natovaren list po sve tri mase (± 0,05 %); reference se tada ne porede (r8 sa skena).
- **Jedna teretnica grupe (#136):** drugi spisak istog voza i grupe (druga kola, zbir ≤ broj kola grupe) dopunjuje aktivnu teretnicu – i kada je spisak stigao ranijim mailom; stari spisak ostaje kao zamenjena teretnica. Uputna po stavci.
- **Grupa spiska (B2):** po znacima; bez znaka teretnica bez grupe + INTERNO (nikad grupa 1 po podrazumevanju).
- **Poruke o nespojenom paru (B4)** nisu razlog za mail „Ažuriran posao“.
- **Teretnica:** r62 lista po kolima → Dokument stavke; RID lista na kola tog lista, RID grupe na sva kola samo uz jedan NHM.
- **Tara u tonama (V14):** KP CIT 23 sa kolonom tare i jednom vrednošću 8–45 po kolima je tara u tonama.
- **R1 (V16):** r1 bez ikakve države ostaje GREŠKA (J12); država rečima / skraćenicom je upozorenje – 10 slučajeva od 10.12. su bez države.
- **SQL ispravke 3.3.9 (COMMIT):** F6 (voz 291: 3488 → 4543, CUV 17670-1 → 4051), F7 (3697 28 kola, 4542 pripojen), F8 (GG058+059: 4541 pripojen 4540, jedna teretnica 30 stavki), F10 (4549 tara 675,700), F13 (4547 NAJAVLJENO).

### 17.28 v3.3.10 – tranzit po 1.1.1 u upisu i noćnoj proveri, strana stanica nije ETA posla, priloženi mail, probni podaci (PROMPT_v3.3.10, noć 11.–12.12.)

- **Tranzit (C1, #16):** povratak istih kola u suprotnom smeru se automatski pripaja prvom prolazu kao grupa 2 – samo uzajamno jedini kandidat, prvi prolaz pre povratka (ne istog dana), bez evidencije izlaska i bez zaštite (NajavaID, ručne izmene) na obe strane; zaštita važi u oba prolaza. Stari primeri (2450+2451, 2025) spajaju se po istom pravilu.
- **Strana stanica (E1, #145):** polje ETA posla menja samo događaj na prepoznatoj srpskoj stanici sa pouzdanošću ≥ 60; ostalo samo u istoriji.
- **Predložena predaja (E5):** ETA „traži potvrdu“ (pouzdanost 50) ostaje događaj, ne menja posao.
- **Priloženi mail (E2, #146):** čita se kao mail; vremenski događaji iz njega su niže pouzdanosti (≤ 55).
- **Najava ↔ dokument (S3, #149):** posao iz dokumenta bez kola je kandidat najave od 3 dana pre maila najave do 3 dana posle predaje.
- **Probni podaci (S4, #150):** brisanje samo Izvor Alat / Provera, tačan naziv.
- **KP7-INFO (C4):** samo INTERNO. **K501 (V12):** uvek KP pošiljka.
- **Nedeljni plan (A5), A8, D7 (pravac1/pravac2), V4, V8–V11:** nisu urađeni u 3.3.10 – IZVESTAJ_v3.3.10.
- **SQL ispravke 3.3.10 (COMMIT):** F14 (4515 stanice posla 1931), F15 (4931 → PRIPOJEN 4836), F17 (ETA1 3473 → 10.12. 15:00). F16 – bez izmene (spisak u izveštaju), F18 – nema probnih redova.


### 17.29 v3.3.11 – razmak tranzita, prazna kola, zbir listova istog voza, pragovi sigurnosti (PROMPT_v3.3.11, subota 12.12.)

- **Razmak tranzita (K1, #154 – odluka korisnika 12.12. u 11:12):** „nema granice za tranzit ali za sada neka ostane razmak od 60 dana“ – tranzit sa razmakom > 60 dana se ne spaja automatski (predlog + INTERNO); granica u exe.config (`MaxRazmakTranzitaDana`). Hronologija po prijemu, pri istom mailu po datumu dokumenta. Za par dolazak/odlazak razmak ostaje samo napomena.
- **Prazna kola (X1, #151, izvedeno iz odluke 3.12. 20:24):** prazna samo uz NHM 9921/9922 (ili CUV / „prazna“ u r21 bez robe i bez neta); nesigurna vrsta lista daje samo INTERNO.
- **Zbir listova istog voza (X1, #152, izvedeno iz #3):** broj kola i mase grupe porede se sa zbirom svih listova istog voza.
- **Pragovi sigurnosti (T, odluka korisnika 12.12. u 12:28 „Sve je DA“):** partner 0,80 uz proveru reči (#155, menja #81), stanica 0,80 uz reči i državu (#156), r25 sa API-ja 0,60 uz tačnu invarijantu (#157); vrednosti i liste u exe.config.
- **Nedeljni plan (A5/A8, odluka iz prompta 3.3.11):** posao iz plana se uključuje u produkciji tek kada ponovna obrada planova WEEK 50 / WEEK 49-50 pokaže 0 duplikata; do tada prekidač `PosaoIzPlana` ostaje isključen. Važi samo za nove mailove (bez obrade unazad).
- **Referenca ugovora nije oznaka voza (D2, izvedeno iz R-L363):** „KP 42/26“, „RC 10/2026“, „KP3212“ ne vezuju spisak za posao; referenca koja je broj voza (284F) ostaje jaka veza.
- **Tara 0 u r25 (D5 K5c):** znači „tara nije upisana“ – tara i bruto ostaju prazni, INTERNO.
- **Kod stanice nije NHM (F9):** kada spisak ima kolonu NHM, kolona „Kod“ se ne čita kao roba.
- **Loše ranije mase (K5b, izvedeno iz invarijante bruto = neto + tara):** kada je nova vrednost odbijena, a stara krši invarijantu, polje se prazni (ručno menjano ostaje) – bolje prazno nego pogrešno.
- **r29 na skenu (D5, povučeno):** prazna obavezna rubrika ostaje GREŠKA (1.1.3); samo strana ispod PragSkena 0,75 ide u jedan NEPOUZDANO-OCR INTERNO red (T11).
- **Prilozi po pravcu (D7, #135):** spojen posao (dokumenti obe grupe) – `<ID>\pravac1` i `<ID>\pravac2`; premeštanje postojećih priloga komandom `--pravci-priloga` pokreće korisnik (prvo `--suvo`).
- **Nepodržan jezik (#134):** najava na grčkom, arapskom/hebrejskom ili CJK pismu se ne tumači – INTERNO „nepodržan jezik“.

### 17.30 v3.3.12 – ispravke iz dnevne analize 13.12. (PROMPT_v3.3.12, noć 13.–14.12.)

- **Nova verzija lista sa OCR referencom (Y1/Y2, R-L427):** referenca pročitana OCR-om i referenca iz teksta istog lista su iste posle zamene znakova koje OCR meša (O↔0, I↔1, S↔5; razmaci, „_“ i „-“ se ne gledaju). Tada je novi list verzija starog (zapis TL se zamenjuje, kola i mase se ne sabiraju), a nova verzija sme da osveži polja koja korisnik nije menjao (referenca, ključ, mase). Prava razlika cifre (SRB05 / SRB06, 284F / 288F) ostaje drugi list.
- **Razlog predloga tranzita (Y3, R-L428, #154):** kada list nema datum, a prijem je istog dana, razmak se računa od datuma lista ili prijema; razmak > 60 dana je razlog predloga („razmak N dana > 60“). Hronologija i dalje nije sigurna – tranzit se ne spaja automatski.
- **Pravilo reči i tačan naziv druge stanice (R-L433):** ako je tekst tačan naziv stanice koja za to polje nije dozvoljena (druga država), pravilo reči (0,80–0,88) ne bira drugu stanicu sličnog naziva – polje ostaje prazno, korisnik bira.
- **R62-OBLIK 3659 (Y4):** tabela RICS agenta = izvor `CIT_RICS_kodovi_2021.xlsx` (3659 = Orion Kolej, PL); nalaz ostaje dok korisnik ne potvrdi novi izvor.

### 17.31 v3.3.13 – odgovori korisnika 14.12. (O1–O12), Z1, ručne izmene teretnice (PROMPT_v3.3.13, noć 14.–15.12.)

- **Nacrt i konačni list (O1 = A, R-L413):** konačni CUV/CIM sa r62 iste relacije (isti posao i grupa), istog dana (datum lista ili prijem) i iste vrste (prazna/puna) uvek zamenjuje raniji list bez r62, i kada je broj kola drugačiji; INTERNO „nacrt zamenjen konačnim listom (N → M kola)“.
- **UIC broj (O2 = B):** RICS lista UIC 2021 je izvor (fajl `pravila\rics_2021.csv`, zamenljiv); kad god je partner prepoznat po UIC broju, pregled kaže „upisano po UIC broju XXXX (RICS 2021: naziv, država)“. Šifre u Partnerji ispravlja korisnik (Excel 3.3.13).
- **Tranzit (O3):** 2450 i 2451 ostaju dva posla (testiranje dokumenata prethodne godine) i ne predlažu se ponovo; razmak tranzita 45 dana (umesto 60).
- **Interni pošiljalac (O4):** mail sa domena @kprevoz.co.rs se ne uzima u obzir za događaje (tekst maila); dokumenti se obrađuju.
- **x86 + LAA (O5 = A):** ostaje dok se ne pojavi pad zbog memorije (K13 zatvoren odlukom 14.12.).
- **PRAZNO_KANDIDAT (O6 = A):** prazno polje partnera/stanice uz kandidate se beleži u istoriji (razlog PRAZNO_KANDIDAT posle OP_925 korisnika).
- **RIV D248 (O7 = B):** obrađuje se, uz obavezan INTERNO mail za ručnu proveru.
- **Nedeljni plan (O8):** ostaje isključen (#125 „delimično – isključeno odlukom korisnika 14.12.“); kod ostaje.
- **Ručne izmene teretnice (APP, 14.12. 12:46):** brisanje stavke (RB bez praznog mesta), dodavanje stavke (poslednja), dodela teretnice postojećem poslu – ručne izmene; agent ih kasnijim dokumentom ne vraća, samo INTERNO.
- **Spisak sa istim brojem voza bez sufiksa (O13 – otvoreno, konzervativno):** samo predlog „verovatno posao X“, bez automatskog vezivanja.
- **OCR varijanta (D5, moja odluka):** „tačan tekst“ je vrednost pouzdanijeg izvora – nova verzija iz teksta PDF-a menja OCR varijantu upisane vrednosti; OCR ne menja tekst.
- **Lokomotiva (D8, po #117/#145):** rečenica o lokomotivi (tuđa vuča, dolazak po voz) nije ETA voza; dolazak lokomotive sa vremenom je samo vest (OSTALO_VAZNO).

### 17.32 v3.3.14 – odgovori korisnika 15.12. (O1, O4), pogrešni izveštaji i podaci 15.12. (PROMPT_v3.3.14, noć 15.–16.12.)

- **Stanica sa utovarnim mestom (O1, 15.12.):** „Šid (u.m. Kukujevci)“ = Šid (glavna stanica); samo „Kukujevci“ = Kukujevci. Važi ispred odluke 29.11. „Sombor (u.m. Bukovački Salaši) → Stanica2 = u.m.“ (pitanje O1a u OTVORENA_PITANJA_v3.3.14). „X (Y)“ bez „u.m.“ ostaje kao ranije.
- **Poslednji dokument (O4, 15.12.):** poslednji dokument ažurira datume grupe (spisak drugog dela voza postaje poslednji dokument posla; razmak u noćnoj proveri od poslednjeg dokumenta dolaska). Hronologija para (dolazak posle odlaska = sledeći obrt) ostaje po datumu lista – konzervativno, pitanje O4a.
- **Ugovor nije tovarni list (A1):** dokument bez sidara CIM-a (kola, šifra stanice) sa naslovom člana, ugovornim stranama i numerisanim stavovima nije tovarni list.
- **KP prvi prevoznik (A2):** list gde je KP prvi prevoznik u Srbiji je KP tovarni list i pre overe – interni izveštaj, napomena „posle overe…“ za praznu r62; za tuđi list pre overe ostaje odluka 8.12.
- **Vozila kao roba (A3):** vozila na sopstvenim točkovima (NHM 8601–8606) su stavke teretnice; lokomotiva bez NHM vozila i dalje nije.
- **Red veličine mase (A4):** mase sa skena koje ne mogu biti mase voza (bruto < tara, tara po kolima van 7–45 t, bruto > 140 t po kolima) se ne upisuju – INTERNO.
- **Ista kola u više poslova (A5):** prednost poslu čija teretnica nosi oznaku voza maila (i grupe 2), pa najnovijem poslu.
- **Šifra van RICS 2021 (O9, 14.12.):** samo INTERNO „šifra nije u RICS 2021“, nikad GREŠKA.
- **Strana stanica na putu (D1, po #145):** ETA na stanici van Srbije je prolaz (OSTALO_VAZNO), ne ETA posla; slično ime srpske stanice („Rajac“) nije mesto događaja.
- **Odredište nije prolaz (D1, zlatni skup 3322 – Claude):** strano mesto koje mail navodi kao odredište pošiljke („destination Ghergani“) ostaje ETA (bez promene polja posla, #145); prolaz su samo stanice na putu.
- **Dozvola (D8):** dozvola prevoznika nije tovarni list i ne ide u ručnu proveru samo zbog reči CIM u naslovu.
- **Tranzit 3697 / 6316 (D9, po 1.1.1 / C1):** povratak istih kola je grupa 2 posla prvog prolaza (kao 1866 ← 3473); drugi posao PRIPOJEN.
- **K-200 / KOL-65 (E):** obrasci iz teretnice agenta samo za prikaz i štampu (ReportViewer); bez K200Bosna i bez snimanja PDF-a u folder posla.
- **„Preuzeto u Srbiji“ za A2 (Claude, konzervativno):** samo po zemlji/šifri r16 ili unutrašnjoj srpskoj stanici; granična stanica suseda nije dovoljna. Posledica A2 za izvoz iz Srbije (KP u r57, r62 prazna): interni izveštaj umesto izveštaja pošiljaocu – pitanje O-A2 u OTVORENA_PITANJA_v3.3.14.
- **Kolona „Dokument“ K-200 / KOL-65 (O5 = A):** broj dokumenta nije NHM; spisak nižeg prioriteta samo popunjava prazno.
- **Najava iz teksta maila (D4):** kada prilog najave nije pročitan, svaki voz iz teksta maila (datum, sat, petocifreni broj voza) je stavka najave sa relacijom pročitane najave + INTERNO.

## 17.33 Utovarno mesto po pravcu (3.3.14.1, korisnik 16.12. 09:14 i 09:27)

- „X (u.m. Y)“ i slični oblici („X u.m. Y“, „X um Y“, „X (U.M Y)“, „X (Y)“) na svim jezicima → **stanica = X, utovarno mesto = Y**, za sve stanice (menja O1 od 15.12. koji je važio samo za Šid i O2 iz 3.3.14).
- Utovarno mesto je **po pravcu** (OP_932: UtovarnoMesto1/2 ID ili tekst): pravac 1 dolazak, pravac 2 odlazak; tranzit i domaći – pravac 1.
- Samo „Kukujevci“ → stanica Kukujevci, utovarno mesto prazno. Samo „u.m. Y“ bez stanice → stanica kako je agent odredio, utovarno mesto Y, INTERNO „proveriti“.
- Mesto u zagradi bez „u.m.“ je utovarno mesto samo kada je stanica u Srbiji i nije granični prelaz („Kraljevo-Valjevo (Dimitrovgrad gr.)“ nije).
- Prepisivanje: kasniji dokument popunjava prazno, ručno se ne dira. Agent ne prebacuje u najavu; dbo.Najava nema polje za utovarno mesto (B4 – predlog u izveštaju).

## 17.34 v3.4.0 – ispravke iz rada 16.12. (P), ostatak 3.3.15, Faza 0 (PROMPT_v3.4.0, noć 16.–17.12.)

- **P1 (provera na originalima):** dolazak posle odlaska istih kola je sledeći obrt – teretnica odlaska (4918) ostaje na poslu odlaska (4934).
- **P2:** faktura, carinska faktura i EUR.1 maila sa jednim poslom pripadaju tom poslu; VDD nije spisak kola.
- **P3:** 6714 i 6715 nisu par; CIT 7 285.1E → 3471, 281.1E → 4835; par 4835 + 6715 samo predlog.
- **P3a:** 6713 je duplikat 6315 (PRIPOJEN).
- **O1 = vraćen A2 (3.3.14):** list pre overe sa KP kao prvim prevoznikom nije KP list.
- **O4 = B:** 2231 ima 33 kola. **O5 = B:** 4050 i 5816 su dva posla, 5816 svoja teretnica grupe 2. **O7:** kola ranijeg obrta ne blokiraju par (4052 + 6315 spaja noćna provera). **O9:** duplikat iz nečitljivog OCR-a – veza samo uz ≥ 80 % kola. **O10 = B:** ETA/ETD iz odgovora KP-a u niti prevoznika.
- **Odluke 16.12. t. 7–11:** tabela graničnih prelaza (popuniti i koristiti), utovarno mesto u paru, samo „u.m. Y“ = stanica, platilac samo predlog, F = pun / E ili bez oznake = prazan voz.
- **Samostalno (Claude):** carinsko pravilo P2 suženo posle regresija (R-L506, R-L507); A2 i kod (teretnica drugog posla ne menja posao maila), ne samo SQL; razlog istorije ispravki IZRACUNATO dok OP_933 ne doda ISPRAVKA.
- **Samostalno (Claude, posle pregleda koda):** (1) samo „u.m. Y“ popunjava praznu Stanica2 postojećeg posla samo iz spiska kola, nikad tranzitu ni iz ponovljenog maila (NOVA_VERZIJA ne menja stanice); (2) kriterijum „druga Stanica2“ iz P1 se ne primenjuje kada listovi posla maila nose kola teretnice, a listovi starog posla ne (#144) – pogrešno vezan spisak i dalje prelazi na svoj CIM; grupa i raniji obrt važe uvek; (3) A15 – oznaka voza samo sa E/F ili iz „voz/train/Zug N“, ne goli broj; (4) A9 – 3841 se ne upisuje ponovo (isti sadržaj već stigao kao 3910), samo VTK 42955 → 5105; (5) F0.2 ponovljivost na 150 najnovijih mailova arhive (UID 3817–3967), ne na celoj arhivi (7–10 h po prolazu).

## 17.35 v3.5.0 – Faza 1: klasifikacija dokumenata i čitanje (PROMPT_v3.5.0 + potvrda, 17.–18.12.)

- **Klase dokumenata (potvrda t. 2):** TipDokumenta i CK_tmpDokument_Tip ostaju; nova klasa je posebna kolona (OP_934 – Klasa, KlasaOcena, KlasaRazlozi, pokreće korisnik). EUR.1, faktura, ugovor, dozvola, sertifikat, ponuda → TipDokumenta OSTALO; EX/VDD/TAD → JCI; T2 → T1; plan → NAJAVA.
- **D3.4 pravilo 3 (ispravljeno u potvrdi, #107 ostaje):** OCR i API oba prolaze proveru, a razlikuju se → upisuje se API + INTERNO, bez GREŠKE pošiljaocu; prazno samo kada nijedna vrednost ne prolazi.
- **Q2 (korisnik 17.12. 08:18 „ostaje tako kako si rekao“):** Kukujevci 384 i 1525 = 1572 „Kukujevci - Erdevik“ – tmpSinonimi, `pravila\stanice_kanonske.csv`; dbo.stanice se ne menja.
- **OP_933:** razlog ISPRAVKA u istoriji važi za sve SQL ispravke (bkp_350_*).
- **Sigurna klasa koja nije list** (naslov dokumenta u zaglavlju strane ili API), bez sidara obrasca CIM (< 40) → bez ručne provere „liči na obrazac“ i bez izveštaja pošiljaocu; sukob sa pročitanim listom ostaje list (razlog „SUKOB“ u klasi strane).
- **Arhiva na suvo** je rađena offline (bez upisa u bazu) – posledice na nivou posla se ne mere (odstupanje od potvrde „Izvor Alat“, razlog u izveštaju).
- **Izjava proizvođača je sertifikat (R-L560, odluka moja):** „manufacturer's / supplier's declaration“, „gyártói nyilatkozat“ = SERTIFIKAT (ne FAKTURA); strana sa ≥ 85 % znakova dokumenata koji nisu list je sigurno „nije list“.
- **Primerak posle D3.4 (R-L561, odluka moja):** OCR primerak lista se poredi i sa OCR otiskom prve strane pre API-ja – zamena OCR vrednosti API vrednostima ne sme da napravi drugi list od primerka.
- **Nepotpuna r62 i kopija (R-L562, odluka moja):** r62 sa skena bez punog ključa (zemlja, stanica, preduzeće, broj) ne razlikuje dva lista sa istim neto/tara/bruto (± 0,1 %) – to je kopija.
- **Slika iz tela maila (R-L563, odluka moja):** slika gotovo bez teksta koja je ugrađena u telo maila (Outlook ime imageNNN, png-img-) ili manja od 100 KB nije znak tovarnog lista; priložena fotografija (veća, drugo ime) i dalje jeste.
- **Ručna provera i neprioritetne rubrike (R-L564, odluka moja – otvoreno pitanje O2):** nečitljiva neprioritetna rubrika (r9, r20, r29…) ne stavlja list na ručnu proveru; nalaz ostaje INTERNO. Prioritetne rubrike (B4) i dalje da.
- **Strana koja sigurno nije list (R-L566, odluka moja):** API ≥ 0,95 sa vrstom iz klase koja nije list (sertifikat/izjava proizvođača, dozvola, faktura, ugovor…) skida ručnu proveru i uz list u mailu; carinska/tranzitna klasa nikad (može biti CIM u ulozi tranzitnog dokumenta).
- **Glavni list među kopijama (R-L567, odluka moja):** puna r62 > pouzdana nepotpuna r62 > pouzdanost strane – nikad list sa nepouzdanom r62 ispred pouzdano pročitanog.
- **Prazna .doc najava (R-L568, odluka moja):** dokument najave bez ijednog voza se za D4 (voz iz teksta maila) smatra nepročitanim.
- **Godina predaje (R-L569, odluka moja):** predaja više od 60 dana pre datuma samog maila se ne upisuje (INTERNO); stari primeri nisu pogođeni jer se poredi sa datumom maila.
- **D3.4 i rubrike bez invarijante (R-L570, odluka moja – tumačenje potvrde #107):** pravilo 3 („oba prolaze → API + INTERNO“) važi za rubrike sa proverom (r62, r18, r21, r25); za ostale API mora preći prag API-ja na skenu (B4), inače ostaje OCR + INTERNO.
- **Ručna provera samo za prioritetne rubrike (R-L572, odluka moja – B4 2.12.):** nečitljiva neprioritetna rubrika je INTERNO bez ručne provere lista; niska pouzdanost cele strane (< prag skena) i dalje znači ručnu proveru.
- **Klasa K200 po imenu fajla (R-L573, odluka moja):** „K200“, „Kol65“, „K-200“ u imenu fajla (ne „SK200“, ne „K2000“) daje klasu K200 i kada je sadržaj spisak kola; tovarni list sa takvim imenom ostaje list.

## 17.36 v3.6.0 – T1, A16/A17, Faza 2 (PROMPT_v3.6.0, 18.–21.12.)

- **A1 (korisnik):** r62 sa skena koju API pročita i koja prođe proveru (oblik, Luhn, RICS/država) – samo INTERNO, bez ručne provere.
- **A2 (korisnik 18.12. 08:24):** pečat r58a sa skena ispod 0,75 – samo INTERNO, pečat neutvrđen; nalazi koji zavise od pečata ostaju upozorenja.
- **A6 (korisnik 18.12. 08:24):** Dependabot – samo System.Text.Json i System.Data.SqlClient; obe su već na verziji ≥ tražene (SqlClient 4.8.3, Text.Json 10.0.16 iz [mobile] 8b5ad87) – bez izmene.
- **A6a (korisnik 18.12. 08:24):** Niš i Niš ranžirna su isti čvor za par (kao Bor / Bor teretna); Stanica2 posla se ne menja, INTERNO navodi obe. Isti naziv i država u OP_Stanice (dupli red) = isti čvor (odluka moja).
- **N33 / N34 / N45 (odluke moje po pravilima prompta):** najava dopunjuje postojeći posao (kola i bruto ±2 %, ±7 dana); najava u niti nikad nov posao; jedno mesto → samo nit / oznaka voza.
- **N36 (otvoreno – čeka korisnika):** 5812 Kragujevac i 6310 Beograd – jedan ili dva posla; do odgovora samo C1 (druga teretnica 7223 Zamenjena, kola nisu u dva posla) i INTERNO.
- **N43 (odluka moja):** „ex <voz>“ koji se ne slaže sa referencom dolaska je sukob para (INTERNO); bez posla dolaska teretnica ostaje bez posla. Razmak > 7 dana je sukob samo kada ista kola nisu ≥ 95 % – odluka 8.12. (#26 ukinut, K1) i potvrđeni parovi 1851 (8 dana) i 1931/4543 (13 dana) se ne menjaju; automatski par sa razmakom uvek ide uz INTERNO „razmak N dana – proveriti“ (pitanje korisniku u izveštaju).
- **A13 (odluka moja):** tovarni list natovarenih kola sa drugim ključem, a istom relacijom, brojem kola i sve tri mase (±0,01 t) kao tačno jedan aktivan posao = nova verzija tog posla (INTERNO); prazna kola se ne porede (šatl – svaki obrt ista tara).
- **N47 (odluka moja):** KP izveštaj teretnice (K-200/KOL-65) ne pravi teretnicu bez posla kada su u mailu listovi; ostala kola voza – INTERNO.
- **T1:** DDL OP_935 pokreće korisnik; kod radi pre i posle (dužine se čitaju iz baze).
- **A10 (odluka moja):** kopija se prepoznaje samo prema listovima iz tekstualnih priloga ISTOG maila (tekst PDF-a, Excel, Word) – prva strana lista uvek ide na puni OCR (r62 + masa r25 se proveravaju), preskaču se nastavak (ista r62) i spisak čija su sva kola poznata; kopija se ne čita kao list (bez API-ja i pravila). Listovi iz ranijih mailova (3941) nisu obuhvaćeni – baza nema masu po listu; predlog za 3.6.1.
- **A8 (odluka moja):** isečak rubrike na API samo za r62/r4/r7/r23 na skenu i samo kada je čitanje cele strane nesigurno; isečak važi kada je pouzdaniji (r62: ili prolazi proveru). r62 sa samo brojem otpravljanja iz isečka (≥ 0,80) je ono što piše – GREŠKA R62 (nepotpuna) ostaje.
- **C2 drugi prelaz (odluka moja):** kada r13/r57 daju istu granicu za ulaz i izlaz tranzita, izlaz se uzima iz teksta puta (r13, r50, r57, naslov) samo ako on navodi tačno dva različita prelaza u Srbiji, a ulaz je prvi; inače izlaz ostaje prazan uz INTERNO (kao do sada).
- **A12 (odluka moja):** novi jezici samo kroz izraze koji nisu reči drugih jezika rečnika (srpski/hrvatski/engleski); `OcrDodatniJezici` na serveru se ne menja (korisnik: predlog `+ces+tur` tek kada stigne prvi takav list).
- **A9 / A11 (odluke moje):** skup kućica PDF obrasca (ista kućica na više primeraka) čita se po stanju widgeta svake strane (/AS), kao i pojedinačna kućica; šablon se pravi tek za porodicu obrazaca sa ≥ 3 pojavljivanja – u arhivi takva porodica nije tovarni list (odobrenje CIM čl. 6 § 6 → dozvola).

## 17.37 v3.7.0 – APP, nalazi 18.–21.12., identitet voza (PROMPT_v3.7.0, 21.–22.12.)

- **A7 / N36 (korisnik):** „Ovo je jedan posao, i jedinstven slucaj kada moze da se desi da jedinim vozom ulaze vagoni za 3 razlicite stanice. svakako to treba da bude jedan posao, a teretnica treba da kaze koji vagon ide u koju stanicu.“ – Stanica2 = stanica sa najviše kola, uputna po stavci teretnice, INTERNO „voz za više stanica“.
- **A9 (korisnik):** loši skenovi – prvo dijagnoza bez keša, pa poboljšanje.
- **A10 (korisnik):** OP_935 pokrenut sa ispravkom varchar(4) (21.12. ~09:55).
- **N56 (korisnik):** 8750 i 8751 su jedan voz (Cinkoturk → Crveni Krst, 16 listova) – SQL B COMMIT.
- **C1 (odluka moja):** „isti voz“ u upisu samo uz jak znak (r62, oznaka voza, mase, ID najave) i jednog kandidata; sama kola + relacija (šatl bez oznake) = INTERNO. Posao sa drugim stanicama grupe nikad. Drugi list istog voza se pripaja samo kada su SVA njegova kola na spisku posla (≤ 48 h, datumi grupe ≤ 2 dana).
- **C1 SQL (odluka moja):** M9/M5 parovi „istog obrta“ (2290/6311 EMU 03/04, 3699/4934 008/009NISBAR26, 2296/3471, 3708/8752) nisu spojeni – svaki ima dokaz drugog voza; 2296 ima ručne izmene.
- **A3 (odluka moja, po odluci 2.12. „ostale strane samo razvrstati“):** u skenu čija prva strana nije list/spisak/CIT 7/najava, prateća strana se ne čita punim OCR-om.
- **A6 (otvoreno):** kopija lista iz ranijeg maila – 3941 ima i nove CIT 7 strane; cilj ≤ 30 s traži odluku (vidi IZVESTAJ_v3.7.0).
- **C2 (Claude, 21.12.):** događaj bez posla se ne vezuje „po sličnosti“ – samo kada sve poruke iste niti (±14 dana) imaju tačno jedan posao (pripojen → posao kome je pripojen); šatl povratak (SAD-HER n ↔ HER-SAD n−1) ostaje predlog (N22). Polja posla se ne menjaju.
- **A6 (Claude, 21.12.):** kopija lista iz ranijeg maila samo uz istu r62 **i** istu masu r25 **i** bar 2 kola tog lista (bez tuđih kola) – ispravljena nova verzija lista (druga masa) uvek se čita.

## 17.38 v3.8.0 – Faza 4 (S8 izveštaji), ostatak Faze 3, odgovori iz 3.7.0, N57–N60 (PROMPT_v3.8.0, 22.–23.12.)

- **A2 (korisnik):** 5812 = jedan posao sa 24 stavke; 6310 PRIPOJEN 5812 – SQL A COMMIT.
- **A3 / N53 (korisnik):** list ima prednost nad najavom; jedan posao, teretnica 7225 i ZAHTEV ZA OM vezani, ETA 19.12. 12:00, HIP (ind. kolosek Petrohemije) kao utovarno mesto – SQL A3 COMMIT (posao 8868).
- **A4 (korisnik):** posao 8548 se briše – SQL A COMMIT.
- **A5 (korisnik):** starija verzija lista – samo INTERNO (već tako od R-L626).
- **A8 (korisnik):** rub isečka 3 %; r62 od 0,30 samo uz oblik, kontrolnu cifru, RICS ↔ država i potvrdu drugim čitanjem (ili primerkom); oznaka „nečitljivo i za čoveka“ ne ulazi u cilj.
- **A9 (korisnik):** NE.
- **A10 (korisnik):** Primedba stavke najviše 50 znakova.
- **A11 (korisnik):** M4/M5 SQL samo gde identitet voza kaže isti obrt; ostali na spisak sa razlogom. **Odluka moja:** svi parovi M5 istog obrta na spisku (1–2 kola po odluci 20.12., dokaz međuobrta, 3708/8752 drugi voz i druga uputna); SQL nije potreban; merenje M5 ispravljeno – obrt ranijeg dolaska je zatvoren kada njegov posao ima odlazak tih kola (2607/8858).
- **A12 (korisnik):** da, pravila se ne menjaju.
- **A13 (korisnik):** za 8750 samo navesti listove i vrednosti (IZVESTAJ_v3.8.0).
- **A14 (korisnik 22.12.):** „da“ – Novi Sad (230) i Novi Sad ranžirna (231) su isti čvor za spajanje (`isti_cvor.csv`).
- **PosaoIzPlana (korisnik):** ostaje isključen (ranija odluka).
- **A8 – model isečka (korisnik 22.12. uveče):** „ostani na sonnet za isečak“ – `ApiModelIsecak` ostaje prazan (isti model kao ApiModel); merenje opus-5-5 na 5 mailova S2 bez nove prihvaćene r62 (IZVESTAJ_v3.8.0).
- **A8 – jači model za nesiguran isečak (korisnik 22.12. kasnije, dopunjuje prethodnu):** „zapravo za isecke koje ne mozes da procitas sa velikom sigurnoscu koristeci sonet, prebaci na opus pa uporedi rezultat i bolji prihvataj“. Isečak prvo čita sonnet; opus (`ApiModelIsecakJaci`, podrazumevano claude-opus-5-5, prazno = isključeno) čita isti isečak kada sonnet nema vrednost sa citatom, ima pouzdanost < 0,70 ili kod r62 ne daje punu r62 (kontrolna cifra, RICS ↔ država). Izbor (`LokalniCitac.BoljiIsecak`): r62 sa istim ciframa oba modela = potvrda (≥ 0,70); inače prednost ima puna r62, pa invarijanta, pa veća pouzdanost; ostale rubrike – dokaz, pa veća pouzdanost (jednaka = sonnet). Opus r62 ispod 0,70 bez potvrde i dalje ide kroz pravilo drugog čitanja (A8 0,30–0,70). L81.
- **A8 – „bolji“ za r62 (odluka moja, 23.12., R-L648 iz arhive v380c):** kod r62 „bolji“ znači puna r62 (kontrolna cifra, RICS ↔ država) ili iste cifre oba modela; veća pouzdanost dela broja nije „bolje“ čitanje (voz 284: opus „175500“ 0,85 → lažna GREŠKA R62-OBLIK). Za ostale rubrike važi veća pouzdanost uz dokaz (citat). Puna r62 prvog primerka se ne menja nepotpunim tekstom primerka (R-L649).
- **B2 (odluka moja):** u bazi i arhivi nema priloga (xlsx/doc) sa više vozova osim nedeljnog plana (iza PosaoIzPlana) i N7 3780 (dva .doc, oba voza u tekstu maila – 3.3.14 D4); svi ostali obrasci najave su za jedan voz.

## 17.39 NT1 (3.8.0-nt1) – kontrola dokumenata NT (PROMPT_NT1, deo2, korakB, 22.–23.12.)

- **Poreklo EX ↔ faktura (odluka 23.12.):** druga zemlja je žuto uz razlog; tarifa, masa, iznos i koleta ostaju crveni.
- **Ambalaža na EX-u (odluka 23.12.):** razlika neta NT ↔ EX tačno jednaka netu ambalaže (tarifa 4415, 0 koleta) je žuta; svaka druga razlika ostaje crvena.
- **„Razlika“ (odluka 23.12.):** šalje se dok `OtisakCrvenih` nije jednak `OtisakJavljen`; razlike iz arhive se ne šalju.
- **Vreme rada (korisnik 23.12. 17:42):** korak B nije čekao 19:00 – samo za taj rad i taj dan; pravilo 19:00–06:30 i dalje važi.
- **Koleta na EX-u (odluka moja, 4796/4879):** kolona koleta se završava kod sledećeg koda „[..“; kod „Totaal aantal colli“ počinje od „Totaal“ (original 17 = NT 17, pročitano je bilo 23.900).
- **Veza NT pošiljke sa poslom** ostaje predlog u `tmpNTPosiljka.JobID`; NT1 ne menja tmpJobs, teretnice ni odluku o mailu.

## 17.40 v3.8.1 – ostatak 3.8.0, priprema za Live (PROMPT_v3.8.1, 23.–24.12.)

- **A1 (korisnik 23.12.):** paralelni OCR sa 2 radnika, isti ishod kao redom; sken preko 4000 × 5000 tačaka na 200 dpi.
- **A2 / N65 (korisnik):** da – dolazak trećeg posla posle odlaska para je kasniji obrt.
- **A3 (korisnik):** opus sam ispod 0,70 – NE.
- **A4 (korisnik):** 8750 je jedan posao, NHM po stavci teretnice.
- **A5 (korisnik):** više vozova u jednom prilogu (B2 iz 3.8.0) – zatvoreno.
- **A6 (korisnik):** N59 je prihvatljivo, pratiti M5 i M9.
- **A7 (korisnik):** slaganje sonneta i opusa je nezavisna potvrda samo za celu r62, uz oblik, kontrolnu cifru i RICS ↔ država. Važi za sve zemlje (R-L663): kontrolna cifra stanice se računa i za zemlje van `LuhnZemlje`.
- **C2 (korisnik):** Test režim ostaje; u Live INTERNO ide na priprema@kprevoz.co.rs, izveštaj stvarnom pošiljaocu. Prekidač uključuje samo korisnik (`prompt\LIVE_kontrolna_lista.md`).
- **C2 (odluka moja):** Live i dalje traži `OdobreniPosiljaoci` (v3.0.5) – bez spiska se ne šalje ništa; prazan `KopijaNa` u Live znači priprema@; sanduče koje agent čita (agenti@) nije primalac internih poruka u Live.
- **C2.4 (korisnik):** uslovi za Live i ciljevi M4, M5, M9, Referenca važe za poslove od 23.12.2026. 04:14 („novi“); ceo period od 25.11. ostaje radi poređenja.
- **C2.5 (korisnik):** očekivanja zlatnog skupa se ne menjaju posle pregleda S1/S2.
- **C2.6 – zamrzavanje podataka (korisnik 23.12.):** od postavljanja 3.8.1 nema SQL ispravki podataka u `planiranje` bez izričitog odobrenja korisnika. Greške se ispravljaju u kodu; stari podaci ostaju ili ih korisnici menjaju na formi (ulazi u „ručne izmene < 5 %“). Datum poslednje SQL ispravke je početak brojanja 14 dana za Live.
- **B3 / B6 (odluka moja):** događaj se vezuje SQL-om samo kada oznaka voza u naslovu niti (SURC015, SURC016, SURC017, prazan S15) i dokumenti posla kažu isti voz.

## 17.41 v3.8.2 – CIM, NT i forme zajedno (PROMPT_v3.8.2, 24.12.)

- **Korisnik 24.12.:** bez SQL ispravki postojećih poslova, teretnica i događaja; agent ne dobija pravo ALTER; Test režim ostaje.
- **A4 (korisnik):** otpravna posla iz najave ostaje prazna dok ne stigne CIM; CIM se vezuje za isti posao.
- **A5 / N75 (korisnik):** isti list u drugom formatu = isti posao samo uz identitet voza i bez novog obrta između.
- **B7 (odluka moja):** poruka koja pominje oba voza, ili nijedan ni u tri citirane poruke, ide po starim pravilima niti.
- **B16 (odluka moja):** ispravljen list istog voza sa drugom uputnom ne menja stanicu posla (invarijanta), nego INTERNO – voz 306, Venezia → Poggio Rusco; pitanje korisniku.
- **B14 (odluka moja):** spisak koji ima samo tare u tonama važi samo kada je zbir na spisku i nije zbir dužina.
- **Granica 5 (odluka moja):** kola ručno dodata na teretnicu nova verzija spiska ne briše (INTERNO).

## 17.42 v3.8.3 – jedan voz, NT verzije, pravac najave (PROMPT_v3.8.3, 25.–28.12.)

- **Korisnik 25.12. 09:11:** SQL ispravke iz odeljka S su odobrene posle postavljanja 3.8.3; posle poslednje ispravke zamrzavanje (17.40, C2.6) ponovo važi, a brojanje 14 dana kreće od narednog dana.
- **B1 (korisnik):** listovi istog maila, relacije, partnera i datuma = jedan voz; dva voza samo uz jasan dokaz (različit broj voza ili datum). Broj ugovora („KP 052/26“) i oznaka pošiljke („GG 060/26“) nisu broj voza.
- **B7 (korisnik):** 2408/9328 i 3475/9430 su dva obrta i ne spajaju se. **Odluka moja:** prag u merenju je 14 dana.
- **B11 (korisnik):** spajanje dva posla iz baze je celo ili nikako; kada najavu ili ručne izmene imaju oba – samo INTERNO.
- **B10 (odluka moja):** K-200/KOL-65 preuzima redosled samo kada mail nosi najmanje dva spiska različitih delova voza; uz jedan CIT 23 celog voza redosled ostaje po CIT 23.
- **B17 (odluka moja):** posao iz niti stare 14–45 dana je samo kandidat, nikad automatska veza.
- **B5 (odluka moja):** NT ne čita ponovo stranu koju je glavni tok pročitao u punoj rezoluciji.

## 17.43 v3.8.4 – zaštita grupa, SDS, odgovori Pripreme i IT-a (PROMPT_v3.8.4, 28.12.)

- **Korisnik 28.12.:** neto kontejnera i prikolica = masa jedinice + masa robe (ukida 3.3.6 Q1); otkazan posao se više ne menja; CIT 7 menja i CIT 23; nova uputna sa ispravljenog lista; OM broj iz odgovora RID-a u prazno polje (menja „agent nikad ne piše OMBroj“); platilac prazan na ručni unos; za Bosnu Brasina i Zvornik Novi; kada krene Live, izveštaj ide samo pošiljaocu; NT i CIM prelaze u Live zajedno.
- **Korisnik 28.12.:** za svaku RID robu (UN + NHM) voza potreban je SDS; prazna neočišćena kola u povratku ne.
- **Korisnik 28.12. („tih 17 kola treba prepisati“):** broj kola iz Excela ili teksta sa neispravnom kontrolnom cifrom upisuje se kako piše, uz INTERNO.
- **SQL ispravke (odeljak S):** odobrene 28.12., posle postavljanja 3.8.4; zatim zamrzavanje ponovo važi, a 14 dana se broji od narednog dana.
- **Odluke moje – A1:** najviše 20 % kola ili mase sme da nestane bez poništavanja; neispravna stara masa sme da se isprazni; skraćen spisak istog fajla čiji je zbir jednak redu Ukupno je dozvoljen.
- **Odluke moje – K2, K4:** otkaz samo jednog pravca ostavlja drugi živ; otkaz posla u najavi je samo INTERNO; K4 ne važi za CIT 7, pouzdanost ispod 85, stariji list i dolazak koji već ima odlazak.
- **Odluke moje – SDS:** dve robe istog UN-a sa različitim NHM traže dva SDS-a; nesiguran SDS ne pokriva robu; „traženo“ se beleži tek kada je izveštaj otišao pošiljaocu; SDS se upisuje posle COMMIT-a maila.
- **Odluke moje – K17:** tara iz r18 samo kada svako kolo ima svoj par i tara + granica = osovine × 22,5 t (± 1,5 t).
- **Odluke moje – C9:** „on Sunday“ je prvi takav dan od dana maila; „Saturday or Sunday“ i „last Friday“ se ne uzimaju; izričit datum ima prednost.
- **Odluke moje – više listova istog maila:** delovi istog maila su jedna teretnica samo kada se kola koja se ponavljaju slažu u masi; samostalan spisak bez zajedničkih kola je drugi voz. Zamenjen list samo kada noviji tačno pokrivaju sva kola (ili isti broj kola i neto ± 1 kg).
- **Odluke moje – NT (K10):** izveštaj ide samo pošiljaocu maila sa fakturom ili EX-om, za razliku veću od 1 kg koja ranije nije javljena.
- **Odluke moje – C2:** relacija stranog prevoznika do granice daje otpravnu i našu granicu; Stanica2 i uputna ostaju prazne do tovarnog lista.
- **Odluke moje – M12:** platilac, napomena korisnika, RID i OM broj su polja korisnika; ručni unos u njih nije ispravka agenta.

## 17.44 v3.8.5 – RID brojevi, jedan voz = jedan posao (PROMPT_v3.8.5, 29.–30.12.)

- **Korisnik 29.12. 08:06:** u polje RID broj upisuju se svi različiti RID brojevi iz dokumenata, u obliku „11/2026;12/2026;13/2026“ – kod nas Kemler/UN, razdvojeno „;“ bez razmaka.
- **Korisnik 29.12.:** SQL ispravke iz odeljka S prompta 3.8.5 su odobrene; posle njih zamrzavanje ponovo važi, a 14 dana se broji od narednog dana.
- **Odluke moje – A1:** list bez RID-a se ne poredi; ista poruka se šalje jednom; zahtev se pamti 30 dana.
- **Odluke moje – A4:** bez Kemlera „UN 1965“; spisak sa više brojeva nikad se ne prepisuje na jedna kola.
- **Odluke moje – B2:** isto mesto je za sada samo Pančevo (247, 405, 406, 954, 1079, 1455, 1605); broj ugovora nije oznaka voza.
- **Odluke moje – B5:** najava za dan dolaska ili sutradan je isti voz; kasniji dan posle dolaska je nov voz.
- **Odluke moje – B6:** list bez datuma ostaje u poslu do 14 dana i samo uz iste mase; posle suprotnog pravca je nov obrt.
- **Odluke moje – B9:** mase na „Wagenliste“ su cele tone; tara = ukupno − tovar.
