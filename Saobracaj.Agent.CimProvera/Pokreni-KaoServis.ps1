# Jednokratna provera POD SERVISNIM NALOGOM svc_cimprovera (v3.2, PROMPT_v3.2 tacka 7) - pokrenuti NA SERVERU, kao administrator:
#
#   powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Pokreni-KaoServis.ps1" -Komanda test-veze
#   powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Pokreni-KaoServis.ps1" -Komanda proveri-sanduce
#   powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Pokreni-KaoServis.ps1" -Komanda proba-api
#
# Zasto ovako: lozinka sanduceta, konekcija i kljucevi su sifrovani (DPAPI) za nalog svc_cimprovera, a lozinku tog naloga niko ne zna
# (Instaliraj.ps1 je pravi nasumicno). Zato komandu izvrsava postojeci zadatak 'Saobracaj\Arhiva CimProvera' (radi pod svc_cimprovera):
#   1. skripta upisuje fajl komanda.zahtev (jedna komanda) u folder agenta,
#   2. pokrece zadatak arhiviranja; agent tada izvrsava SAMO tu komandu (bez arhiviranja, bez obrade poste, bez slanja),
#   3. izlaz je u komanda.izlaz.txt, zahtev postaje komanda.gotovo; skripta prikazuje izlaz.
# Dozvoljene su samo komande koje nista ne salju i nista ne menjaju (agent odbija sve ostalo):
#   test-veze        pravila, sablon, OCR, Syncfusion kljuc, IMAP (samo citanje) i SMTP (samo prijava, BEZ slanja), baza
#   proveri-sanduce  provera sanduceta pre ukljucivanja (samo citanje; prvi red SPREMNO ZA UKLJUCIVANJE: DA/NE)
#   proba-api        probni poziv Claude API-ja sa sacuvanim kljucem (samo kada je komanda ugradjena u program; inace agent odgovara
#                    da nije dozvoljena i nista ne pokrece)
#   popuni-priloge-suvo  v3.2.3: spisak priloga poslova (Izvor = 'Agent') koji bi isli u \\192.168.1.6\ai\Agent CIM\<ID posla> - nista se ne upisuje
#   pravci-priloga-suvo  v3.3.11 D7: spisak priloga spojenih poslova koji bi isli u <ID posla>\pravac1 / pravac2 - nista se ne menja
#   pravci-priloga       v3.3.11 D7: premestanje (kopija, provera hesa, pa uklanjanje izvora) i nova tmpDokument.PutanjaFajla
#   popuni-priloge       v3.2.3: prilozi iz arhive poste (samo citanje) u folder posla; pise SAMO fajlove u folder priloga i
#                        tmpDokument.PutanjaFajla (postojeci fajl se ne menja; isti hes se ne snima dvaput); nista se ne salje
#   merenje              v3.4.0 F0.1: merenje tacnosti M1-M11 (samo citanje baze, logova i Analiza) -> Merenje\MERENJE_<datum>.md i .json
# Zadatak obrade poste 'Saobracaj\Agent CimProvera' se NE dira. Iz sanduceta se nista ne brise.
# Skripta je namerno bez slova sa kvacicama (PowerShell 5.1 cita .ps1 bez BOM-a kao ANSI).
param([Parameter(Mandatory = $true)][ValidateSet('test-veze', 'proveri-sanduce', 'proba-api', 'popuni-priloge-suvo', 'popuni-priloge', 'pravci-priloga-suvo', 'pravci-priloga', 'merenje')][string]$Komanda, [switch]$BezPauze)

$ErrorActionPreference = 'Stop'
$ZadArh = 'Arhiva CimProvera'

