# Provera mreze do Claude API-ja (v3.2, PROMPT_v3.2 tacka 7) - pokrenuti NA SERVERU, kao administrator:
#
#   powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Proveri-MrezuApi.ps1"
#
# Sta radi: HTTPS POST na https://api.anthropic.com/v1/messages BEZ ikakvog kljuca, samo TLS 1.2. Ocekuje se HTTP 401 (nema kljuca) - to
# dokazuje da server dolazi do API-ja i da TLS 1.2 radi. Kljuc se NE cita, NE salje i NE prikazuje; ne trosi se nista.
# Ispisuje: nalog pod kojim je provera radjena, HTTP kod, WinHTTP proxy (netsh winhttp show proxy), .NET podrazumevani proxy za taj URL
# i jedan red ZAKLJUCAK.
#
# Pod kojim nalogom: provera treba da radi pod svc_cimprovera (isti nalog kao agent - isti proxy i ista podesavanja). Skripta, pokrenuta kao
# administrator, sama pravi JEDNOKRATNI zadatak 'Saobracaj\Provera mreze API' pod svc_cimprovera bez lozinke (S4U - "Do not store
# password"; za ovu proveru lozinka ni DPAPI nisu potrebni), pokrece ga, ceka izlaz (mreza_api.txt u folderu agenta) i brise zadatak.
# Ako Windows ne dozvoli takav zadatak, skripta to kaze i proveru uradi pod nalogom administratora (rezultat je tada samo okviran).
#   -KaoServis  (interno) sama provera, bez pravljenja zadatka - ovo pokrece zadatak
# Skripta je namerno bez slova sa kvacicama (PowerShell 5.1 cita .ps1 bez BOM-a kao ANSI).
param([switch]$KaoServis, [string]$Izlaz = '', [switch]$BezPauze)

$ErrorActionPreference = 'Stop'
$Url   = 'https://api.anthropic.com/v1/messages'
$Nalog = 'svc_cimprovera'

function Proveri-Mrezu {
    $r = New-Object Collections.Generic.List[string]
    $r.Add("Nalog: $env:USERDOMAIN\$env:USERNAME, racunar $env:COMPUTERNAME, $((Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))")
    $uri = [Uri]$Url
    # 1. WinHTTP proxy (sistemski; .NET ga NE koristi automatski, ali ga koriste neki servisi)
    $winhttp = 'nepoznato'
    try {
        $np = @(& netsh winhttp show proxy 2>$null) | ForEach-Object { $_.Trim() } | Where-Object { $_ }
        $r.Add('netsh winhttp show proxy: ' + ($np -join ' | '))
        $m = [regex]::Match(($np -join ' '), 'Proxy Server\(s\)\s*:\s*(\S+)')
        if ($m.Success) { $winhttp = 'DA: ' + $m.Groups[1].Value } elseif (($np -join ' ') -match 'Direct access|Direktan') { $winhttp = 'nema (direktno)' }
    } catch { $r.Add('netsh winhttp show proxy: nije pokrenut (' + $_.Exception.Message + ')') }
    $r.Add("WinHTTP proxy: $winhttp")
    # 2. .NET podrazumevani proxy za URL (isto sto koristi agent)
    $netProxy = 'nepoznato'
    try {
        $p = [Net.WebRequest]::DefaultWebProxy
        if ($p -eq $null) { $netProxy = 'nema (DefaultWebProxy = null)' }
        elseif ($p.IsBypassed($uri)) { $netProxy = 'nema (direktno)' }
        else { $pu = $p.GetProxy($uri); if ($pu -eq $null -or $pu.AbsoluteUri -eq $uri.AbsoluteUri) { $netProxy = 'nema (direktno)' } else { $netProxy = 'DA: ' + $pu.AbsoluteUri } }
    } catch { $netProxy = 'nije procitan (' + $_.Exception.Message + ')' }
    $r.Add(".NET podrazumevani proxy za ${Url}: $netProxy")
    # 3. HTTPS POST bez kljuca, samo TLS 1.2
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $kod = $null; $status = $null; $poruka = ''
    try {
        $req = [Net.HttpWebRequest]::Create($uri)
        $req.Method = 'POST'; $req.ContentType = 'application/json'; $req.Timeout = 30000; $req.ReadWriteTimeout = 30000
        $req.Headers.Add('anthropic-version', '2023-06-01')
        $telo = [Text.Encoding]::UTF8.GetBytes('{}')
        $req.ContentLength = $telo.Length
        $s = $req.GetRequestStream(); $s.Write($telo, 0, $telo.Length); $s.Close()
        $odg = $req.GetResponse(); $kod = [int]$odg.StatusCode; $odg.Close()
    } catch {
        $e = $_.Exception
        while ($e -ne $null -and -not ($e -is [Net.WebException])) { $e = $e.InnerException }
        if ($e -ne $null -and $e.Response -ne $null) {
            $kod = [int]$e.Response.StatusCode
            try { $sr = New-Object IO.StreamReader($e.Response.GetResponseStream()); $poruka = $sr.ReadToEnd(); $sr.Close() } catch { }
            $e.Response.Close()
        } elseif ($e -ne $null) { $status = [string]$e.Status; $poruka = $e.Message }
        else { $status = 'greska'; $poruka = $_.Exception.Message }
    }
    $poruka = ($poruka -replace '\s+', ' ').Trim(); if ($poruka.Length -gt 200) { $poruka = $poruka.Substring(0, 200) + ' ...' }
    if ($kod -ne $null) { $r.Add("HTTP kod: $kod" + $(if ($poruka) { " ($poruka)" } else { '' })) }
    else { $r.Add("HTTP kod: nema odgovora (status $status) - $poruka") }
    # 4. zakljucak (jedan red)
    if ($kod -eq 401) { $z = 'MREZA I TLS 1.2 RADE: api.anthropic.com odgovara (401 bez kljuca je ocekivan).' }
    elseif ($kod -ne $null) { $z = "NEOCEKIVAN ODGOVOR: HTTP $kod (ocekivan 401) - javiti Claude-u." }
    elseif ($status -eq 'NameResolutionFailure') { $z = 'NE RADI: server ne pronalazi api.anthropic.com (DNS) - javiti Claude-u.' }
    elseif ($status -eq 'SecureChannelFailure' -or $status -eq 'TrustFailure') { $z = 'NE RADI: TLS 1.2 veza nije uspostavljena (TLS / sertifikat) - javiti Claude-u.' }
    elseif ($status -eq 'ProxyNameResolutionFailure') { $z = 'NE RADI: proxy nije pronadjen - javiti Claude-u.' }
    elseif ($status -eq 'ConnectFailure' -or $status -eq 'Timeout') { $z = "NE RADI: veza ka api.anthropic.com:443 nije uspostavljena ($status - firewall ili proxy) - javiti Claude-u." }
    else { $z = "NE RADI: $status - javiti Claude-u." }
    $r.Add("ZAKLJUCAK: $z")
    return $r
}

