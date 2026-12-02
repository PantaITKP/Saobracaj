# Jedinicni testovi agenta CimProvera (v3.3.0, PROMPT_v3.3.0 tacka L2): vstest nad Saobracaj.Agent.CimProvera.Tests.dll (x86), rezultat u
# <repo>\Saobracaj.Agent.CimProvera\TestResults\jedinicni_poslednji.json - Azuriraj-Agenta.ps1 ga cita i odbija postavljanje ako testovi nisu prosli.
#   powershell -ExecutionPolicy Bypass -File Proveri-Testove.ps1 [-Filter "FullyQualifiedName~V330"]
# 3.3.5 (A1): testovi otvorenih gresaka registra imaju kategoriju "Otvoreno". Pun prolaz ih izvrsava odvojeno:
# njihov pad se samo belezi (otvoreno_palo) i NE blokira postavljanje; svaki drugi pad blokira.
# Skripta je namerno bez slova sa kvacicama.
param([string]$Filter)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dll = Join-Path $repo 'Saobracaj.Agent.CimProvera.Tests\bin\x86\Debug\net462\Saobracaj.Agent.CimProvera.Tests.dll'
$vst = Get-ChildItem 'C:\Program Files\Microsoft Visual Studio' -Recurse -Filter vstest.console.exe -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match 'TestPlatform' } | Select-Object -First 1
if (-not $vst) { Write-Host 'GRESKA  vstest.console.exe nije nadjen' -ForegroundColor Red; exit 2 }
$tr = Join-Path $PSScriptRoot 'TestResults'
New-Item -ItemType Directory -Force $tr | Out-Null

function Pokreni([string]$f) {
    $arg = @($dll, '/Platform:x86', '/logger:trx', "/ResultsDirectory:$tr")
    if ($f) { $arg += "/TestCaseFilter:$f" }
    $ErrorActionPreference = 'Continue'
    $izl = & $vst.FullName @arg 2>&1 | ForEach-Object { "$_" } | Out-String
    $ErrorActionPreference = 'Stop'
    $u = if ($izl -match 'Total tests:\s*(\d+)') { [int]$Matches[1] } else { 0 }
    $p = if ($izl -match 'Failed:\s*(\d+)') { [int]$Matches[1] } else { 0 }
    $o = if ($izl -match 'Passed:\s*(\d+)') { [int]$Matches[1] } else { 0 }
    $pali = @([regex]::Matches($izl, '(?m)^\s*Failed\s+(\S+)') | ForEach-Object { $_.Groups[1].Value })
    return [pscustomobject]@{ izlaz = $izl; ukupno = $u; palo = $p; proslo = $o; pali = $pali }
}

$glavni = if ($Filter) { $Filter } else { 'TestCategory!=Otvoreno' }
$r = Pokreni $glavni
$r.izlaz | Out-File (Join-Path $tr 'jedinicni_poslednji.txt') -Encoding UTF8
$ot = $null
if (-not $Filter) {
    $ot = Pokreni 'TestCategory=Otvoreno'
    $ot.izlaz | Out-File (Join-Path $tr 'jedinicni_otvoreno.txt') -Encoding UTF8
}
$prosao = ($r.ukupno -gt 0) -and ($r.palo -eq 0) -and (-not $Filter)
[pscustomobject]@{
    vreme = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'); dll_vreme = (Get-Item $dll).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss')
    ukupno = $r.ukupno; proslo = $r.proslo; palo = $r.palo; pali = $r.pali; filter = $Filter; prosao = $prosao
    otvoreno_ukupno = $(if ($ot) { $ot.ukupno } else { $null }); otvoreno_palo = $(if ($ot) { $ot.palo } else { $null }); otvoreno_pali = $(if ($ot) { $ot.pali } else { $null })
} | ConvertTo-Json | Out-File (Join-Path $tr 'jedinicni_poslednji.json') -Encoding UTF8
Write-Host "Testova $($r.ukupno), proslo $($r.proslo), palo $($r.palo)" -ForegroundColor $(if ($r.palo -eq 0) { 'Green' } else { 'Red' })
if ($ot) { Write-Host "Otvoreno (ne blokira): testova $($ot.ukupno), palo $($ot.palo)" -ForegroundColor Yellow }
if ($r.palo -gt 0) { exit 1 } else { exit 0 }
