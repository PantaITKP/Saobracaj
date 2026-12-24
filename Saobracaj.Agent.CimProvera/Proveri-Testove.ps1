# Jedinicni testovi agenta CimProvera (v3.3.0, PROMPT_v3.3.0 tacka L2): vstest nad Saobracaj.Agent.CimProvera.Tests.dll (x86), rezultat u
# <repo>\Saobracaj.Agent.CimProvera\TestResults\jedinicni_poslednji.json - Azuriraj-Agenta.ps1 ga cita i odbija postavljanje ako testovi nisu prosli.
#   powershell -ExecutionPolicy Bypass -File Proveri-Testove.ps1 [-Filter "FullyQualifiedName~V330"] [-Redom]
# 3.3.5 (A1): testovi otvorenih gresaka registra imaju kategoriju "Otvoreno". Pun prolaz ih izvrsava odvojeno:
# njihov pad se samo belezi (otvoreno_palo) i NE blokira postavljanje; svaki drugi pad blokira.
# 3.8.2: pun prolaz ide u vise istovremenih delova po klasi (svaki proces ima svoj TEMP). Poslednji deo je "sve sto nije u ranijim delovima",
#   pa nova klasa nikad ne ispada. Brojevi se citaju iz .trx svakog dela; deo bez .trx (prekinut) = pad. -Redom: jedan proces, kao do 3.8.1.
# 3.8.2: -Filter ne menja jedinicni_poslednji.json (dokaz za postavljanje) - pise jedinicni_filter.json.
# Skripta je namerno bez slova sa kvacicama.
param([string]$Filter, [switch]$Redom)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dll = Join-Path $repo 'Saobracaj.Agent.CimProvera.Tests\bin\x86\Debug\net462\Saobracaj.Agent.CimProvera.Tests.dll'
$vst = Get-ChildItem 'C:\Program Files\Microsoft Visual Studio\*\*\Common7\IDE\Extensions\TestPlatform\vstest.console.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $vst) { Write-Host 'GRESKA  vstest.console.exe nije nadjen' -ForegroundColor Red; exit 2 }
$tr = Join-Path $PSScriptRoot 'TestResults'
$rad = if ($env:CIMPROVERA_RAD) { $env:CIMPROVERA_RAD } else { 'C:\CimProvera_rad' }
$krug = Join-Path $rad ('testovi\krug_' + (Get-Date).ToString('yyyyMMdd_HHmmss'))
New-Item -ItemType Directory -Force $tr, $krug | Out-Null

function K([string[]]$klase) { '(' + (($klase | ForEach-Object { "FullyQualifiedName~.$_." }) -join '|') + ')' }
$glavni = 'TestCategory!=Otvoreno'
$delovi = @()
if ($Filter) { $delovi += [pscustomobject]@{ ime = 'filter'; f = $Filter } }
elseif ($Redom) { $delovi += [pscustomobject]@{ ime = 'sve'; f = $glavni } }
else {
    $grupe = @(@('RegistarRaniTests'), @('RegistarKasniTests'), @('RegresijaTests', 'V302Tests'), @('SacuvaniProstoriTests'), @('V303Tests', 'V300KesTests'), @('V284Tests', 'V283Tests'), @('V336Tests'), @('NtTests', 'V382NtTests', 'V340Tests'), @('TestniPrimeriTests', 'V3311StvarniTests', 'V300RadionicaTests'))
    $i = 0
    foreach ($g in $grupe) { $i++; $delovi += [pscustomobject]@{ ime = "deo$i"; f = "$glavni&$(K $g)" } }
    $ostalo = (($grupe | ForEach-Object { $_ } | ForEach-Object { "FullyQualifiedName!~.$_." }) -join '&')
    $delovi += [pscustomobject]@{ ime = 'ostalo'; f = "$glavni&$ostalo" }
}
if (-not $Filter) { $delovi += [pscustomobject]@{ ime = 'otvoreno'; f = 'TestCategory=Otvoreno' } }

