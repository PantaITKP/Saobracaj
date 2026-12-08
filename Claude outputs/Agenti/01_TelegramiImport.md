# Agent TelegramiImport

**Posao:** čita sanduče `telegrami@kprevoz.co.rs` i upisuje telegrame IŽS (PDF prilozi) u tabelu `Telegrami`. Prvi agent; postavio je obrazac za ostale.

## Tok jednog pokretanja

1. Uzme zaključavanje u bazi (`sp_getapplock`). Ako drugi proces radi, izlazi sa kodom 0.
2. Ugasi istekle telegrame (`Aktivan = 0` kada je `VaziDo` prošao), i ručno unete. Radi i kada mail server ne radi.
3. Učita šifarnik pruga i stanica.
4. Uzme nove poruke posle poslednjeg obrađenog UID-a (IMAP samo čitanje).
5. Svaku poruku obradi u **jednoj transakciji**: PDF → tekst → parser → prepoznavanje pruge i stanica → upis ili otkazivanje.
6. Upiše rezultat u `AgentRunLog`.

## Odluke po vrsti poruke

| Poruka | Ishod |
|---|---|
| Zatvor pruge/koloseka/skretnice, zabrana preko skretnice, naročita pošiljka | upis u `Telegrami` |
| Otkazivanje, van snage, izmena | ciljni redovi `Aktivan = 0`, napomena dopunjena |
| Lagana vožnja, posedanje, putni prelazi, red vožnje i slično | samo arhiva |
| Excel najava | samo arhiva |
| Nepoznata pruga ili stanica, sken, poruka bez PDF-a | `NeedsReview` (u `Telegrami` se ništa ne upisuje) |

`NeedsReview` rešava korisnik u aplikaciji (frmTelegrami → „Na pregled“). Potvrđeni nazivi se pamte u `TelegramiAlias`, pa ih agent sledeći put prepoznaje sam.

## Kod

| Fajl | Uloga |
|---|---|
| `Program.cs` | argumenti, zaključavanje, petlja po porukama, `AgentRunLog` |
| `Obrada.cs` | jedna poruka u jednoj transakciji |
| `Mail\ImapIzvor.cs` | IMAP samo čitanje; `FolderIzvor` za test iz foldera |
| `Pdf\PdfTekst.cs` | tekst iz PDF-a (PdfPig) |
| `Parsing\` | `TelegramParser`, `VremenskiIzraz`, model |
| `Data\TelegramStore.cs`, `Sifarnik.cs` | upisi, duplikati, otkazivanja, šifarnici |
| `AgentConfig.cs`, `Log.cs` | podešavanja, DPAPI tajne, log po danu |
| `Sql\001`, `002` | migracije (samo dodaju, mogu više puta) |
| `README.md` | instalacija, komande, praćenje |

## Komande

`--once`, `--dry-run`, `--upis`, `--import-folder <dir>`, `--parse-folder <dir> [--tsv]`, `--preuzmi <dir>`, `--zastiti <vrednost>`

## Na šta paziti

- U `App.config` u repozitorijumu je `DryRun = true` i test baza `Perftech2`. Za produkciju se menja na serveru.
- `ID = MAX(ID)+1` pod zaključavanjem, jer tabela `Telegrami` nema identity.
- Procedure `InsertTelegrami` i `UpdateTelegrami` imaju upisano ime produkcione baze. Agent ih ne koristi.
- Ne šalje upozorenje mailom kada padne. Greška se vidi samo u logu i u `AgentRunLog`.
- README predlaže prava `db_datareader` + `db_datawriter`, što je šire nego što agentu treba.
