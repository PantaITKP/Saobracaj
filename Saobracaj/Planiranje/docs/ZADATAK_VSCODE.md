# Zadatak za izradu u VS Code (Claude Code): izveštaj Largo vs cenovnik + Lead → Tražnja + Ponuda

Projekat: `Saobracaj` (WinForms, .NET Framework), folder `Saobracaj\Saobracaj\Planiranje`. Pročitaj pre rada, redom:
`docs/SPECIFIKACIJA_PLANIRANJE.md` (pravila 3.x), `docs/SPECIFIKACIJA_PONUDE.md`, `docs/PRENOS_PONUDE_U_LARGO.md`, `docs/PREDLOG_LEAD_TRAZNJA_PONUDA.md`.
Kod koji je već napisan **nije preveden ni probavan**: prvo prevedi projekat i ispravi greške u fajlovima iz odeljka 1.

## Pravila rada
- Baza: `WindowsFormsApplication1.Properties.Settings.NedraConnectionString`. **Lozinku ne upisuj ni u kod ni u dokumente ni u komentare.** Za razvoj koristi nalog sa najmanjim pravima (ne `sa`).
- Upis u `dbo` (Largo) samo u fazi upisa (odeljak 4), uvek prvo probni upis sa `ROLLBACK`, stvarni tek uz `PONUDA_LARGO_UPIS = 1`.
- Ostala pravila Planiranja: `BaseForm`, `*.NoviIzgled.cs`, `PraviloPristupa`, repozitorijumi preko `Db.*`, SQL u novim idempotentnim skriptama (BOM UTF-8), nove `.cs` dodati u `Saobracaj.csproj`.
- Izmene postojećih fajlova svedi na minimum; ne briši tuđe izmene (fajlovi su se menjali posle prvih verzija, proveri `git diff`).

## 1. Prevesti i proveriti već napisano
| Fajl | Namena |
|---|---|
| `Pravila/PonudaPredpregled.cs`, `Modeli/PonudaIspis.cs` | predpregled/štampa ponude (A4) |
| `Podaci/PonudeLargoRepo.cs`, `Forme/frmOPPonude.Largo.cs` | upis u Largo (probni/stvarni) |
| `Podaci/IzvestajLargoRepo.cs`, `Forme/frmOPPonude.Izvestaj.cs` | izveštaj iz odeljka 2 |
| `SQL/OP_041_LargoAnaliza.sql`, `SQL/OP_042_PonudaLargoUpis.sql` | analiza brojača, prekidač upisa |

## 2. Izveštaj: Largo ponude od 25.10.2026 vs cenovnik
**Cilj:** za sve stavke Largo ponuda (`dbo.Ponudba`/`PonudbaPostav`, pogled `planiranje.OP_vPonudaLargo`) od zadatog datuma uporediti **cenu unetu u Largu** sa **cenom po našem cenovniku**.
**Izlaz (kolone):** Ponuda, Datum, Platilac, Stavka, Artikal, Relacija, NHM, Masa t, Km, Osnova km, Slučaj, Cena uneta, Valuta, Cena izračunata, Razlika, Razlika %, Napomena. Prikaz u tabeli + izvoz u CSV (UTF-8 BOM, `;`, decimalni zarez).
**Pokretanje:** dugme „Izveštaj: Largo vs cenovnik“ u tabu „Slične ponude“ (`frmOPPonude`), traži datum (podrazumevano 25.10.2026).

**Obračun (već u `IzvestajLargoRepo.Napravi`):** ruta iz naziva artikla (`FaktureRuta.Razlozi` → stanice, `FaktureRuta.Km`), km komercijalni ako postoji, inače mrežni; cena preko `CenovnikObracun.IzracunajPoOsnovi`. 2 stanice = jedan pravac puno, 3 stanice = dva pravca puno-prazno. RID kad je NHM tarifni razred 2 (`planiranje.tmpNHM`), inače Jeftina roba. Masa iz stavke (t); bez mase nema cene. Usluge i neprepoznate relacije nemaju izračunatu cenu, razlog ide u „Napomena“.