$sw = [Diagnostics.Stopwatch]::StartNew()
$staroT = $env:TEMP; $staroP = $env:TMP
foreach ($d in $delovi) {
    $dir = Join-Path $krug $d.ime; $tmp = Join-Path $dir 'tmp'
    New-Item -ItemType Directory -Force $tmp | Out-Null
    # isti trajni kes procitanog teksta (OCR) kao u rednom krugu (-Redom): kopija po delu, bez njega bi svaki deo ponovo citao sve skenove
    foreach ($k in @(Get-ChildItem (Join-Path $staroT 'CimProveraTest') -Directory -Filter 'stanje*' -ErrorAction SilentlyContinue)) {
        $iz = Join-Path $k.FullName 'kes'; if (-not (Test-Path $iz)) { continue }
        $u = Join-Path $tmp ('CimProveraTest\' + $k.Name + '\kes'); New-Item -ItemType Directory -Force $u | Out-Null
        Copy-Item (Join-Path $iz '*_strane_*') $u -ErrorAction SilentlyContinue
    }
    $env:TEMP = $tmp; $env:TMP = $tmp
    $arg = "`"$dll`" /Platform:x86 /logger:trx;LogFileName=rez.trx `"/ResultsDirectory:$dir`" `"/TestCaseFilter:$($d.f)`""
    $p = Start-Process $vst.FullName -ArgumentList $arg -PassThru -WindowStyle Hidden -RedirectStandardOutput (Join-Path $dir 'izlaz.txt') -RedirectStandardError (Join-Path $dir 'greske.txt')
    $null = $p.Handle
    $d | Add-Member dir $dir; $d | Add-Member proces $p
}
$env:TEMP = $staroT; $env:TMP = $staroP
$delovi | ForEach-Object { $_.proces.WaitForExit() }

function Procitaj($d) {
    $f = Join-Path $d.dir 'rez.trx'
    if (-not (Test-Path $f)) { return [pscustomobject]@{ ime = $d.ime; ukupno = 0; proslo = 0; palo = 1; pali = @("$($d.ime): nema rezultata (prekinuto ili nema testova)"); sek = 0 } }
    $x = New-Object Xml.XmlDocument; $x.Load($f)
    $c = $x.TestRun.ResultSummary.Counters
    $r = @($x.TestRun.Results.UnitTestResult)
    $pali = @($r | Where-Object { $_.outcome -notin @('Passed', 'NotExecuted', 'Inconclusive') } | ForEach-Object { $_.testName })
    $palo = $pali.Count
    # prekinut test host: neki testovi nemaju ishod, a proces javlja gresku
    if ($palo -eq 0 -and $d.proces.ExitCode -ne 0) { $palo = 1; $pali = @("$($d.ime): vstest izlazni kod $($d.proces.ExitCode)") }
    $sek = [int](New-TimeSpan ([datetime]$x.TestRun.Times.start) ([datetime]$x.TestRun.Times.finish)).TotalSeconds
    [pscustomobject]@{ ime = $d.ime; ukupno = $r.Count; proslo = @($r | Where-Object { $_.outcome -eq 'Passed' }).Count; palo = $palo; pali = $pali; sek = $sek }
}
$rez = @($delovi | Where-Object { $_.ime -ne 'otvoreno' } | ForEach-Object { Procitaj $_ })
$otd = $delovi | Where-Object { $_.ime -eq 'otvoreno' } | Select-Object -First 1
$ot = if ($otd -and (Test-Path (Join-Path $otd.dir 'rez.trx'))) { Procitaj $otd } else { $null }
$ukupno = ($rez | Measure-Object ukupno -Sum).Sum; $proslo = ($rez | Measure-Object proslo -Sum).Sum; $palo = ($rez | Measure-Object palo -Sum).Sum
$pali = @($rez | ForEach-Object { $_.pali })
$prosao = ($ukupno -gt 0) -and ($palo -eq 0) -and (-not $Filter)
Get-Content ($delovi | Where-Object { $_.ime -ne 'otvoreno' } | ForEach-Object { Join-Path $_.dir 'izlaz.txt' }) | Out-File (Join-Path $tr $(if ($Filter) { 'jedinicni_filter.txt' } else { 'jedinicni_poslednji.txt' })) -Encoding UTF8
[pscustomobject]@{
    vreme = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'); dll_vreme = (Get-Item $dll).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss')
    ukupno = $ukupno; proslo = $proslo; palo = $palo; preskoceno = ($ukupno - $proslo - $palo); pali = $pali; filter = $Filter; prosao = $prosao; trajanje_s = [int]$sw.Elapsed.TotalSeconds
    delovi = @($rez | Select-Object ime, ukupno, proslo, palo, sek)
    otvoreno_ukupno = $(if ($ot) { $ot.ukupno } else { $null }); otvoreno_palo = $(if ($ot) { $ot.palo } else { $null }); otvoreno_pali = $(if ($ot) { $ot.pali } else { $null })
} | ConvertTo-Json -Depth 4 | Out-File (Join-Path $tr $(if ($Filter) { 'jedinicni_filter.json' } else { 'jedinicni_poslednji.json' })) -Encoding UTF8
$rez | Format-Table ime, ukupno, proslo, palo, sek -AutoSize | Out-String | Write-Host
$pali | ForEach-Object { Write-Host "  PAO $_" -ForegroundColor Red }
Write-Host "Testova $ukupno, proslo $proslo, palo $palo, preskoceno $($ukupno - $proslo - $palo); $([int]$sw.Elapsed.TotalSeconds) s; $krug" -ForegroundColor $(if ($palo -eq 0) { 'Green' } else { 'Red' })
if ($ot) { Write-Host "Otvoreno (ne blokira): testova $($ot.ukupno), palo $($ot.palo)" -ForegroundColor Yellow }
# cisti se samo TEMP ovog kruga; ostaju 3 poslednja kruga (samo folderi krug_* koje pravi ova skripta)
$delovi | ForEach-Object { Remove-Item (Join-Path $_.dir 'tmp') -Recurse -Force -ErrorAction SilentlyContinue }
Get-ChildItem (Join-Path $rad 'testovi') -Directory -Filter 'krug_*' | Sort-Object Name -Descending | Select-Object -Skip 3 | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
if ($palo -gt 0) { exit 1 } else { exit 0 }
