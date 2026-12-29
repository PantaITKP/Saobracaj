# CimProvera – izmene programa

## 2026-12-30 – 3.8.5: RID iz zahteva za OM, svi RID brojevi, jedan voz = jedan posao

- **A1 / N150 (UID 5742, 5747):** UN i Kemler iz zahteva za OM porede se sa tovarnim listom istih kola, i kada list stigne kasnije (`stanje\om_zahtevi.json`, 30 dana). Razlika, ili UN kog nema u spisku RID (`UnBrojevi.cs`) – INTERNO „HITNO – …“ na vrhu i u naslovu; pošiljaocu ništa. Za posao i SDS važi tovarni list.
- **A2:** OM broj u obliku „4829/26“; bez godine u polju – godina iz datuma davanja; prazan obrazac ostaje prazan. **Ispravljena greška 3.8.4:** agent nije mogao da upiše OM i RID broj grupe ni u prazno polje.
- **A3 / N151 (3698):** zahtev za OM na tranzitu – pravac po polaznoj i uputnoj stanici i istim kolima.
- **A4 (odluka korisnika 29.12.):** RIDBroj1/2 = svi različiti RID brojevi pravca, svaki jednom, „85/2031;80/1824;80/1789“ (`RidSpisak.cs` – jedini postupak za upis, najavu i poređenje). Stari zapis sa zarezom je isti spisak; kola dobijaju samo svoj RID; broj se nikad ne seče.
- **B1 / N148:** broj teretnih kola sa ispravnom kontrolnom cifrom se ne odbacuje zbog druge serije ili zemlje.
- **B2 / N149 (8868, 10576):** ista kola (≥ 80 %), ista oznaka voza i stanice u istom mestu (Pančevo) = jedan posao, Stanica2 sa lista odlaska, uz INTERNO.
- **B4 / N143:** ako ni upis samo sa dokumentima ne prođe zaštitu grupa – prilozi se čuvaju bez posla, INTERNO umesto izuzetka.
- **B5 / N153 (10193, 10513, 10963):** razmaci u oznaci voza se ne računaju; isti voz do granice je isti posao 7 dana, a nov posao nastaje tek kada je prethodni voz stigao i najavljuje se kasniji dan.
- **B6 / N154 (8752, 10964):** ista cela r62 = isti list bez obzira na datum maila; list bez datuma ostaje u postojećem poslu.
- **B7 / N155 (8862, 10965):** tekst rubrike 13 nije uputna stanica; jedna nesigurno pročitana stanica uz ista kola i istu oznaku voza ne otvara nov posao.
- **B8 / N156 (UID 5895, 5896, 5898):** slika iz potpisa ne vezuje mail za posao i ne računa se u ponovljen mail.
- **B9 / N157 (10966):** „22"P" Leere kesselwagen“ = 22 kola; čitač „Wagenliste für Güterzüge“ (RailIT); spisak iz iste niti sa istim brojem kola vezuje se kada stigne list bez brojeva kola.
- **C2 / N142 (7284):** pravilo „RID po kolima na spisku“ gleda sve spiskove voza.
- **APP / N144:** „Prebaci u najavu“ i „OP_Jobs iz najave“: RID broj ide u polje „RID broj“ (`Najava.OnBroj`), a OM broj u „OM Broj“ (`Najava.RIDBroj`); do sada je bilo obrnuto. Brojevi koji ne staju u 50 znakova navode se u napomeni.
- **Pregled koda:** zahtevi za OM se pamte tek posle COMMIT-a; referenca od 8 cifara bez razmaka je broj voza samo kod najave do granice; isti dan sledeće nedelje je sledeći voz; druga kola na listu bez datuma = drugi obrt; poslu u najavi se Stanica2 ne menja; „Wagenliste“ sa preskočenim redom je nepotpuna; izostavljeni događaji se navode u INTERNO.
- Čitač L100.

## 2026-12-28 – 3.8.4: zaštita grupa pre upisa, bezbednosni listovi (SDS), odgovori Pripreme i IT-a

- **A1 / N114 (5813):** pre COMMIT-a se poredi stanje svake grupe pre i posle maila; ako grupa izgubi teretnicu, taru, neto ili kola – upis tog posla se poništava, dokument ostaje, INTERNO „pre / posle“. Izuzeci: ista cela r62, CIT 7, otkaz, ručna radnja.
- **A2 / N113:** zahtev i odgovor za OM broj prepoznaju se po sadržaju (ćirilica i latinica); nikad nisu CIT 23. **K5:** OM broj iz odgovora ide samo u prazno polje. Izuzetak je „drugi deo“ voza (2789 → 3703): kola kojih nema ni u jednom poslu samo se dodaju kada su broj i masa jednaki listu bez brojeva kola (11 + 10 = 21).
- **A3:** spisak bez tare ili neta samo dopunjuje prazna polja potpunije teretnice.
- **A4 / N121:** zlatni skup može da proveri stanje posle svakog maila niza (`posle`, `grupa`, `stanje`); ponovna obrada piše `stanje_po_mailu.jsonl`.
- **A5 / N116:** izuzetak u upisu i proveri para ide i u log (WARN, sa mestom).
- **B – SDS:** klasa `SDS`, čitanje odeljaka 1 i 14, pravilo `SDS-NEDOSTAJE` (jedan red po paru UN + NHM, jednom po vozu), kartica SDS na formi tmpJobs, RID vozovi bez SDS-a u dnevnom sažetku. Tabela `planiranje.tmpSds` – OP_945 (pokreće korisnik; program radi i bez nje). Iz zahteva za OM broj SDS se traži samo za kola sa neto masom opasne robe (prazna neočišćena kola ne).
- **RID sa spiska kola (7284):** kada list u r21 samo upućuje na spisak („Siehe Wagenliste“), UN brojevi se uzimaju sa spiska iz istog PDF-a – za SDS (UID 4025: „2 od 4“), RIDBroj posla (80/1791, 85/2031, 80/1789, 80/1824) i RID po kolima. Skraćen NHM („2901“) je ista roba kao pun („290122“). Čitač L98.
- **K1:** neto kontejnera = roba + tara jedinice, tara = samo kola (ukida 3.3.6 Q1). **K2 / C1:** otkazan posao se više ne menja; vrsta HŽ obrasca se čita iz „Predmet“. **K3:** CIT 7 menja uputnu i na stavkama. **K4:** nova uputna sa ispravljenog lista. **K6:** platilac prazan + INTERNO (već tako).
- **K7:** kola dodata u odlasku su napomena; ETA sa disp@ uz oznaku voza i sat; spisak bez posla 7 dana u sažetku. **K8:** Brasina i Zvornik Novi. **K9:** u Live izveštaj ide samo pošiljaocu maila (Live ostaje isključen). **K10:** razlika mase faktura / izvozna deklaracija ide pošiljaocu.
- **K13–K18:** kola se u grupi broje jednom; „Netto“ uz procenat koncentracije nije masa robe; broj kola iz Excela sa 12 cifara upisuje se kako piše (i zamenjuje ispravnim sa drugog spiska); Kol65 „Težina“ je bruto; tara iz r18 po kolima.
- **C2–C4:** ista oznaka i relacija = isti posao; pogrešna godina ETA; posao se traži i preko pripojenih; kola kao roba – neto = masa vozila.
- **C5 / N130 (5569):** CIT 13 i CIT 24 nisu tovarni listovi; mail sa listovima oba smera – smer daje sam spisak.
- **C6 / N112:** NT dokumenti prelaze na pošiljku svoje pozicije (`--nt-arhiva --proba`). **C7 / N117:** ETA najave šatla se dopisuje kada posao nastane.
- **C8 / N118, N131:** Excel sa zalutalom ćelijom u milionitom redu (3 min → sekunda); fotografije iz priložene poruke se samo razvrstavaju.
- **C9:** dan u nedelji („on Sunday“) daje datum (N107); NHM stavke iz lista na kome su ta kola (N109); zbir dužine samo kada je imaju sva kola (N115).
- **C10 / N120:** pokazatelj M12 – % novih poslova bez ručne i SQL ispravke 7 dana posle otvaranja. M4 više ne izuzima podelu neto / tara po starom Q1.
- **Mail sa više listova istog voza (7284, 5813):** delovi istog maila su jedna teretnica (22 + 15 → 30 kola); zamenjen list se prepoznaje i po masi; Excel sa „Br. Gew.“ i „Nett. Gew.“ bez kolone tare – tara = bruto − neto.
- **K17 (8750):** tare i brojevi kola iz r18 skena; delimičan zbir tara se ne upisuje u posao. **C2:** država otpravne iz stranog kraja relacije („Slatina – Stamora Moravita“ = Slatina RO), granica Vršac gr.
- **Pregled koda pre postavljanja (10 nalaza):** spisak sa novim kolima nije „samo dopuna“; potpun spisak ima prednost nad delom sa masama; nova uputna jednog od više listova ne menja uputnu koju nose ostali; „arrived on Sunday“ je prošli dan; izveštaj NT-a ide samo pošiljaocu fakture ili EX-a i samo za novu razliku; ista kola uz drugu r62 posle više od 2 dana su nova vožnja za SDS; strana skena bez r62, masa i kola uz pravi list ne otvara posao (4812).
- **N110 (4835):** kraći spisak praznih kola istog fajla (28 → 24, zbir = Total) je nova verzija i kada raniji list ima više kola. **7284:** Excel sa više roba daje NHM po kolima (2806, 2815, 2808, 2828).
- **SURC017:** najava iz teksta maila bez priloga – datum posla je iz ključa, ne vreme upisa.
- **M12 u izveštaju merenja (izdanje r2):** `--merenje` je računao M12, ali ga nije ispisivao.
- Čitač L98; `VerzijaTeksta` ostaje L20.

## 2026-12-25/28 – 3.8.3: jedan voz sa više listova = jedan posao, ispravljen NT, dugme „Prebaci u najavu“ po pravcu

- **B1 / N95 (5133):** listovi istog maila sa istom relacijom, partnerima i datumom su jedan voz bez obzira na referencu (GG 060/26 + GG 061/26); izuzetak je samo različita oznaka voza ili datum. Posao suprotnog smera nije kandidat za spisak.
- **B3 / N98:** isti voz upisan u dva posla (ista oznaka voza, Stanica2, ≥ 80 % istih kola, spiskovi u razmaku do 4 dana) se spaja.
- **B4 / N96, N97:** „CIT 23 CG061.pdf“ je CIT 23; broj kola iz reda „Total 15 Tara: …“ u r21.
- **B10 / N99 (5147, 5187):** spisak čija je otpravna Stanica2 ide samo u grupu 2; K-200 / KOL-65 celog voza je merodavan za sastav i redosled kada mail nosi spiskove delova; poredi se sa zbirom listova; deo spiska ne zamenjuje potpuniji.
- **B11 / N100 (5155, 5224):** dva posla jednog voza koja su već u bazi spajaju se celo ili nikako (tačka čuvanja). Posao sa najavom ili ručnim izmenama ostaje; ako ih imaju oba – samo INTERNO.
- **B12 / N101 (5178):** različita r62 je različit list, ne različit voz (17 + 16 = 33 kola, jedna teretnica).
- **B13 / N102 (5163):** najava se poredi sa datumom prijema iz teksta maila, ne sa datumom maila.
- **B2 / N91 (NT):** isti LRN i MRN, a druga jedinica, masa, koleta ili fakture = nova verzija NT-a. **B15 / N104:** pošiljka sa drugim brojem pozicije nije ista vožnja. **B16 / N103:** otkačena kola i poništena isprava iz maila = pošiljka je crvena.
- **B5 / N92:** NT kontrola preuzima strane skena koje je glavni tok već pročitao (5135: 68 s → 0 s na laptopu); brzo pročitana strana se čita ponovo samo kada liči na NT, EX, fakturu ili ladeliste.
- **B6 / N90:** r62 pročitana OCR-om ispod 0,80 – R62-OBLIK je samo INTERNO. **N83:** slika potpisa ne ide na ručnu proveru.
- **B7 / N94:** isti sastav istog smera posle 14 i više dana je drugi obrt i ne ulazi u M5/M9.
- **B8 / N86:** „Počet vagónů: 29“ ima prednost nad „226 056 / Počet“ (56).
- **B9 / N88:** zlatni skup čita lokalnu kopiju ulaza uz proveru heša (`Ulaz-Lokalno.ps1`).
- **B14 / N106:** vrsta slike za API po sadržaju; GIF iz tela maila se ne šalje. **B17 / N105:** „događaj bez posla“ INTERNO jednom po niti; kandidat i iz niti stare 14–45 dana.
- **APP3:** „Prebaci u najavu“ pita za pravac kada su oba uneta i nijedan nije prebačen (Pravac 1 / Pravac 2 / Oba pravca / Odustani); blokiran pravac je siv sa razlogom.
- **Pregled koda pre postavljanja (R-L687–R-L690):** pri spajanju dva dela ostaje potpunija teretnica (ručno menjana ima prednost; obe ručne – samo INTERNO), prazna masa ne briše postojeću, puna teretnica ne dobija tuđa kola; listovi istog dana spajaju se i uz drugu referencu, a različitog dana nikad; poljsko „Ilość wagonów:21“ je broj kola (8754).
- **R-L691, R-L692 (nađeno proverom ostalih poslova):** „Ilość wagonów:21“ i kada je OCR iskrivljen („lose wagonow:21“); spisak čija su kola već u novijem poslu ide na taj posao, a ne na posao drugog voza iz istog maila (4900: 3471 → 4835).
- **R-L693–R-L696 (nađeno glavnim zlatnim skupom):** „Total Wagons: 15 Tara“ kao broj kola; K-200 celog voza daje redosled, a mase ostaju sa CIT 23; kola pošiljke bez lista u mailu (GG056) ostaju odvojena; kada jednom listu nije pročitan broj kola, spisak se potvrđuje zbirom tare.
- Čitač L91; `VerzijaTeksta` ostaje L20; čitač NT ostaje NT1.0.

## 2026-12-24 – 3.8.2: CIM agent, NT agent i forme zajedno (B0–B16, BN2–BN6, APP1, APP2), bez SQL ispravki podataka

- **B0 / BN2 (NT):** upis NT-a više ne zavisi od prava ALTER (18 mailova od 24.12. je preskočeno); čita se i ABD bez teksta i faktura sa slikom strane.
- **B1 / N74 (M7):** broji se samo izveštaj pošiljaocu; interno „Ažuriran posao“ ne ulazi u M7 ni u uslov (d) za Live.
- **B2 / N67:** samo broj otpravljanja – cela strana i isečak sa istim ciframa (bar jedno ≥ 0,80) su potvrda. **B3 / N68:** lažni X u r23 se skida samo kada API kaže prazno (≥ 0,85), a r21 je pročitana i nema RID znak. **B4 / N69:** r4/r7 na bledom otisku – dva ista čitanja.
- **B5 / N71:** klase strana (izjava, fusnote CIT 7, češki EUR.1, ćirilična JCI, izjava proizvođača, fotografija kola); **A2:** fotografija bez teksta dobija klasu preko API-ja (najviše 6 po mailu).
- **B6 / N73:** mesto predaje između prevoznika („hand over“) nije otpravna u poslu iz najave; broj kola iz teksta.
- **B7 / M6:** nit sa dva voza serije („(SURC 016) + empty train S15“): događaj ide poslu voza o kome poruka govori (tekst, pa najviše tri citirane poruke); prazan povratak = grupa 2.
- **B8 / M8:** strane isečene na trake i lažno „bez teksta“ se čitaju – ručna provera na istim mailovima od 23–24.12. sa 27 na 17 mailova.
- **B11 / N77:** strana sastavljena od traka ili slojeva slike se iscrtava cela (UID 4992 – 32 kola). Stari keš prazne strane se ponovo čita.
- **B12:** jedan voz kada se broj ugovora razlikuje u jednoj cifri (4975 – 9431/9432). **B14:** puna i prazna kola iste relacije, spisak u tonama, RID po listu (5813).
- **B13 / N79:** nov voz u staroj niti ne menja posao niti (5003 / 4812). **B15:** najava bez ETA i dopune.
- **B16 (4835, 7951):** CIT 7 – prevoznici i prelaz; spisak odlaska ide u grupu 2; kraći spisak istog fajla (28 → 24) je nova verzija; ispravljen list istog voza; najava nalazi posao po ispravljenom listu.
- **N75:** isti list u drugom formatu (isto ime fajla sa datumom, ista kola, ista relacija) = isti posao, osim kada su ista kola u međuvremenu u drugom poslu.
- **BN3–BN6 (NT):** fakture Novelis i ostali čitači, stavke, poređenje i prikaz na frmTmpNT.
- **APP1:** „Novi posao“ na tmpJobs (ručno unet, čeka dokument; agent ga dopunjuje). **APP2:** „Izmeni stavku“ direktno na formi teretnice. TRANZIT: pravac 2 je zatvoren, „Predaje operateru“ na pravcu 1.
- **Pregled koda:** čitač baze zatvoren pre sledećeg upita (B13); kola koja je korisnik dodao nova verzija spiska ne briše; „Osveži“ ne briše započet nov posao; ručno unet posao se prepoznaje i po ključu; samo tare u tonama traže zbir; ponavljanje posle deadlock-a pri brisanju probnih redova.
- **R-L664 (zlatni skup, pre postavljanja):** broj kola lista menja se po spisku u istom fajlu samo kada je zbir spiska potvrđen redom „Ukupno“, a spisak ima više kola; list bez svog broja kola samo kada je prazan uz puna kola istog maila (1631, 1703, 2863, 3803).
- **Testovi (G4):** ulazi su na `S:\Agenti\CimProvera\Testiranje` (`CIMPROVERA_TESTIRANJE`), izlazi u `C:\CimProvera_rad`; `Proveri-Testove.ps1` radi u više delova istovremeno (`-Redom` = kao ranije); dodat `_ZlatniSkup382`.
- Čitač L89; `VerzijaTeksta` ostaje L20.

## 2026-12-23/24 – 3.8.1: ostatak 3.8.0 (N61–N66), paralelni OCR, priprema za Live (merenje uslova, prekidač, bez uključivanja)

- **A1 / N64 (R-L650):** strane jednog skena čitaju 2 radnika (`PredOcr`: glavni tok + pomoćna nit sa svojom Tesseract mašinom; appSettings `OcrRadnika`, podrazumevano 2, 1 = redom). Rezultat je isti kao redom: glavni tok uzima unapred pročitanu stranu samo za iste bajtove slike i isti dpi. Pomoćna nit staje kada x86 proces pređe granicu memorije. Sken preko 20 Mpx (4000 × 5000) čita se na 200 dpi.
- **A2 / N65 (R-L651):** dolazak trećeg posla posle odlaska para je kasniji obrt i ne blokira spajanje (3496 + 3699 / 8652); isti dan, nepoznat datum i dolazak pre odlaska i dalje blokiraju.
- **B1 / N61 (R-L652):** „Wagenliste“ (posao 5812): masa kola „29634.0“ je neto, ne tara – red masa se čita ispod opisa robe („Tare: 0kg, Net: 29634kg“); kada je poznat samo neto iz opisa, tara ostaje prazna. Spisak čiji je zbir „tare“ jednak netu iz r25 (± 0,1 %) je spisak neta.
- **A8 / N66 (R-L653):** rubrika se dopunjuje sa sledećeg primerka samo kada je strana sigurno primerak istog lista; r16 prima samo stanicu, ne opis puta („by barge from Bratislava to Prahovo“).
- **A7 (R-L654):** sonnet i opus koji daju istu CELU r62 (oblik, kontrolna cifra, RICS ↔ država) su nezavisna potvrda, i bez šifarnika stanica.
- **B6 / M6 (R-L656):** događaj maila bez dokumenata ide u posao po oznaci serije voza iz naslova („SURC015“, „SURC 015“) kada je ista oznaka u naslovu maila sa dokumentima tačno jednog posla (45 dana), a čekajući događaji iste serije dobijaju posao čim takav mail stigne (14 dana). Naslov sa dva voza („SURC 016 + empty train S15“) se ne vezuje.
- **M10 – dodatno:** predčitanje API-ja već od dva različita lista u skenu i 5 poziva istovremeno (bilo 3); dok glavni tok klasifikuje strane ili čeka API, pomoćna OCR mašina čita strane sledećeg priloga istog maila (`LokalniCitac.PostaviSledece`) – i dalje najviše dva radnika, ishod isti kao redom.
- **R-L659 (4466 „13+3.pdf“):** kratak skok memorije na jednoj velikoj strani više ne gasi čitanje unapred do kraja priloga – pomoćna nit čeka da se memorija oslobodi.
- **R-L660 (5812, 4552 str. 15):** tabela kola čiji se red zbira slaže ima prednost nad opštom analizom koja je dala više „kola“ bez ijedne mase (6 kola umesto 11; 130,054 t neto).
- **R-L657 (4552, nađeno merenjem M10 pre postavljanja):** pad nativnog OCR-a je ostavljao zaključanu bravu, pa bi sledeća pomoćna nit čekala zauvek – brava se otpušta u obradi pada, a glavni tok ne čeka nit koja je nestala. Pregled koda (R-L658): spisak praznih kola se ne pretvara u neto, red zbira „1045880.0“ se čita, N65 i u proveri posle upisa, puna interna kopija samo internim adresama, broj lažnih grešaka u json-u zlatnog skupa, SQL ispravka samo „Ispravka <verzija>“, granica memorije čitanja unapred (1,5 GB).
- **C1 – uslovi za Live:** pokazatelj `LIVE` u `--merenje` i u dnevnom sažetku (blok TAČNOST): tabela po danu od 16.12. (SQL ispravke, ručne izmene, M6, M7, lažne greške) i red „Live: ispunjeno / nije (koji uslov)“.
- **C2 – prekidač Live (isključen):** jedan izbor internih primalaca (`AgentConfig.PrimaociInterno`): Test – samo agenti@; Live – priprema@kprevoz.co.rs i kada je `KopijaNa` u config-u servera prazno. „INTERNO – ažuriran posao“ se u Live ranije nije slao nikome (R-L655). Test šalje svih šest vrsta poruka u oba režima kroz lažni transport.
- **C2.4 – merenje na dva načina:** kolone „ceo period (od 25.11.)“ i „novi (od 23.12. 04:14)“. **C2.5:** u S2 i procenat bez stavki nečitljivih za čoveka (`segmenti\necitljivo.json`).
- **Arhiva na suvo 3.8.1 (4615 mailova, 42 sa razlikom) – tri ispravke pre postavljanja:** **R-L661** isečak rubrike koji je samo početak teksta sa cele strane ne skraćuje rubriku (r4 bez „TURKEY“ → lažna GREŠKA R4); **R-L662** KP57 na skenu sa nepouzdano pročitanom r7 ili r13 ima težinu „KP u drugoj rubrici“ (bez pečata upozorenje); **R-L663** (A7) ista cela r62 oba modela u propisanom obliku, sa ispravnom kontrolnom cifrom stanice i državom = preduzeće, je potvrda i za zemlje van `LuhnZemlje` (56 12006-3 3080 06903-5).
- Čitač L85 (promena čitanja spiska, dopune sa primerka i izbora isečka); `VerzijaTeksta` ostaje L20.

## 2026-12-23 – 3.8.0-nt1 (NT1): kontrola dokumenata NT – fakture, EX, NT i TCD (bez uticaja na poslove)

