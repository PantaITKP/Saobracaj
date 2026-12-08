# Agenti u rešenju Saobracaj – pregled

Stanje po kodu i dokumentaciji u repozitorijumu, 7. 12. 2026. Server i baza nisu proveravani.

## Šta je agent ovde

Konzolni program u C# (.NET Framework 4.6.2) koji Task Scheduler na serveru 192.168.1.6 pokreće na 2 minuta. Uradi jedan prolaz (pročita poštu, obradi, upiše u bazu) i ugasi se. Aplikacija Saobracaj prikazuje rezultate, a čovek odlučuje o spornim stvarima.

## Projekti

| Projekat | Šta je | Detalji |
|---|---|---|
| `Saobracaj.Agent.TelegramiImport` | Agent: telegrami IŽS iz maila → tabela `Telegrami` | [01_TelegramiImport.md](01_TelegramiImport.md) |
| `Saobracaj.Agent.CimProvera` | Agent: provera tovarnih listova CIM/CUV i otvaranje poslova | [02_CimProvera.md](02_CimProvera.md) |
| `Saobracaj.Agent.CimProvera.Jezgro` | Biblioteka CimProvera: čitanje, pravila, upis | isto |
| `*.Tests` (dva) | Testovi za oba agenta | |
| `Saobracaj.Common` | Deljeno sa aplikacijom: `SqlDb`, tekst, najave | |
| `Saobracaj.Agent.CimRadionica` | **Nije agent.** Ostali su samo `bin`/`obj`; alat je ukinut u verziji 3.1 | folder se može obrisati |

## Poređenje

| | TelegramiImport | CimProvera |
|---|---|---|
| Sanduče | `telegrami@` (samo čitanje) | `agenti@`, INBOX i Sent (samo čitanje) |
| Šalje mail | ne | da (režim Test: samo na `agenti@`) |
| Upis u bazu | `dbo.Telegrami` i pomoćne tabele | samo šema `planiranje` |
| Probni rad | `DryRun` (rollback) | `Rezim=Test`, `--dry-run`, `--proveri-folder` |
| Jedna instanca | `sp_getapplock` (cela mreža) | Windows `Mutex` (jedan računar) |
| Gde pamti šta je obrađeno | baza (`TelegramiMailLog`) | fajl `stanje.json` |
| Dnevnik rada | log fajl + `AgentRunLog` | log fajl, `Analiza\`, dnevni sažetak |
| Pravila | u kodu (parser) | JSON fajl + kod |
| AI (Claude API) | ne | opciono, za čitanje skenova |
| Veličina | mali (nekoliko klasa) | veliki (verzija 3.3.6) |

Za pisanje novih: [03_PRINCIPI.md](03_PRINCIPI.md) i [04_SABLON_novi_agent.md](04_SABLON_novi_agent.md).