function Korak($t) { Write-Host ''; Write-Host "=== $t" -ForegroundColor Cyan }
function Ok($t)    { Write-Host "    OK  $t" -ForegroundColor Green }
function Kraj($kod) { if (-not $BezPauze) { Write-Host ''; Read-Host 'Enter za izlaz' | Out-Null }; exit $kod }
function Stop-Greska($t) { Write-Host "    GRESKA  $t" -ForegroundColor Red; Kraj 1 }

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { Stop-Greska 'Pokrenite PowerShell kao administrator (desni klik > Run as administrator).' }
$share = Get-WmiObject Win32_Share -Filter "Name='Cloude'"
if ($share -eq $null) { Stop-Greska 'Share Cloude ne postoji na ovom racunaru. Skripta se pokrece na serveru 192.168.1.6.' }
$Folder = Join-Path $share.Path 'Agenti\CimProvera'
$Exe    = Join-Path $Folder 'Saobracaj.Agent.CimProvera.exe'
if (-not (Test-Path $Exe)) { Stop-Greska "Nema $Exe" }
Korak "Komanda --$Komanda pod nalogom svc_cimprovera (preko zadatka 'Saobracaj\$ZadArh')"

$obrada = Get-ScheduledTask -TaskPath '\Saobracaj\' -TaskName 'Agent CimProvera' -ErrorAction SilentlyContinue
if ($obrada) { Ok "zadatak obrade 'Saobracaj\Agent CimProvera': $($obrada.State) (ne dira se)" }
$arh = Get-ScheduledTask -TaskPath '\Saobracaj\' -TaskName $ZadArh -ErrorAction SilentlyContinue
if ($arh -eq $null) { Stop-Greska "Nema zadatka 'Saobracaj\$ZadArh' (pravi ga Instaliraj.ps1 -ObradaIskljucena)." }
if ($arh.State -eq 'Running') { Stop-Greska 'Arhiviranje upravo radi - sacekati da zavrsi (par minuta) i pokrenuti skriptu ponovo.' }

$zahtev = Join-Path $Folder 'komanda.zahtev'
$gotovo = Join-Path $Folder 'komanda.gotovo'
$izlazF = Join-Path $Folder 'komanda.izlaz.txt'
if (Test-Path (Join-Path $Folder 'komanda.u_toku')) { Stop-Greska 'Prethodna komanda je jos u toku (komanda.u_toku) - sacekati par minuta.' }
Remove-Item $izlazF -Force -ErrorAction SilentlyContinue
$pocetak = Get-Date
[IO.File]::WriteAllText($zahtev, "--$Komanda`r`n# Pokreni-KaoServis.ps1 $($pocetak.ToString('yyyy-MM-dd HH:mm:ss')) $env:USERNAME`r`n", (New-Object Text.UTF8Encoding($false)))
Ok 'komanda.zahtev upisan'
Start-ScheduledTask -TaskPath '\Saobracaj\' -TaskName $ZadArh
Write-Host '    zadatak pokrenut; ceka se izlaz (do 10 min) ...'
$rok = (Get-Date).AddMinutes(10)
do {
    Start-Sleep -Seconds 5
    $spremno = (Test-Path $izlazF) -and (Test-Path $gotovo) -and ((Get-Item $gotovo).LastWriteTime -ge $pocetak.AddSeconds(-2))
} while (-not $spremno -and (Get-Date) -lt $rok)
if (-not $spremno) {
    if (Test-Path $zahtev) { Remove-Item $zahtev -Force; Stop-Greska 'Zadatak nije preuzeo komanda.zahtev za 10 min - zahtev je obrisan, nista nije pokrenuto. Javiti Claude-u (log: logs\).' }
    Stop-Greska 'Komanda je preuzeta, ali izlaz nije stigao za 10 min. Javiti Claude-u (log: logs\).'
}

Korak "Izlaz ($izlazF)"
$redovi = @(Get-Content $izlazF -Encoding UTF8)
$redovi | ForEach-Object { Write-Host "    $_" }
$kod = 0
$poslednji = $redovi | Where-Object { $_ -match '^# .* kod (\d+)\s*$' } | Select-Object -Last 1
if ($poslednji -match ' kod (\d+)\s*$') { $kod = [int]$Matches[1] }
Write-Host ''
Write-Host "Gotovo (kod $kod). Izlaz je sacuvan u $izlazF" -ForegroundColor Green
Kraj $kod