**Šta proveriti i poboljšati:**
1. Prevesti; proveriti stvarne kolone pogleda `OP_vPonudaLargo` (koristi se: `PonStPon, Datum, Partner, RB, ArtikalSifra, Relacija, Masa, Cena, Valuta, NHM`).
2. Masa: u Largu je `PonPKol2` često 0 (npr. ponuda 9491). Predlog: ako je 0, probati masu iz teksta ponude (Tekst 3, „bruto težina … t“) ili ostaviti prazno uz napomenu.
3. Ponude sa više masa po relaciji (kao 9493: 1200–2200 t) su zasebne stavke; proveriti da svaka dobije svoju cenu.
4. Smer (puno/prazno) se pretpostavlja; razmotriti čitanje iz načina isporuke (`PonNacinDobave`: 6 = prazno, 8 = puno/prazno), pošto je to vidljivo u Largu.
5. Dodati rezime na dnu: broj stavki, koliko ih je uporedivo, prosečna i najveća razlika po partneru.
6. Ne meša se valuta: razlika se računa samo za EUR.
7. Proveriti na ponudi 9491 (Dimitrovgrad gr – Subotica gr, 1000 t, NHM 8606 99, uneta 10.869) i 9493 (Vršac gr – Beograd – Vršac gr, mase 1200–2200 t, ceni 7.847–9.437).

**Prihvatanje:** izveštaj za period od 25.10.2026 se pravi bez greške, svaka stavka ima ili cenu ili razlog u „Napomena“, CSV se otvara u Excelu sa pravilnim slovima i brojevima.

## 3. Lead (L-0001) i Tekst mejla
Prema `PREDLOG_LEAD_TRAZNJA_PONUDA.md`, faza A: broj `P-` → `L-`, nazivi (Lead, Leadovi), polje „Tekst mejla“, polja kontakt osoba / referent / uslovi isporuke / mesto troška / modul, `SQL/OP_043_Lead.sql`, tekst mejla u predpregledu. (U `frmOPPonude.NoviIzgled.cs` već postoje delovi ove izmene: proveri stanje pre rada.)

## 4. Upis Tražnje (PovKupcev) i Ponude (faze B i C)
Redosled i polja su u `PREDLOG_LEAD_TRAZNJA_PONUDA.md`, odeljak 3.5. Uslovi pre pisanja koda (traži od korisnika izlaz upita, ne pogađaj):
1. Veza Tražnja ↔ Ponuda na primeru ponude **9508**: `PonVrstDokRef`, `PonStDokRef`, `PonPDokZap = PkPPovZap`?
2. Struktura i okidači `PovKupcev`, `PovKupcevPostav`; maksimumi `PkStPov`, `PkPPovZap`, `PkOznaka`.
3. Largo skripte `PovkvPon.sam` (funkcija `Uvoz`), `povst.sam` (`SpremeniStatus1`), kao i dodela `PkOznaka` (`FunProd.CreateDenForDoc`) i `PkStPov`.
Ispravka: `PonPStDokRef` i `PonPDokZap` su reference na Tražnju, **nisu brojači** (ukloni MAX+1 za PKU i `PonPDokZap` iz `PonudeLargoRepo.SledeciBrojevi`).

## 5. Redosled rada
1. Prevesti projekat (odeljak 1), ispraviti greške.
2. Izveštaj (odeljak 2) → pustiti → CSV korisniku.
3. Lead i tekst mejla (odeljak 3).
4. Posle izlaza upita: Tražnja + Ponuda, probni upis, pa stvarni na kopiji baze (odeljak 4).
5. Na kraju svake faze upisati „Urađeno“ i datum u `docs/PLAN_RAZVOJA_OP.md`.
