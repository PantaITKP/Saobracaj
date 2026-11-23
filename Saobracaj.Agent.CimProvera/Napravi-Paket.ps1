# Paket za Claude iz analiza agenta CimProvera (v3.1, PROMPT_v3.1 tacka 4) - pokrenuti NA SERVERU ili sa racunara koji vidi share:
#
#   powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Napravi-Paket.ps1" -Od 2026-11-24 [-Do 2026-11-25]
#
# Pravi \\192.168.1.6\Cloude\Agenti\CimProvera\_Paket\Claude_Agent_<od>_<do>.zip sa:
#   - analizama svakog obradjenog maila (Analiza\<datum>\<NNN>_<vreme>_<naslov>\: ANALIZA.md, rezultat.json, odgovor.html, PRIMER, slike strana),
#   - dnevnim INDEKS.md, SAZETAK.md i rezultati.jsonl,
#   - originalnim prilozima iz arhive (bez slika iz potpisa) - do 300 MB; preko toga bez originala, uz spisak (ORIGINALI_NISU_U_PAKETU.md).
# Bez lozinki, DPAPI fajlova i connection string-a. Mail se ne salje; nista se ne menja u sanducetu ni u arhivi.
# Skripta je namerno bez slova sa kvacicama (PowerShell 5.1 cita .ps1 bez BOM-a kao ANSI).
param([Parameter(Mandatory = $true)][string]$Od, [string]$Do = '', [string]$Izlaz = '')

$ErrorActionPreference = 'Stop'
$Folder = Split-Path -Parent $MyInvocation.MyCommand.Path
$Exe = Join-Path $Folder 'Saobracaj.Agent.CimProvera.exe'
if (-not (Test-Path $Exe)) { Write-Host "Nema $Exe" -ForegroundColor Red; exit 1 }
$arg = @('paket-claude', '--od', $Od)
if ($Do) { $arg += @('--do', $Do) }
if ($Izlaz) { $arg += @('--izlaz', $Izlaz) } else { $arg += @('--izlaz', (Join-Path $Folder '_Paket')) }
& $Exe @arg
exit $LASTEXITCODE
