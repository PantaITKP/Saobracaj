# Provera sanduceta agenti@ PRE ukljucivanja (v3.2, PROMPT_v3.2 tacka 7) - SAMO CITANJE. Pokrenuti NA SERVERU, kao administrator:
#
#   powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Proveri-Sanduce.ps1"
#
# Agent (komanda --proveri-sanduce) pod nalogom svc_cimprovera, preko zadatka 'Saobracaj\Arhiva CimProvera' (Pokreni-KaoServis.ps1):
#   - folderi INBOX i folder poslatih koji agent cita se otvaraju SAMO ZA CITANJE (ReadOnly); flagovi se ne menjaju, nista se ne brise,
#     SMTP se ne koristi, nista se ne salje; zadatak obrade poste ostaje kakav jeste (iskljucen);
#   - po folderu: broj poruka, UIDVALIDITY i da li je isti kao zapisan (stanje agenta stanje.json i arhiva\indeks.csv), UIDNEXT,
#     za INBOX i da li prvi novi mail dobija UID posle nulte tacke (899 -> UIDNEXT >= 900).
# Prvi red izlaza: "SPREMNO ZA UKLJUCIVANJE: DA" ili "SPREMNO ZA UKLJUCIVANJE: NE" (+ razlozi) - u fajlu je sa slovom C sa kvacicom.
# Izlaz: komanda.izlaz.txt i provera_sanduceta.txt u folderu agenta. Izlazni kod skripte: 0 = DA, 2 = NE, 1 = provera nije uradjena.
# Skripta je namerno bez slova sa kvacicama (PowerShell 5.1 cita .ps1 bez BOM-a kao ANSI).
param([switch]$BezPauze)

$skripta = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'Pokreni-KaoServis.ps1'
if (-not (Test-Path $skripta)) { Write-Host "GRESKA  nema $skripta" -ForegroundColor Red; exit 1 }
& $skripta -Komanda 'proveri-sanduce' -BezPauze
$kod = $LASTEXITCODE
$share = Get-WmiObject Win32_Share -Filter "Name='Cloude'"
$prvi = $null
if ($share) {
    $f = Join-Path $share.Path 'Agenti\CimProvera\komanda.izlaz.txt'   # brise ga Pokreni-KaoServis.ps1 pre svake komande - uvek sveze
    if (Test-Path $f) { $prvi = Get-Content $f -Encoding UTF8 -TotalCount 1 }
}
Write-Host ''
if ($kod -eq 0 -and $prvi -match ': DA$') { Write-Host 'SPREMNO: DA - sanduce je spremno za ukljucivanje.' -ForegroundColor Green; $izlaz = 0 }
elseif ($kod -eq 0 -and $prvi -match ': NE$') { Write-Host 'SPREMNO: NE - stani i javi Claude-u (razlozi su gore).' -ForegroundColor Red; $izlaz = 2 }
else { Write-Host 'Provera nije uradjena - stani i javi Claude-u (poruke su gore).' -ForegroundColor Red; $izlaz = 1 }
if (-not $BezPauze) { Write-Host ''; Read-Host 'Enter za izlaz' | Out-Null }
exit $izlaz