if ($KaoServis) {
    $redovi = Proveri-Mrezu
    if ($Izlaz) { [IO.File]::WriteAllLines($Izlaz, $redovi, (New-Object Text.UTF8Encoding($false))) }
    $redovi | ForEach-Object { Write-Host $_ }
    exit 0
}

function Kraj($kod) { if (-not $BezPauze) { Write-Host ''; Read-Host 'Enter za izlaz' | Out-Null }; exit $kod }
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'GRESKA  Pokrenite PowerShell kao administrator (desni klik > Run as administrator).' -ForegroundColor Red; Kraj 1
}
$share = Get-WmiObject Win32_Share -Filter "Name='Cloude'"
if ($share -eq $null) { Write-Host 'GRESKA  Share Cloude ne postoji na ovom racunaru. Skripta se pokrece na serveru 192.168.1.6.' -ForegroundColor Red; Kraj 1 }
$Folder  = Join-Path $share.Path 'Agenti\CimProvera'
$Skripta = Join-Path $Folder 'Proveri-MrezuApi.ps1'
if (-not (Test-Path $Skripta)) { Write-Host "GRESKA  Nema $Skripta" -ForegroundColor Red; Kraj 1 }
$IzlazF  = Join-Path $Folder 'mreza_api.txt'
Remove-Item $IzlazF -Force -ErrorAction SilentlyContinue

Write-Host ''
Write-Host "=== Provera mreze do Claude API-ja pod nalogom $Nalog (jednokratni zadatak, bez lozinke)" -ForegroundColor Cyan
$ime = 'Provera mreze API'
$uspeh = $false
try {
    $akcija = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument ('-NoProfile -ExecutionPolicy Bypass -File "' + $Skripta + '" -KaoServis -Izlaz "' + $IzlazF + '"') -WorkingDirectory $Folder
    $princ  = New-ScheduledTaskPrincipal -UserId "$env:COMPUTERNAME\$Nalog" -LogonType S4U -RunLevel Limited
    $podes  = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes 5)
    Register-ScheduledTask -TaskName $ime -TaskPath '\Saobracaj\' -Action $akcija -Principal $princ -Settings $podes -Description 'Jednokratna provera mreze do Claude API-ja (bez kljuca) - brise se odmah posle provere' -Force | Out-Null
    Start-ScheduledTask -TaskPath '\Saobracaj\' -TaskName $ime
    $rok = (Get-Date).AddMinutes(3)
    do { Start-Sleep -Seconds 3 } while (-not (Test-Path $IzlazF) -and (Get-Date) -lt $rok)
    Start-Sleep -Seconds 1
    $uspeh = Test-Path $IzlazF
    if (-not $uspeh) { $inf = Get-ScheduledTaskInfo -TaskPath '\Saobracaj\' -TaskName $ime; Write-Host "    PAZNJA  zadatak nije dao izlaz za 3 min (Last Result: $($inf.LastTaskResult))" -ForegroundColor Yellow }
} catch {
    Write-Host "    PAZNJA  jednokratni zadatak pod $Nalog nije napravljen ili pokrenut: $($_.Exception.Message)" -ForegroundColor Yellow
} finally {
    Unregister-ScheduledTask -TaskPath '\Saobracaj\' -TaskName $ime -Confirm:$false -ErrorAction SilentlyContinue
}

if ($uspeh) {
    Get-Content $IzlazF -Encoding UTF8 | ForEach-Object { Write-Host "    $_" }
    Write-Host ''
    Write-Host "Izlaz je sacuvan u $IzlazF" -ForegroundColor Green
} else {
    Write-Host "    Provera se radi pod nalogom administratora ($env:USERNAME) - rezultat je OKVIRAN (proxy naloga $Nalog moze biti drugaciji)." -ForegroundColor Yellow
    $redovi = Proveri-Mrezu
    [IO.File]::WriteAllLines($IzlazF, (@('(NIJE svc_cimprovera - provera pod nalogom administratora)') + $redovi), (New-Object Text.UTF8Encoding($false)))
    $redovi | ForEach-Object { Write-Host "    $_" }
    Write-Host ''
    Write-Host "Izlaz je sacuvan u $IzlazF" -ForegroundColor Green
}
Kraj 0
