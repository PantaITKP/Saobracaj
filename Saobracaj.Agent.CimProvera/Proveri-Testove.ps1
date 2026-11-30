# Jedinicni testovi agenta CimProvera (v3.3.0, PROMPT_v3.3.0 tacka L2): vstest nad Saobracaj.Agent.CimProvera.Tests.dll (x86), rezultat u
# <repo>\Saobracaj.Agent.CimProvera\TestResults\jedinicni_poslednji.json - Azuriraj-Agenta.ps1 ga cita i odbija postavljanje ako testovi nisu prosli.
#   powershell -ExecutionPolicy Bypass -File Proveri-Testove.ps1 [-Filter "FullyQualifiedName~V330"]
# Skripta je namerno bez slova sa kvacicama.
param([string]$Filter)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dll = Join-Path $repo 'Saobracaj.Agent.CimProvera.Tests\bin\x86\Debug\net462\Saobracaj.Agent.CimProvera.Tests.dll'
$vst = Get-ChildItem 'C:\Program Files\Microsoft Visual Studio' -Recurse -Filter vstest.console.exe -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match 'TestPlatform' } | Select-Object -First 1
if (-not $vst) { Write-Host 'GRESKA  vstest.console.exe nije nadjen' -ForegroundColor Red; exit 2 }
$tr = Join-Path $PSScriptRoot 'TestResults'
New-Item -ItemType Directory -Force $tr | Out-Null
$arg = @($dll, '/Platform:x86', '/logger:trx', "/ResultsDirectory:$tr")
if ($Filter) { $arg += "/TestCaseFilter:$Filter" }
$ErrorActionPreference = 'Continue'
$izlaz = & $vst.FullName @arg 2>&1 | ForEach-Object { "$_" } | Out-String
$ErrorActionPreference = 'Stop'
$izlaz | Out-File (Join-Path $tr 'jedinicni_poslednji.txt') -Encoding UTF8
$ukupno = if ($izlaz -match 'Total tests:\s*(\d+)') { [int]$Matches[1] } else { 0 }
$palo = if ($izlaz -match 'Failed:\s*(\d+)') { [int]$Matches[1] } else { 0 }
$proslo = if ($izlaz -match 'Passed:\s*(\d+)') { [int]$Matches[1] } else { 0 }
$prosao = ($ukupno -gt 0) -and ($palo -eq 0) -and (-not $Filter)
[pscustomobject]@{ vreme = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'); dll_vreme = (Get-Item $dll).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'); ukupno = $ukupno; proslo = $proslo; palo = $palo; filter = $Filter; prosao = $prosao } |
    ConvertTo-Json | Out-File (Join-Path $tr 'jedinicni_poslednji.json') -Encoding UTF8
Write-Host "Testova $ukupno, proslo $proslo, palo $palo" -ForegroundColor $(if ($palo -eq 0) { 'Green' } else { 'Red' })
if ($palo -gt 0) { exit 1 } else { exit 0 }