- **Kod:** `Jezgro\NT\` (čitači, upis `planiranje.tmpNT*`, veza sa poslom kao predlog), `Saobracaj.Common\TmpNt*.cs` (poređenje i boje), forme `frmTmpNT` i `frmOPCarinskeIspostave`, šifarnik `planiranje.OP_CarinskeIspostave`.
- **Prekidač `NTKontrola`** (appSettings, podrazumevano `false`): poziv posle postojeće obrade maila; greška je samo WARN, odluka o mailu, poslovi i teretnice se ne menjaju. Uključen samo u config-u servera.
- **INTERNO „Unet NT“ i „Razlika“** samo na agenti@, posle COMMIT-a; „Razlika“ po `OtisakJavljen` (OP_944). Arhiva i ponovna obrada ne šalju ništa.
- **Komande:** `--nt-citaj`, `--nt-arhiva` (`--suvo`, `--min-uid`, `--uid`, `--preracunaj --osvezi`).
- **SQL:** OP_940, OP_941 (dbo, pokreće korisnik), OP_942, OP_943, OP_944.

## 2026-12-22/23 – 3.8.0: Faza 4 (S8 izveštaji: tabela pravila, jedna odluka, deduplikacija), ostatak Faze 3 (događaji, najave), odgovori iz 3.7.0, N57–N60

- **C1 – tabela pravila kao podatak:** `pravila\tabela_pravila.csv` (121 pravilo: težina, primalac, pre overe, KP list, sken, samo KP, uvek važi, zavisi od vrste, samo CIM) i `Pravila\TabelaPravila.cs`; skupovi u `Provere` i „samo interno“ u `Motor` se čitaju iz tabele (jedan izvor); test poredi tabelu sa JSON pravilima i skupovima iz 3.7.0.
- **C2 – jedna odluka o izveštaju:** `Izvestaj.Odluci` (vrsta: bez odgovora / interni nepročitano / nema lista / nije KP / isti list / ponovi kasnije / interni / pošiljaocu); sve grane u `ObradaPoruke` i `--proveri-folder` idu kroz nju (ponovna obrada više ne štampa izveštaj za „nije KP“).
- **C3 – deduplikacija nalaza:** `Motor.Dedupliciraj` – jedan red po (pravilo, rubrika, samo interno), najveća težina, spojen tekst i primeri; interni red ostaje poseban od reda za pošiljaoca. Mera `_Arhiva_350\alati\s8_nalazi.py` (dupli, kontradiktorni, numeracija).
- **C4 – N11:** oblik zemlje koji je već ISO 3166 („CZ“) ni u putanji „zemlja rečima u rubrici“ nije nalaz (`Provere.JeVecIso`).
- **A1 (R-L631):** posao sa samo odlaskom posle odlaska para i drugom oznakom voza je kasniji obrt – ne blokira par (3496 + 3699).
- **A3 / N53 (R-L632):** „PANČEVO VAROŠ ⏎ ind.kol. PETROHEMIJE“ (r10) – industrijski kolosek ispod stanice je utovarno mesto; „exSDEE17“ u naslovu vezuje događaj za posao čija je referenca SDEE17 pročitana baš iz „exSDEE17“ (posao „RuSz008“ i dalje nije „exRuSz008“).
- **A7 (R-L633):** zapis istorije listova bez mase (pre 3.7.0) dobija masu iz `pravila\mase_listova.csv` (r62 broj, masa r25, kola – arhiva v370c, 127 listova) – kopija lista iz ranijeg maila bez punog OCR-a i API-ja.
- **A8:** rub API isečka 3 % (bilo 1 %; L78). r62 iz isečka 0,30–0,70 se prihvata samo kada prolazi oblik, kontrolnu cifru stanice (zemlja iz LuhnZemlje), šifarnik i RICS ↔ država **i** kada drugo čitanje istog isečka (druga obrada slike – sivo, kontrast) da iste cifre; isečak bez vrednosti i u drugom čitanju = „nečitljivo i za čoveka“ (napomena, `necitljivo_za_coveka` u dnevniku API-ja, ne ulazi u cilj). VerzijaCitaca L79.
- **A8 – `ApiModelIsecak`:** opciono drugi model samo za API isečak rubrike (appSettings `ApiModelIsecak` ili `CIMPROVERA_API_MODEL_ISECAK`; prazno = `ApiModel`, ključ API keša uključuje model) – za merenje jačeg modela; na serveru se ne menja.
- **A8 – jači model za nesiguran isečak (odluka korisnika 22.12., L81):** isečak koji sonnet ne pročita sigurno (bez citata, < 0,70, r62 bez kontrolne cifre / RICS ↔ država) čita i opus (`ApiModelIsecakJaci` = claude-opus-5-5, appSettings ili `CIMPROVERA_API_MODEL_ISECAK_JACI`; prazno = isključeno); bolji se prihvata (`BoljiIsecak`: iste cifre r62 = potvrda, puna r62, invarijanta, pouzdanost). Dnevnik API-ja beleži model svakog isečka i izbor (`isecak_jaci_r<id>`). **R-L648 (arhiva v380c, voz 284, L82):** za r62 jači model odlučuje samo punom r62 (kontrolna cifra, RICS ↔ država) ili potvrdom istih cifara; inače ostaje osnovni – deo r62 („175500“, opus 0,85) više ne zamenjuje čitanje cele strane (lažna GREŠKA R62-OBLIK). **R-L649 (arhiva v380c, voz 291, L83):** puna r62 prvog primerka (≥ 16 cifara) se ne menja nepotpunim tekstom sledećeg primerka („j 47 / 1“ sa strane „Empfangsschein“) – `DopuniSaPrimerka`.
- **A11 / B5 – merenje M5:** raniji dolazak čiji posao ima svoj odlazak sa većinom tih kola je zatvoren obrt i kada je teretnica odlaska upisana pre teretnice dolaska (2607/8858); isto za dolazak kasnijeg posla kod dva odlaska.
- **A10:** forma „Izmeni stavku“ / dodavanje – Primedba najviše 50 znakova.
- **A14 (odluka 22.12. „da“):** `isti_cvor.csv` – Novi Sad 230 = Novi Sad ranžirna 231.
- **B1 – M6 (R-L634):** događaj maila bez posla sa oznakom šatla („HER-SAD 92“, „SAD-HER93“) ide u posao te oznake (referenca ili teretnica grupe, 60 dana, pripojen → glavni), grupa po smeru; SQL B1 40 događaja.
- **B4 – M10 (R-L635):** sken sa ≥ 3 različite r62 (više listova istog voza, 4466) – strane listova idu na API po 3 istovremeno pre čitanja (keš); primerci iste r62 se ne šalju.
- **B4 (R-L639):** ključ lista za predčitanje je r62, a kada r62 nije u jednom redu teksta (TCDD obrazac 4466) – prvi broj kola sa ispravnom kontrolnom cifrom. Strana ≥ 2 skena sa ≥ 5 strana koja već ima sloj teksta skenera (≥ 30 reči), a ni ona ni prva strana nisu list/spisak/CIT 7/najava/carinska-T1, razvrstava se po sloju bez OCR-a (4466 „13+3.pdf“ str. 7 EUR.1 4120×5905 px – ~4 min OCR-a).
- **B4 (R-L646, L80):** T1/carinska strana skena koju brzo čitanje ne prepozna kao carinsku ide na pun OCR najviše 2 puta po prilogu; ostale – brzo čitanje 110 dpi (4466 „13+3.pdf“: ~40 turskih T1 strana punim OCR-om → prekid posle 20 min).
- **A6 (R-L628 dopuna):** carinski dokument iz OCR-a bez tarifnog broja (najviše 2 u prilogu sa tovarnim listom) – prva strana ide na API samo za r33 (`CitanjeApi.SistemTarifa`); tarifa se prihvata samo uz citat, pouzdanost ≥ 0,70 i HS poglavlje 1–97.
- **B3 / N27 (R-L642, R-L643):** `Red()` vraća `null` (ne `DBNull`) za NULL – uslov `is DBNull` u `PripojiNajaveListu` (A4.7 od 3.5.0) i `PredlogPlatioca` (3.6.0 C3) je preskakao svaki posao; sada `Prazna()`. Datum posla iz najave za proveru zbira je najranije `Primljeno` njenih dokumenata (u ponovnoj obradi `Kreirano` = vreme obrade). Odgovor na prilog koji ranije nije pročitan („… 2 част, odgovor.doc“ → posao 48068 iz teksta maila 3780) dopunjuje baš taj posao (dokument nepročitanog priloga nosi JobID); razlika broja voza (48086 / 48068) → INTERNO. N58 ne dopunjuje posao niti sa drugim brojem voza.
- **B3 / N42 (R-L644):** događaj maila čija nit nije u bazi po Message-ID nalazi posao po naslovu niti iz reda istorije „Mail“ (−14 / +1 dan, SURC017 3916/3933).
- **N59 (R-L645):** odlazak istog šatla (ista Stanica2 – čvor, isti osnovni broj voza ili isti pošiljalac odlaska = primalac dolaska, kada CIM odlaska nema broj voza – proba 22.12.) bez spiska kola, strogo između dolaska i odlaska para, je dokaz mogućeg međuobrta – nema automatskog para, INTERNO (4567 297F 21.12. ↛ 3209 279E 01.12. jer je 4836 297F otišao 11.12.).
- **N57 (R-L636):** identitet voza poredi stanice po glavnom čvoru (Novi Sad / Novi Sad ranžirna). **N58 (R-L637):** najava u niti posla dopunjuje taj posao.
- **R4:** `Azuriraj-Agenta.ps1` upisuje red POSTAVLJANJE/VRAĆANJE u `azuriranje.log` i kada je zadatak pre postavljanja bio isključen (pauza obrade).
- **SQL 3.8.0:** A (N57 8857 → 8858, N58 8860 → 8859, A2 5812 sa 24 stavke i 6310 PRIPOJEN, A4 brisanje 8548), B1 (40 događaja šatla), A3 (posao exSDEE17, teretnica 7225).

## 2026-12-21/22 – 3.7.0: dorade forme (APP), nalazi 18.–21.12. (B), identitet voza (C1), ostatak 3.6.0 (A)

- **APP:** forma posla – kartica „Opšti podaci“ levo; pregled teretnice – „Izmeni stavku“ (dopuna postojeće stavke, ručna izmena polja sa istorijom; agent ne prepisuje ručno menjana polja stavke).
- **N56 (R-L611):** delimično pročitan naziv stanice („Crveni“) bira samo stanicu čiji naziv počinje pročitanim rečima (više takvih → prazno + INTERNO); listovi istog maila, pošiljaoca, otpravne i niza r62 / oznake voza = jedan voz do 3 stanice (A7): Stanica2 = stanica sa najviše kola, uputna po stavci, INTERNO „voz za više stanica“.
- **N52 (R-L612):** spisak čija je puna oznaka voza suprotnog smera (010BARNIS26 / 010NISBAR26) nije nova verzija teretnice.
- **N50 (R-L613, R-L614):** r25 „N. … / B. …“ su neto i bruto; nova verzija već prijavljenog lista bez ijedne ispravke ide samo u INTERNO.
- **N51 (R-L616):** mail čiji naslov kaže primer / sample / Muster ne otvara posao ni teretnicu bez posla.
- **N54 (R-L617):** „isti spisak – bez izmene“ umesto „nova verzija … bez izmena“.
- **C1 – identitet voza:** jedna funkcija (`OceneIdentiteta`) sa težinama i razlozima (r62, kola uz jednu OCR cifru, oznaka voza/serije, ex-oznaka, relacija i čvor, mase, broj kola, nit, ID najave; veto: međuobrt, > 45 dana, suprotan smer). List koji bi otvorio nov posao ide u posao istog identiteta samo uz jak znak (r62, oznaka voza, mase, ID najave) i tačno jednog kandidata; inače INTERNO sa kandidatima. Drugi list istog voza čija su sva kola na spisku posla (N50) → PRIPOJEN.
- **A1 (R-L621):** šatl zaštita noćne provere ne broji treći posao čiji je obrt ceo pre dolaska ili posle odlaska para (3496 + 3699).
- **A2 (R-L619):** strana > 7 800 px se smanjuje pre API-ja. **A3 (R-L622, L76):** prateće strane skena bez lista na prvoj strani – samo brzo čitanje. **A4:** merenje M9/M5 – parovi sa dokazom međuobrta posebno. **A5 (R-L620):** „exRuSz008/26“ → „oznaka prethodnog voza“. **A10 (R-L618):** OP_935 / OP_919 – promenljive varchar dovoljne dužine.
- **A3 (R-L628):** A3 ne važi za carinsku/T1 stranu (`LiciNaCarinskuIliT1`); VerzijaCitaca L77, VerzijaTeksta ostaje L20 (svež OCR T1 strane u Holcim_opet gubi tarifu 262190 – otvoreno).
- **C2 (R-L629, M6):** nevezani događaji čekaju posao svoje niti (`stanje\dogadjaji_niti.json`, 14 dana): kasniji mail iste niti (Message-ID / In-Reply-To / References ili isti naslov niti koji nije opšti) sa tačno jednim poslom ih vezuje; i jedina oznaka voza niti = referenca posla. Opšti naslovi (dnevni avizo, plan nedelje, „Kopija Nova najava KP.xlsx“) samo po Message-ID; naslov sa dve oznake šatla („HER-SAD 95 / SAD-HER 94“) ne čeka. SQL `Ispravka_poslova_3.7.0_C2.sql` – 118 postojećih događaja.
- **A6 (R-L630):** kopija lista iz ranijeg maila (istorija listova: r62 + masa r25 + kola, nova polja `Masa` u zapisu) – strana samo brzo čitanje, bez punog OCR-a i API-ja; zapis bez mase (pre 3.7.0) se ne koristi.
- **A9:** `CIMPROVERA_KES` – drugi folder keša za `--proveri-folder` (merenje bez keša, ne dira keš testova).

## 2026-12-18/19 – 3.6.0: T1 (dužina teksta), A16/A17 (duplikati i pogrešni parovi), Faza 2 (teretnica, stanice, platilac)

- **R-L610 (zlatni skup 2b50c29, 3704 Vreoci → Ravenna):** ključ keša rezultata priloga sada zavisi i od toga da li je šifarnik stanica (baza) dostupan – jedinični testovi (bez baze, API r62 se ne potvrđuje po OP_Stanice) i zlatni skup / server (sa bazom) koji rade istovremeno sa istim build-om više ne dele rezultat (3704: r62 sa API-ja nije prihvaćena, posao bez ključa r62).
- **R-L609 (arhiva v360b, UID 1021 „CIM 6&6 … .docx“, čitač L75):** Word dopis o odobrenju po CIM čl. 6 § 6 je prepoznat (A11), ali je strana „ličila na obrazac“ (Versandbahnhof, Absender) i brojala se kao nepročitana, a ime fajla („CIM …“) tražilo je ručnu proveru – sada dozvola bez ručne provere (NemaCim).
- **Code-review 3.6.0 (R-L603–R-L608, 19.12.):** „ex“ u r8 mora biti posebna reč i referenca ugovora („KP 42/26“) nije oznaka dolaska (N43); A13 ista pošiljka po masama samo u istom obrtu i uz ≥ 80 % istih kola; N35/N36 spisak ne ide poslu ranijeg obrta (razmak dokumenata > 4 dana); A10 strana sa natpisom obrasca lista nije „kopija spiska“, kopija lista posle punog OCR-a samo u skenu sa 5+ strana (L74); C3 predlog platioca nikad uz KP7-NIJE-PLATILAC ni uz postojeći predlog A11; N48 neto 0 uz taru je pravi neto (promena = nova verzija); „Voz 22.12.“ nije broj voza; N47 dokument K-200/KOL-65 vezan za posao lista; N34 samo nit istog obrta; `--merenje --zlatni` važi sam, bez `_ocena.json`; SQL D (1865 pouzdanost 100). Najava bez broja voza dobija red Referenca sa razlogom (C3).
- **T1 (R-L576, B):** svaki upis teksta u šemu `planiranje` ide kroz `Baza\DuzineKolona` – stvarna dužina kolone iz baze (keš po koloni), skraćivanje sa „…“ i INTERNO „tekst skraćen: kolona, dužina“; dužina teksta više nikad ne poništava upis maila (8152). Radi pre i posle `OP_935_tmp_Tekst_Max.sql` (nvarchar(max), pokreće korisnik). „Prebaci u najavu“ (`Saobracaj.Common\DuzineDbo`) skraćuje tekst na dužinu dbo kolone (samo čitanje dužine).
- **N33 (R-L577):** najava bez posla dopunjuje posao iz dokumenata iste relacije (±7 dana, isti broj kola, bruto ±2 %; tranzit – grupa 2 obrnute relacije) – upisuje se samo ETA; više kandidata → INTERNO.
- **N34 (R-L578):** najava u niti posla nikad ne otvara nov posao (INTERNO); stanice najave i posla se porede po čvoru (Portogruaro Caorle 960 = 1001); ETA pre vremena maila → INTERNO; kasnija ETA najave zamenjuje raniju.
- **N45 (R-L579):** najava sa jednim poznatim mestom vezuje se samo po niti ili istoj oznaci voza; inače INTERNO sa kandidatima.
- **N43 (R-L580):** „ex <voz>“ (r8 / napomena „ex voza: …“) je sukob para kada se ne slaže sa referencom dolaska; razmak > 7 dana između dolaska i odlaska je sukob (nikad automatski par, INTERNO). Referenca iz imena fajla kada r8 nema oznaku voza.
- **N46 (R-L582):** najava u tekstu sa kolonama razdvojenim sa dva razmaka (SŽ „Napoved vlaka“) i godinom sa dve cifre uz sat.
- **A6a (R-L581, odluka 18.12.):** `pravila\isti_cvor.csv` (Niš 225 = Niš ranžirna 226) i isti naziv + država = isti čvor za par; Stanica2 se ne menja, INTERNO navodi obe stanice.
- **N35 / N36 (R-L586, C1):** spisak čija su kola aktivna u teretnici drugog posla (≥ 80 %), a posao niti / lista ima svoja druga kola, ide tom poslu (INTERNO) – kola nisu aktivna u dva posla, grupa nema dve aktivne teretnice.
- **N38 / N39 (R-L583, R-L584, čitač L71):** bugarski spisak „Опис на вагоните / Relevé des wagons“ je spisak kola (ne poleđina); Frachtbrief bez natpisa obrasca, sa platiocem i r62, a bez kola na strani je tovarni list (ne spisak).
- **N47 (R-L585):** K-200 / KOL-65 uz listove u mailu – kola listova idu u posao lista, ostala su „deo voza bez lista“ (INTERNO), bez teretnice bez posla.
- **N48 / N41 / N49 (R-L587):** spisak koji samo dopunjuje prazna polja je primerak (bez nove verzije teretnice); brojač teretnica u logu samo za stvarnu izmenu.
- **C1 „deo voza“ (R-L595):** spisak koji je podskup kola tovarnih listova grupe dopunjuje se kolima iz r18/r21 do BrojKola (INTERNO), jedna teretnica po grupi; SQL B: 4589 – dve teretnice istog voza spojene (4556 → 4555).
- **A10 – kopija lista iz tekstualnog priloga istog maila (4025, 2103_001.pdf):** strana skena (5+ strana) koja je kopija lista ili spiska već pročitanog iz teksta PDF-a / Excela istog maila (prva strana lista: ista r62 i masa r25 posle OCR-a; nastavak: ista r62 po sloju teksta skena ili brzom čitanju 110 dpi; spisak: sva kola, najmanje 3, poznata) ne ide na puni OCR ni API i ne čita se kao list; prilog se tada ne pamti u kešu. 4025: 8 strana kopija, 2103_001.pdf 56 → 25 s (laptop). Listovi iz RANIJEG maila (3941) – otvoreno (predlog: masa po listu u bazi). L72.
- **A8 – API isečak rubrike (S2 r62/r4/r7/r23):** na skenu, kada je API cele strane nesiguran (r62 < 0,80 ili ne prolazi proveru; r4/r7/r23 < 0,70), API čita isečak samo te rubrike (300 dpi); isečak važi kada je pouzdaniji ili (r62) prolazi proveru. r62 sa samo brojem otpravljanja („18663“) iz isečka ≥ 0,80 se prihvata (nepotpuna r62 ostaje GREŠKA R62). Isečci u dnevniku API-ja (`isecci`).
- **C2 – drugi prelaz u Srbiji iz prevoznog puta (R-L599, 1865):** tranzit čije bi obe granice bile ista stanica (Subotica gr. iz r13 i r57) dobija izlaznu granicu iz prevoznog puta / naslova maila kada tekst navodi tačno dva prelaza u Srbiji redom (ulaz prvi: „Subotica gr- Presevo gr“); napomena „drugi prelaz u Srbiji iz prevoznog puta“. SQL C: 1865 Stanica3 = Preševo gr. (274) – noćna provera tada spaja tranzit 1865 ← 4540 (C1).
- **A12 – jezici (D3.9, R-L600):** jezik rečenice i za pl, cs, sk, it; engleska rečenica sa mađarskim mestom („Kiskőrös“) više nije hu; rečnik događaja za it/pl/cs/sk (ETA, DOLAZAK, POLAZAK, KASNJENJE – bez reči koje su i hrvatske, npr. „odjel“); najava: „preavviso“, „awizo“, „zapowiedź pociągu“, „ohlášení vlaku“, „avizácia“; nagoveštaj obrasca za OCR ces/tur (deluje samo kada korisnik doda jezik u `OcrDodatniJezici`). Testovi `V360JeziciTests` (hu/de/bg/en iz arhive; ro/tr/it/pl/cs/sk po obrascu – u arhivi ih nema).
- **A9 – kućica CIM/CUV (R-L601, L73):** arhiva 3.5.0 ima 2 nalaza R30 (oba samo INTERNO) i oba su lažna: 3735 (PDF obrazac – CheckBox1 = Yes u kućici CIM, slika strane bez izgleda polja) i 1766 (sken, „CIM Consignment Note ⊠“). Uzrok 3735: ista kućica na 5 primeraka je jedno polje sa 5 widgeta (PdfPig `AcroCheckboxesField`), koje čitač polja obrasca nije obrađivao – sada „X“ po /AS widgeta strane. Uzrok 1766: deo strana istog skena poravnat po drugom šablonu (TCDD-3370A, pomak ~5 % visine) – kućica merena na praznom mestu, a „pouzdano prazno“ je važilo i samo po praznoj okolini; sada samo kada je nacrtan kvadratić kućice pronađen (inače „nesigurno“, bez R30). Testovi R_L601_* (RegistarKasniTests).
- **A11 – šabloni (R-L602):** u arhivi (bez INTERNO) samo 12 listova „obrazac nije prepoznat“; jedina porodica sa ≥ 3 pojavljivanja je dopis o odobrenju po CIM čl. 6 § 6 (Word, UID 1021/1047/3629 – „ODOBRITEV … CIM § Art. 6“, „approval … CIM 6§6“) – to je dozvola, ne tovarni list (`OdobrenjeCimClan6`); ostalo (TMK Brusnik, CUV 269, ČD Cargo e-CIM, 2 skena, TCDD KUMUR) ≤ 2 pojavljivanja – nov šablon se ne pravi (spisak u izveštaju).
- **N36 suženo (zlatni 3735):** spisak se preusmerava drugom poslu samo kada bi postao druga aktivna teretnica posla lista (posao lista bez teretnice dobija spisak svog lista).
- **C1 (invarijante):** posle upisa – aktivna teretnica bez stavki i bruto grupe ≠ zbir (tara + neto) stavki (> 0,5 % i > 0,1 t) → INTERNO sa brojkama.
- **C3:** platilac – predlog iz ranijih poslova iste relacije (≥ 2 i ≥ 2/3, 120 dana) u `tmpJobsPolje.Kandidati` + INTERNO; PlatilacID se ne upisuje (odluka 16.12.).
- **A1 (R-L589):** r62 sa skena koju je pročitao API i koja prolazi proveru (zemlja, stanica, preduzeće, broj, kontrolna cifra, RICS država) → samo INTERNO „R62-API“, bez ručne provere.
- **A2 (R-L590, odluka korisnika):** pečat r58a ispod 0,75 → samo INTERNO „pečat neutvrđen“; nalazi zavisni od pečata ostaju upozorenja; r58a ne stavlja list na ručnu proveru.
- **A4 (R-L591):** carinska strana pročitana API-jem ≥ 0,95 uz tovarni list u mailu ne ide na ručnu proveru (bez lista u mailu, kada samo naslov pominje CIM, ostaje ručna – strana može biti sam CIM kao tranzitni dokument).
- **Merenje (C1/C3):** M1 – izričit razlog agenta za praznu referencu i platioca („… – nije upisano“, „KP naveden kao platilac“, K501 r27) je „po pravilu“; nov razlog „nema reference: r8 prazna, r7, r62, naslov maila i ime fajla bez oznake voza“. M4 – stavke bez masa i podela neto/tara po tovarnim jedinicama (bruto isti) se navode posebno. M5/M9 – parovi koje je korisnik razdvojio (OdbijeniParovi) se navode posebno.
- **A13 (R-L594):** tovarni list natovarenih kola sa drugim ključem pošiljke, a istom relacijom, brojem kola i sve tri mase (±0,01 t) kao jedan aktivan posao = nova verzija tog posla (INTERNO), nov posao se ne otvara (5815 = 1735; SQL A).
- **C2 (R-L592):** granica iz susedne granične stanice u prevoznom putu (r50 / r13 / r57, `granicni_prelazi.csv`, cela reč) kada nijedno drugo pravilo ne da granicu – pouzdanost 80 + INTERNO.
- **C3 referenca (R-L593):** oznaka voza iz naslova maila i imena fajla u više oblika (HER-SAD 82, SBGT26_SRB05, 26G750, „X Coal 19“, ex…, 296F).
- **A15 (R-L588):** PDF primer – JPEG 85 → 60 → 1240 px → 1000 px/50 → samo strane sa nalazima; ne staje ni tada → WARN „prevelik“, mail bez priloga (ranije ERROR).
- **A14 / M5 / M9 / M1:** `--merenje` čita poslednji `zlatni_skup_*.json` (M11); M5 i M9 „istog obrta“; M1 deli prazna polja na „po pravilu“ i „bez razloga“ (Stanica1/3, platilac, referenca, operateri) i broji predloge platioca.

## 2026-12-17/18 – 3.5.0: Faza 1 – klasifikacija dokumenata i čitanje (A3, A4, D3.1–D3.5)

- **A3/A4 (dnevna analiza 17.12., SQL A COMMIT 16:22):** duple teretnice grupe (3697), lanac pripajanja na krajnji posao (6713 → 4052, A4.6), vrsta posla i stanje grupe se ne menjaju iz nesigurno pročitanih listova (5813, A4.3), teretnica bez stavki se ne pravi (A4.4), zbir najava za list (6704 ← 6313 + 6703, A4.7), relacija najave iz ETA redova (SURC017, A4.2), najava iz imena nepročitanog fajla (3880).
- **D3.1 (R-L553) jedinstveni klasifikator strane** (`Citanje\Klasifikator.cs`): klase CIM, CUV, K501, CIT23, CIT7, K200, NAJAVA, UGOVOR, DOZVOLA, FAKTURA, CARINSKI, EUR1, SERTIFIKAT, PONUDA, PLAN, SLIKA, OSTALO; ocena 0–1 i razlozi; sigurna klasa koja nije list (naslov u zaglavlju strane ili API) skida ručnu proveru „liči na obrazac“; klase u `rezultati.jsonl` i ANALIZA.md; `tmpDokument.Klasa/KlasaOcena/KlasaRazlozi` kada postoji OP_934 (pokreće korisnik). TipDokumenta se ne menja.
- **D3.3 (R-L554) heš strane posle normalizacije slike:** keš OCR-a i po normalizovanom hešu (256 px, sive nijanse) – ista strana iz drugog PDF-a/rasporeda ne ide ponovo na OCR; napomena „isti kao UID …“. A4.5 (3941 < 60 s) nije postignut: strane 3941 nisu iste slike kao 3919 (drugi sken), vidi izveštaj.
- **D3.4 (R-L555) izbor OCR/API po invarijanti:** r62 (oblik, Luhn, šifarnik), r18/r21 (UIC kontrolna cifra), r25 (bruto = neto + tara); prolazi samo jedan → on + napomena; oba prolaze i razlikuju se → API + INTERNO, bez GREŠKE pošiljaocu (#107); nijedan → INTERNO.
- **D3.2 (R-L556) formati:** .doc koji DocIO ne otvori – tekst iz binarnog OLE (UTF-16/cp1250) → PDF; najava u Word-u sa kolonama razmacima i „TRAIN ON … AT 20.12.2026. 23:00“ (3880, A4.1); predaja iz imena fajla uz INTERNO; video prilog se ne čita uz izričit razlog.
- **D3.5 (R-L557) brojevi i mase:** masa spiska „21,80“ je nejasna (ranije 21 kg) – čitač L63; testovi separatora, kg/t, red veličine po broju kola, red „Ukupno“, UIC kontrolna cifra, UIC kod prevoznika u r13 nije ponuda (#89).
- **Q2 (R-L558, odluka 17.12. 08:18):** `pravila\stanice_kanonske.csv` – Kukujevci 384 i 1525 se upisuju kao 1572 „Kukujevci - Erdevik“ (naziv, šifra, sinonim, par poslova); tmpSinonimi u SQL A; dbo.stanice se ne menja.
- **M7 / M2 (A3.2, A3.3, R-L559):** M7 „izveštaj na dokumentu koji nije tovarni list“ iz klasifikatora; M2 po vrsti SQL ispravke (podaci posla / vezivanje dokumenata / ostalo).
- **R-L560 (M8, „50.500 KG GYÁRTÓMŰVI.pdf“):** izjava proizvođača / izjava o poreklu („manufacturer“, „supplier's declaration“, „gyártói nyilatkozat“) je SERTIFIKAT, ne FAKTURA („manufacturer“ sadrži „factur“); strana sa znacima samo dokumenata koji nisu list (≥ 85 % zbira) je sigurno „nije list“ i kada klasa nije sigurna – bez ručne provere „liči na obrazac“ (čitač L64).
- **R-L561 (regresija D3.4, UID 3288 PRAHOVO08):** posle D3.4 API menja vrednosti prve strane, pa OCR primerak (str. 9, K-504) nije prepoznat kao primerak i postao je „CIM list 2“ (ručna provera). Primerak se sada poredi i sa OCR otiskom lista pre API-ja (čitač L65); zlatni skup: vrsta stavke `listova`.
- **R-L562 (009NISBAR, UID 3291/3371):** isti list u dva PDF-a sa istim masama r25 je kopija i kada je r62 sa skena nepotpuna („12 126019“); glavni je list sa punom r62 (kao 3.4.0).
- **R-L563 (M8):** strana sigurno svrstana u dokument koji nije list (faktura, carinski, EUR.1…) i slika iz tela maila („image004.png“, „png-img-…“, ili < 100 KB, < 15 reči) nisu „sken niske pouzdanosti“ – mail ne ide na ručnu proveru samo zbog njih (čitač L66).
- **R-L564 (M8):** list ide na ručnu proveru samo zbog nečitljive prioritetne rubrike (r1, r4, r7, r10, r13, r16, r18, r21, r23, r24, r57, r62, r58a – odluka 2.12., B4); nečitljiva r9/r20/r29… ostaje INTERNO napomena.
- **D3.6 (R-L565):** OCR zamene O↔0, I↔1, S↔5 i B↔8 samo za poređenje oznaka voza i r8, i u dosijeu; tekst se čuva sirov.
- **R-L566 (M8):** strana koju API ≥ 0,95 opisuje kao dokument koji nije list (izjava proizvođača „50.500 KG GYÁRTÓMŰVI.pdf“, consent/Zustimmung = dozvola) nije ručna provera ni kada je u mailu tovarni list ili naslov pominje CIM; carinska/tranzitna strana ostaje ručna provera (CIM kao tranzitni dokument, 3.2.4 F). Čitač L67.
- **R-L567 (zlatni 2199/1617 COFCO 284, regresija R-L562):** među kopijama istih masa glavni je list sa punom r62, pa sa pouzdano pročitanom (i nepotpunom) r62, pa veća pouzdanost strane – nepouzdana r62 sa slabijeg skena (str. 6) više ne postaje glavni list (pogrešne r7/r16 i dve GREŠKE pošiljaocu).
- **R-L568 (zlatni 3780, posledica D3.2):** .doc najava pročitana iz binarnog teksta bez ijednog voza je isto što i nepročitan prilog – voz iz teksta maila (48068) se otvara kao u 3.3.14 D4.
- **R-L569 (zlatni 3366, posledica A4.1):** predviđena predaja iz najave više od 60 dana pre datuma maila („13.12.2025“ u mailu od 12.12.2026) se ne upisuje – INTERNO „proveriti godinu“.
- **R-L570 (zlatni 1556/1566 CRRC, D3.4):** rubrika bez invarijante (r1, r4, r7 …) – „oba prolaze proveru“ ne važi; API zamenjuje OCR samo uz prag API-ja na skenu (B4: prioritetne ≥ 0,70), inače ostaje OCR uz INTERNO (r4 API „67696“ 0,60 više ne zamenjuje OCR „Nemanjina 11000“ 0,96). Čitač L68.
- **R-L571 (stara greška, do sada samo u ponovnoj obradi – zlatni UID 149/152, i u 3.4.0):** napomena teretnice `LEFT(…, 1000)` u koloni nvarchar(512) → SQL 8152 i rollback celog maila; sada 512.
- **R-L572 (arhiva v350d, M8 „sken niske pouzdanosti“):** nečitljivo polje i E3 neprioritetne rubrike (r9, r20, r26, r27 …) – samo INTERNO, bez ručne provere celog lista (R-L564 nije delovao jer je NecitljivaPolja oznaku postavljao uvek); prioritetne rubrike (B4) i sporne ostaju ručna provera.
- **R-L573 (zlatni S1 71,6 %, 33 od 116):** klasifikator – K-200/KOL-65 po imenu fajla (K200Bosna, K65Bosna, K200.xlsx, K-200 S-2078.jpg) je K200, a ne CIT23; „plan week 51“ = PLAN; sigurna vrsta API-ja (≥ 0,95) jača od pretpostavke „kopija lista bez naslova“ (DAE = CARINSKI); klasa samo iz prve odluke čitača koju je čitač ispravio (strana 4 lista „faktura (ime: cim, invoice)“) nije sukob; nesigurne strane CMR-a = OSTALO; prilog bez pročitanog dokumenta (fotografija) dobija klasu po imenu. Menja samo klasu (izveštaj, M7), ne obradu.
- **R-L574 (zlatni 1305, arhiva M8):** novi EU izvozni prateći dokument („Ausfuhrzollstelle“, „Art der Anmeldung“, MRN) sa „In Rechnung gestellter Gesamtbetrag“ je izvozna deklaracija, ne faktura; API „approval“ / „autorizzazione“ (InRail odobrenje, SZTP) = dozvola; fotografija koja se ne čita (tekstualni izvor postoji) dobija klasu po imenu („K-200 S-2078.jpg“ = K200). Čitač L70. Namerna promena testa V326 `A_UID_1305_CMR_ne_daje_tovarni_list`: fajl 4255_001.pdf (CMR + EX A) se u bazi beleži kao JCI (kao VDD/EAD, 3.4.0 P2), ne OSTALO; tovarnog lista i posla i dalje nema.
- **R-L575 (arhiva v350f, „stanje vozova + plan utovara“ – Prahovo br.2.pdf, posledica R-L574):** X22 – r9 „MRN : 26SK526402637204B7“ navodi carinski dokument i bez reči „export“/„E MRN“; ranije lažna GREŠKA „carinski dokument nije naveden u r9“ čim je strana EX A prepoznata (prefiks u r21 i dalje proverava R21-MRN, upozorenje).
- **V324ApiStrane (namerna promena D3.1):** UID 909 str. 1–2 su fakture (natpis i iznos u zaglavlju; pravi API „commercial invoice“ 0,98) – sigurna klasa koja nije list skida ručnu proveru i kada API kaže „ostalo“.
- **Zlatni skup:** vrsta stavke `klasa` (S1 iz klasifikatora).
- **OP_934** (`Saobracaj\Planiranje\SQL\OP_934_tmp_Dokument_Klasa.sql`) – pokreće korisnik; agent radi i bez njega.

## 2026-12-16/17 – 3.4.0: ispravke iz rada (P), ostatak 3.3.15 (A), Faza 0 (merenje, izolacija testova)

- **P1 (R-L499, UID 3876 → 6705/4934):** teretnica istog spiska se ne premešta na drugi posao kada je teretnica druge grupe od listova maila, spisak iz ranijeg obrta (> 4 dana) ili druga Stanica2 (Bor 55 = 56) (`OdlukaDrugogObrtaTeretnice`); list bez pročitanih kola nije dokaz za premeštanje. SQL P: 4918 → 4934.
- **P2 (R-L500, R-L501, UID 3882):** carinski obrazac (VDD/EAD/EX-A/ECS po imenu, natpis izvozne/tranzitne deklaracije, EUR.1) bez masa po kolima nije spisak kola (L59); prateći dokumenti (OSTALO/T1/JCI) maila sa jednim poslom dobijaju JobID posla (`PriloziPosiljkeUPosao`, ISNULL). SQL P: VDD → JCI, 220 dokumenata u 47 poslova.
- **R-L506 / R-L507:** ime „MRN.pdf“/T1 ostaje na ranijim pravilima; sam MRN bez natpisa čini carinski obrazac samo na strani sa brojevima kola (UID 1254, UID 1305) – L60.
- **P3 (R-L502, UID 3906):** CIT 7 se vezuje za posao istog voza iz imena fajla („285.1E“, „281.1E“) – ≤ 45 dana, tačno jedan kandidat, inače INTERNO; čekajući CIT 7 isto. SQL P: 42954 → 3471 (Odžaci), 42953/40113 → 4835, ETA 6714.
- **P3a:** 6713 = duplikat 6315 (voz 296) – SQL P: 6713 PRIPOJEN poslu 6315.
- **P4 (aplikacija):** forma tmpJobs – „Opšti podaci“ desno (platilac, organizator, tip, otpravna, uputna, stanice 1/2/3, status, napomena), pravac 1 i 2 levo (preuzima od / predaje, ETA, utovarno mesto, pošiljalac/primalac …), kartica „Relacija“ ukinuta (`KarticePoljaLevoDesno`).
- **F0.6 (R-L503, UID 3841):** transakcija vraćena na serveru bez uzroka = privremena greška (ponavljanje); `--cekaj-server` – ponovna obrada i zlatni skup čekaju kraj prolaza servera.
- **F0.1:** komanda `--merenje` (M1–M11, samo SELECT i čitanje logova) → `Merenje\MERENJE_<datum>.md/.json`; blok TAČNOST u dnevnom sažetku; `Pokreni-KaoServis.ps1 -Komanda merenje`.
- **A1 (O1):** vraćen A2 iz 3.3.14 – list pre overe sa KP kao prvim prevoznikom ide pošiljaocu (R62 GREŠKA); interno samo list sa r62 KP-a.
- **A2 (R-L504, O5):** teretnica drugog posla ne menja grupu ni zaglavlje posla maila. SQL A: 3969 → grupa 1 (4050), 5816 nova teretnica grupe 2.
- **A3 (R-L530, O7):** kola trećeg posla iz ranijeg obrta (odlazak pre dolaska para) ne blokiraju par – upis, noćna provera, provera posle spajanja.
- **A4 (R-L505, O4):** SQL A – 2231: kolo 31785300693-8 otkačeno, 33 kola.
- **A5 (R-L532, O9):** CIM sa nečitljivom stanicom ide na posao istog voza samo uz ≥ 80 % istih kola, inače nov posao + INTERNO sa kandidatom.
- **A6 (R-L510–R-L513, O10):** ETA/ETD sa satom iz odgovora KP-a u niti prevoznika se upisuje (posao po niti); ostali tekst KP-a ne.
- **A7 (R-L520 = R-L492):** spisak sa tačno brojem kola grupe prima se i kada r18 navodi samo prva kola.
- **A8 (R-L521 = R-L447):** OCR spisak sa manje kola od broja u imenu fajla („12wagons“) je nepotpun (API); broj kola „wagonów/Waggons/vagónov/вагони“ – L61.
- **A10:** N21 pravna napomena (disclaimer) nije događaj (R-L514); N22 broj voza iz mail-pitanja se ne upisuje, INTERNO navodi kandidata povratka šatla (R-L516, R-L517); N23 keš OCR-a po hešu slike (R-L522); N24 „Kraj: obrađeno N poruka (izveštaj za M)“ (R-L523).
- **A11 (R-L544):** prazan platilac → PRAZNO_KANDIDAT sa kandidatima (referenca/serija, isti pošiljalac i primalac, najave, relacija) – bez upisa PlatilacID.
- **A12 (R-L543):** `pravila\granicni_prelazi.csv`; granica iz relacije samo uz jednog kandidata + INTERNO.
- **A13 (R-L531):** isto mesto para i preko utovarnog mesta (Stanica2 jednog = u.m. drugog, isto u.m.).
- **A14 (R-L541, R-L542):** samo „u.m. Y“ → Y je stanica pravca, utovarno mesto prazno; „}“ iz OCR-a zatvara zagradu. SQL A: 3211 otpravna → Ruma.
- **A15 (R-L533):** F = pun, E/bez oznake = prazan voz; protivrečnost sa dokumentom → INTERNO; C12 287 ↔ 287F samo kada spisak kaže pun voz.
- **A16 (R-L540):** testovi utovarnog mesta (16 primera).
- **P2 najava (R-L545):** „Prebaci u najavu“ – utovarno mesto grupe ide u komentar najave („…, u.m. Y“; naziv iz OP_Stanice ili tekst), bez izmene dbo.
- **A9 (UID 3841):** sadržaj je već u bazi preko UID 3910 (isti prilozi); SQL A: VTK Rajka (42955) → 5105. Ponovna obrada 3841 na 3.4.0 prolazi bez greške.
- **A10 (SQL A):** lažan događaj 13823 (pravna napomena) obrisan (bkp_340_A_tmpJobsDogadjaj).
- **F0.3:** zlatni skup po segmentima `_ZlatniSkup\segmenti\S1…S9` (285 stavki, 271 potvrđeno); `Proveri-ZlatniSkup.ps1` ocenjuje i segmente, nove provere `tip_dokumenta` (S1) i `rubrika` (S2), `-SamoOceni <izlaz>`; M11 dobija tabelu po segmentima.
- **F0.4:** registar grešaka – kolone Segment (S1–S10) i Izvor (Č/M/R) za 857 zapisa, ponovljene klase na vrhu.
- **OP_933 (predlog, pokreće korisnik):** razlog istorije ISPRAVKA, `tmpJobs.PreuzimaOdID2` i `PredajeOperateruID1`.
- **Pregled koda (/code-review lokalno, 9 nalaza):** istorija NAJAVLJENO → STIGLA bez duplog reda (A5 je presekao `else if`); progutane SQL greške (kandidati šatla, nit, predlog platioca) se beleže kao prva greška transakcije – prekid posle njih nije „privremen“ (F0.6); samo „u.m. Y“ ne upisuje Stanica2 tranzitu ni iz ponovljenog maila; „druga Stanica2“ (P1) važi samo kada teretnica nije dokazano posao maila (#144); čekajući CIT 7 ne ponavlja INTERNO „više poslova“; pravna napomena bez dvosmislenih naslova („Avvertenza:“, „Nyilatkozat:“); ključ OCR keša slike uključuje `VerzijaTeksta`; A15 ne uzima goli broj iz r8 / imena fajla kao oznaku voza.

## 2026-12-16 – 3.3.14.1: utovarno mesto po pravcu (HITNO, ODLUKE 17.33)

- **B1 (OP_932):** `planiranje.tmpJobs.UtovarnoMesto1ID/2ID` (OP_Stanice) i `UtovarnoMesto1Tekst/2Tekst` (mesto van šifarnika). Ime OP_932 jer OP_930 već postoji (TeretnicaVeza).
- **B2 (agent):** „X (u.m. Y)“, „X u.m. Y“, „X um Y“, „X (U M Y)“, „X (Y)“ → stanica pravca = X, utovarno mesto pravca = Y (`PosaoIzDokumenata.ParoviUtovarnogMesta`, `UtovarnoMestoPravca`). Y više nikad nije Stanica2. Dolazak iz r10, odlazak iz r16, domaći r16 pa r10, uz naslov maila i ime fajla; CIT 7 Box 10, spisak i ponovljen mail popunjavaju samo prazno polje pravca (ručno se ne dira). Mesto u zagradi bez „u.m.“ samo kada je stanica u Srbiji i nije granični prelaz; „u.m. Y“ bez stanice → INTERNO „proveriti“; „um“ bez tačke u tekstu maila se ne prihvata (nemačka reč).
- **B3 (forma tmpJobs):** polja „Utovarno mesto – dolazak (1) / odlazak (2)“ (šifarnik) i „… – van šifarnika“ (tekst) pored stanica, kolone „Utovarno mesto 1/2“ u listi, ručna izmena kao ostala ručna polja (`TmpJobsUpiti.KoloneUtovarnogMesta`).
- **B5 (SQL):** poslovi 1729, 1730, 1852, 2295, 3211, 6309 – stanica X, utovarno mesto Y (bkp_33141_tmpJobs, bkp_33141_tmpJobsPolje).
- **R-L497:** SQL A 3.3.14 (6311) je kopirao stavke iz probne obrade sa DokumentID probnog dokumenta (40173) – brisanje Provera redova padalo na FK; prevezano na 40100 (bkp_33141_tmpTeretnicaStavke).
- Testovi preskočeni po odluci korisnika (16.12. 09:27); parser proveren na 16 primera (refleksija), upis probnom obradom UID 1077 i 1856.

## 2026-12-16 – 3.3.14: pogrešni izveštaji i podaci (A1–A6), odgovori 15.12. (O1, O4), nalazi 15.12. (D), K-200/KOL-65 iz teretnice agenta (ODLUKE 17.32)

- **A1 (R-L469, UID 3760):** tekst ugovora (naslov člana, ugovorne strane, numerisani stavovi – višejezično) bez kola i šifre stanice nije tovarni list (`LokalniCitac.UgovorZnaci`, L57). SQL A: posao 6312 obrisan (DELETE, bkp), dokument → OSTALO.
- **A2 (R-L470, UID 3784 / 3807):** KP prvi prevoznik (r16 u Srbiji, KP u r57/r7, r62 bez preduzeća i broja) = KP tovarni list i pre overe – interni izveštaj; prazna r62 = napomena „posle overe“, KP7-PLATILAC = info (`Provere.KpPrviPrevoznik`, `Motor.Kontekst.KpPrvi`).
- **A3 (R-L471, UID 3735):** vozila kao roba (NHM 8601–8606 na spisku ili u r24, broj vozila u r21, „+1 waggon“) ostaju u teretnici (`UpisUBazu.VozilaKaoRoba`). SQL A: 6311 = 7 stavki, BrojKola1 7, Duzina1 219,5.
- **A4 (R-L472, UID 3704):** red veličine mase sa skena (bruto < tara/neto, tara po kolima van 7–45 t, bruto > 140 t ili neto > 110 t po kolima) – mase se ne upisuju + INTERNO (`PosaoIzDokumenata.RedVelicineMasa`).
- **A5 (R-L473, UID 3684 / 3834 / 3837):** oznaka voza maila jednaka oznaci teretnice druge grupe istog posla nije suprotan smer (`OznakeGrupePosla`, `OznakeRelacije` – „SAD-HER 92“ = „Novi Sad-Herne 92“); ista kola u više poslova – prednost oznaci voza, pa najnovijem poslu (`IzaberiPosaoKola`).
- **A6 (R-L474):** zamena teretnice istom ili već zamenjenom teretnicom se odbija (krug 4788); dužina grupe = zbir aktivnih stavki (`OsveziDuzinuGrupe`); grupa sa brojem kola bez aktivne teretnice → INTERNO. SQL A: 1932 Duzina2, 4788, 2298 COMMIT; 1854 / 3481 / 4544 bez duplikata (izveštaj).
- **B1 (R-L475, odluka O1 15.12.):** „Šid (u.m. Kukujevci)“ = Šid; samo „Kukujevci“ = Kukujevci (`StanicaSaUm`, `GlavnaStanicaPreUm`). SQL B1: 1852 / 3489 Stanica2 → 381, teretnica 5743 StanicaOd → 381 COMMIT.
- **B2 (R-L460, odluka O4 15.12.):** spisak upisan na teretnicu posla postaje poslednji dokument posla; noćna provera računa razmak od poslednjeg dokumenta dolaska (`DatumPoslednji`), hronologija para ostaje po datumu lista (konzervativno).
- **B4 / O9 (R-L461):** šifra preduzeća van RICS 2021 – samo INTERNO „šifra nije u RICS 2021“.
- **D1 (R-L464):** mesto događaja iz teksta maila samo uz siguran naziv („Rajka“ ≠ „Rajac“); ETA na stanici van Srbije ili van šifarnika = OSTALO_VAZNO „prolaz: … – ETA …“.
- **D3 (R-L467):** dnevni sažetak – noćna provera u blokovima „spojeno“, „predlozi“, „nije spojen“; isti red iz ranijih dana = „ponovo (N dana, prvi put dd.MM.)“.
- **D5 (R-L466, UID 3836):** „ETA … 08:00 ?“ je izjava (pouzdanost −15), mesto iz prethodne rečenice („arrival … in Vrsac“); tekst maila bez ijedne stanice nije najava (napomena, bez INTERNO).
- **D6 (R-L463):** upisan ISO kod („CZ“) – bez napomene R1-ISO / R4-ISO.
- **D7 (R-L468, UID 3805):** zamenjene kolone neta i tare u redu „Ukupno“ OCR spiska prepoznate i uz razliku OCR cifara do 2 % kada je tara po kolima nemoguća.
- **D8 (R-L465):** dozvola (permission, Genehmigung, povolení, dozvola …, API ≥ 0,90) nije tovarni list ni uz „CIM“ u naslovu – bez ručne provere.
- **D10 (R-L462):** INTERNO poruke maila bez ponavljanja (`ListaInterno` – poređenje bez razmaka i „⏎“).
- **D9 (R-L476):** SQL D9 – tranzit 6316 (povratak istih 28 kola) pripojen poslu 3697 kao grupa 2 COMMIT.
- **E (aplikacija):** `frmTmpTeretnica` – dugmad „Kreiraj K-200“ i „Kreiraj KOL-65“ (Izvestaji\K200.rdlc / Kol65.rdlc, DataSet2, parametar ID; `Saobracaj.Common.TmpTeretnicaObrazac` sa kolonama dbo.SelectTeretnica); bez stavki „Teretnica nema stavki“; samo prikaz u ReportViewer-u.
- **A2 – suženje posle punog skupa testova:** „preuzeto u Srbiji“ samo po zemlji r16 (72/RS/SRB/Srbija), šifri stanice 72xxxx ili unutrašnjoj srpskoj stanici (`Provere.PreuzimanjeUSrbiji`) – granične stanice suseda (Kelebia, Tovarnik, Erdut, Dimitrovgrad, Stamora, Tabanovce, Zvornik) nisu dovoljne; izričit režim („spoljni“/„kp“) ima prednost (KP prvi samo u režimu auto). Testovi B7, T9, R62 (Pad_pravilo) i vo1621 – B7 važi za tuđi list; snimci CIM_258_1, CIM_263_1, CIM i kalibracija (Bor Teretna → Zabrze CUV, Status najave 16.11.) ažurirani namerno: R62 je napomena, odluka „interni izveštaj (KP tovarni list)“.
- **A4 – broj kola za proveru reda veličine (R-E214):** najveći broj iz r18 / r21 / spiska i reči („30 cisterni“, „24 tanks“, „Kesselwagen“) – r18 često navodi samo prva kola (`BrojVozilaURecima`).
- **B1 – stari testovi utovarnog mesta:** „X (u.m. Y)“ = X po odluci 15.12. i za Pančevo glavna (u.m. Pančevo Varoš) i Sombor (u.m. Bukovački salaši, odluka 29.11.) – potvrda za 264F je pitanje O1a; samostalno „u.m. Y“ i dalje daje utovarno mesto.
- **C3 (R-L446, O5 = A):** kolona „Dokument“ K-200 / KOL-65 (178200) nije NHM ni kada je red „T O V“ sa razmacima (`LokalniCitac.Kol65DokumentNijeNhm`, L58).
- **D4 (R-L477, UID 3780):** najava iz teksta maila uz nepročitan prilog (.doc) – svaki voz iz teksta („За 17.12.2026 г в 03:00 … 48068“) je stavka najave sa relacijom prve najave + INTERNO (`PosaoIzNajave.VoziIzTekstaMaila`).
- **C1 (R-L440, Euro Gas UID 3603):** broj kola listova grupe – list sa manje pročitanih kola od svog broja kola (r18 samo prvo kolo) broji se po broju kola lista (`UpisUBazu.KolaListovaGrupe`); A4 sa jednim poznatim kolom proverava samo odnose masa (arhiva na suvo: UID 221 bez masa posle prve verzije A4).
- **Code-review 3.3.14 (R-L480–R-L489):** NHM na K-200/KOL-65 iz `planiranje.tmpNHM` (ne dbo.NHM); `OsveziDuzinuGrupe` samo teretnice te grupe (bez Grupa NULL); D5 uslov po izvoru „tekst maila“; ETA bez šifre mesta je prolaz samo uz poznato strano mesto (`StranoMestoUTekstu` – „u Šidu“ ostaje ETA); lokomotiva 9x bez NHM vozila ostaje izvan teretnice i kada spisak nosi vozila kao robu; INTERNO kroz uslovni izraz bez ponavljanja; dozvola samo po vrsti strane; „tank container“ nije broj kola; odbijene mase ne ulaze u dalje provere; ključ reda noćne provere bez datuma i „razmak N dana“; obrazac u formi u try/catch (putanja od foldera programa).
- **Zlatni skup 3.3.14 (R-L491, stavka 3322):** D1 ne pretvara u prolaz ETA na mestu koje mail navodi kao odredište („destination Ghergani“, „Bestimmung“, „odredište“, „uputna“) – `UpisUBazu.OdredisteMaila`; prolaz ostaje samo za strane stanice na putu (Rajka).
- **Drugi pregled koda 3.3.14 (R-L493–R-L496):** kopija lista čija su pročitana kola podskup drugog primerka se ne sabira u broj kola grupe (`KolaListovaGrupe`); INTERNO za najavu iz teksta maila uz nepročitan prilog ili instrukciju ostaje (napomena samo za čist „tekst maila“ bez stanica); jedna kola – donja granica tare (7 t) i dalje važi, gornja ne (`RedVelicineMasa(..., samoDonjaGranica)`); „Tankcontainer“ / „tanks container“ nisu broj kola; NHM bez naziva na K-200/KOL-65 ostaje šifra. Otvoreno R-L492: spisak sa tačno brojem kola grupe (Euro Gas 24) se i dalje ne prima kada r18 daje samo prva kola (`SpisakMenjaPosao`).
- **C6:** test sa bazom `V3314BazaTests.C6_*` (APP1–APP3: brisanje, dodavanje, premeštanje u drugu grupu – R-L455, R-L456; probni redovi Izvor = Provera, obrisani, SELECT = 0).
- **D5 i test 3.3.13 D8_3516:** isti tekst („loaded train … in Vrsac. ETA remain … ?“) – po D5 ETA Vršac niže pouzdanosti (test prilagođen).
- Testovi `V3314Tests`, `V3314BazaTests`. Čitač L58.

## 2026-12-15 – 3.3.13: Z1 (2546), spisak i tovarni list, nacrt i konačni list, odgovori 14.12. (O1–O12), ručne izmene teretnice (ODLUKE 17.31)

- **A / Z1 (R-L442, 2546):** `UpisVoza.SamoGrupa1Spiska` – spisak tranzita ide samo u grupu 1 dok grupa 2 ne postoji (pripojen povratak 5181 je grupa 2); `ZastitaKolaIMasa` zaustavlja mase/BrojKola/NHM kada aktivne teretnice imaju više stavki od različitih kola (ista kola dvaput) i kada prazna kola (neto 0) idu preko natovarene grupe; „posao se ne menja“ samo kada se zaista ništa nije menjalo (`IshodUpisa.OznaciIzmenjen`); D4 – svaka zaustavljena invarijanta u logu i SAMOPROVERI (UID, posao, grupa, polje). SQL A (2546) COMMIT.
- **B1 (R-L443, 2231):** Excel – list bez ijednog natpisa (pomoćni list sa 31 drugim kolom) se ne sabira sa listom CIT 23 (`ExcelCitac.IzaberiListove`, L55); spisak sa ≥ 3 i > 25 % više kola od tovarnih listova grupe ne menja broj kola i mase (`SpisakPrelaziTovarniList`) – INTERNO. SQL B1 COMMIT.
- **B2 (R-L438, R-L444, voz 300):** opseg plombi sa crticom („162783-162785“) nije broj kola (L56); stanica iz rezervnog izvora (grad primaoca r4, r57) ne obara vezu sa postojećim poslom (`RezervniIzvorStanice`). SQL B2: 5814 → PRIPOJEN 4932, lažno kolo obrisano, 4932 = 31 kola / 1.848,84 t (CIT 23) COMMIT.
- **B3 (R-L439, UID 3617):** dve kopije istog lista bez pročitanih kola sa istim masama su jedan list (`IstiUIstomMailu`) – r25 se ne udvostručuje.
- **B4 (R-L445, R-L446, voz 287):** radna verzija lista bez kola i masa nije dokaz drugog obrta (`NacrtBezSadrzaja`); zaglavlje „Dokument Neto“ (K200/KOL-65) je kolona dokumenta, ne NHM. SQL B4: 3489 → PRIPOJEN 1852, VRNP 5743 1782 → 1001 COMMIT.
- **B5 (R-L440, UID 3603 Euro Gas):** CIM po grupi kola (r18 prvo kolo, r25 zbir grupe) – spisak grupe nije „tuđ“ (`ListPoGrupiKola`). SQL B5: 5813 = 24 kola, teretnice 5745–5747 u 5748 COMMIT.
- **B6:** razlog predloga tranzita bez ponovljenog „proveriti“.
- **C1 (R-L413, O1 = A):** konačni CUV/CIM sa r62 iste vrste (prazna/puna), istog obrasca i istog dana zamenjuje nacrt bez r62 i kada je broj kola drugačiji – INTERNO „nacrt zamenjen konačnim listom (21 → 12 kola)“ (`NacrtIKonacni`). SQL C1: 1932 = 12 kola / 271,2 t COMMIT.
- **C2 (O2 = B):** `Pravila\rics_2021.csv` (RICS lista UIC 2021, 1457 šifri, zamenljiv fajl) – tabela agenta se slaže sa PDF-om šifru po šifru (0 razlika); partner prepoznat po UIC broju nosi tekst „upisano po UIC broju XXXX (RICS 2021: naziv, država)“. Excel `Partnerji_UIC_ispravke_3.3.13.xlsx` (3 sigurne, 17 za proveru) – ispravlja korisnik.
- **C3 (O3):** razmak tranzita 60 → **45 dana**; odbijeni parovi (`OdbijeniParovi`, podrazumevano 2450-2451) se ne predlažu ponovo.
- **C4 (O4):** događaji iz teksta maila pošiljaoca @kprevoz.co.rs se ne upisuju (dokumenti, spiskovi i najave se obrađuju).
- **C6 (O6 = A):** polje partnera/stanice ostavljeno prazno uz kandidate → red istorije PRAZNO_KANDIDAT (do 3 kandidata, izvor); do `OP_925_PRAZNO_KANDIDAT.sql` (pokreće korisnik) razlog IZRACUNATO.
- **C7 (O7 = B):** RIV narudžbenica D248 se obrađuje kao spisak uz obavezno INTERNO „RUČNA PROVERA“.
- **C12 (O13, konzervativno):** spisak bez posla sa istim brojem voza (287 = 287F) i jednim kandidatom → samo predlog „verovatno posao X“ (INTERNO i napomena teretnice), bez automatskog vezivanja.
- **D3 (R-L441, UID 3518):** phishing po zaglavlju – ime pošiljaoca ≠ adresa, prazno To/Cc, zahtev za ponudu (RFQ) sa .xls/.xlsm/.html – dva znaka = SUMNJIV, prilog se ne otvara.
- **APP1–APP3 (aplikacija, `Saobracaj.Common\TmpTeretnicaRucno.cs`, `frmTmpTeretnica`):** brisanje stavke (RB 1…N), dodavanje stavke (poslednja, UIC kontrolna cifra, upozorenje za ista kola u drugom poslu), dodela teretnice poslu (combo, pretraga, grupa, zameni/dodaj) – zbir grupe i istorija RUCNO u istoj transakciji. Agent ne vraća kola koja je korisnik obrisao (INTERNO).
- **D5 (R-L436, posao 3702):** uzrok – pravilo „OCR varijanta iste vrednosti – zadržan tačan tekst“ (v3.0.2) uvek je zadržavalo UPISANU vrednost, i kada je ona bila OCR („SBGT26_SRBOS“), a nova verzija tačan tekst PDF-a („SBGT26_SRB05“). Sada se zadržava samo kada nova vrednost nije pouzdanija od upisane (`OcrVarijantaZadrzava`, pouzdanost iz tmpJobsPolje).
- **D6 (R-L430):** zapis TL čuva sirovu r8 (`r8s`); verzija lista traži iste grupe cifara posle OCR zamena („KP 1/26“ ≠ „KP 12/6“, „SBGT26_SRBOS“ = „SBGT26_SRB05“). Zapisi pre 3.3.13 (bez r8s) – kao ranije.
- **D7 (R-L437):** pregled testova sa fiksnim datumom – još dva testa sa Ponavljanja.Sacuvaj (rok 30 dana): V284Tests.T6_Isti_prilog… (14.11., pao 14.12.) i V300ArhivaTests (17.11., pao bi 17.12.) – vreme relativno.
- **D8 (UID 3516, 3519, 3530):** rečenica čiji je subjekat lokomotiva („Our loco is in Stamora…“, „The locomotive PSP will arrive in Vrsac around 10:00“) nije ETA/ETD/DOLAZAK/POLAZAK ni POZICIJA voza (dolazak lokomotive sa vremenom = OSTALO_VAZNO „nije ETA voza“); „ETD Herne … / ETA Decin …“ – „ / “ je granica dela rečenice, a ETA nosi svoje mesto i vreme (Děčín – strana stanica, #145 ne menja polje posla). 3525 (vezivanje ETA po niti) – nije urađeno.
- **/code-review (lokalno, 15.12., R-L450–R-L457):** APP1 – kolo koje je i dalje u aktivnoj teretnici posla se ne skida sa novog spiska (korisnik je obrisao samo dupli red); odbijen par se ne spaja ni po 1.1.1 ni kao tranzit (`SaProveromKola`); nacrt → konačni list ne prenosi mase ni broj kola nacrta; phishing po zaglavlju samo uz zahtev za ponudu sa prilogom (odeljenje + BCC nije sumnjivo), grupa „undisclosed-recipients“ = 0 primalaca; brojanje stavki bez NULL broja kola; aplikacija – grupa NULL = 1, premeštanje u drugu grupu istog posla preračunava staru grupu, mase koje nisu poznate za sva kola se ne menjaju (upozorenje), grupa bez kola → NULL; „Verovatno posao X“ na početku napomene i prepoznat bez obzira na veličinu slova (kandidat je prvi u combu). Nalaz „nacrt bez veze sa konačnim listom“ ostaje (odluka O1 – otvoreno pitanje O10).
- SQL D2 (4589: dodato kolo 37807819979-1 u teretnicu 4556) COMMIT. Testovi `V3313Tests`. Čitač L56.

## 2026-12-14 – 3.3.12: nova verzija lista sa OCR referencom, razlog predloga tranzita (ODLUKE 17.30)

- **Y1/Y2 (R-L427, UID 3451 / posao 3702):** `UpisUBazu.IstaReferencaOcr` – referenca OCR-a („SBGT26_SRBOS“) i teksta („SBGT26_SRB05“) iste posle O/0, I/1, S/5; `IstaVerzijaLista` ih poredi tako. Nova verzija zamenjuje zapis TL (nema lažnog „spisak (27) ≠ tovarni list (54)“) i osvežava referencu, ključ i mase. SQL Y2 za posao 3702 (COMMIT, `bkp_3312_y2_*`).
- **Y3 (R-L428, #154):** `OdlukaTranzita` – list bez datuma uz prijem istog dana: razlog predloga je razmak (2450 + 2451: „razmak 418 dana > 60“), ne „datum prolaza nije poznat“.
- **Code-review (R-L429–R-L431):** cifra i slovo u obe reference (simetrično), razdvajači ostaju granice („KP 1/26“ ≠ „KP 12/6“), SQL Y2b (m25 zapisa TL 3702).
- **K5e (R-L432, K31 iz 3.3.6):** događaj sa brojem voza koji je već vezan za tačno jedan aktivan posao tekućeg obrta (≤ 4 dana, R-L434) vezuje se za taj posao i kada referenca posla nije taj broj (2122 „26G742 KP/LTE“ → 1731, referenca 26X621).
- **R-L433 (arhiva na suvo, „posle T“):** stanica po pravilu reči se ne bira kada je tekst tačan naziv druge stanice koju je isključio filter države („Lukavac“ = 463 Lukavac BiH, ne 762 Lukavac Kolubarski) – polje ostaje prazno uz napomenu.
- **Drugi code-review (R-L434, R-L435):** K5e – vreme veze iz tmpDokument.Primljeno (ne vreme obrade), normalizovan broj voza, samo aktivni poslovi, šatl 4 dana, poslovi kao kandidati; pravilo reči – tačan naziv druge stanice samo za ceo tekst i stanicu van filtera. R-L430 deluje samo u funkciji (ZapisTl.Ref je već bez razdvajača – kao pre 3.3.12).
- **R-L437:** V284Tests T6/T8 – fiksni datum 13./14.11.2026 ispao je 14.12. iz roka od 30 dana (padali i na 3.3.11); vreme u testu relativno.
- **Otvoreno (R-L436, 3.3.13):** nova verzija lista osvežava kola i mase, ali ne i Referencu (3451 / 3702 – produkcija ispravljena SQL-om Y2).
- Testovi `V3312Tests` (7), `V3312ArhivaTests` (2). Čitač nije menjan (L54).

## 2026-12-12 – 3.3.11: razmak tranzita, prazna kola samo uz NHM 9922, zbir listova istog voza, pragovi sigurnosti (ODLUKE 17.29)

- **K1 (#154, odluka 12.12. 11:12):** tranzit – hronologija po prijemu (tmpDokument.Primljeno), pri istom mailu po datumu dokumenta; prijem i datum dokumenta u suprotnom redosledu → predlog. Razmak > 60 dana (`MaxRazmakTranzitaDana` u exe.config) → samo predlog + INTERNO; razmak veći od prozora obrta → napomena „razmak N dana – proveriti“ u istoriji, INTERNO i sažetku. Par dolazak/odlazak: razmak ostaje samo napomena (#26 ukinut).
- **X1 (#151):** kola su prazna samo uz NHM 9921/9922, ili CUV / „prazna“ u r21 kada list ne nosi robu (NHM) ni smislen neto (≥ 1 t po kolima) – vrsta lista (CUV, „X u kućici“) sama ne uključuje logiku praznih kola; CUV sa robom → INTERNO (UID 3180, 4812).
- **X1 (#152):** broj kola se poredi sa zbirom svih listova istog voza (grupe); drugi list istog voza sa istim ključem zapisa u istom mailu (bez r62 i kola, druge mase) dobija poseban zapis („|m:<bruto>“), pa se mase sabiraju (EXA 23628 + EXA 23629: 26 kola, 1.375,245 / 602,890 / 1.978,135 t).
- **Pragovi sigurnosti** (`Pravila\PragoviSigurnosti.cs`): vrednosti i liste reči iz appSettings (MaxRazmakTranzitaDana, PartnerSiguran/PartnerDonji, StanicaSigurna/StanicaDonji, MaseApiDonji, PravneForme, OpsteReci, PosredniciOznake …).
- **T1/T2 (#155, #156):** partner i stanica po najbližem nazivu od 0,80 uz proveru reči (pravne forme, opšte reči i posrednici se ne broje; stanica i po državi); ispod 0,80 samo predlog + INTERNO. **T3 (#157):** r25 sa API-ja od 0,60 samo uz tačnu invarijantu bruto = neto + tara. **T4:** Bar – samo približno ime stanice nije dovoljno (šifra/država).
- **A5 (#125):** nedeljni plan šatla Novi Sad – Herne (`NedeljniPlanCitac`); oznaka „SAD-HER 89“ / „HER-SAD89“ / „SAD HER-89“ normalizovana u ključ voza u `BrojVozaIzReference` i A2; posao NAJAVLJENO po vozu iz plana samo uz prekidač `PosaoIzPlana` (podrazumevano **isključen** – vidi IZVESTAJ_v3.3.11, A8).
- **X2:** Bulmarket najava (bugarski natpisi „номер на влака“, predaja operateru). **X3/X4/X6:** događaj sa delom dana bez sata nije ETA sa satom (#153), „informed late“, avizo „56535 010“, događaj bez posla → INTERNO.
- **K3 (aplikacija):** frmTmpJobs – stanje NAJAVLJENO, filter „čeka dokumentaciju“, pripojen posao, uputna po stavci u koloni Uvozna.
- **R-L397 (u commitu ec54d0d pogrešno R-L383):** šifarnik (Lazy) se posle greške konekcije ponovo učitava – ranije je ostajao prazan do restarta.
- **V4:** italijanski FS CIT 23 „distinta“ (NUM.SPEDIZIONE, mase u tonama sa tačkom, COD.ONU) – posao 4052.
- **V10:** CIT 23 sa kg i razmakom hiljada (3049; tara nije RB), red „Ukupno“ u Excelu bez masa kola završava tabelu; K14 – r57 i broj otpravljanja kao početak drugog = isti list (PRAHOVO08, 3288).
- **V12:** CIT 23 sa „GTM“/natpisom spiska nije K501 kada ime fajla nije K501; KOL-65 – izvozna/uvozna stanica iz redova spiska (UID 3080).
- **#138:** RID poslednjeg tereta praznih neočišćenih cisterni („letzte Ladung 30 1202“, „last product“, „poslednji teret“) – Kemler/UN i sa razmakom; sam četvorocifreni broj nije RID.
- **B3:** zbir stavki ≠ red „Ukupno“ – jedna INTERNO poruka sa oba broja (ranije dve protivrečne), prazna kola bez NHM → VRNP 9922.
- **D1:** stavka početne teretnice nosi DokumentID svog lista (4048). **D2:** referenca ugovora („KP 42/26“, „KP3212“) nije oznaka voza za vezu spiska (UID 2676). **D3:** dopunjena teretnica u kojoj deo natovarenih kola nema neto nije potpuna (neto 0 → nepoznat).
- **D5 (E7):** prazna r29 na nepouzdanom skenu – široko pravilo povučeno (kršilo 1.1.3), važi T11: strana ispod PragSkena → NEPOUZDANO-OCR INTERNO, iznad praga GREŠKA; r25 „tara 0“ = tara nije upisana (K5c); stanica u Srbiji iz naslova maila kada list ne daje drugi kraj (K6); citat naše poruke nije događaj (K20).
- **R2 (16 pravila iz registra):** testovi #29, #34, #51, #80, #84, #86, #111 (inicijali „G.M.I.“), #112, #119, #120, #126, #131, #133, #134 (najava na bugarskom/turskom/ćirilici; grčki/arapski/CJK → INTERNO „nepodržan jezik“).
- **F9 / R-L398:** kolona „Kod“ (šifra stanice) nije NHM kada postoji kolona NHM (VRNP 1274).
- **K5b / R-L416:** kada je izmena Neto/Tara/Bruto odbijena (zaštita kola i masa), a ranije mase krše bruto = neto + tara (> 0,5 t i > 0,5 %), polja se prazne (osim ručno menjanih) uz istoriju i INTERNO – loše mase ne ostaju.
- **D7 (#135):** prilozi spojenog posla (dokumenti obe grupe) idu u `<ID>\pravac1` (dolazak) i `<ID>\pravac2` (odlazak); komanda `--pravci-priloga [--suvo]` premešta postojeće priloge (pokreće korisnik; prvo `-suvo`).
- **R-L414:** isti CUV u dva obrasca (K14) – OCR šum ispred r62 („[@2)“) se ne računa, kopija strane drugog obrasca je primerak (PRAHOVO08 neto 1.089,3 t, ne dvostruko).
- **R-L415:** CIT 23 sken u kg – mase u redu ispod broja kola i bez razmaka za hiljade („51950“); PRAHOVO tara stavki 474,7 t (ranije 186 t).
- **R2 #34:** CIT 7 koji 30 dana čeka svoj list uklanja se uz INTERNO (ranije tiho).
- **/code-review (lokalno, 10 nalaza, R-L417–R-L426):** evidencija izlaska tranzita po istoj hronologiji kao odluka; pražnjenje masa na poslu u najavi uz POSLE_NAJAVE; stanica po pravilu reči prolazi sinonim i graničnu varijantu; dvoznačne reči dela dana samo iza datuma; težina najave u kg nije tona; drugi list istog ključa samo uz usklađene mase i bar dve različite; izbor Uvozne korisnika ima prednost nad uputnom stavke; KOL-65 zemlja samo poznata šifra; datum plana dd.MM pre invarijantnog; PartnerSiguran/StanicaSigurna iz config-a.
- **Zlatni skup:** nova vrsta stavke `dogadjaj` (polja događaja, `uz_dokument`, `nema`).
- **Čitač L49 → L54** (keš rezultata se osvežava). SQL ispravke 3.3.11: F1, F2, F3, F9, F10b, F12, F19, F20, F21 (`Saobracaj\Planiranje\SQL\Ispravke\Ispravka_poslova_3.3.11_F*.sql`); F16 samo predlog.

## 2026-12-12 – 3.3.10: tranzit po 1.1.1, stanice premeštene teretnice, događaji (strana stanica, priloženi mail, tuđi voz), .odt, zaštita probnih podataka (ODLUKE 17.28)

- **C1 (#16, 1.1.1):** tranzit istih kola u suprotnom smeru (≥ 80 %, uzajamno jedini kandidat, prvi prolaz pre povratka, ne istog dana, bez evidencije izlaska i bez zaštite NajavaID / ručno) spaja se u upisu i u noćnoj proveri istom funkcijom (SpojiTranzite): povratak postaje grupa 2 prvog posla (zapisi TL Smer 2, teretnice grupa 2 + stanice), drugi posao PRIPOJEN (ne briše se). Stanje grupe 2 tranzita sa povratkom = STIGLA i ostaje pri sledećem dokumentu (TranzitObaSmera, PovratakTranzitaOstaje). Inače predlog + INTERNO kao do sada.
- **S2 (#148):** teretnica premeštena spajanjem (SpojiPoslove, PonovoParPosleCit7, tranzit) dobija stanice novog posla (StaniceTeretnicePosla; ručno menjana teretnica se ne dira); povratak tranzita – deo puta obrnut (Stanica3 → Stanica1).
- **S10:** noćna provera navodi već spojene parove („VEC SPOJENO …“), bez ponavljanja spajanja istog prolaza.
- **C3 (#14):** pri upisu teretnice – kola aktivna u drugom aktivnom poslu (≥ 80 % manjeg skupa, bar 2 kola) → INTERNO „ista kola u dva posla“ (KolaAktivnaUDrugomPoslu).
- **S3 (#149):** najava nalazi posao iz dokumenta bez kola (radna verzija lista) i kada je dokument stigao od 3 dana pre maila najave do 3 dana posle predaje (4836 CIM 297F ↔ najava 4931).
- **S4 (#150):** brisanje tmp podataka samo za Izvor tačno „Alat“ ili „Provera“ (nepoznat naziv bi NormIzvor pretvorio u Agent) – inače izuzetak.
- **S5:** greška jednog priloga (Defender „file contains a virus“) navodi fajl, dokument, UID i posao (WARN + INTERNO); ostali prilozi se i dalje snimaju; Defender se ne dira.
- **S6:** OpenDocument tekst (.odt) se čita – content.xml (pasusi, tabele, liste) → Word dokument (DocIO) → PDF; neuspeh → ručna provera sa razlogom. **Verzija čitača L48.**
- **S7:** rečnik PDF primera – šifre carinskih dokumenata u r9 (820 T1 / T2 / T2L, tranzitna, EX1) i oblik MRN (26RS…, 26BA…, 26SK…) nisu nepoznate reči.
- **E1 (#145):** ETA/ETD/predaja menja polje ETA posla samo za prepoznatu stanicu sa Drzava = SRB i pouzdanost ≥ 60; strana stanica / bez mesta → samo napomena u istoriji.
- **E2 (#146):** priloženi mail (message/rfc822) – naslov i telo se čitaju kao mail (vremenski događaji iz njega pouzdanost ≤ 55); oštećena kola / slanje u radionicu (workshop, repairs, TVB, oštećena kola, isključena iz saobraćaja) → KOLA_ISKLJUCENA sa brojem kola, i kada je rečenica molba.
- **E4 / E6 (#147):** rečenica o tuđem vozu („vlak drugog operatera“, „other operator's train“) se preskače; „spreman za polazak“ → OSTALO_VAZNO (nije POLAZAK); BROJ_VOZA se ne uzima iz rečenice sa datumom više od 2 dana pre maila.
- **E5:** „confirm take over in Subotica, 13.12 at 02:00“ → ETA „predložena predaja – traži potvrdu“ (pouzdanost 50; ne menja polje ETA posla).
- **B6 / E3:** „… train … is in Piatra Olt“ → POZICIJA; „ETA Vrsac: 12.12.2026 night“ → ETA kao datum + deo dana („12.12.2026 noć – bez sata“, bez izmišljenog sata, pouzdanost ≤ 50).
- **C4 (#98, J2):** KP7-INFO (platilac za deonicu SRB nije KP) samo INTERNO – pošiljaocu ni kao informacija.
- **V12 (#142):** domaći K501 je uvek KP pošiljka – NIJE-KP / KP-NESIGURNO se na K501 ne primenjuju.
- **B5:** spisak koji samo dopunjuje teretnicu, a neto istih kola se razlikuje > 1 % → INTERNO sa obe vrednosti (zadržani spisak ostaje upisan).
- **Posle /code-review (8a75e98):** spajanje tranzita proverava ista kola u trećem poslu (tačka čuvanja, ROLLBACK + INTERNO); ETA povratka → ETA2; grupa 2 tranzita STIGLA samo uz tranzitni list smera 2 (pogrešno pročitan odlazak nije povratak); nov list povratka (drugi ključ) ide u grupu 2 po zamenjenim granicama; stavke povratka čuvaju izvoznu/uputnu lista povratka; najava – posao bez kola samo uz poznatu i istu drugu stranu relacije; događaji priloženog maila bez BROJ_VOZA / ID_NAJAVE, svi ≤ 55, datum priloženog maila.
- **Testovi:** V3310Tests (S1–S7, S10, C1, C3, C4, E1–E6, B5, B6, V12, R2 #101/#114/#121/#132, CR – ispravke posle pregleda). Snimci Kalibracija/Primeri ažurirani (7 mailova: KP7-INFO → INTERNO, C4). Zlatni skup: 1698 Vt 0033 je grupa 2 tranzita Vt 0072 (C1, hronologija dokumenata).
- **SQL (COMMIT 12.12.):** Ispravka_poslova_3.3.10_F14_F15_F17.sql – teretnica 4515 stanice 276 → 52 (F14), 4931 pripojen 4836 (F15), ETA1 3473 = 10.12.2026 15:00 (F17); rezervne kopije planiranje.bkp_3310_*.

## 2026-12-11 – 3.3.9: posao iz najave, jedna teretnica grupe, voz 291 / 3697 / GG058+059, instrukcija za utovar (ODLUKE 17.27)

- **V1 / V15 / V6 (#139, voz 291 u poslu 3488):** listovi sa različitom Stanicom2 nikad nisu isti voz u mailu; jaka veza po ključu je samo pun r62 – „ref:“, „sadrzaj:“, „list:“ i „r62x:“ prolaze proveru drugih stanica i drugog obrta; prazan i natovaren list sa različitom uputnom (otpravnom za dolazak) nisu isti voz (CUV „za dva vagona“ Sl. Brod ≠ CIM 291 Revere); isti natovaren list bez pouzdane r62 prepoznaje se po masama (neto ≥ 10 t, sve tri mase ± 0,05 %, isti obrazac/grupa/datum) – skenovi 3002 (r8 „7“) i 3027/3028 (291F) su jedan list; posle odbijene veze traži se sledeći kandidat verzije lista (ne isti).
- **V7 (#140):** kopije istog CUV-a bez r62 i bez brojeva kola (isti obrazac, roba, broj kola > 1, stranke, vrsta, reference i datumi isti ili prazni) su jedan list – 28 kola, ne 84.
- **#144:** teretnica koja je stigla uz list drugog posla premešta se samo uz sigurnu odluku (OdlukaPremestanjaTeretnice), inače INTERNO.
- **A – posao iz najave (N1–N5, PosaoIzNajave = true):** najava iz priloga (Najava, Excel obrazac „PROMJENA PODATAKA / train announcement“) ili iz teksta maila bez priloga (ne RE/AW/Odg/SV, tekst do prvog citata) otvara posao NAJAVLJENO (grupa po smeru: otpravna u Srbiji → odlazak, uputna → dolazak, obe → DOMACI, nijedna uz granicu → TRANZIT; minimum stanica/granica u Srbiji i datum, broj voza ili broj kola), napomena „iz najave – mail (UID, pošiljalac, datum, izvor)“, ključ „najava:…“, polja najave pouzdanost 50 (dokument ih prepisuje), ETA samo sa satom; INTERNO „Nov posao … iz najave – čeka dokumentaciju“. Postojeći posao iste relacije ±3 dana (ista nit > iz najave > iz dokumenta; drugi broj voza isključuje) se menja (istorija NAJAVA_IZMENA, posao iz dokumenta samo prazna polja); otkaz → OTKAZANO + INTERNO. Prvi dokument istog voza (N5) dopunjuje posao NAJAVLJENO (istorija „NAJAVA → dokument“, kola > 10 % razlike INTERNO, više kandidata INTERNO). Nedeljni plan (WEEK nn) samo INTERNO (3.3.10).
- **V13 (#108):** instrukcija / specifikacija za utovar („LOADING INSTRUCTIONS“, Verladeanweisung, istruzioni di carico, instrucțiuni de încărcare, rakodási utasítás, uputstvo za utovar) – Word/Excel obrazac CIM-a uz takav naslov nije tovarni list (nema provere rubrika ni „potrebne ispravke“); tekst maila je najava (loading station, loading date „17/12“, wagons, max. gross weight) → posao NAJAVLJENO.
- **B1 / V5 (#136, #141):** drugi spisak istog voza i grupe (druga kola, zbir ≤ broj kola grupe, prva teretnica nije početna iz r18/r21) dopunjuje postojeću teretnicu, uputna po stavci; i posle svih spiskova maila – naknadno povezan spisak se dopisuje u jedinu drugu aktivnu teretnicu grupe (stavke se premeštaju, spisak ostaje kao zamenjena teretnica). CIM bez broja voza dobija broj voza sa spiska istog maila ili dosijea sa istim kolima (GG058 / GG059 → voz 46960 = jedan posao, 30 kola, jedna teretnica); dva CUV-a istog broja voza su jedan voz.
- **B2:** spisak maila bez sigurne grupe ide u grupu po znacima (broj kola, tara ± 1 %, prazno/puno); bez znaka – teretnica bez grupe + INTERNO, nikad grupa 1 po podrazumevanju.
- **B4:** „Par poslova … nije spojen“, „Predlog para …“ (osim tranzita) i „više kandidata za par“ nisu bitan INTERNO – mail „Ažuriran posao“ bez izmena se ne šalje; te poruke ostaju u noćnoj proveri i sažetku.
- **V2:** r62 lista po kolima → polje „Dokument“ stavke teretnice (broj otpravljanja, 6 cifara; kola na više listova se preskaču; menja se samo prazno ili podrazumevano).
- **V3:** RID iz r21 lista na kola tog lista; RID grupe na sva kola samo kada grupa ima jedan NHM/RID; samo prazna polja.
- **Testovi:** V339Tests (V1/V15/V6/V7, #144, B1, B2, B4, V2, V3, V5, V13, A N1–N5).
- **V14 (4549 / UID 3102):** CIT 23 KP obrazac sa tarom u tonama („Tara kola 23,3“, Ukupno 675,70) – tara po kolima, kola prazna; tara iz kolone tone je jedina decimalna vrednost reda > 0, a tabela je zatvorena samo uz potvrdu reda zbira (inače API).
- **R-L377 / R-L378 / R-L379 (zlatni skup 11.12.):** tara u tonama bez reda zbira ne zatvara tabelu (947 GG054: 13 od 15 kola – API); natovaren spisak u tonama (neto 84,21 + tara 34,8, UID 1766) nije spisak praznih kola; ključ po referenci koja je broj voza (ref:284F|231|480) ne odvaja drugi obrt u nesigurnoj zoni 3–4 dana (3.3.6 K8), a voz 291 (6 dana) ostaje drugi obrt.
- **R-L380 / R-L381 (zlatni skup 11.12.):** teretnica bez stavki (ispražnjena spajanjem spiskova #136) nikad nije stara verzija po ključu (GG058 + GG059 = jedan posao, 30 kola); tara u tonama upisuje samo taru i oznaku praznih kola – neto 0 i bruto = tara računa spisak praznih kola, pa „samo CIT 23“ (UID 1778) ostaje grupa 2.
- **R-L382 (zlatni skup 11.12., 1772+1778):** opšta tabela kola koja zameni kola spiska preuzima NHM, RID, seriju i oznaku praznih kola sa ranije pročitanih istih kola – spisak praznih kola zadržava VRNP 9922 i ne zamenjuje natovarenu teretnicu grupe 1. **Verzija čitača L47** (keš priloga ima verziju u ključu – stari rezultati se ne koriste).


## 2026-12-10 – 3.3.8: početna teretnica iz r18/r21, partner po najbližem nazivu, instrukcija za CIM, spisak kao deo voza (ODLUKE 17.26)

- **B1 (AU1):** početna teretnica iz r18/r21 svih listova grupe (prioritet 7, najniži) kada grupa nema spisak i pročitan je tačan broj kola; mase po kolima samo kada list ima jedna kola. CIT 23 je zamenjuje i potvrđuje; razlike (kola, mase) idu u INTERNO. Broj kola ≠ BrojKola grupe → INTERNO „nije upisana“.
- **B2 (AU2):** partner po najbližem nazivu – opisni dodaci („Ker. és Term.“, „Kereskedelmi és Termelő“, Handels, Trading …) se uklanjaju; jedan kandidat 0,70–0,85 (sledeći bar 0,05 niže, iste reči naziva) se upisuje uz napomenu i INTERNO „Partner upisan po najbližem nazivu“; ispod 0,70 ili dva bliska kandidata – prazno.
- **C1:** natovaren spisak bez lista u mailu, a kola su drugi deo voza postojećeg posla (list posla bez brojeva kola istog broja kola i neto ±0,5 %, ili ista kola u teretnici; iste stanice; zbir ≤ BrojKola grupe) – dopunjuje aktivnu teretnicu posla (3703: 11 + 10 = 21), ne pravi teretnicu bez posla.
- **C3:** spisak predaje (SŽ „Poročilo o prehodu“, Übergabe, handover) – tekst INTERNO po vrsti; „nedostaje CIM“ samo kada grupa 2 nema list; broj voza iz predaje je događaj BROJ_VOZA.
- **C4 / W9:** događaj bez posla – stanica događaja + partner posla naveden u mailu, samo otvoren posao tekućeg obrta (tačno jedan), inače kandidati u INTERNO.
- **W1:** instrukcija / nalog za CIM (Instrukcije za CIM, Instructions for CIM, Versandauftrag, Frachtbriefdaten) je uputstvo – ne proverava se po rubrikama, ništa pošiljaocu, ne otvara posao; INTERNO „Instrukcija za CIM“. Prepoznaje se i po imenu fajla sa greškom u kucanju ili na mađarskom („CIM instukció“, utasítás) – pre čitanja tabelarnog CIM-a i K501 (UID 2885/2912); čitač L44.
- **W2:** država skraćenicom ili ISO šifrom na kraju adrese („RS BiH“, B&H, HR, HU) je država – upozorenje, ne GREŠKA.
- **W5:** spisak bez lista – posao kojim su kola ušla prvo po brojevima kola (≥ 80 % kola u otvorenom dolasku), pa po stanicama; teretnica bez posla i prilog van foldera posla su bitan INTERNO (šalje se).
- **W6:** nesigurna r9 (OCR < 0,90, bez API-ja) uz priložen spisak ne daje G3/X9/X20 – samo INTERNO.
- **W7:** posle upisa maila `Izmenio = CimProvera` za svaki posao koji je mail izmenio.
- **E4 (AU5):** započet, a nezavršen mail (pad procesa) daje INTERNO „Obrada prekinuta: UID, naslov, razlog“ odmah, ne tek posle trećeg pokušaja; ponavlja se u sledećem krugu.
- **E5 (AU7):** spisak usklađen sam sa sobom (bruto = neto + tara) ne odbacuje se zbog r25 drugog reda veličine („011100 tons“ → 11,1 t); upisuje se CIT 23, razlika ide u INTERNO.
- **R-L363 (nađeno u zlatnom skupu 9.12.):** CIM voza 07 ALRO (UID 2863, r62 nečitljiva) upisan kao nova verzija posla 2546 voza 06 – veza po ključu „ref:KP4226|391|1350“ (referenca = broj ugovora) preskakala je proveru drugog obrta. Veza po referenci koja nije broj voza je sada slaba veza (provera drugih stanica i drugog obrta); referenca = broj voza (284F) ostaje jaka veza (3.3.6 K8).
- **R-L364 (nađeno u celoj arhivi 10.12.):** „CUV_Instrukcie_ Prahovo - Bratislava Pálenisko.pdf“ (popunjen CUV K-505, 229 sidara) proglašen je instrukcijom zbog „Instrukcie“ u imenu – posao nije otvoren (3.3.7: posao 3979). Ime fajla više ne čini uputstvo od strane sa naslovom obrasca tovarnog lista (natpis u zaglavlju i Excel instrukcija važe kao do sada); čitač L45.
- **Snimak kalibracije (namerno):** Lukavac02 – G3 samo INTERNO (W6); „koks za Bor“ i „predaja ID 1657“ – R4 sa ISO šifrom države je upozorenje R4-ISO (W2).
- **Prenosi se u 3.3.9:** N (posao iz najave, AU3), E2 (pravac1/pravac2), E3 (automatsko spajanje tranzita), ostatak E7.

## 2026-12-09 – 3.3.7.1: noćna provera parova = upis pri obradi (ODLUKE 17.25)

- **A1:** jedna odluka para za upis pri obradi i za proveru posle upisa / noćnu proveru – datum grupe je datum dokumenta, bez njega datum prijema (teretnica, pa list posla; pri upisu datum prijema maila); dolazak posle odlaska istih kola = sledeći obrt (3710 + 1794); bez poznatog datuma nema spajanja; evidencija izlaska i iz teretnica drugih poslova (≥ 80 % istih kola, datum između) i za vreme upisa; posao bez zajedničkih kola nije evidencija (3481 za 2023 + 3495).
- **A2:** šatl sa istim kolima u drugom obrtu – noćna provera ga ne spaja sama: predlog + INTERNO „noćna provera i upis se ne slažu: …“.
- **A3 (Q1):** neto upisan kao masa robe tovarnih jedinica ne menja kasniji spisak bez mase robe (UID 2791 → 3710: 624,392 / 867,722).
- **A4:** komanda `--nocna-provera-suvo [--izvor Agent]` – noćna provera nad bazom sa ROLLBACK-om (9.12.: spojilo bi samo 2023 ← 3495; 3710 + 1794 i 3209 + 2157 odbijeni hronologijom).
- **A5:** red „Noćna provera parova“ i dnevni sažetak nose ceo tekst svakog spajanja i predloga iz jednog spiska (bez odsecanja).
- **A6:** prilozi ranijih mailova se premeštaju samo za poslove koje mail menja; spisak premeštanja u log/analizu, ne u INTERNO.

## 2026-12-09 – 3.3.7: pravilo para 1.1.1, pripojen posao ostaje, mase 0,5 %, RID bez OM, ETA po pravcu, jedan CUV u dva šablona (ODLUKE 17.24)

- **A (noćno spajanje):** par se spaja samo kada su oba posla jedan drugom jedini kandidat (A1, bez obzira na redosled); noćna provera ne spaja zaštićene poslove (A2); pripojen posao se ne briše – StanjeGrupe1/2 = PRIPOJEN, `PripojenPoslu` (OP_931), napomena i istorija na oba posla (A3); spajanje u tački čuvanja transakcije – ista kola ne smeju ostati aktivna u dva posla, inače ROLLBACK spajanja + INTERNO (A4/A5); spajanja i predlozi noćne provere u dnevnom sažetku (A7).
- **K-PAR (1.1.1):** dolazak i prvi sledeći odlazak iste Stanica2 sa ≥ 80 % istih kola = jedan posao, u svim kombinacijama prazan/pun; dva posla samo uz evidenciju izlaska (dokument istih kola između); oznaka voza, referenca, ID najave i r15 su samo potvrda (B12 ukinut); bez brojeva kola – predlog para. Tranzit istih kola u suprotnom smeru – predlog para + INTERNO (automatsko spajanje tranzita: 3.3.8). Poruka para sa nazivom Stanica2 (V5).
- **Mase (1.1.2, K-MASA):** CIT 23 merodavan kada je zatvoren; razlika prema r25 > 0,5 % → INTERNO sa obe vrednosti. Nedosledan red „Ukupno“ (zamenjene kolone) – zbir po kolima (K5). Spisak sa kontejnerima ispod kola: neto po kolima = roba + tara kontejnera (K23). Tara praznih iz r18/r21 kada r25 nema cifara (K26), bez R25-MASA (K30). Grupa STIGLA bez masa i spiska → bitan INTERNO „čeka CIT 23“ (V4).
- **RID (1.1.6, K-RID):** agent nikad ne piše OMBroj; RIDBroj u obliku „Kemler/UN“ (85/2031), bez Kemlera samo UN; klasa i PG u napomeni; r23 bez UN broja i bez RID robe je samo info (K10).
- **R62 (1.1.3, K-PRAZNO):** država r62 mora odgovarati šifri preduzeća (tabela RICS, `Pravila\RicsKodovi.cs`); prazna r62 = GREŠKA na svakom listu.
- **Spiskovi:** oznaka voza presuđuje između spiskova; spisak ranijeg obrta (> 4 dana) se ne vezuje (V1, voz 288); broj kola iz r21 „28 SZ RIV“, „24 / WAGON“ (V2, K26); T1/T2/TAD/MRN/EAD fajl nikad nije spisak kola (V3); lokomotiva 9x nije stavka (K21); oznaka dokumenta nije broj kola (K3a); odbačena kola i razlika broja kola – bitan INTERNO (K29); uputna stavki po spisku teretnice (K24, GG060 Sindos / GG061 Thriasio).
- **K14 (UID 2205 / 2279):** isti CUV u PDF-u pročitan po dva šablona (K-505 i CIT) – ista r57, r62 jednog je početak r62 drugog, bez drugih kola i masa – jedan list i jedan posao; merodavno je čitanje sa više sidara (čitač L43). Spisak voza (27 kola) se naknadno ne vezuje za posao jednih kola (spisak ≥ 3× veći, većina kola nije u poslu).
- **Partneri i platilac:** znak para „primalac = pošiljalac“ samo sa stvarnim primaocem r4 (K28); „L Q A d.o.o.“ = LQA (K9); „KP SRB 8957“ uz deonicu SRB = broj ponude (K8); zapis platioca van r7 – INTERNO (K-R278); zemlja rečima u adresi – upozorenje (K16).
- **Granice (K7, odluka 7.12.):** 277 Prijepolje teretna nije granični prelaz; prelaz prema Crnoj Gori je Vrbnica gr. (802).
- **Posle najave (K4):** NajavaID ne zaustavlja ažuriranje broja kola – posao se ažurira i označava (M).
- **ETA (K2, K17, OP_931):** ETA1 (dolazak) / ETA2 (odlazak) po srpskom vremenu; noviji mail važi; forma prikazuje ETA po pravcu umesto ETD.
- **Ostalo:** nesigurna vrsta sa praznim kolima = CUV (K27); „neto:1309.300,00“ je smislen token (K11, čitač L42); događaj se ne vezuje za posao oznake voza suprotnog smera (K18); prekid sandučeta – zapis van maila `UPOZORENJE_yyyyMMdd.txt` (+ EventLog kada izvor postoji) i upozorenje o oporavku (K12).
- **SQL:** `OP_931_tmp_Pripojen_ETA.sql`; `Ispravke\Ispravka_poslova_3.3.7.sql` (F6, F9, F11–F15, F17, F19–F23, F25–F28; bkp_337_*); `Ispravke\Sinonimi_3.3.7.sql` (K15: DP WORLD → 3366, BORSODCHEM → 1670).
- **Prenosi se u 3.3.8:** N, K25 (fascikle priloga), automatsko spajanje tranzita, K6, K13, K19, K20, K22, K31, drugi deo K5, F10, F18, x64.

## 2026-12-07 – 3.3.6: pad procesa i memorija, dupli poslovi i tuđe teretnice, broj kola, platilac, RID, izmene posle najave, napomena korisnika (ODLUKE 17.23)

- **A (UID 1973 – pad procesa):** uzrok je pad nativnog Tesseract-a (AccessViolation u `classify_word_and_language`, str. 11 skena CIM-KUMUR), ne memorija; .NET 4.x ga ne hvata pa proces nestaje. Svaki poziv OCR-a sada hvata pad nativne biblioteke, odbacuje Tesseract mašine i baca običnu grešku – strana ide drugim putem (PDFium / API) ili ostaje nepročitana, ostali prilozi se čitaju.
- **A2 (UID 2250 – memorija):** x86 exe ima oznaku LargeAddressAware (4 GB na 64-bitnom Windows-u; `Postavi-LAA.ps1` posle build-a); slike strana i unutrašnje slike se oslobađaju odmah (GDI curenje po strani); stvarni nestanak memorije (OOM uz veliku zauzetost ili drugi put u prilogu) prekida samo taj prilog – ručna provera, bez ponovnog OCR-a, bez upisa u keš; ostali prilozi se čitaju.
- **A3 (bezbedni režim):** prilog koji se čita upisuje se u stanje poruke pre OCR-a; posle pada procesa sledeći pokušaj taj prilog preskače (INTERNO, ručna provera), ostatak maila se obrađuje.
- **B:** neobrađen mail (pad procesa / ručna provera) je na tri mesta – INDEKS, SAZETAK („Nisu obrađeni“) i dnevni sažetak („GREŠKE OBRADE“ sa pošiljaocem i prilogom pri padu).
- **C (phishing):** dodatni znaci – naša adresa u naslovu spoljnog pošiljaoca („Email address confirmation for priprema@…“), najavljen prilog bez priloga, „Re:/Fwd:“ bez veze sa prethodnom porukom, potvrda e-mail adrese (višejezično); pošiljalac iz Return-Path kada je From neispravan. Pregled poslednjih 600 mailova arhive: samo 2461, 2005, 1976 (svi stvarni) – 0 lažnih.
- **D (događaji):** „after arrival“, „will arrive“, „posle/po dolasku“, „nach Ankunft“… nikad nisu DOLAZAK (D2); DOLAZAK sa mestom bez vremena u rečenici dobija vreme maila (D3); „Arrived Carpinis 21:54“ – mesto iza „Arrived“ ima prednost nad relacijom, mesta van mreže (Carpinis, Stamora Moravita, Busca) se upisuju kao tekst (D4); OSTALO_VAZNO samo iz naslova („urgent“) bez vremena i mesta nije događaj (K5b); stanica od dve reči („ETD Niš ranžirna: …“) je mesto (K5d).
- **E1 (R-L278):** r18/r21 upućuje na spisak kola („wg. wykazu wagonowego“, „siehe Wagenliste“), a spisak sa robom/NHM nije pouzdano pročitan (nema spiska iz Excela/Worda; spisak iz PDF-a ili OCR-a bez NHM = nepročitana kolona robe) – R21/R24 samo INTERNO, nikad GREŠKA pošiljaocu; Excel spisak bez NHM ostaje GREŠKA R24 (HER-SAD 80/81). KP7-PLATILAC sa r7 skena pročitane < 90 % (bez API potvrde) – samo INTERNO, sa pročitanim tekstom (K4).
- **E2 (R-L279, GG055 + GG057):** teretnica nastala iz zahteva za OM broj nikad nije „stara verzija“ pravog spiska – pravi spisak je nova teretnica, zahtev ostaje bez posla (tara 644,39 umesto 321,95).
- **E4 / Q1:** CIT 23 nepotpun (kola bez tare/neta, zbir ≠ „Ukupno“), a r25 ima neto (bez sukoba sama sa sobom) → mase iz r25 + INTERNO „CIT 23 nepotpun/nesiguran – mase iz r25“ (HER-SAD 89: 1.035,293 t). Tovarne jedinice (prikolice, kontejneri): neto posla = masa robe, tara = bruto − masa robe (SAD-HER 88: 759,138 t; SAD-HER 80: neto 479,626, tara 882,014 – testovi R_E198 i SAD_HER_80 ažurirani). NHM2 18249 posla 3495 je ID šifre 4421 (proizvodi od drveta) u planiranje.tmpNHM – najčešći NHM po tovarnim jedinicama, ispravno. K9.4/J7: platilac iz r7 kada ponuda glasi na drugog partnera (test V292 ažuriran).
- **E5 / E5a / E5b (platilac, mase):** KP7-INFO navodi platioca, a PlatilacID ostaje prazan → uvek INTERNO sa razlogom (LQA postoji u Partnerji); rečenica platioca se seče na sledećoj deonici („, für MAV strecke ist …“) – platilac druge deonice se ne upisuje (2070 → Budamar South); upisana masa robe 0 na CIT 23 (kola na sopstvenim točkovima) se prepisuje kako piše – „pre utovara“ samo kada kolona mase nije upisana.
- **E7:** prozori obrta šatla na jednom mestu (≤ 3 dana isti obrt, > 4 dana drugi obrt); između 3 i 4 dana se ne spaja – INTERNO (pitanje P20).
- **K1 / K1.3 / L5 (UID 2105):** oznaka obrasca („CIT 23“, „K-200“, „KOL-65“) nije broj kola; kola druge serije/zemlje sa ispravnom kontrolnom cifrom se ne odbacuju kada su na spisku iz Excela/teksta PDF-a istog maila ili kada spisak sa njima ima broj kola tovarnog lista; broj kola koji nije ni broj sa lista ni broj stavki se ne upisuje (INTERNO). 2105 → 18 kola, 18 stavki, 1.312,58 / 462,94 / 1.775,52.
- **K2 / Q2:** cilj sinonima GRANICA (Bijelo Polje / MNE → 277 Prijepolje teretna) je granica i kada u OP_Stanice nema oznaku GranicniPrelaz.
- **K3:** poruke istog upisa se slažu sa upisanim stanjem – platilac nađen preko ponude nema „Platilac nije upisan“.
- **K6.1:** opšti naslov maila („RE: Status najave“, bez cifre) nije referenca teretnice.
- **K7 / K7b:** dnevni sažetak – predlozi i spajanja parova „pri upisu“ i „noćna provera“ odvojeno (isti izvor kao log); par samo po istoj Stanica2 bez ijednog znaka više nije „predlog para“.
- **K8.1 / K8.3 / L2 / L3 (dupli poslovi):** nesigurno pročitana r62 (< 0,90) nije ključ drugog lista; pre otvaranja novog posla traži se posao iste Stanica2 čija ista grupa već postoji (≥ 80 % istih kola ili isti broj voza) – nova verzija, ne nov posao (voz 284 → 2295, Futog → 1857, Surčin → 2612); teretnica se ne prebacuje sa posla koji je ima (L3.2).
- **K9 / K9.4:** UIC kod prevoznika („13.3 3212 KP - 2178 HŽC“) nikad nije broj ponude; kada r7 jasno navodi drugog platioca za deonicu SRB nego ponuda – upisuje se r7 + INTERNO (J7).
- **L4:** spisak drugog voza (K200 27 kola) uz CUV jednih kola nije spisak tog lista – samo dopunjuje teretnicu posla koji ima ta kola.
- **L8:** CIT_23.xls – format ćelije sa doslovnim ciframa („37 80 932 “ + broj) daje broj kola.
- **M (posle najave):** izmena polja, teretnice ili dokumenta grupe koja već ima NajavaID → oznaka `IzmenjenoPosleNajave1/2`, istorija „POSLE_NAJAVE: najava N“, INTERNO „uskladiti najavu ručno“; spajanje para postavlja oznaku; dnevni sažetak „AŽURIRANO POSLE NAJAVE“. Forma frmTmpJobs: boja reda, natpis sa izmenama i dugme „Najava usklađena“ (briše oznaku, upis u istoriju).
- **O (napomena korisnika):** kolone `NapomenaKorisnika1/2` (nvarchar(1000)); agent ih nikad ne piše; spajanje para ih prenosi (obe – spojen tekst „[iz posla N]“ + INTERNO). Forma: polja „Napomena – dolazak / odlazak“, kolona na listi poslova.
- **P (RID):** jedan prepoznavač (`Pravila\RidPrepoznavac.cs`) za r21, r23, spisak (kolona Kemler/UN), K501: „33 UN 1203“, „33UN1203“, „УН 1203“, „33/1203“ (samo u RID kontekstu); nikad datum, ponuda, r62, broj kola.
- **Q3:** zahtev za OM broj popunjava prazne RIDBroj/OMBroj grupe posla iz Kemler/UN po kolima („UN 1203 Kemler 33“) + INTERNO.
- **Q4:** prilog bez imena – vrsta po potpisu sadržaja (PDF, xlsx/docx ZIP, slike) i ime sa nastavkom; prosleđena poruka (message/rfc822) dobija ime po naslovu.
- **Q5:** nesigurne strane u fajlu koji je razvrstan kao CMR/carinski/faktura (bez tovarnog lista) nisu znak CIM-a – „Zaduženje ID …“ sa TAD/dostavnicom bez CIM-a ima isti ishod (bez ručne provere).
- **Čitač L40** (keš rezultata čitanja se obnavlja).
- **SQL (šema):** `OP_929_tmp_PosleNajave_Napomena.sql` (izvršen 7.12.). Ispravke podataka: `Razdvajanje_2296_3.3.6.sql`, `Razdvajanje_1851_(2290)_3.3.6.sql` (F1–F2).
- **Testovi:** V336Tests; zlatni skup + 2105, 1112/1591/1598 (GG + zahtev za OM), 2375/2402/2466 (SAD-HER 88), 2384 (HER-SAD 89), 2169/2199/2209/2212 (voz 284 – nova verzija posla 1617), 2261/2271 (Surčin – posao 1805); HER-SAD86 (1116) Neto1 1.021,5 → 781,688 (Q1, masa robe). Ažurirani testovi (namerne izmene): R_E198, SAD_HER_80 (Q1), V292 ponuda drugog partnera (J7), snimak kalibracije (Lukavac02, YU DIN: INTERNO KP7-PLATILAC, K4).
- **Nije u ovoj verziji (3.3.7):** N (posao iz najave), x64 build, D1 (izveštaj o prelazu VAG-65 kao događaj predaje), D5, K5a/K5c/K5e, K6.2 (RIV narudžbenica), E6 (natpisi K-504 u rubrikama), 1973 – grupisanje 14 CIM-ova TCDD po jedna kola u jedan posao, r7 tekst-PDF-a PKP (1805).

## 2026-12-02 – 3.3.5: rad po praksi prijema i otpreme (odluke korisnika 2.12.) i greške iz rada 2.12. (ODLUKE 17.22)

- **A1 (bez `-PreskociTestove`):** otvorene greške registra (R-E134, R-E279, R-L106, R-L221) su u kategoriji testova „Otvoreno“; `Proveri-Testove.ps1` ih izvršava posebno – njihov pad se beleži (`otvoreno_palo`) i ne blokira postavljanje; svaki drugi pad blokira.
- **A2 (UID 1937, 1829):** uzrok 1937 je CHECK `CK_tmpJobsDogadjaj_Tip` – nalog servera ne vidi definiciju ograničenja (bez VIEW DEFINITION), pa je 3.3.4 zaključivala „svaki tip je dozvoljen“ i upisala PRIJEM_PLAN → 547 → rollback. Sada: nevidljiva definicija = poznata lista OP_926 (isto za razloge istorije), svaki nepoznat tip ide kao OSTALO_VAZNO. Upis maila: privremena greška (deadlock 1205, istek 1222/-2, prekid veze) – cela transakcija se ponavlja do 3 puta (pauza 2 s, 5 s), svaki put nova; posle toga mail ide u sledeći prolaz (prilozi se ne pamte kao „isti prilog“, izveštaj se ne šalje drugi put – `IzvestajPoslat`). Pravi uzrok u logu i upozorenju („SQL greška 1205 (deadlock): …“), nikad „This SqlTransaction has completed“; transakcija koju je server vratio se više ne koristi (`UpisPrekinutException`).
- **B1 (primerci):** strana koja je po lokalnom OCR-u sigurno primerak već pročitanog lista (isti broj otpravljanja i mase, ili ista r8 i iste mase r25) ne ide na API ni na ponovni OCR rubrika; rubrike prvog primerka pročitane nesigurno (< 0,80) uzimaju se sa primerka kada su tamo bolje (C8: r8). Primerak se prepoznaje i po istoj r8 i r25 kada kućica r30 nije pročitana (C4). 10 CIM-ova po jedna kola (različita r62/mase) nisu primerci.
- **B2 (CIT 23 merodavan):** pravilo „spisak i r25 razlika < 1 % → ostaje r25“ (3.2.5 C) više se ne primenjuje – mase iz spiska (CIT 23), r25 samo za proveru (napomena; veća razlika INTERNO kao do sada).
- **B4 / C6 (prioritetne rubrike r1, r4, r7, r10, r13, r16, r18, r21, r23, r24, r57, r62 i r58a):** na skenu kod neslaganja važi API ≥ 0,70 (citat, provera, nije tekst druge rubrike); r13, r57 i r58a se međusobno ne smatraju „tuđom rubrikom“ (nose iste prevoznike). INDEKS 054: r13 i r58a („Kombinovani prevoz … UIC CODE KP 3212“) i r7 („… ist EurologSystem doo Beograd“) sada iz API-ja.
- **B5 (granice):** Stanica1/Stanica3 iz r13 i r57; r50 (pa r20) samo kada r13 i r57 ne daju granicu; razlika r13/r57 ↔ r50 → INTERNO.
- **B6:** tara po kolima van 8–45 t se ne upisuje (INTERNO „proveriti jedinicu i kolonu“).
- **B7 (R62 uvek GREŠKA):** prazna ili nepotpuna r62 (zemlja / stanica / šifra preduzeća / broj) je GREŠKA i na radnoj verziji bez pečata i za list drugog izdavaoca (`severity_spoljni` ukinut); samo oblik broja (crtica pred kontrolnom cifrom) ostaje upozorenje; nesiguran sken – INTERNO (kao do sada).
- **B8 (KP u r7, r13 i r57):** novo pravilo KP7 – r7 bez KP je GREŠKA (menja odluku 2.7; „KP 7492/25“ iza naziva firme = KP naveden, broj ponude); KP3 i KP57 kada je KP samo u drugoj rubrici više nisu upozorenje nego GREŠKA. Za nova/pooštrena pravila važi pravilo pečata (radna verzija bez pečata – upozorenje, J6); na skenu bez API čitanja r7 – INTERNO.
- **B10 (Bor):** Stanica2 Bor (55) se upisuje kao Bor teretna (56); pri spajanju su 55 i 56 isti čvor; uputna/otpravna ostaju kako piše na listu.
- **B11 / C1 (šatl, voz 280):** „samo CIT 23“ važi samo za prazna kola; natovaren spisak bez lista ide uz posao samo istog obrta (list istih kola iz poslednja 3 dana ili prazan dolazak istih kola sa praznom grupom 2), inače teretnica bez posla + INTERNO. List istog broja voza čija grupa posla ima listove udaljene više od 4 dana je drugi obrt – nov posao. CIM istog voza kasnije pripaja teretnicu bez posla i kada se oznaka piše drugačije („voz 280“ = „280F“ = „280 F“, „voz br. 26G742“). Referenca „280 F“ → „280F“.
- **B12 (r15 „Vlak br. X / N vagona“):** broj voza X presuđuje; X različit od voza dolaska je sukob (osim ≥ 80 % istih kola uz redosled u vremenu); N sam nije znak.
- **B14:** `KopijaNa` u App.config = priprema@kprevoz.co.rs (samo Live; config na serveru se ne menja – upisuje se pri prelasku na Live).
- **C3 (ZAHTEV ZA OM BROJ):** zahtev za OM broj i svaki spisak bez tare (kada postojeća teretnica ima taru) nisu nova verzija teretnice – samo dopunjuju prazna polja; prazna/nulta vrednost nikad ne briše taru, dužinu, seriju, osovine, NHM ni RID postojeće stavke; ne primenjuje „samo CIT 23“.
- **C5 (X19):** zapis spiska „72 16503-5 2026 03200-3“ (godina na mestu šifre preduzeća) nije r62 – ne poredi se.
- **C7:** „in care of“, „on behalf of“, „c/o“ nikad nisu platilac; „Lokomotiva d.o.o. KP 7492/25“ → platilac Lokomotiva, BrojPonude 7492/25 (UID 1806).
- **C9 (KP5):** oznaka deonice („Transport in SRB:“) nije naziv; OCR varijanta „Kombinovi Prevoz“ je KP; jedan nalaz po rubrici.
- **C10 / D (događaji):** broj voza iz naslova sa više poslova istog broja (šatl) → posao tekućeg obrta (menjan u poslednja 4 dana); „završilo vožnju … kao voz 45660“ = DOLAZAK; „without delay“ nije kašnjenje; događaj stariji od 10 dana se ne beleži.
- **Čitač L38** (keš rezultata čitanja se obnavlja).
- **SQL:** `Ispravka_poslova_3.3.5.sql` (1730/3211, 1731 + teretnica 3079, teretnica 1797); `Razdvajanje_2296_3.3.5.sql` – samo pripremljeno (H4, čeka potvrdu).
- **Testovi:** V335Tests; ažurirani `RegresijaTests.Kp_bez_kp_u_r57_i_r58a_daje_KP57_a_r7_bez_kp_daje_KP7` i `V334Tests.B4` (odluke 2.12.).

## 2026-12-01 – 3.3.4: nijedna poznata greška se ne sme ponoviti – registar grešaka, spajanje parova, tabele kola, API prvo na skenu, RID, samo CIT 23 (ODLUKE 17.21)

- **B (spajanje):** jedna funkcija ocene para (`UpisUBazu.OceniPar`, `Baza\PravilaPara.cs`) za oba prolaza (za vreme upisa i posle upisa maila / noćna provera) – isti znaci i sukobi. ID najave („ID 313“ / „ID 328“) nije oznaka voza: isti ID je jak znak, različit je neutralan. Brojevi vozova sa E/F („279E“ ≠ „279F“) nisu oznaka za sukob; dolazak „NNNE“ za koji postoji odlazak „NNNF“ je povratak praznih (šatl) – za par mu treba jak znak; dolazak istih kola posle odlaska je sledeći obrt (sukob). r15 „Vlak br. 281 / 30 vagona“ je jak znak (broj praznog voza = voz dolaska ili N = broj kola dolaska); čuva se u zapisu TL („r15v“). Kola voza za poređenje samo iz spiskova koji pripadaju tom vozu (Excel „ex279“ ne pripada CIM-u 288). Spisak odlaska istih kola kao dolazak je nova teretnica grupe 2 (ne nova verzija spiska dolaska).
- **C (razvrstavanje):** svaki list sa svojim kolima je poseban list (10 CIM-ova po jedna kola, UID 1766) – primerci istog lista samo uz pretežno ista kola; poleđina po obračunskim natpisima (kurs, tarifa, valuta naplate, „Totale generale / Montant général“ – UID 1779 str. 6–10); u skenu sa 5+ strana carinske i prateće strane (deklaracija, T1, MRN/LRN, EUR.1, faktura, dobavnica, specifikacija, zapisnik) se čitaju brzo (110 dpi), bez punog OCR-a.
- **D (tabele kola, `Citanje\TabelaKola.cs`):** broj kola bez kontrolne cifre (11 cifara, „Seznam vagonov“ UID 1772) – kontrolna cifra UIC se izračunava; mase u kg ili t sa zarezom/tačkom (19620, 10.247,00, 21,800); kolona koda (NHM 9922 / 701980 / 100100, plombe) nikad nije masa; red razlomljen u dva se spaja; kolone po zaglavlju; „zatvaranje“ (red zbira, poslednji RB) – nezatvorena tabela je nepotpuna → API za stranu; stanice i put iz zaglavlja spiska (CIT 23 GTM, Seznam vagonov). Granica bruta po broju osovina (2 → 50 t, 4 → 90 t, 6 → 135 t, 8+ → 180 t, nepoznato 135 t; ranije fiksno 92 t). Broj koji se razlikuje od dominantne serije kola i u prve dve cifre i u šifri zemlje nije broj kola (INTERNO).
- **E (API prvo na skenu):** skenirana strana tovarnog lista uvek ide na API; kada se OCR i API razlikuju, važi API (≥ 0,85, na strani sa OCR < 0,85 ≥ 0,75; citat i provera – kontrolna cifra, stanica, zbir); izjava o platiocu (r7) sa nepouzdanim OCR-om ustupa API-ju (≥ 0,55). GREŠKA pošiljaocu sa rubrike skena samo kada je rubrika pročitana preko API-ja ili pouzdano (≥ 0,90) – inače INTERNO. Upozorenje na 80 % dnevnog limita API strana; limit u dnevnom sažetku.
- **F:** otpravna = uputna je pogrešno pročitan list (slovenački obrazac: r16 = r10) – otpravna iz šifre r62 (i nepouzdane, kada vodi na tačno jednu stanicu) ili mesta r29; uputna iz grada primaoca r4 kada r10/r12 ne daju stanicu (Ravenna); Stanica1/Stanica3 iz prevoznog puta r13/r50/r57 (prvi granični prelaz u Srbiji, „ŠID“ = „Šid gr.“; susedna zemlja po UIC šiframa u r50 – 52 → Dimitrovgrad gr.); franko mesto iz r20 ne potiskuje granicu. Platilac: slovenački „Plačnik prevoza na RS je SŽ TP“, „po ponudbi KP št. RC 10/2026“ je ponuda. Pečat: otisak van okvira r58a se ne traži (žig stanice r61 i carinski žig bi dali lažnu overu).
- **G:** RID iz r23 + r21 (UN, klasa, Kemler, PG – „UN 1830 kl. 8 Kemler 80 PG II“); broj odobrenja vanredne pošiljke (r7 7.11) nije RID – napomena. BrojPonude „RC 10/2026“ (i iz r8 kada je OCR tamo smestio r7); referenca iz r8 sa skena samo uz API ili pouzdanost ≥ 0,90; „Train no: 54F, ref. 23G124“ → „54F“.
- **H (samo CIT 23, odluka korisnika 1.12.):** spisak bez tovarnog lista se vezuje za posao kojim su kola ušla (ista kola, inače stanice spiska: uputna = otpravna posla, otpravna/r62 = Stanica2) kao grupa 2; uputna posla = uputna spiska; teretnica bez posla uvek uz INTERNO.
- **I:** ograničenje po mailu 20 min (bilo 8), proverava se pre svake strane koja ide na OCR i pre svakog poziva API-ja; napredak „strana n/N“ u logu; nepotpun prilog se ne pamti u kešu.
- **Posle ponovne obrade arhive (927 mailova, 3.3.3 → 3.3.4):** API ne zamenjuje OCR vrednošću druge rubrike (r7 = r9, r4 = r7, r8 = adresa); GREŠKA sa skena samo uz API ili ≥ 0,90 i na stranama ispod praga skena; lažna kola van serije samo na OCR spisku; delimičan spisak ne određuje redosled; ulazni/izlazni prelaz redom puta; otpravna = uputna bez zamene ostaje (K501 izuzet); X21 bez UN broja nije greška; kontrolni znaci u regex-u ispravljeni.
- **Registar grešaka:** ispravke iz registra (R-E063 КР (KP), R-E154 kućica CIM uz natpis, R-E165 carinarnica iz nepouzdanih reči, R-E277 r9 po vozu lista, R-E288 kućica r22 sa skena, R-E290/E298 mase sa strane, R-E293 plombe nisu kola, R-E297 red „Ukupno“ u t, R-E309 zbir stavki, R-E313/E319 broj voza iz r8, R-E320 trenutna pozicija, R-L002 neto iz bruto − tara, R-L130/L136 otkaz voza i planirani prijem, R-L139, R-L090, R-L126, R-L128–L137, R-L140, R-L215–L219, R-L226); testovi `RegistarRaniTests`, `RegistarKasniTests` (API samo iz keša).
- **Provera na laptopu:** `--proveri-folder … --izvor Alat` – druga provera istovremeno sa ponovnom obradom arhive (redovi Izvor = 'Alat'); `Proveri-ZlatniSkup.ps1 -Izvor Alat`.
- **Zlatni skup:** + UID 1375, 1764, 1766, 1771, 1772, 1778, 1779, 1784 (testovi 1.12.); V334Tests; testovi registra grešaka (RegistarRaniTests, RegistarKasniTests).
- **SQL:** `Saobracaj\Planiranje\SQL\Ispravke\Ispravka_poslova_3.3.4.sql` (2603 + 2604, 2607 + teretnica 2427, 2608, 2157/279E, 2290, OP_Stanice 391).

## 2026-12-01 – 3.3.3: lošiji spisak ne prepisuje bolji, CIT 23 sa skena, stanice i platilac KP, pečat po boji (ODLUKE 17.20)

- **A (UID 1726, teretnica 2154):** postojeća teretnica se zamenjuje samo novom verzijom koja je bar jednako dobra – izvor istog ili višeg prioriteta (Excel iz dosijea = Excel u mailu), bar isto kola (osim nove verzije istog izvora i ključa) i zbir mase usklađen sa r25 kada je postojeća usklađena; inače postojeće stavke ostaju, novi spisak samo popunjava prazna polja po broju kola, uz INTERNO „spisak X … zadržan spisak Y“. Kontrolna cifra je sudija: broj kola koji izvor nije mogao da upiše (neispravna kontrolna cifra) ostaje zapisan sa mestom i masama, a kasniji izvor istih kola na tom mestu upisuje ispravan broj (Excel red 21 „…5397-7“ → CIT 23 „…5393-7“). Mase posla iz zadržane teretnice (stroga invarijanta, provera 120 t po kolima ostaje). Dokumenti teretnice bez posla dobijaju posao kada se teretnica veže.
- **B (CIT 23 sa skena):** red CIT 23 = broj kola (kontrolna cifra) + tri mase na kraju reda, kolone po zaglavlju (Masa robe / Tara vagona / Bruto masa vag., neto + tara = bruto); kolone plombi nisu NHM ni mase; red zbira (i iznad tabele) važi samo kada je jednak zbiru kolona; NHM iz zaglavlja („NHM … 2818.20“) – X29-NHM6 se ne prijavljuje kada je NHM sa 6 cifara u zaglavlju; nepotpun spisak (poslednji RB / red zbira) ide na API za tu stranu, a nalazi sa nepouzdanog spiska su samo INTERNO.
- **C (stanice):** rezervni izvori za otpravnu i uputnu – šifra stanice, naziv sa oznakom države u šifarniku („SLATINA / ROMANIA“ → „Slatina RO“, presuđuje država), prevozni put r57 (prva i poslednja relacija), za otpravnu i r50/r13; isti naziv – otpravna/uputna je stanica koja nije „na granici“ (OP_Stanice.Granicna). Besmislen OCR (ćirilica pročitana kao latinica, reči od mešanih cifara i slova) ustupa API-ju u r1, r4, r10, r16, r18, r58a; r1/r4/r10/r16 sa OCR-om ispod praga – API ≥ 0,70. Agent ne dodaje stanice u OP_Stanice (odluka 4).
- **D (platilac, odluka korisnika 1.12.):** KP kao platilac za deonicu kroz Srbiju je GREŠKA (KP7-NIJE-PLATILAC, novi tekst: naziv i šifra frankature) i na skenu niske pouzdanosti kada je r7 pročitana preko API-ja ili pouzdano; PlatilacID ostaje NULL (ručni izbor na formi), INTERNO navodi zapis i kandidate; platilac druge deonice („fuer ŽRS Strecke ist Nova Alumina“) nije kandidat.
- **E:** referenca iz r7 – broj pošiljke za KP iz niza po prevoziocima („CIM 6: ŽRS 89/26, KP 42/26, DBC RO 26/26“ → „KP 42/26“); r8 ima prednost (deo iz r7 u INTERNO). Pošiljalac preko sinonima „NOVA ALUMINA“ → 1669 (API r1).
- **F (pečat):** plavi/ljubičasti otisak u r58a (maska boje strane; keš strana se dopunjuje bez novog OCR-a) i tekst pečata koji je API pročitao u r58a (ćirilica, naziv prevozioca) = pečat prevozioca.
- **G:** r62 sa neispravnom kontrolnom cifrom stanice (Luhn, zemlje iz LuhnZemlje) ide na API. Prepoznavanje primerka pre punog OCR-a (brzo čitanje 110 dpi) je probano i izmereno – nijedna strana Vp 0040 nije prepoznata, a brzo čitanje je produžilo obradu preko 8 min – nije uključeno (ODLUKE 17.20).
- **D1 i na CUV-u:** KP7-NIJE-PLATILAC važi i za CUV (Vt 0033 „16. Plaćanje u RS KP : 3212“); KP7-PLATILAC (platilac nije naveden) ostaje samo za CIM.
- **H (Lukavac02):** sken kome OCR nije pročitao Srbiju u putu nije „nije KP“ kada je drugi list istog fajla KP pošiljka – INTERNO KP-NESIGURNO i ručna provera.
- **I:** zlatni skup + 1557, 1726, Lukavac02; provera nalaza i pečata po mailu (Message-ID) u `Proveri-ZlatniSkup.ps1`; snimak poslova nosi i T1KolaRb21; V333Tests.
- **SQL:** `Saobracaj\Planiranje\SQL\Ispravke\Ispravka_posla_2546.sql` (korisnik ga je pokrenuo 1.12.) – nova SQL ispravka nije potrebna.

## 2026-12-01 – 3.3.2: teretnica (redosled kola, RB, kontrolna cifra), više listova u PDF-u, K-200/KOL-65, tranzit, brzina (ODLUKE 17.19)

- **A (teretnica):** jedan izvor redosleda po teretnici – spisak koji pokriva kola (po ispravnim brojevima kola), po prioritetu izvora (tekst/Excel i teretnica prevoznika → K-200/KOL-65 PDF → OCR → API → fotografija); ostali spiskovi samo dopunjuju prazna polja; RB = 1…N; broj kola bez ispravne kontrolne cifre UIC se ne upisuje (INTERNO, ispravka sa drugog spiska istih kola na istom mestu); osovine 2–12 (veće od 8 a različite od UIC – iz broja kola); VRNP = NHM robe posla; stanica od/do i otpravna stavke po delu puta grupe (dolazak S1→S2, odlazak S2→S3, tranzit S1→S3), uputna stavke = uputna lista; jedna kola domaćeg/K501 lista → teretnica sa jednom stavkom; dužina istih kola iz tekstualnog spiska druge teretnice posla pre istorije.
- **B:** dva CIM-a u istom PDF-u sa različitim brojem otpravljanja i masama r25 su dva lista (Acte tren S2078: 60615 + 60616 – mase sabrane, jedan posao); primerci istog lista (isti sadržaj, „Original“ sledećeg primerka) su jedan list; r62 koje se razlikuju samo po kontrolnoj cifri stanice su isti list; reference istog voza „AG-0069 - CDEE S 2078“ / OCR „82078“ su kompatibilne; bruto iz r25 kome je OCR izgubio vodeću cifru (139 409 → 1 139 409) uz proveru neto + tara teretnice.
- **C:** K-200 / KOL-65 / „Teretnica“ sa kolima su spisak (sadržaj ima prednost nad imenom fajla); kolona „Dokument“ nije NHM (NHM iz kolone COD); KOL-65 „Težina“: PRA = tara, TOV = bruto; stroga invarijanta mase i za mase sa spiska; CUV-CUV sa istim kolima – prazna tara grupe iz druge grupe (IZRACUNATO); masa iz tovarnog lista ostaje kada se spisak razlikuje < 1 %.
- **D:** dosije po kolima samo u istom smeru (izuzetak: par dolazak/odlazak oko stanice u Srbiji); suprotan smer je suprotan znak; Stanica3 tranzita – natpis „Prevozni put“ („prevo:“) nije stanica (Preševo gr. → Vršac gr.).
- **E:** HŽ teretnica (tekst, „T e r e t n i c a“) je spisak kola najvišeg prioriteta; najava partnera (Excel „NAJAVA VLAKA“) je najava – događaj ETA predaje i dužina (samo prazna); digitalni dokument nije sken (CITLJIVOST samo INTERNO); X19 ne poredi neuverljivu r62 spiska ni K-200/KOL-65.
- **F:** „Plaćanje u RS KP : 3212“ nije platilac – prazno, bez teksta „nije pronađeno“, INTERNO nalogodavac/kandidati.
- **H:** carinske strane posle dve zaredom – brzo čitanje 110 dpi (puni OCR samo za stranu koja liči na list/spisak); fotografija bez punog OCR-a kada postoje tovarni list i tekstualni spisak; redosled čitanja priloga; najviše 8 min čitanja priloga po mailu (INTERNO „obrada prekinuta“).
- **J:** invarijante teretnice pre upisa; snimak poslova (poslovi_*.json) nosi sažetak teretnice po grupi (T1/T2: stavki, prva kola, RB redom, tara, dužina, osovine, od/do); zlatni skup + 1698, 1700, 1703, 1706.
- **Aplikacija Saobracaj:** forma tmpJobs – prazan tekst porekla se ne prikazuje kao „? “ (NULLIF).

## 2026-11-30 – 3.3.1: ručna uputna i spajanje, suva provera SQL skripti, overeni sken i kopija, pošiljalac/primalac na formi tmpJobs (ODLUKE 17.18)

- **A (2296):** pri spajanju dolaska i odlaska ručna UputnaID jednaka Stanica2ID (korisnik je ispravio samo odredište dolaska) postaje uputna odlaska; Stanica2 ostaje ručna; INTERNO „uputna posla promenjena posle spajanja: … (ručna vrednost je bila odredište dolaska)“ i istorija PAR_GRUPA. Isto za ručnu OtpravnaID = Stanica2ID (postaje otpravna dolaska). Ručna vrednost različita od Stanice2 ostaje, uz INTERNO „predlog: uputna odlaska …“. Dokument (CIT 7) sa istom vrednošću kao ručni unos – bez INTERNO poruke. Važi u sva tri puta spajanja (grupa uz postojeći posao, posle CIT 7, spajanje dva posla).
- **B:** `Ispravka_poslova_3.3.0.sql` u repou = v2 (provera 2299: uputna San Martino; 2296: uputna Portogruaro). Suva provera SQL skripti bez baze (`Tests\SqlProvera\SuvaProveraSql.cs`: stanje „pre“ iz bkp_330_*, naredbe skripte, svi uslovi provere); pravilo spajanja je jedna funkcija (`UpisUBazu.PlanSpajanja`) – test poredi SQL spajanje i agenta za sva četiri para 3.3.0 i model „posle“ sa stanjem u bazi.
- **C (1566, 4632_001):** list bez čitljivog r62 i stanica se vezuje za postojeći posao uz bar dva znaka – kola ≥ 80 %, r25 ±1 %, MRN (r99 lista ili drugog lista maila), pošiljalac + primalac (šifra ili značajne reči r1/r4); overena verzija (pečat) ili kopija, posao se ne menja, nov posao se ne otvara. Sama kola više nisu dovoljna (F1 iz 3.3.0). MRN sa OCR greškom u oznaci zemlje („26S1…“ → „26SI…“). Zapis TL čuva značajne reči r1/r4 i MRN.
- **D:** partner koji nije pronađen ostaje kao tekst u poreklu kolone PosiljalacID/PrimalacID grupe (forma ga prikazuje „? tekst“). SELECT za korisnika: `Saobracaj\Planiranje\SQL\Provera_Posiljalac_Primalac_3.3.1.sql`.
- **F (aplikacija Saobracaj, forma tmpJobs):** Pošiljalac 1/2 i Primalac 1/2 – izbor na karticama Roba (ručna izmena kao Platilac), kolone u listi, redovi na kartici „Agent“; bez OP_928 forma radi kao do sada. Upiti u `Saobracaj.Common\TmpJobsUpiti.cs`.
- **G:** `--proveri-folder … --rucno <json>` (simulirana ručna izmena pre zadatog maila, samo Izvor = 'Provera'); zlatni skup: slučajevi A, C, D4 i provera veze dokumenta.

## 2026-11-30 – 3.3.0: ispravke posle prvog dana na pravom saobraćaju (30.11.) i domaći tovarni list K501 (ODLUKE 17.17)

- **A (dosije, 2299/1647):** opšti naslov („Najava voza“, „Status najave“, „Dokumentacija“, „instrukcije“, „Slike“, „voy …“, prazan) nikad ne spaja; dosije po sadržaju (ključ/r62, kola ≥ 3, ID najave, broj voza, r8 sa cifrom); nit istog dana bez suprotnog znaka; drugi broj voza je suprotan znak; dokumenti iz dosijea samo istog voza, raniji dan samo uz r62/kola; „overena verzija“ samo uz isti r62 (ili iste otpravna/uputna/pošiljalac/primalac i broj kola/kola/r29); veza mimo ključa koja nosi druge stanice → drugi tovarni list (nov posao, INTERNO); nova verzija lista nikad ne menja Otpravnu/Uputnu/Stanicu1/Stanicu2 postojeće grupe.
- **B (CIT 7):** veza po r62 i kada list nema broj otpravljanja, po pošiljaocu i primaocu (r1/r4), po broju voza iz imena fajla, kola, r8 samo sa cifrom; suprotan znak (druga r62 / drugi voz) poništava vezu; nikad samo po dosijeu ili stanici; nepovezan CIT 7 čeka list (stanje\cit7_cekaju.json) i primenjuje se kad list stigne; datum CIT 7 samo napomena; Box 13/50 u Napomenu; Box 4 → primalac grupe.
- **C (parovi):** provera para posle svakog upisa maila (i za postojeće poslove) i jednom dnevno pre sažetka; znaci: kola ≥ 80 %, primalac dolaska = pošiljalac odlaska, ponuda, ID, oznaka voza; datum nije uslov; samo ista stanica → INTERNO „predlog para“; posao sa najavom/ručnim izmenama ostaje, drugi se pripaja.
- **D (veliki PDF, 1647):** vidljiv tekst PDF-a ima prednost nad OCR-om; tekst sa svih strana (do 400), OCR do 60. strane; poljski „Wykaz wagonów“ (broj kola 4+7 + kontrolna cifra, mase u kg); strana sa kolima i masama je spisak i kada ime fajla kaže „invoice/cim“.
- **E:** spiskovi različitih vozova se ne sabiraju (isti r62, isti broj voza ili isti mail); spisak istog ključa bez r62 sa drugim kolima je nova teretnica (F6, teretnica 1580).
- **F:** neprepoznat obrazac → API (pravilo F); vozila na sopstvenim točkovima (NHM 8601–8606): neto = masa vozila, tara 0; kopija lista po istom MRN-u; „Allegato casella 57“ nije tovarni list; spisak istih kola – jasna napomena; mase iz spiskova jednom po mailu; prazna kola iz r25: neto 0, bruto = tara.
- **G (K501):** čitač domaćeg tovarnog lista (Word/RTF i Excel sa tekstualnim okvirima, po sadržaju i rasporedu), K-pravila (K27 platilac obavezno, KSRB, K10/K16, K12/K30, K22, K24/K41, K40, K42, K44, K66) umesto pravila CIM-a (i za ZS-DOMACI), platilac iz r27 → PlatilacID.
- **H:** naziv ŽS stanice u zagradi ima prednost (Niš ranžirna); tara praznih kola iz CUV-a nije neto (1856); pošiljalac/primalac po grupi (OP_928 – kolone PosiljalacID1/2, PrimalacID1/2; bez njih u zapisu TL), „Prebaci u najavu“ ih koristi.
- **I (događaji):** ETA/ETD samo sa satom; „danas/today“ bez sata nije DOLAZAK/POLAZAK; neizvestan/otkazan polazak nije POLAZAK/ETA; ETA u prošlosti se ne upisuje; „Očekivano vreme prijema“ = ETA; zona samo izričita, inače CET.
- **J:** INTERNO „Ažuriran posao“ samo uz izmene ili bitno INTERNO; podnožje „Automatska provera agenta CimProvera 3.3.0 (pravila 3.1)“.
- **L:** `Proveri-ZlatniSkup.ps1`, `Proveri-Testove.ps1`; `Azuriraj-Agenta.ps1` odbija postavljanje bez prolaza testova i zlatnog skupa za build (`-PreskociTestove "<razlog>"`); samoprovera u dnevnom sažetku (predlozi para, CIT 7 koji čeka, invarijante).
- **SQL:** `Saobracaj\Planiranje\SQL\OP_928_tmp_Posiljalac_Primalac.sql` (nove NULL kolone u planiranje.tmpJobs).

## 2026-11-29 – 3.2.7: udvostručen posao, događaji na srpskom, Word domaći tovarni list (ODLUKE 17.16; NIJE postavljeno na server)

- **A (1963):** IstiList ne menja posao (izuzetak: Stanica2 iz „u.m. Y“ u naslovu/tekstu maila, odluka 29.11.); kopija lista prepoznaje mase u pogrešnoj jedinici; zaštita pre upisa – dvostruka kola uz spisak i bruto ≠ neto + tara se ne upisuju (INTERNO).
- **B:** molbe na srpskom/mađarskom/nemačkom nisu događaj; vreme ETA iz dela rečenice; očekivano ≠ dolazak; spreman ≠ polazak; naslov ne daje DOLAZAK/POLAZAK; broj voza ne iz potpisa; pokvaren text/plain → HTML.
- **C:** šablon ZS-DOMACI (domaći ŽS tovarni list iz Word-a); brojevi kola u svakom rasporedu razmaka.
- **D:** uputstvo za prevoz – posebna vrsta, bez posla.
- **E:** dužina sa spiska (< 1 % ostaje upisana); bez INTERNO „Ažuriran posao“ za „istih N“; OCR šum nije serija kola.
- **SQL (pokreće korisnik):** `Saobracaj\Planiranje\SQL\Ispravke\Ispravka_poslova_3.2.7.sql` (1963 – 27 kola i mase, lažni TL zapis; 1854 – 28 kola, mase opciono; 1795 – opciono).

## 2026-11-28 – 3.2.6: CMR nije CIM, minimum za posao, phishing sa lažnim domenom (ODLUKE 17.15; postavljeno 28.11. u 16:18, `5cb2453`)

- **A:** nova vrsta strane `cmr` (u bazi OSTALO) – pre pravila CIM-a, bez API-ja, bez posla; delovi istog fajla „nije KP pošiljka“ + posao ispod minimuma → INTERNO „nesigurno“.
- **B:** minimum za otvaranje posla (otpravna i uputna, r62, kola/spisak, šifra r12/r17) – inače INTERNO „premalo podataka“; stanica iz približnog imena (< 0,95, bez šifre) se ne prihvata; referenca/broj voza ima prednost nad poslom maila/niti ispod minimuma.
- **C:** izuzetak sopstvenog domena samo uz naš Return-Path (ili cpanel@ bez njega); lažni pošiljalac iz našeg domena je znak phishing-a; provera i pre preskakanja automatskih poruka.
- **D:** KOLA_ISKLJUCENA samo uz broj kola u rečenici i ne iz pitanja; „shunt out the train“ nije isključenje kola.
- **E:** isti vremenski događaj (tip, mesto, dan) u istom mailu jednom – sa vremenom i najvećom pouzdanošću.
- **F:** `Azuriraj-Agenta.ps1 -Sql` – 3 pokušaja, `-l 60`, poruka za ručno pokretanje u SSMS, zadatak se vraća u Enabled.
- **G5:** broj kola iz r18 uz masu ima prednost nad r21; tara praznih kola do 45 t po kolima.
- **SQL (pokreće korisnik, `Saobracaj\Planiranje\SQL\Ispravke\`):** `Ispravka_poslova_3.2.6.sql` (2001 i 1936 – brisanje, 1933 – referenca i ključ, 1935 – 2 kola, tara i bruto 74,45; CMR dokumenti → OSTALO; 1795 – brisanje kao zakomentarisan blok) i `Sinonim_Bar_3.2.6.sql` („Industrijski kolosek luke Bar“ → 27 Bar). Bez nove OP skripte.

## 2026-11-27 – 3.2.5: događaji iz teksta maila, referenca, mase (ODLUKE 17.14; postavljeno 27.11. u 19:45, `cbd60fb`)

- **A1:** predaja voza („hand over … at Subotica … at around 10 pm“) = ETA, i u mailu sa tovarnim listom; vreme „10 pm“; nov tip KOLA_ISKLJUCENA (broj kola u Vrednost, vezivanje po broju kola u tačno jednom poslu).
- **A2:** KP obrazac „Status najave“ po poljima – ID_NAJAVE, BROJ_KOLA, ETA, POZICIJA (nov tip); IZ/DO nije POLAZAK/DOLAZAK.
- **A3:** BROJ_VOZA nikad iz datuma/vremena; samo uz oznaku ili kao prepoznat obrazac oznake.
- **A4:** pitanje/molba („please send us an ETA“) nije događaj.
- **A5:** vezivanje po referenci/broju voza samo na celu oznaku i samo za referencu koja prolazi B; u vezi piše vrednost.
- **A6:** sopstvene i automatske poruke bez događaja.
- **A7:** phishing → status `Sumnjiv`, bez događaja i odgovora; red „SUMNJIVI MAILOVI (PHISHING)“ u dnevnom sažetku.
- **B:** referenca mora imati cifru, nije obična reč ni rečenica (NULL + INTERNO).
- **C:** spisak i r25 razlika < 1 % → ostaje r25, bruto = neto + tara.
- **D:** broj kola iz r21 bez reči „kola“; INTERNO nepotpunog spiska opisuje upisano; INTERNO kada bruto ≠ neto + tara.
- **E1:** PDF obrazac – u r57 sa poljem obrasca samo vrednost polja (FreeText nije polje). **E2:** prazna kola tara–tara bez lažne napomene.
- **Aviza:** nov tip BROJ_AVIZE („Aviso: 45695/14“), posebna vrednost za vezivanje – nije broj voza.
- **E3/1 Excel:** red se čita samo do poslednje ćelije sa vrednošću (UID 1111: 12,5 min → 6 s).
- **`--proveri-folder --nastavi`:** bez brisanja ranijih redova Provera na početku.
- **SQL:** `Saobracaj\Planiranje\SQL\OP_926_tmp_Dogadjaj_tipovi.sql` (samo prošireno CK_tmpJobsDogadjaj_Tip – KOLA_ISKLJUCENA, POZICIJA, BROJ_AVIZE; bez njega agent upisuje stare tipove).
- **Ispravka postojećih poslova:** `Ispravka_poslova_3.2.5.sql` (1734, 1735, 1736, 1858; ključ voza Lukavac02, prevezivanje 1736 → 1735) i `Brisanje_1736_3.2.5.sql` – pokreće korisnik.

## 2026-11-26 – 3.2.4: rani spisak bez neta, CIT 7 u istom mailu, kola odlučuju, prekid veze, API za strane „liči na CIM/CUV“, pečat odlučuje (ODLUKE 17.13; NIJE postavljeno na server)

- **A (1725 / ID 1650):**
  - „empty wagons“ samo kao natpis (≤ 40 znakova), ne u rečenici uputstva;
  - kolona „NHM code“ daje NHM po kolima;
  - spisak bez neto mase → neto i bruto se ne upisuju, tara sa spiska, INTERNO „verovatno pre utovara“;
  - „Train nr.“ iz bilo koje rubrike;
  - dokument bez ijednog ispravnog broja kola nije spisak.
- **B (UID 904):**
  - CIT 7 bez r62 se vezuje po starim vrednostima (r10/r12/r4) i broju voza;
  - nova uputna grupe 1 menja Stanica2 (INTERNO);
  - posle CIT 7 se ponovo traži par grupa.
- **D:** kola odlučuju kada su poznata za obe grupe:
  - ≥ 80 % isti posao;
  - 20–80 % ne spaja se;
  - < 20 % različiti poslovi, INTERNO „znaci u sukobu“;
  - INTERNO „posao treba razdvojiti“.
- **E:**
  - upozorenje „imap“ tek posle 3 uzastopna neuspela prolaza;
  - jedno obaveštenje „veza ponovo radi“;
  - lokalna vremena;
  - red „PREKIDI VEZE SA SANDUČETOM“ u dnevnom sažetku.
- **F:**
  - strane „liči na CIM/CUV“ i nepročitane strane (i „kopija lista“ bez lista ispred) idu na API i bez CIM-a u naslovu; list iz rubrika API-ja (`CimIzApi`);
  - API ≥ 0,90 „ostalo“ uz opis i citat sa strane skida ručnu proveru (osim kada mail pominje CIM/CUV ili ima tovarni list) – „nema CIM/CUV“ i red u dnevnom sažetku.
- **G:**
  - r29 budućnost, r25 masa nije upisana i X26 po pečatu (bez pečata upozorenje + „Posle overe … ovo će se smatrati greškom.“);
  - R29 i X25 jedan nalaz.
- **H:** `Analiza\<datum>\poslovi_agent.json` (Izvor = 'Agent', taj dan) u dnevnom paketu.
- **I:** isti spisak dvaput (≥ 80 % istih kola, druga NHM, oba puna ili oba prazna) → stariji zamenjen.
- **K:** `Azuriraj-Agenta.ps1` – ažuriranje bez gašenja Test režima i bez nove nulte tačke (pauza zadatka, rezervna kopija, heš, provera prvog prolaza, `-Vrati`).
- **SQL:** nema.

## 2026-11-25 – 3.2.3: ispravke iz pregleda 51 posla, prilozi po poslu, forma tmpJobs (ODLUKE 17.12; postavljeno na server 25.11. u 13:39)

- **A1:** domaći posao samo uz pouzdano srpsku otpravnu i uputnu; inače prevozni put → dolazak / odlazak / tranzit + INTERNO.
- **A2:** par grupa odbijen samo zbog Stanice2 → INTERNO sa obe stanice i ID-jevima (pravilo se ne menja).
- **A3:** BrojPonude samo ako postoji u dbo.Ponudba; broj ugovora („42-0003-26“) i nepostojeća ponuda → NULL + INTERNO.
- **A4:** neverovatna masa po kolima se ne upisuje (tara praznih 10–35 t, bruto punih ≤ 92 t) + INTERNO.
- **A6:** treća masa iz dve poznate, poreklo „izračunato“.
- **B:** prilozi po poslu u `\\192.168.1.6\ai\Agent CIM\<ID>` (config `PriloziFolder`):
  - isti heš jednom, isto ime → vreme prijema u imenu;
  - pri spajanju se prebacuju, uz `PREBACENO_U_<ID>.txt`;
  - nedostupan folder → INTERNO i dnevni sažetak;
  - `--popuni-priloge [--suvo]` (i `Pokreni-KaoServis.ps1 -Komanda popuni-priloge[-suvo]`);
  - provera koristi `<izlaz>\_Prilozi`.
- **C (Saobracaj):**
  - frmTmpJobs: prazno ostaje prazno (KP/greške, ETD, šifra van liste);
  - ručni unos samo u tmp (poreklo „Ručno“, ko i kada; agent ga ne prepisuje – INTERNO „razlika sa ručnim unosom“);
  - „Otvori dokument“ i dvoklik (i na frmTmpTeretnica).
- **SQL:** `OP_925_tmp_Prilozi_Rucno.sql` – PutanjaFajla, Izmenio, razlozi RUCNO / IZRACUNATO (samo tmp, NULL kolone, ograničenje prošireno).
- **Ukljuci-TestRezim.ps1:** limit API-ja se prikazuje i kada ključ nije upisan („300 – podrazumevano“).

## 2026-11-25 – 3.2.2: dopune pravila kasnijeg dokumenta (ODLUKE 17.11; obrada pošte ostaje ISKLJUČENA)

- Nova verzija istog lista koja menja vrstu prazni polja koja model nove vrste propisuje kao prazna (dolazak: Stanica3, odlazak: Stanica1, tranzit/domaći: grupa 2) – samo kada ih je upisala ranija verzija tog lista; INTERNO „vrsta promenjena … ispražnjeno: …“.
- CIT 7 = izmena ugovora o prevozu: menja samo izričito navedeno (otkačena kola, uputna, primalac, Box 25), svaka izmena u INTERNO; neto samo iz pouzdano pročitanog CIT 7 za poznatu grupu sa jednim listom, inače INTERNO. Stanica3 se više ne izvodi iz uputne CIT 7.

## 2026-11-24 – 3.2.1: dorade posle pregleda izveštaja 3.2 (ODLUKE 17.9; obrada pošte ostaje ISKLJUČENA)

- TIK: vrsta posla po većini listova, list koji odstupa → INTERNO; broj kola za listove po vagonu.
- Nepoznate mase i broj kola su NULL (nikad 0) + INTERNO; prazna kola: neto 0, tara iz CUV-a/spiska. SQL: `OP_924_tmp_Tara_NULL.sql`.
- Broj kola iz „Počet vagónů / Number of wagons: N“; tara iz neusklađenog spiska kada je potpuna (SAD-HER 81).
- Bor → Zabrze jedan posao (broj kola grupe 2); Zmajevo Stanica3 za povratak praznih.
- Platilac po UIC šifri iz r7; „plaćanje u RS za prevoznike na HR, SI, IT“ nije platilac KP.
- API keš: samo odgovor ispravnog oblika; odsečen odgovor se odmah ponavlja jednom sa 8 192; neuspeh po hešu strane, najviše 2 pokušaja ukupno, pa lokalni OCR; neispravni zapisi se brišu.
- Forme: NULL tara se prikazuje prazno / „–“; zbir stavki teretnice označava stavke bez podatka.
- **Opšte pravilo kasnijeg dokumenta (ODLUKE 17.10):** kasniji dokument popunjava prazno, a popunjeno menja samo kao nova verzija istog dokumenta iste grupe; upis jedne grupe ne dira polja druge (i kada druga postoji samo kao spisak); popunjeno se nikad ne briše; KP „da“ ostaje. Zadržane razlike → INTERNO „razlika: polje staro → novo (dokument)“. Jedno mesto: `PrimeniPromene` → `PraviloKasnijegDokumenta`; testovi `V321PraviloKasnijegDokumentaTests`.

## 2026-11-24 – 3.2: čitanje preko Claude API-ja, model posla po grupama, ispravke upisa iz provere 3.1 (obrada pošte ostaje ISKLJUČENA, `CitanjeApi` u config-u Iskljuceno)

Odluke su u `docs/ODLUKE.md`, odeljak 17. SQL: `OP_922_tmp_Grupe_v32.sql` (samo tmp kolone i razlog istorije). Čitač L29, tekst L19.

- **API klijent bez NuGet paketa** (`ApiKlijentHttp`, HttpClient, TLS 1.2, 2 ponavljanja na 429/5xx, ključ se maskira u svakoj grešci); `--postavi-api-kljuc` (skriveni unos → DPAPI korisnika) i `--proba-api`.
- **Čitanje preko API-ja u čitaču:**
  - šalju se CIM/CUV strane sa OCR < 0,80, nečitljivim rubrikama ili nesigurnom r62, spisak kola sa OCR < 0,80 i strana nesigurne vrste;
  - prihvata se samo čitanje sa citatom koje prođe proveru: 0,50–0,80 samo uz nezavisnu potvrdu, Luhn r62 po zemlji (`LuhnZemlje`), nepotpun OCR, citat „=“;
  - INFO-API u izveštaju; dnevnik strana i slike u `_API`; `--proveri-folder --api [--api-limit N]`.
- **Orijentacija:** proba 180° za svaku nepouzdanu stranu; ugao se čuva i u kešu rezultata (slike u analizi i PRIMER-u su uspravne).
- **Listovi CIM kompleta** (broj lista po natpisu ili velikoj cifri + ista r62; r62 ispod 0,50 samo za spajanje) → jedan list, jedan posao.
- **Model posla po grupama:**
  - grupa 1 = dolazak, grupa 2 = odlazak oko Stanice2; stanice po smeru;
  - VrstaPosla, StanjeGrupe1/2, Grupa u dokumentu, teretnici i događaju;
  - par grupa (ista Stanica2 + znak), INTERNO za sukobe, premeštanje i deljenje kola;
  - mešovita roba u istoj grupi; spisak je jedna grupa.
- **Ispravke upisa** (provera 3.1):
  - referenca iz r7 („Train no: 264F“);
  - broj i serija kola iz opisa („32 Uagps“, „20 empty“);
  - otpravna iz potvrđene r62;
  - nepouzdana r25 se ne upisuje;
  - granica mora biti stanica u Srbiji (inače granica iz prevoznog puta ili INTERNO);
  - NHM sa spiska van tarife ne briše NHM lista;
  - partner po jedinstvenoj reči naziva (Kopax).
- **Forme (aplikacija Saobracaj):** `frmTmpTeretnica` usklađena sa formom teretnice (samo čitanje, podaci agenta na kartici „Agent“); `frmTmpJobs` prikazuje vrstu posla i stanje grupa.
- **Posle provere 24.11. (ODLUKE 17.8):**
  - `OP_923_OP_Stanice_dopuna.sql`: Hulín upisan u OP_Stanice (1 red);
  - nova verzija lista nalazi posao po zapisu grupe (GK30 u 1146, 270F jedan posao);
  - „TEST/FW/RE“ nisu oznaka voza; broj voza iz teksta i „ex <voz>“ za prazna kola kao znak para (Prahovo 4);
  - teretnica zadržava grupu, spisak praznih uz natovaren voz je grupa 2 (Zmajevo), dva CUV-a = dva posla (Srem);
  - „KP ist <firma>“ = firma plaća deonicu KP; KP tovarni list i po r58a;
  - Napomena samo kratki redovi agenta (mail → istorija, događaji → Događaji); BROJ_KOLA samo ceo broj; mesto događaja → ID stanice.

## 2026-11-24 – 3.2 (priprema za server, PROMPT_v3.2 tačka 7; ništa nije postavljeno ni pokrenuto, obrada pošte ostaje ISKLJUČENA)

Odluke su u `docs/ODLUKE.md`, 17.7. Uputstvo za korisnika: `docs/UPUTSTVO_Ukljucivanje_3.2.md` (koraci 1–11 i ponovna obrada).

- **`--proveri-sanduce`** (samo čitanje, bez SMTP-a): po folderu broj poruka, UIDVALIDITY (isti kao u stanju agenta i u arhivi?), UIDNEXT; za INBOX da li prvi novi mail dobija UID posle nulte tačke (899 → ≥ 900). Prvi red „SPREMNO ZA UKLJUČIVANJE: DA|NE“ + razlozi. Skripta `Proveri-Sanduce.ps1`.
- **`komanda.zahtev` / `Pokreni-KaoServis.ps1 -Komanda test-veze|proveri-sanduce|proba-api`:** jednokratna provera pod `svc_cimprovera` preko zadatka arhiviranja (umesto arhiviranja u tom pokretanju); samo komande sa spiska, izlaz u `komanda.izlaz.txt`.
- **Promena UIDVALIDITY:** folder se više ne čita ispočetka – prolaz za taj folder staje, INTERNO upozorenje (jednom u 24 h) i red u logu da treba ponovo pokrenuti `Ukljuci-TestRezim.ps1`.
- **Arhiviranje praznog sandučeta:** postojeća arhiva (.eml, `indeks.csv`) ostaje netaknuta (test); folder arhive se pravi i kada nijedna poruka nije upisana.
- **`Proveri-MrezuApi.ps1`:** HTTPS POST bez ključa na api.anthropic.com (TLS 1.2, očekuje se 401), WinHTTP i .NET proxy, zaključak; pod `svc_cimprovera` preko jednokratnog S4U zadatka.

## 2026-11-23 – v3.1: ispravke posle prvog kruga testiranja, OP_Stanice, provera bez GUI-ja, ukidanje CimRadionice (obrada pošte ostaje ISKLJUČENA)

Odluke su u `docs/ODLUKE.md`, odeljak 16. Pravila 3.1 (novo pravilo R62-OBLIK).

- **Ispravke (3.0.6 tačke 1–5):** R62-OBLIK (upisano, a ne po obliku → upozorenje sa predlogom); CIM unutar PDF-a sa više dokumenata; spisak kola bez sidara obrasca; kopije istog lista (jedan list, jedan posao, jedan izveštaj); „nije KP pošiljka“; mail od KP-a i izveštaj bez grešaka → samo interno; r9 „Wagon list“ sa OCR greškom; r29 kao donji red r62; r10 nečitka; „Platitelj“; „KP_9343“; UN broj; upis poslova (kopije, .xlsm, nepotpun spisak, prazna kola, tri mase, referenca, CIT 7); događaji (rečenice, opseg dana, nazivi mesta). Čitač L28.
- **Svaka poruka dobija ishod;** uzrok dva preskočena maila (adresa „(disp@…“ u .msg) ispravljen.
- **Stanice iz `planiranje.OP_Stanice`** (umesto `dbo.stanice`); `OP_920_tmp_v31.sql` (Izvor 'Provera', prevod tmp redova i sinonima), `OP_921_tmp_Prava_v31.sql` (GRANT SELECT na OP_Stanice, pokreće korisnik).
- **`--proveri-folder`** (provera na laptopu bez GUI-ja, Izvor 'Provera', ništa se ne šalje) i **`paket-claude` / `Napravi-Paket.ps1`**.
- **Analiza agenta za pregled** u `Analiza\<datum>\<NNN>_<vreme>_<naslov>\` + dnevni INDEKS, SAŽETAK, rezultati.jsonl.
- **Čitanje preko API-ja** napravljeno i isključeno (`CitanjeApi`); `Instaliraj.ps1 -PostaviApiKljuc | -UkljuciApi | -IskljuciApi`. HTTP klijent čeka odobrenje biblioteke.
- **Nulta tačka** = poslednji UID pre ponovnog uključivanja prosleđivanja: `Ukljuci-TestRezim.ps1 -PrvaPorukaOd "…"` / `-DoUid N`, komanda `nulta-tacka-arhiva --prva-poruka-od | --do-uid`.
- **CimRadionica ukinuta** (projekat, GUI testovi, `InternalsVisibleTo`); lokalni tag `pre-uklanjanja-radionice`. Kalibracija i Primeri su regresioni testovi iz `Desktop\Testiranje\_Sacuvano_iz_radionice`.
- **Forma tmpJobs** (aplikacija Saobracaj) prati formu JOBS; podaci agenta na delu „Agent“.

## 2026-11-20 – v3.0.5: priprema Test režima na serveru (obrada pošte ostaje ISKLJUČENA)

Odluke su u `docs/ODLUKE.md`, odeljak 15.

- **Server:** 20.11. u 00:28 postavljen je `Jezgro.dll` 3.0.4 (merilo pečata, ODLUKE 14). Rezervna kopija je `backup-pre-3.0.4-20261120-0028`.
- **Prekidač** (`Mail\Prekidac.cs`) radi pri svakom slanju i na početku svakog prolaza:
  - Test → isključivo agenti@;
  - Live → samo uz `OdobreniPosiljaoci`;
  - sve ostalo → ništa se ne šalje (INTERNO: log, `stanje\neposlato`, dnevnik).

  `Rezim` se čita iz config-a pri svakom slanju. Fajl `SLANJE_ZAUSTAVLJENO` služi za hitno isključivanje.
- **Nulta tačka iz arhive:** komanda `nulta-tacka-arhiva [--suvo]` postavlja poslednji UID pokriven arhivom, bez IMAP-a i bez SMTP-a.
- **Dnevni sažetak** ide na agenti@ jednom dnevno (`DnevniSazetakSat`, podrazumevano 7), iz `stanje\dnevnik\*.jsonl`.
- **Skripte:**
  - `Ukljuci-TestRezim.ps1 [-Suvo]`: provera → arhiviranje → nulta tačka → uključivanje zadatka;
  - `Iskljuci-Hitno.ps1`;
  - `Instaliraj.ps1 -ObradaIskljucena -SaSyncfusion`: Syncfusion ključ bez uključivanja obrade.
- **CimRadionica:** `--testiranje [--neuspele]`, a kartica Testiranje posle svake obrade pravi `_Paket\Claude\Claude_Testiranje_<datum>.zip`.
- **Novi ključevi config-a** (svi neobavezni): `OdobreniPosiljaoci`, `DnevniSazetakSat`. Config servera se ne menja.

## 2026-11-19 – v3.0.3 (postavljeno na server; obrada pošte ostaje ISKLJUČENA)

Server prelazi sa 2.9.2 na 3.0.3. Sve odluke su u `docs/ODLUKE.md` (odeljci 10–13), a ovde je kratak pregled.

- **3.0** – CimRadionica (alat za ponovnu obradu), arhiva sandučeta, događaji iz teksta maila (OP_918).
- **3.0.1** – R16, R1/R4 i ISO zemlje; „nema dokaza – nema tvrdnje“ (mera čitljivosti polja); samoprovera pre slanja; upis poslova (kopije, spiskovi, provera smisla mase).
- **3.0.2** – kućice sa X sa slike, vrsta dokumenta CIM/CUV; KP3, KP57 i KP uz OCR toleranciju; R29/R62 kod radnih verzija; CIT 18; mase.
- **3.0.3** – kućica CIM (R30 samo INTERNO, kada su obe kućice pouzdano prazne); CUV uz prethodni tovar; CIT 18 (mase i original po ponudi); zamenjena teretnica; kolona `Izvor` u tmp tabelama (OP_919, već pokrenut); `arhiviraj` bez SMTP-a i sa izveštajem o sandučetu; `Instaliraj.ps1 -ObradaIskljucena` pravi zadatak arhiviranja (07:10, 15:10) pod svc_cimprovera.
- **Rezervna kopija** 2.9.2 je u `backup-pre-3.0.3-20261119-1357`.
- **Pravila** su sada iz 3.0.3 (do sada su bila 2.8.4).
- **Config servera nije menjan.** Novi ključevi imaju podrazumevane vrednosti.


## 2026-11-17 – v2.9.2: platilac preko broja ponude, KP u r57, ispravke posle testova 16.–17.11. i ponovne obrade od UID 191 (pravila ostaju 2.8.4)

- **Platilac preko broja ponude** (`Baza\Ponude.cs`, `Provere.PonudaZaList`): broj ponude iz r7, pa r13, pa r14 („Ponuda 8957“, „Ponuda8957“, „Ponuda br.“, „ponuda:“, „KP Ponuda“, „po ponudi 8926“, „prema ponudi“, „Offer“, „offer nr 5856“, „according offer nr“, „acc. to offer no.“, „Angebot (Nr.)“, „Ajánlat“; najbliži oznaci SRB / KP / 3212). Samo ceo broj (1–6 cifara) se traži parametrizovanim upitom nad `dbo.Ponudba` (samo `PonStPon`, `PonPart`) i `dbo.Partnerji`; važenje se ne proverava. Nađena ponuda: nema KP7-NIJE-PLATILAC / KP7-PLATILAC / KP7-NEJASNO, r7 se ne označava u PRIMER-u, `PlatilacID = PonPart`, `BrojPonude`, poreklo „ponuda 8957 → PonPart naziv“ (100). Nije nađena: greška kao do sada + „Ponuda 8957 nije pronađena u sistemu KP“. Firma X u r7 i ponuda drugog partnera Y: samo INTERNO „r7 navodi X, ponuda 8957 glasi na Y“, upisuje se Y. Baza nedostupna: pošiljaocu ništa, interno „ponuda nije proverena – baza nedostupna“, mail se ponavlja u sledećem prolazu (posle poslednjeg pokušaja – samo interno). `OP_913`: `GRANT SELECT ON dbo.Ponudba` (pokreće korisnik); ponovna obrada čeka to pravo.
- **KP u r57** (`Provere.KP57`, `CimSablon.PrelivanjeR57`): KP u bilo kom obliku („3212“, „3212 KP“, „KP 3212“, „RS: 3212 KP“, „SRB: KP UIC 3212“, „3212 Kombinovani Prevoz“, „Kombinovani prevoz d.o.o.“). Naziv i UIC – ispravno; samo naziv – upozorenje „dopisati UIC 3212“; samo UIC – upozorenje „dopisati naziv“; ni jedno – greška. Dopuna „3212 KP“ u PRIMER-u samo u novom redu, uz srpsku deonicu, nikad pored strane deonice. Redovi r57 koji na skenu prelaze donju liniju rubrike („CIM - overen.pdf“: „5059 Fortrack Rail Kft“, „3212 Kombinovani Prevoz – Subotica br. – Bor Teretna“) pripadaju r57. Sken bez KP u r57/r58a: isečak rubrike se ponovo čita (400 dpi; r57 i kolona prevozilaca velikim slovima i ciframa) i prihvata samo kada nađe KP; srpska deonica u r57 sa ostatkom šifre („32 … Ostružnica – Subotica br.“) ili KP 3212 u r13 → samo interna napomena „KP nije pouzdano pročitan – proveriti ručno“, ne greška; pečat preko r58 bez čitljive šifre i naziva prevoznika → upozorenje. Preporuka za r14 („upišite broj ponude“) se ne daje kada je broj ponude u r7/r13.
- **Klasifikacija** (`LokalniCitac.TipStraneJezgro`, `Raspakivanje.SopstveniPrimer`): „Wagen Liste / Wagenliste / Lista de vagoane / CIT 23“ u naslovu je spisak kola i kada naslov pominje Frachtbrief (CIT 23 Zmajevo-CR.pdf); bez naslova obrasca CIM se prepoznaje po mreži rubrika (poravnat šablon), ne po rečima (opšti uslovi Imerys); sopstveni PDF primer (Title „Primer ispravnog tovarnog lista“ / Producer CimProvera, i pod drugim imenom) se preskače – ne proverava se i ne upisuje. „Liči na obrazac“ (interna ručna provera) samo uz natpis obrasca, mrežu rubrika ili 40+ natpisa. Ime fajla „CIM …“ i sadržaj tovarnog lista (platilac, „CIM 6“, 13.3, CIT 23, tara) → tovarni list, ne faktura („CIM za voz br. 262 ….pdf“). Verzija čitača L21 (keš OCR-a se obnavlja).
- **Interna poruka „nije pročitano“** (`Obrada.MozdaCim`): samo kada strana liči na CIM/CUV ili naslov/tekst maila pominje CIM, CUV, tovarni list, teretnicu ili Frachtbrief; inače samo log i tmpDokument.
- **Isti CIM sa novim prilogom**: pošiljaocu ništa; nova verzija spiska ažurira posao (istorija); u režimu Test kratka interna poruka „[INTERNO] Ažuriran posao“ sa izmenama. Spisak kome fali tara za neka kola → napomena „nedostaje tara: kola …“.
- **Zemlja u r1/r4** iz adrese: poljski poštanski broj „41-800“, PDV broj sa oznakom zemlje („PL6292256576“), gradovi (Zabrze, Gliwice, Žilina…); ne iz r62 ni prevoznika.
- **Bez izmišljenih imena u PRIMER-u**: kontakt „XXXX“ umesto „Marko Marković“ / „John Smith“; kontrola pre slanja (`Dopune.NepoznateReci`) – svaka reč dopune mora biti iz dokumenta, X šablon ili iz rečnika primera; inače se dopuna ne upisuje, a izveštaj ide samo INTERNO (PRIMER-KONTROLA).
- **Duplikati istog voza** (`PosaoIzDokumenata.R62Ispravna`, `UpisUBazu.PosaoPoZnacima`): r62 je ključ samo kada je ispravna (važeći UIC kod zemlje, kontrolna cifra stanice – Luhn); inače posao po zbiru znakova: ID iz naslova ili r8 + relacija, ili kola ≥ 50 % (ispravna kontrolna cifra) + relacija, ili r62 ista osim oznake zemlje; ista prepiska + relacija + NHM + mase ± 1 % (sken bez kola i r8); datum ± 5 dana; različite r8 (Coal 16 / Coal 17) i dve ispravne različite r62 bez ID-a/r8 nisu isti voz. Relacija toleriše nepouzdano pročitanu otpravnu (OCR šum u r16).
- **Mase**: masa sa spiska jednaka drugoj masi iz tovarnog lista (Coal 16, Prahovo 05) ili dve kolone spiska sa istim zbirom (natovarena kola) se ne upisuju – „proveriti kolone spiska“; natovaren spisak se ne pripaja teretnici/poslu praznih istih kola (exLDC7 prazan → LDC8 natovaren); grupa bez kola sa masama grupe 1 se ne pravi (005NISBAR26).
- **Platilac – bliski kandidati**: pravna forma kao znak zemlje (s.r.o./a.s. → SK/CZ; d.o.o. → SRB/HR/SI/BA; Kft./Zrt. → HU; GmbH → DE/AT; Sp. z o.o./S.A. → PL; S.R.L. → RO/IT; A.Ş. → TR), pa zemlja iz dokumenta; sinonim partnera je ceo sadržan u nazivu (pravna forma ostaje), najduži ima prednost. `OP_914`: Budamar South s.r.o. → 3355, Budamar South → 3143, Budamar Logistics → 1580, Budamar → 3143.
- **Šifra stanice sa kosom crtom** („72/12601“) se normalizuje pre traženja po `Kod`.
- **tmpDokument**: ponovo primljen fajl ne prepisuje `JobID` (raniji posao ostaje vezan za dokument).
- **x64 build** (`bin\Release-x64`, na serveru `rezerva-x64-2.9.2`): radi i obrađuje 230 mailova u jednom procesu bez nedostatka memorije, ali 64-bitni Tesseract na nekim skenovima čita drugačije (Drenik UID 533: 15 umesto 201 natpisa, gube se otpravna i uputna) – glavni ostaje 32-bitni build sa obradom u delovima od po 20 mailova.
- **Posle probe**: kopije skena sa jednom masom (Prahovo 05) su isti list (mase se ne sabiraju); ključ spiska „kola:“ razlikuje prazna i natovarena ista kola; isti posao i po istoj ponudi + NHM + broju kola (Bor ID 1657); CUV bez kola sa masama CIM-a istog maila je isti voz (005NISBAR26); list bez obe tačke deonice ide u voz istog maila sa istom stanicom ili robom („12 е въглища.pdf“); ponovo pročitana r7 se ne gubi pri ponovnom čitanju r57/r58a. Masa „1.848,150“ (hiljade + tri decimale) su tone; natovaren spisak ne ide uz posao praznih kola ni iz dosijea; teretnica istog spiska prelazi na posao čiji je tovarni list u istom mailu (LDC8).

## 2026-11-16 – v2.9.1: ispravke upisa poslova (tmp tabele) posle testova 15. i 16.11. (pravila ostaju 2.8.4)

- **Šema** (`OP_916_tmp_Izmene.sql`; u zadatku „OP_914_tmp_Izmene“ – broj 914 je zauzet sinonimima): `tmpJobs.PredajePartneruID`, `Tara1`/`Tara2` (t, NOT NULL 0), `tmpTeretnica.Grupa` (1 = natovarena kola, 2 = prazna / druga roba), nova `planiranje.tmpNHM`, tip `GRANICA` u `tmpSinonimi`, razlozi istorije `POVRATAK_PRAZNIH` i `PONOVLJEN_MAIL`. `OP_911` briše i `tmpNHM`, `OP_913` daje SELECT na `tmpNHM` (pokreće korisnik).
- **NHM iz tarife** (`SQL\NHM\uvoz_nhm_tarife.py` → `OP_917_tmp_NHM_Podaci.sql`, 12 406 redova): NHM1/NHM2 čuvaju `tmpNHM.ID`. Šifra (r24, r21, spisak): 8 cifara → tačan Kod8; Kod6 sa tačno jednim redom → taj red; inače red grupe Kod4; bez šifre – naziv robe (NazivNorm, sinonimi tip NHM). Intermodalni voz: NHM1 = grupa najčešća po tovarnim jedinicama, ostale šifre u napomenu. VRNP stavki = 4 cifre.
- **Jedan voz = jedan posao** (`Baza\UpisVoza.cs`): kopije istog lista (ista r62; bez pouzdane r62 – ista kola (≥ 80 %) ili ista otpravna, uputna i mase) su jedan tovarni list, polje iz najbolje pročitane kopije; listovi istog maila sa istom deonicom KP (Stanica1, Stanica3) su jedan posao (ID 1602 + 1496 → dva posla po 12 kola); drugi list iz istog dosijea i iste deonice se dodaje poslu; grupe posla iz zapisa tovarnih listova (`tmpJobsPolje`, Kolona „TL:…“): grupa 1 = natovarena kola, grupa 2 = prazna kola (CUV / 9922) ili druga roba, više od dve → Napomena; povratak praznih kola (≥ 80 % istih kola, suprotan smer, 30 dana) → grupa 2 istog posla, zaglavlje se ne menja. Ključ posla bez pouzdane r62: `ref:<r8>|<OtpravnaID>|<UputnaID>` (jedinstven, „#2“ za drugi voz).
- **Provera jednom po tovarnom listu** (`Motor.Proveri`): kopije sa istom pouzdanom r62 (original, faktura, list prijema…) se proveravaju i prijavljuju jednom („WAGON 1 stampa.pdf (+4 kopije)“); kopije ostaju za upis (`RezultatProvere.KopijeListova`).
- **Mase** (`PosaoIzDokumenata.Mase`, `IzSpiska`): oznake Neto/Netto/Ntto/Ladung/Wg.Ladung/Masa incărcată/Rakomány tömege, Tara/Tare/Dara/Tara vg./Tara vagona, Bruto/Brutto/Btto/Gesamt/Ukupna težina/Masa brută/Elegytömeg; r25 bez oznaka = masa robe → neto; tara nikad u bruto; dve od tri → treća („izračunato“); nije navedeno → 0. Spisak kola ima prednost: zbir sa spiska (samo mase koje spisak ima), red „Ukupno“ (± 0,5 %, inače „Ukupno“ i ručna provera), prazna kola sa jednom masom → tara; razlika neto r25 ↔ spisak > 1 % → napomena u poreklu i istoriji.
- **Spiskovi** (`ExcelCitac`): kolone kola imaju prednost nad kolonama tovarnih jedinica (LKW „Specification“: Tara vagona / Wg.Ladung / Ukupna težina), zaglavlje u dva reda (CER „Súly (t) – Saját / Rakomány / Elegy“), CIT 23 po numerisanim kolonama (6 neto, 7 tara, 8 bruto) i po šablonu neto + tara = bruto (OCR pomera kolone – Šabac GIPS.pdf str. 7), red „Ukupno“, dužina voza, zbirovi i prelazni put iz zaglavlja (CER „Vonat hossza“, „Érkezési állomás“; PSP „Itinerariu“; CIT 23 „Prevozni put“), prevoznik sa spiska („CER Hungary Zrt. UIC: 3085“).
- **Partneri i prevoznici** (`Poklapanje.Partner`): tačan UIC među Prevoznik = 1, pa među svim partnerima (napomena), pa skraćenica iz r57/r13 kao posebna reč naziva (CRW → „CENTRAL RAILWAYS A.S. CRW“, pouzdanost 90; više kandidata → NULL), pa naziv; bliski kandidati – bira se samo kada jedan odgovara zemlji iz dokumenta ili oznaci uloge. Nazivi zemalja i „Joint stock company“/„J.P.“ ne ulaze u poređenje. KP nije u r57: polazi iz Srbije → PredajeOperateru = prvi prevoznik susedne deonice; završava se u Srbiji → PreuzimaOd = poslednji prevoznik susedne deonice, pa prevoznik sa spiska, pa pošiljalac maila (Prevoznik = 1), pouzdanost ≤ 60. `PredajePartneruID` = primalac iz r4 kada je KP poslednji. Dnevna interna lista „nije nađen u Partnerji / nema UIC / nema oznaku Prevoznik“ (stanje\za_sifarnik.txt, najviše jednom dnevno).
- **Platilac** (`Provere.AnalizirajR7`): „for KP firma“, „za KP firma“, „für KP firma“, „KP: firma“, „KP-CINKOTURK LOJISTIK“ → firma plaća deonicu KP (lažna greška KP7-NIJE-PLATILAC, Draft CIMa i CIT23, UID 531); novi red r7 je nov zapis (prevoznici „RS: KP 3212“ u drugom redu nisu platilac). „SRB: KP UIC 3212, KP“ ostaje greška. Broj ponude iz r7 („KP Ponuda 8957“).
- **Stanice**: šifra stanice iz r62 kada je r16 nema (LDC8 „72 165167“ → 380 Šid), ceo tekst r16 potvrđuje šifru (Kwidzyn); granični prelaz iz `tmpSinonimi` (GRANICA: Kelebia/0711/HU → 328, Tovarnik/HR → 381, Stamora/RO → 93, Kapikule/Svilengrad/Dragoman/Kalotina/BG → 118, Tabanovci/MK → 273; samo po zemlji – pouzdanost 60), iz spiska kada posao nema pouzdan prelaz; Stanica2 i iz zagrade („Beograd Ranžirna (Ostružnica)“ → 240). SRB kodovi bez šifre u šifarniku → `sifarnici\predlog_kodova_stanica.csv` (šifarnik se ne menja).
- **PDF** (`PdfStrane`): `ParsingOptions { UseLenientParsing, SkipMissingFonts }` – „CIM WAGON … stampa.pdf“ (font /Helvetica) se čitaju (strana bez teksta → OCR).
- **CIT 7** (`Cit7Citac`, `Cit7Provera`, `UpisUBazu.PrimeniCit7`): „Correction: Box 25: …“; potpis/pečat prevoznika ili ispravka → bez pravila o pravu raspolaganja; otkačivanje kola i „+ 17 wagons“ nisu deljenje pošiljke; posao po ključu lista, r62, kolima ili dosijeu: Box 25 → neto (spisak ima prednost – razlika u istoriju), „wagon … detached“ → `Otkacena = 1` samo za kola sa spiska sa ispravnom kontrolnom cifrom i samo kada CIT 7 nije sken (OCR može da pogreši cifru – tada napomena „proveriti“), Box 4/10/12 → primalac / uputna (PredajePartneru); istorija (izvor CIT 7, datum) i jedan red u Napomeni.
- **Ponovljeni mail**: odgovor se i dalje ne šalje, ali se prijem beleži (`tmpDokument.BrojPrijema`, `PoslednjePrimljeno`) i tekst maila ide u Napomenu posla (istorija `PONOVLJEN_MAIL`).
- **Napomena, Referenca, BrojPonude**: svaki mail tačno jednom (po zaglavlju „datum pošiljalac: naslov“), i kada se posao ne menja; bez potpisa (posle pozdrava ostaje ime), pravnih upozorenja, linkova i telefona. r8/r14 samo kada liče na oznaku („il 1 42-0003-26“ → „42-0003-26“; „©j 520 o 0“ → NULL).
- **Ponovna obrada** (`ponovna-obrada --od-uid N`): mailovi iz sandučeta (samo čitanje) od UID-a N kao `validate --upis` sa privremenim stanjem – ne šalje se nijedan mail, `stanje\posiljke.json` i ostalo stanje agenta se ne menjaju. Lokalne probe: `validate … --upis --prefiks planiranje.tmpProba` (kopije tmp tabela). Mailovi se obrađuju u delovima od po 20, svaki u posebnom procesu (32-bitni proces sa OCR-om je posle ~70 mailova ostajao bez memorije), sa zajedničkim stanjem dosijea.
- **Forme** (`frmTmpJobs`, `frmTmpTeretnica`): kolone Tara 1, Tara 2, „Predaje partneru“, NHM „šifra – naziv“ iz `tmpNHM`; grupa teretnice i otkačena kola.
- **Ispravke posle probe (odluke 16.11.)**: deonica KP iz šifara u r57 („3212 KP 72 0711 210013“ → Stanica1 328, Stanica3 404; KP poslednji i r10/r12 nečitljivi → i Uputna); Stanica1/Stanica3 se ne pogađaju – ista granična stanica na oba kraja → NULL i kandidati; ista šifra kod više stanica (Wlasna/Kwidzyn) → pravilo 6 (najviše korišćena), nijedna korišćena → NULL i kandidati; skraćenica prevoznika: kandidat sa drugim UIC-om nije pogodak, a kada UIC iz dokumenta ne postoji – samo kandidati bez UIC-a, pouzdanost ≤ 70 i „proveriti“ na dnevnoj listi; HR samo po zemlji → NULL i kandidati (Šid gr. / Bogojevo gr.); `OP_914`: sinonim „CINKOTURK LOJISTIK“ → 2531, prelazi BA/Zvornik → 417, MNE/Bijelo Polje → 1365, Erdut/Dalj → 51, red „HR“ obrisan.
- **Testovi**: 21 nov jedinični test (V291_*), kopije u proveri (`MotorTests`), integracioni test SAD-HER 79 + ponovljeni mail (rollback, `CIMPROVERA_TMP_PREFIKS`).

## 2026-11-14 – v2.9.0: upis poslova i teretnica u privremene tabele planiranje.tmp* (pravila ostaju 2.8.4)

- **Novi korak posle provere** (`Baza\UpisUBazu.cs`): kada je `UpisUBazu = true`, posle provere i izveštaja svaki obrađen mail se upisuje u `planiranje.tmpDokument`, `tmpJobs`, `tmpTeretnica`, `tmpTeretnicaStavke`, `tmpJobsPolje` (poreklo vrednosti) i `tmpJobsIstorija`. Jedan mail = jedna transakcija; greška → rollback, log i jedno interno obaveštenje (najviše jednom na 6 h). Provera i izveštaj se ne menjaju. Ništa vezano za najavu.
- **Posao iz tovarnog lista** (`Baza\PosaoIzDokumenata.cs`): ključ iz dosijea (r62, ili pošiljalac + r8 + relacija) – nov posao, nova verzija (samo promenjena polja, `Verzija + 1`, polja sa `RucnoIzmenjeno = 1` se ne menjaju) ili isti sadržaj (samo veza dokumenta). Platilac za deonicu KP iz r7 (`Provere.AnalizirajR7`, ciljani OCR r7 iz v2.8.4), otpravna r16/r17, uputna r10/r12, deonica KP iz r13 (13.3 redosled prevoznika, 13.4 granični prelazi) i r57: PreuzimaOd/PredajeOperateru = susedni prevoznici (UIC), a kada voz polazi / završava se u Srbiji – pošiljalac / primalac (odluka 14.11.); Stanica1/Stanica3 = tačke predaje u Srbiji sa prednošću „X gr.“ (po nazivu – `Granicna` samo za izbor), odnosno otpravna/uputna. Mase u tonama (bez masa 0; samo tara → bruto = tara), broj kola, NHM1/NHM2, RID (r7 šifra 11) i Kemler/UN samo kada postoje. Napomena posla = tekst maila (najnoviji blok gore, najviše 2000 znakova; ceo tekst u `tmpDokument.TekstMaila`).
- **Teretnica iz spiska kola**: stavka po kolima (broj kola „33839338201-9“; dužina u m, tara i neto u t kao `dbo.TeretnicaStavke` – 14.800 / 19.990; bez podatka 0), Otpravna/Uputna = deonica KP, Izvozna = otpravna, Uvozna = krajnja uputna, Dokument = broj otpravljanja iz r62, VRNP = NHM sa 4 cifre. Spisak se povezuje sa poslom: isti mail → r62 → broj voza (r8 / naslov / zaglavlje spiska) → ista kola → dosije pošiljke; spisak pre tovarnog lista ostaje bez posla i povezuje se kada list stigne. Nova verzija spiska (isti ključ ili ista kola u 10 dana): dodata/uklonjena/izmenjena kola u istoriju. Posle povezivanja posao dobija BrojKola, Bruto, Neto, Duzina, SerijaKola, NHM i OMBroj sa spiska (razlog `SPISAK_KOLA`); razlika u broju kola tovarnog lista i spiska ide u istoriju i poreklo.
- **Šifarnici** (`Baza\Sifarnici.cs`, `Baza\Slicnost.cs`): stanica po nazivu (normalizacija, OCR šum oko naziva, ćirilični natpisi obrasca), duplikati u šifarniku → stanica koja se najčešće koristi u `OP_Jobs`/`TeretnicaStavke` (Portogruaro Caorle → 1009), pa šifra stanice iz dokumenta. Partner po nazivu (`PaNaziv`, `PaDoNaziv`; bez pravnih oblika, zagrada i grada) – prag 0,85, značajna reč bez para drži ocenu ispod praga (pogrešan partner je gori od praznog); prevoznik prvo po tačnom UIC među `Prevoznik = 1` (7853 → 3440 GRAMPET RAIL), naziv za potvrdu; `tmpSinonimi` imaju prednost. NHM: tačno, pa po 4 cifre i podgrupi (252010 → 2520, 992200 → „9922 00“). Ispod praga: NULL, tekst i 3 kandidata u poreklu polja.
- **Serija kola** (`Baza\BrojKola.cs`): dvoslovna oznaka (Ea, Ua, Za, Sg…, kao `dbo.VagoniSerije`) i broj osovina iz 5. i 6. cifre broja kola po tabeli izvedenoj iz 519 378 postojećih stavki; nepouzdane kombinacije (K/O/R, L/S, R → Rg/Ri) ostaju NULL.
- **Spisak kola iz Excel-a** (`ExcelCitac.PodaciPoKolima`, `ZaglavljeSpiska`): tara/neto/bruto, broj osovina, dužina, serija, napomena, Kemler/UN i redni broj po kolima; broj voza, otpravna, uputna i NHM iz zaglavlja CIT 23.
- **Zaštite posle obrade pravih mailova 14.11.**: isti voz (broj iz r8) sa istom otpravnom i uputnom u 10 dana je isti posao i kada je ključ drugačiji (OCR pošiljaoca na drugom skenu); u novoj verziji nepročitana vrednost (NULL/0) ne briše već pronađenu; spisak iz PDF-a/OCR-a ne menja vrednosti spiska iz Excel-a (samo dodata/uklonjena kola), OCR ne menja postojeću vrednost; mase po kolima sa smislom (tara 8–40 t, neto 0 ili 1–100 t) – pomerene kolone skena se odbacuju; bruto sa spiska samo kada spisak ima taru (inače ostaje bruto lista); mase „2.234533“, „Btto: 2.090,52 to“, „Netta“, oba razdvajača; tačka predaje – prednost granična stanica.
- **Odluke 14.11. (posle tačke 8)**:
  - partner: dva kandidata bliža od 0,05 → NULL i kandidati (izuzetak `tmpSinonimi`); „Panšped“ → 1969 (`OP_914_tmp_Sinonimi.sql`);
  - platilac uvek iz r7, iz zapisa za srpsku deonicu (SRB, RS, IŽS, ŽS, KP, Kombinovani prevoz, 3212…) ili za ceo put – r15 se više ne koristi;
  - Pančevo → 246 (sinonimi „Pančevo“, „Pančevo Glavna“; sinonim važi i kada je izabrana stanica 1464 „Pančevo“);
  - PreuzimaOd / PredajeOperateru samo iz lanca prevoznika (r57/r13): prevoznik pre / posle KP-a, KP prvi → NULL, poslednji → NULL (zamenjuje „pošiljalac / primalac“);
  - Stanica2 = utovarno mesto („u.m. Kukujevci“) iz r16, naslova maila, imena fajla ili zaglavlja spiska, kada nije otpravna stanica;
  - dužina: sa spiska, inače poslednja dužina istih kola iz `dbo.TeretnicaStavke` (poreklo „istorija“), inače NULL (i u poslu, ne 0);
  - prioritet izvora spiska: novija verzija ima prednost nad starijom; u istom mailu Excel ima prednost nad skenom; OCR ne gazi popunjenu vrednost iz Excel-a.
- **Izveštaj** (`Obrada.NapomenaBrojaKola`): interna napomena „Broj kola u r21 (26) ne odgovara spisku kola (28).“ kada su list i spisak u istom mailu ili dosijeu.
- **Config / server**: `UpisUBazu` (podrazumevano false u kodu, true u App.config), konekcija samo `Konekcija.dpapi` (DPAPI pod servisnim nalogom; `Instaliraj.ps1` korak 3c – lokalno `.\SQLEXPRESS2008K`, Windows prijava `svc_cimprovera`, bez lozinke) ili `CIMPROVERA_KONEKCIJA` za ručni test; otvoreni tekst se ne koristi. `--test-veze` proverava prava. `validate --upis [--meta <json>]` za ručnu obradu foldera sa upisom.
- **SQL** (`Saobracaj\Planiranje\SQL`): `OP_910_tmp_Kreiranje.sql`, `OP_911_tmp_Brisanje.sql`, `OP_912_tmp_Forme.sql` (forme `frmTmpJobs`, `frmTmpTeretnica` u Priprema → Porudžbine), `OP_913_tmp_Prava.sql` (login `KPSRV-NOVI\svc_cimprovera`: pisanje samo u `planiranje.tmp*`, čitanje šifarnika i tabela za poređenje), `OP_914_tmp_Sinonimi.sql` (potvrđeni prevodi), `OP_915_tmp_BrisanjePodataka.sql` (samo podaci, tabele i sinonimi ostaju). Baza je na nivou kompatibilnosti 80 – filtrirani indeksi traže `ARITHABORT ON` (agent ga postavlja pri otvaranju konekcije).

## 2026-11-14 – v2.8.4: ispravke posle pravog saobraćaja 13–14.11. i priprema za produkciju

- **Strana 2/2 spiska kola** (`LokalniCitac.NastavakSpiska`): zaglavlje kolona CIT 23 ili red zbirova „Σ“ → nastavak spiska, nikad tovarni list. Natpisi koji samo liče na rubrike bez natpisa obrasca nisu „neprepoznat CIM“.
- **Bez odgovora samo kad je sigurno**: mail bez tovarnog lista (spisak kola, carinski dokumenti, najava, sastav voza) ne dobija nikakav odgovor – samo red u logu. Strana koja liči na obrazac CIM/CUV a nije pročitana (`LokalniCitac.LiciNaObrazac`) ide na internu ručnu proveru. JCI „Specifikacija prevoznih sredstava uz rubriku 18“ je carinski dokument.
- **Položeni i crno-beli skenovi** (`Ocr.Prepoznaj`, `PdfCrtac`): orijentacija (OSD, proba 90°/270°) ispod 0,75; ugao po strani važi za svako iscrtavanje i uzima u obzir /Rotate strane; 1-bit sken – sivi tonovi, uvećanje, nagib. Sken obrasca bez pročitanih natpisa prepoznaje se po okviru i brojevima rubrika uz šifru stanice (voz 258).
- **r7** (`Provere.AnalizirajR7`, `LokalniCitac.PonoviR7`): tolerancija jednog slova za veznike i reči za platioca, nove reči za platioca, naziv do kraja reda, „SRB: KP 3212“ → upozorenje „nejasno“, šifra 16 samo u propisanom obliku, ponovni OCR isečka r7.
- **Anotacije** (`PdfStrane.FreeTextAnotacije`): vidljive FreeText anotacije koje se štampaju su podatak (SAD HER 79 r58a „UIC: 3212“, GK30 r62 preduzeće 3212 → KP tovarni list).
- **Zemlja, r29, r30, r24**: zemlja posle mesta je zemlja; nepoznata reč na kraju adrese uz uputnu u inostranstvu → napomena „proverite zemlju“; datum „2026.10.26“; X po obliku (`CimSablon.ImaX`); K-505 kućica r24; sporno čitanje kućice ne menja cifre opšteg OCR-a.
- **X19**: neupisana identifikacija na spisku je napomena.
- **Ponavljanja** (`Ponavljanja.cs`, `stanje\ponavljanja.json`): isti prilog i isti tovarni list (ključ: r62 sa slovnim brojem otpravljanja, pošiljalac + r8 + relacija, sadržaj) se ne prijavljuju ponovo; jedna interna poruka po mailu.
- **Dosije pošiljke** (`Dosije.cs`, `stanje\posiljke.json`): povezivanje mailova (7 dana), priloženost na celom dosijeu, „nova verzija – ispravljeno / ostalo“, overena verzija digitalnog lista (samo r58a, r62, r29). `validate --stanje` i `.eml` kao ulaz; `preuzmi <uid> --eml`.
- **Ko popunjava** (`popunjava` i `popunjava_basis` u pravilima, odluka KP 2026-11-14): r57 i r58a pošiljalac (KP57, R57, R58A – greške pošiljaoca); r62 pošiljalac ako zna – prazan/nepotpun r62 je napomena za spoljnog pošiljaoca, kod KP tovarnog lista interni nalaz; r49 i r50 prevoznik – samo INTERNO; ostale rubrike 1–30 pošiljalac.
- **Nova verzija** navodi samo greške, bez napomena. **Naslov** sa nepouzdanom r62: „… Tovarni list CIM (<fajl>) – r62 nečitljiva“.
- **„Out of memory.“ u ciljanom OCR-u** (`LokalniCitac.CiljaniOcr`, `Slike.Unutar`): nije bio nedostatak memorije – kućica preslikana ispod ivice strane (ZIJIN C1-2298 str. 5) davala je isečak van slike, što GDI+ prijavljuje kao OutOfMemoryException. Takva kućica se preskače, isečak ostaje u slici, greška jedne kućice ne prekida ostale. Proces ostaje 32-bitni (x64 radi sa svim bibliotekama, ali menja OCR rezultate bez koristi za ovaj problem). Čitač L20.
- **Primaoci u Live režimu** (`Mail\PrimaociLive.cs`, samo priprema): odgovor svima iz prepiske, nit i naslov „RE: … – CIM provera: …“; Test zaglavlje `X-CimProvera-Live-Primaoci`.
- **Interni izveštaji**: „Primer ispravke je u prilogu.“; nepouzdano pročitane rubrike u jednom redu.
- **r62 nečitljiva**: rukom upisana r62 sa nepouzdanim ciframa se ne koristi za odluke.
- **Zaštita režima Test** (`Slanje.Posalji`): svaki primalac osim agenti@kprevoz.co.rs se uklanja pre slanja; u log „TEST: uklonjen primalac …“.

## 2026-11-14 – v2.8.3: ispravke posle testa sa 6 mailova (13–14.11.)

- **Bez izmišljenih naziva** (`Pravila\Dopune.cs`): naziv/adresa/platilac/primalac u dopuni su šablon („XXXXX, ulica i broj, poštanski broj mesto, XX“, „Platilac za deonicu SRB: XXXXX“). Izvor „Transport Partner d.o.o.“ (R1/R4 i KP7-PLATILAC) uklonjen. Na skenu nema dopune u rubrici koja nije pouzdano pročitana. Test `Dopune_nikad_ne_izmisljaju_naziv_firme` pada ako dopuna sadrži naziv firme koji nije pročitan iz priloga.
- **Zemlja r1/r4**: iz adrese (`Dopune.ZemljaIzAdrese` – poštanski broj sa oznakom zemlje, poznata mesta), pa iz stanice te strane; nikad druga strana ni r62; nepoznato „XX“. HERSAD79/80 r1 → DE.
- **Interni redovi**: odeljak „INTERNO (ne ide pošiljaocu)“ na dnu maila (Test); u Live nikad pošiljaocu (`Izvestaj.ZaPosiljaoca`). REC4 (r57) obrisan.
- **Kolona „Kako treba da izgleda“** iz iste dopune kao PDF primer; r58a = preduzeće iz r62; NHM „XXXXXX“; „posle „…““ samo iza reda sa bar 3 slova/cifre.
- **Najava voza** (`Citanje\NajavaVoza.cs`): poseban tip, ne proverava se; u log broj voza, stanice, broj kola, težina, dužina, ETA. „Натурен лист на влак“ → sastav voza.
- **TCDD 3370A** (`sablon\obrasci\tcdd-3370a.json`): raspored CIT, visina natpisa 0,0042 (podaci TCDD štampe su sitni i ranije su odbacivani kao natpisi), r16/r62 kućice i r29 na mestu TCDD štampe; bira se samo kada je na strani „Taşıma Belgesi“ (`natpisi` u šablonu, prednost pred nacionalnim šablonima). r7/r15 „FREIGHT PAYER FOR X AND KP3212 – Y“ → platilac za Srbiju Y.
- **CIT 2006 sa skena druge razmere** (`Obrasci.HipotezaOkvir`): početno poravnanje po okviru obrasca, potvrđeno sa ≥ 6 krugova brojeva rubrika (SET EXPORT str. 4: ranije 0 sidara, sada 91).
- **Interni izveštaj**: kratak uvod bez pisma (`Izvestaj.UvodInternogKratak`), listovi grupisani po fajlu.
- **Sitnice**: naslov bez „CIM CIM“; `DnoNatpisa` – viši pojas odmah ispod natpisa je upisan tekst (r29 „Wittenberg“ više ne ide na marginu); Excel sa oznakama UTI bez kola → „spisak tovarnih jedinica“; trajanje obrade svakog maila u log; mail sa ≥ 6 PDF/slika ili ≥ 8 MB obrađuje se posle ostalih u krugu, a poslednji UID se pomera samo preko neprekinutog niza završenih poruka.

## 2026-11-13 – v2.8.2: šabloni umesto izmišljenih brojeva, r25, CIT 7 samo pouzdana veza, A4

- **PDF primer – šabloni sa X** (`Pravila\Dopune.cs`, klasa `Sablon`)
  - Brojevi propisanog oblika se ne izmišljaju: broj otpravljanja „XXXXX-X“, šifra stanice „XX XXXXX-X“, broj kola „XX XX XXXX XXX-X“, MRN „26RSXXXXXXXXXXXXX“, preduzeće „XXXX“ (kada nije poznato iz r58a).
  - Datum se uzima iz dokumenta, a nepoznat sat je „XX“ („11-13-XX“).
  - Ime, telefon i mail ostaju realan primer.
- **r25**
  - Natpis, tačkice ili tekst umesto broja daju grešku „Rubrika 25: masa nije upisana kao broj“.
  - U primeru se „X kg“ upisuje u redove koje obrazac ima (T= / N= / G=, Netto / Tare / Brutto).
  - Mase koje se mogu izračunati iz Excel spiska kola (zbir kolona tara / neto / bruto) upisuju se kao prave vrednosti. COAL 16: tara 703 000 kg.
- **CIT 7**: veza samo po identifikaciji (r62), brojevima kola ili referenci (r8). Bez pouzdane veze CIT 7 je „NEPOVEZAN“ (CUV_257).
- **R1/R4/R1-ISO/R4-ISO**: zemlja se traži samo u redovima adrese, ne u nazivu firme. Za 55 16261 to sada daje grešku R1 „nedostaje zemlja“, sa dopunom HU.
- **PDF primer – izgled**: strana ostaje A4 (list se umanji); ono što ne staje ide na donju marginu, sa brojem u krugu. Dopuna ne ide u red štampanih natpisa na vrhu rubrike.
- **Završne ispravke primera**
  - r62 po poljima (kućice 62.1–62.4); mase sa razmakom („703 000 kg“).
  - Krug je uvek u svojoj rubrici, van okvira drugih rubrika.
  - Datum se uzima samo iz dokumenta; nepoznat je „XXXX-XX-XX“ / „MM-DD-XX“.
- **Testovi**: 450 prolazi, 1 preskočen.

## 2026-11-13 – v2.8.1 (program i pravila): dopune posle prihvatanja v2.8

Detalji su u `cim_validation_rules.json` → `meta.changelog` (v2.8.1). Program ima verziju 2.8.1 (csproj `<Version>`), a log svakog kruga počinje redom „Program 2.8.1, pravila 2.8.1“.

- **`.strane.json` samo u testovima.** U obradi maila takav prilog se ignoriše; u log ide upozorenje „nedozvoljen tip priloga“. `validate` ga prihvata samo uz `--test-strane`.
- **r62 na skenu (GIPS)**
  - Ciljani OCR kućica čita dva isečka: osnovni i očišćen (proširen za 30 % gore i dole, bez isprekidanih pregrada i tačaka). Glasa i sa ciframa opšteg OCR-a.
  - GIPS: 72 / 163501 / 3212 / 158900, umesto „jj2 1 6350.1 / 3212“.
  - Nepouzdano čitanje daje internu napomenu „r62 nečitljiva – proveriti ručno“ (sa onim što je agent pročitao), a ne grešku.
- **Jezik za opšte domene** (gmail.com, yahoo.com, outlook.com, hotmail.com, live.com, icloud.com…): određuje se po tekstu koji je pošiljalac sam napisao (naslov i telo, bez citata i potpisa). Primer: „IZVOZ“ daje srpski. `validate --naslov … --telo …`.
- **Excel spiskovi kola** (55 16261, CUV_257, CIM COAL 16) dodati su u test podatke; X26 više nije greška.
  - COAL 16: `wagon list 16.xlsx` nema mase robe (sva kola „Empty“, samo tara), pa R25-MASA ostaje greška. Poruka to sada kaže.
- **CIT 7 – naknadni zahtev**
  - Čitač obrasca: `Citanje\Cit7Citac.cs`.
  - Veza sa tovarnim listom iz istog maila ili iz istorije obrađenih listova (`stanje\listovi.json`, najviše 3000 zapisa i 180 dana; samo r62, strane, relacija, r7 i brojevi kola).
  - Poseban interni izveštaj „[INTERNO] CIT 7 – naknadni zahtev – …“: šta se menja (stara → nova vrednost), razlike između CIT 7 i lista i upozorenja (duplikat lista, r7 „Primalac nema pravo raspolaganja“ / 7.1, deljenje pošiljke, carinsko područje). Pošiljaocu ništa.
- **Testovi**: `TestniPrimeriTests` +17.
- **PDF primer – novi izgled** (`PrimerPdf.cs`, `Pravila\Dopune.cs`)
  - Nema strane sa legendom i tabelom; PDF ima samo strane lista (i spiska kola kada na njemu ima nalaza).
  - Upisan tekst ostaje vidljiv, a oko rubrike je samo tanak okvir. Crvenom se dopisuje samo ono što nedostaje: prvo ispod poslednjeg upisanog reda, pa desno od teksta, pa u drugi prazan prostor rubrike (pravougaonik bez mastila na slici strane), Arial 9 → 6 pt.
  - Pogrešan deo se precrtava, a ispravka ide pored. To se radi samo nad stvarnim rečima (tekstualni sloj, OCR, Word); kod polja PDF obrasca položaj reči je procena, pa se samo dopisuje.
  - Pomak tekstualnog sloja prema iscrtanoj strani (CropBox) određuje se po mastilu.
  - Krug sa brojem iz tabele maila (ispravke i napomene se broje posebno) stoji u gornjem desnom uglu i ne prekriva tekst.
  - Što ne stane ni sa 6 pt ide na marginu strane, pored rubrike, sa istim brojem.
  - Dopuna (`Nalaz.Dopuna`, `Pogresno`, `DopunaSigurna`) je stvarna vrednost iz dokumenata ili realan primer. Opis formata („naziv, ulica i broj“, „<šifra>“, „npr.“) se nikad ne upisuje.
- **Mail**: pasus o primeru je posle tabela, sa novim tekstom (brojevi u krugovima = brojevi u tabeli).
- **Testovi za primer**: nema legende; dopuna nije opis; krug sa brojem iz tabele za svaki nalaz koji nije interni; dopuna je u svojoj rubrici; pasus. Ukupno 446 prolazi, 1 preskočen.

## 2026-11-13 – pravila v2.8: ispravke posle testa („Testni primeri“, 9 dokumenata)

Detaljan spisak izmena pravila je u `cim_validation_rules.json` → `meta.changelog` (v2.8). Ukratko:

- **r7 – platilac**
  - Prepoznaje se i sa greškama u kucanju i OCR-a („Payer fo/on“, „Frachjzahjler“).
  - „Serbian path/section“ i „IŽS“ znače Srbiju.
  - „Payer for HU: A; SRB: B“ znači da je B platilac za SRB.
  - Naziv platioca se završava na kraju rečenice ili reda, pa „KP/26“ iz „CIM 6: …“ nije platilac.
  - G5 (oblik „šifra + tekst“) je samo upozorenje.
- **Tip strane**
  - Sadržaj ima prednost nad imenom fajla.
  - Natpis obrasca CIM/CUV čini stranu tovarnim listom; kopije i poleđine lista se pripajaju listu i nisu faktura.
  - CIT 7 (naknadni nalog) je poseban dokument.
  - Bez tovarnog lista, a sa skenom niske pouzdanosti: interna ručna provera, nikad „nema tovarnog lista“.
- **Interni izveštaj**
  - List koji je izdao KP (r62 = 3212) i list na ručnoj proveri dobijaju samo interni izveštaj, uvek na srpskom.
  - Nalazi „samo interno“ (R49, R50, REC1, REC8) filtriraju se iz izveštaja za pošiljaoca i iz PDF primera, i u režimu Test.
- **Nečitljiv sken** (OCR ispod 0,75): nema grešaka ni upozorenja o sadržaju, samo interne napomene „proveriti ručno“.
- **Jezik**: određuje se po pošiljaocu – interni i .rs/.ba/.me/.hr/.si dobijaju srpski, ostali engleski. Svako pravilo ima `primer_en`.
- **Čitanje**
  - r62 se deli po obliku.
  - Vrednosti polja PDF obrasca (AcroForm) nikad nisu natpis i nisu „nečitljive“.
  - U r9 su nazivi dokumenata podatak.
  - Adresa se proverava po sadržaju cele rubrike.
- **R62 i R58A** važe za svaki list. Kada je r62 = 3212, za r58a važi KP2.
- **Izveštaj**
  - Uklonjen je šum: REC3, KP6, REC6.
  - Nalazi su grupisani po tovarnom listu (podnaslov sa r62 i stranama), a dva lista iz istog fajla imaju posebne oznake.
  - Primer zemlje se uzima iz lista.
  - Spisak kola u primerima je bez šifre 271.
- **Test podaci**
  - `testovi\nezavisni\2026-11-13\` (*.strane.json = pročitane strane iz keša agenta); `validate` prihvata i `<ime>.strane.json`.
  - `validate` određuje jezik po `--posiljalac` (ili `--en` / `--sr`).
- **Testovi**: `TestniPrimeriTests` (26), dopune `MotorTests`, ažuriran snimak nalaza (REC3/REC6 uklonjeni, R58A → KP2 za r62 = 3212, R62 za prazne r62). Ukupno 417 prolazi, 1 preskočen.

## 2026-11-13 – slike iz potpisa i logo se ne proveravaju

- Slika-prilog se ne čita (nema OCR-a) i **ne vodi na ručnu proveru** kada je logo, slika iz potpisa ili ikona:
  - manja od 15 KB;
  - manja od 250 000 piksela (npr. 500×500);
  - traka ili baner (odnos stranica ≥ 3, kraća strana < 500 px);
  - ime logo/signature/potpis/ikona društvene mreže, uz manje od 1,5 Mpx.
- Sken ili fotografija tovarnog lista (velika slika) čita se kao i do sada.
- U logu piše „slika iz potpisa/logo, ne proverava se: <razlog>“, a u redu „Prilozi:“ „slika iz potpisa/logo (ne proverava se)“.
- Mail koji ima samo takve slike ne daje internu „ručnu proveru“.
- Testovi: `UkrasTests` (5).

## 2026-11-13 – tovarni list CIM/CUV kao Word dokument (CUV_exGK33)

Pravila ostaju v2.7.1. Težine pravila nisu menjane. Na server se ne postavlja dok se ne potvrdi da Syncfusion licenca dozvoljava upotrebu na serveru.

- **Word → PDF preko Syncfusion DocIO 18.4.0.34** (`Syncfusion.DocToPDFConverter.WinForms`, isti major kao aplikacija Saobracaj)
  - Formati: .docx, .docm, .doc, .dot, .dotx, .rtf.
  - Pretvaranje radi u memoriji: bez Office-a, bez prozora i bez privremenih fajlova. Ograničenje je 60 s po fajlu.
  - .odt DocIO ne čita, pa ide na ručnu proveru sa razlogom.
  - Word tabela obrasca (.docx) se i dalje čita direktno iz ćelija. Pretvaranje se koristi tek kada tabele nema.
- **Licencni ključ**
  - Čita se samo iz `Syncfusion.dpapi`: DPAPI pod nalogom agenta, upisuje ga `Instaliraj.ps1`, korak 3b. Ključ nije u kodu, config-u, logu ni git-u (`*.dpapi` je u `.gitignore`).
  - Bez ključa se ništa ne pretvara. Word prilog ide na ručnu proveru, greška se upisuje u log i šalje se jedno interno obaveštenje.
  - `--test-veze` prikazuje stanje ključa.
- **PDF dobijen iz Word-a**
  - Podaci se čitaju samo iz tekstualnog sloja, sa koordinatama.
  - Natpisi obrasca (slika iz zaglavlja) se prepoznaju OCR-om uvećane slike i služe samo kao sidra; nikad nisu podatak.
  - Šablon CIT 2006 se poravnava po linijama, brojevima rubrika i natpisima sa slike strane.
- **Dodela po bloku**
  - Reči jednog Word okvira čine blok. Ceo blok ide u rubriku u kojoj je veći deo njegovog teksta, npr. tekst r13 koji prelazi u r14 ostaje u r13.
  - Tekst okvira koji se na strani ne vidi (pokriven drugim okvirom) se ne čita.
- **Polja za čekiranje (r20, r22, r23, r30, r52, r58b):** označen je kvadratić u kome je centar vidljivog „X“ iz tekstualnog sloja.
- **r62 na Word strani:** delovi se čitaju po kućicama šablona (zemlja, stanica, preduzeće, broj).
- **Na Word strani nema „nečitljivih“ rubrika** (isto kao kod Excel tabele).
- **Prilozi:** Word prilog koji se ne pretvori, ili čije ime liči na tovarni list a obrazac nije prepoznat, ide na ručnu proveru. Pošiljaocu se nikad ne javlja „nema tovarnog lista“.
- **Log za svaki Word prilog:** da je pretvoren, trajanje, broj strana i vrsta svake strane.
- **PDF primer:** pravi se i za Word tovarni list, preko PDF-a dobijenog pretvaranjem.
- **PDF sa poljima obrasca (AcroForm, npr. CIM_draft_GK30):** vrednosti se čitaju iz polja preko PdfPig-a (postojalo je i ranije; sada je pokriveno testom).
- **Ispravka (svi formati):** „KP(3212)“ u r57 više ne daje lažno upozorenje „naziv ')'“ uz šifru 3212.
- **Testovi:** novi `WordTests` (13). Bez ključa se 9 testova koji traže pretvaranje preskače, uz razlog.

## 2026-11-13 – HITNO: obrada sanduča stajala od 08:49

- **Uzrok:** `TekstUtil.BezDijakritika` je normalizovao tekst znak po znak.
  - Znak van osnovne ravni (emoji, npr. 🙂 u naslovu ili potpisu maila) zapisan je kao par surogata, pa je polovina para izazivala `Invalid Unicode code point`.
  - Sada se par prepisuje ceo, a usamljeni surogat (zaista neispravan tekst) menja se znakom U+FFFD (`TekstUtil.Ocisti`).
  - `TekstUtil.Normalizuj` ne baca izuzetak: ako normalizacija ne uspe, vraća tekst bez nje i upisuje upozorenje u log. Isto važi za `CimSablon.Norm` (PDF, OCR, Excel i Word tekst).
- **Jedna poruka ne zaustavlja ostale** (`RedPoruka`)
  - Svaka poruka se obrađuje u svom `try/catch`.
  - Pre obrade se u log upisuju UID, Message-ID, pošiljalac, naslov i imena priloga.
  - Posle greške obrada nastavlja sa sledećom porukom. Poslednji UID se ne pomera preko poruke koja čeka ponovni pokušaj.
  - Posle 3 neuspela pokušaja (`MaxPokusaja` = 3) poruka dobija status `GreskaRucnaProvera` i više se ne pokušava. Tada se jednom šalje interno obaveštenje (UID, naslov, pošiljalac, greška); pošiljaocu ništa.
- **Upozorenja**
  - Vreme upozorenja se upisuje tek posle pokušaja slanja. Neuspelo slanje (npr. 535) ponavlja se za 10 minuta i više ne „troši“ upozorenje za 6 sati.
  - Greška celog kruga (prijava, mreža) šalje se najviše jednom na sat.
  - Svaki ishod upozorenja (poslato, nije poslato, preskočeno) vidi se u logu.
  - Slanje upozorenja koristi isti nalog i lozinku kao izveštaji.
- **Log**
  - Mail bez priloga sada ima red „mail nema priloga – preskočeno (BezPriloga)“. Ranije je bio potpuno nevidljiv.
  - Broj neispravnih Unicode znakova i znakovi van osnovne ravni (npr. U+1F642) upisuju se za svaki mail, bez ostalog sadržaja.
- **Testovi**: `RedPorukaTests` (7).

## 2026-11-13 – čitač L17: tovarni list kao Excel/Word (mail „HER-SAD 79“)

Pravila ostaju v2.7.1. Težine pravila nisu menjane.

- **Tovarni list CIM/CUV iz Excela (.xlsx/.xls/.xlsm) i Worda (.docx/.docm)**
  - Prepoznaje se po naslovu obrasca (na bilo kom jeziku) i po brojevima rubrika (najmanje 10 ćelija, od toga najmanje 8 osnovnih). Ime fajla nije dokaz.
  - Vrednosti se čitaju direktno iz ćelija, bez OCR-a. Svaka vrednost pripada najbližoj rubrici gore-levo. Natpisi iz rečnika služe kao putokazi i ne čitaju se kao vrednosti.
  - Šifre upisane po jednu cifru u ćeliji (r12, r17, r62) spajaju se, npr. „80 10128-7“. Polje „X“ se čita za r30 (CIM/CUV), r20 i ostale rubrike.
  - Rečnik natpisa dopunjen je češkim i nemačkim natpisima (+42 reči).
  - Ako obrazac ima naslov, a rubrike nisu pouzdano pročitane, sledi ručna provera sa razlogom, nikad „nema tovarnog lista“.
- **Isti list kao PDF i kao Excel** proverava se jednom:
  - PDF, ako je potpisan ili pečatiran (sken, r1 potpis ili popunjena r58a);
  - u suprotnom tabela.
  - U opisu dokumenta piše koji je fajl proveren.
- **Spisak priloga u svakom odgovoru**: red „Prilozi: …“ sa klasifikacijom svakog fajla.
- **Nove vrste priloga**
  - Izveštaj o sastavu voza (MÁV VTK / Vonatösszeállítás / Zugvorbereitung / Meldezettel): ne proverava se, nije potreban u r9 i ne izaziva grešku.
  - Loadlist/Trainlist: spisak tovarnih jedinica, izvor podataka kao spisak kola.
  - HSL Wagenliste (.xls): spisak kola. Broj kola raspoređen u pet ćelija (2|2|4|3|1) spaja se u jedan broj.
- **Tovarni list nije nađen, a neki prilog nije pročitan ili prepoznat**
  - Šalje se samo interna poruka „[INTERNO] Ručna provera“: „Tovarni list nije automatski prepoznat. Prilog <ime> nije mogao da se pročita – proverite ručno.“
  - Pošiljalac ne dobija ništa.
  - U test režimu poruka ide na adresu izveštaja, u live režimu na KopijaNa i UpozorenjaNa.
- **R22 (naročita pošiljka)** prikazuje se pod rubrikom 22. X5 (šifra 7.11) ostaje pod rubrikom 7.
- **PDF primer i za Excel/Word tovarni list**
  - Primer se uvek šalje kao PDF, bez obzira na to u kom je formatu poslat tovarni list.
  - List obrasca se crta iz ćelija: širine kolona, visine vrsta, spojene ćelije i sivi okvir svake rubrike od njenog broja do sledećeg broja rubrike.
  - Na nacrtan list se kao kod PDF-a ucrtavaju ispravke (crveno) i napomene (narandžasto), a dodaju se i legenda i žig.
  - Ime fajla nosi i alfanumerički broj otpravljanja, npr. `PRIMER_801012873127HER-SAD79.pdf`.
  - Nova biblioteka nije potrebna (GDI+ i PdfPig, kao do sada).
- **Dijagnostika**: `Saobracaj.Agent.CimProvera.exe tabela <fajl> [--celije]`.
- **Testovi**: novi `TabelarniTests` (12). Ukupno 362 prolazi, 1 preskočen (Kelebija 2006 – nema fajla).
