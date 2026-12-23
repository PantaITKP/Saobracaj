# Azuriranje agenta CimProvera BEZ gasenja Test rezima i BEZ nove nulte tacke (v3.2.4, PROMPT_v3.2.4 tacka K).
# Pokrece se SA LAPTOPA (gde je build), kao korisnik sa administratorskim pravima na serveru 192.168.1.6 (isti kao za schtasks /s):
#
#   powershell -ExecutionPolicy Bypass -File "<repo>\Saobracaj.Agent.CimProvera\Azuriraj-Agenta.ps1" -Build "<repo>\Saobracaj.Agent.CimProvera\bin\x86\Debug\net462" -Suvo
#   powershell -ExecutionPolicy Bypass -File "<repo>\Saobracaj.Agent.CimProvera\Azuriraj-Agenta.ps1" -Build "<repo>\Saobracaj.Agent.CimProvera\bin\x86\Debug\net462"
#   powershell -ExecutionPolicy Bypass -File "<repo>\Saobracaj.Agent.CimProvera\Azuriraj-Agenta.ps1" -Build "<repo>\...\net462" -ProveriKorake
#   powershell -ExecutionPolicy Bypass -File "<repo>\Saobracaj.Agent.CimProvera\Azuriraj-Agenta.ps1" -Vrati "\\192.168.1.6\Cloude\Agenti\CimProvera\backup-pre-3.2.4-<datum>"
#
# Agent radi kao zadatak 'Saobracaj\Agent CimProvera' na svaka 2 minuta (jedan prolaz pa kraj). Program se menja IZMEDJU dva prolaza:
#   1. pauza: samo zadatak obrade se iskljucuje (Disable) - bez SLANJE_ZAUSTAVLJENO, nulta tacka i stanje agenta se ne diraju
#   2. cekanje: da tekuci prolaz zavrsi (exe na serveru vise nije zauzet), najvise 10 min; inace zadatak se vraca u Enabled i nista se ne kopira
#   3. rezervna kopija backup-pre-<verzija>-<datum> (svi fajlovi koji se menjaju), provera hesa
#   4. kopiranje fajlova build-a koji se razlikuju od servera, provera hesa; config, *.dpapi, stanje agenta, nulta tacka, logovi i arhiva se NE diraju
#   5. SQL (samo ako je zadat -Sql; samo kompatibilne izmene: nove kolone NULL, ogranicenja samo prosirena) - pre ponovnog ukljucivanja
#      (v3.2.6: 3 pokusaja na 10 s, login timeout 60 s; ako ne prodje - poruka "SQL nije pokrenut - pokreni rucno u SSMS", zadatak se ipak ukljucuje)
#   6. ponovno ukljucivanje zadatka (Enable) i jedan prolaz odmah (schtasks /run)
#   7. provera prvog prolaza u logu: verzija, rezim Test, API, nulta tacka ista, obradjeni mailovi iz pauze, bez ERROR
# Ne radi u 07:05-07:15 ni u 15:05-15:15 (arhiviranje 07:10 / 15:10). Mailovi koji stignu za vreme pauze ostaju u sanducetu i agent ih obradi
# u prvom prolazu posle ukljucivanja (nulta tacka se ne menja).
# -Suvo: samo spisak fajlova. -ProveriKorake: kao pravo pokretanje kroz korake 0-3 (citanje zadatka kao posle iskljucivanja, zauzetost programa,
# hesevi za rezervnu kopiju), BEZ iskljucivanja zadatka i bez ikakve izmene na serveru.
# v3.2.4a: schtasks /s prvi put posle pauze ponekad vrati "ERROR: The system cannot find the path specified" (veza sa Task Scheduler-om servera se
# tek uspostavlja; sledeci poziv uspe) - svaki schtasks poziv ima 3 pokusaja na 5 s; svaka greska (i neocekivana) ispisuje GRESKA i staje,
# a ako je skripta vec iskljucila zadatak, prvo ga vraca u Enabled.
# Skripta je namerno bez slova sa kvacicama (PowerShell 5.1 cita .ps1 bez BOM-a kao ANSI).
param([string]$Build, [string]$Vrati, [switch]$Suvo, [switch]$ProveriKorake, [string[]]$Sql, [string]$Server = '192.168.1.6', [string]$Zadatak = '\Saobracaj\Agent CimProvera', [string]$PreskociTestove)

$ErrorActionPreference = 'Stop'
$Folder = "\\$Server\Cloude\Agenti\CimProvera"
$Exe = Join-Path $Folder 'Saobracaj.Agent.CimProvera.exe'
$Iskljuceno = @('*.config', '*.dpapi', '*.bak', 'komanda.*', 'arhiviranje.*', 'ponovna_obrada.*', 'nulta_tacka.txt', 'SLANJE_ZAUSTAVLJENO', '*.vshost.*')

function Korak($t) { Write-Host ''; Write-Host "=== $t" -ForegroundColor Cyan }
function Ok($t)    { Write-Host "    OK  $t" -ForegroundColor Green }
function Info($t)  { Write-Host "        $t" }
function Paznja($t) { Write-Host "    PAZNJA  $t" -ForegroundColor Yellow }
$script:IskljucioSam = $false
$script:SchtasksGreska = ''

# schtasks sa 3 pokusaja na 5 s; stderr se ne pretvara u gresku PowerShell-a (ErrorActionPreference Stop + 2>&1 u 5.1). Vraca redove izlaza ili $null.
function Schtasks([string[]]$a) {
    $poslednja = ''
    for ($i = 1; $i -le 3; $i++) {
        $eap = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
        try { $out = @(& schtasks.exe @a 2>&1 | ForEach-Object { if ($_ -is [System.Management.Automation.ErrorRecord]) { $_.Exception.Message } else { "$_" } } | Where-Object { $_ -and $_ -ne 'System.Management.Automation.RemoteException' }); $kod = $LASTEXITCODE }
        catch { $out = @($_.Exception.Message); $kod = 1 }
        finally { $ErrorActionPreference = $eap }
        if ($kod -eq 0) { return ,$out }
        $poslednja = (($out -join ' ') -replace '\s+', ' ').Trim()
        if ($i -lt 3) { Info ("schtasks " + $a[0] + " nije uspeo (" + $poslednja + ") - pokusaj " + ($i + 1) + " od 3 za 5 s"); Start-Sleep -Seconds 5 }
    }
    $script:SchtasksGreska = $poslednja
    return $null
}

# ako je skripta iskljucila zadatak - vraca ga u Enabled (pre izlaza zbog greske)
function VratiZadatak {
    if (-not $script:IskljucioSam) { return }
    Write-Host "    ...  zadatak je bio iskljucen ovom skriptom - vraca se u Enabled" -ForegroundColor Yellow
    if ($null -ne (Schtasks @('/change', '/s', $Server, '/tn', $Zadatak, '/enable'))) { $script:IskljucioSam = $false; Write-Host "    OK  zadatak je vracen u Enabled" -ForegroundColor Green }
    else { Write-Host ("    GRESKA  ZADATAK JE OSTAO ISKLJUCEN (" + $script:SchtasksGreska + ") - ukljuciti rucno: Task Scheduler na " + $Server + ", " + $Zadatak + ", Enable; javiti Claude-u") -ForegroundColor Red }
}
function Greska($t) { Write-Host "    GRESKA  $t" -ForegroundColor Red; VratiZadatak; exit 1 }
trap { Write-Host ("    GRESKA  neocekivana greska: " + $_.Exception.Message) -ForegroundColor Red; VratiZadatak; exit 1 }

function StanjeZadatka {
    $r = Schtasks @('/query', '/s', $Server, '/tn', $Zadatak, '/fo', 'LIST')
    if ($null -eq $r) { Greska ("zadatak '" + $Zadatak + "' na " + $Server + " nije procitan (3 pokusaja): " + $script:SchtasksGreska + ". Nista nije menjano na serveru.") }
    $s = $r | Where-Object { $_ -match '^\s*Status:' } | Select-Object -First 1
    if (-not $s) { Greska ("zadatak '" + $Zadatak + "': nema reda Status u izlazu schtasks. Nista nije menjano na serveru.") }
    ($s -replace '^.*Status:\s*', '').Trim()
}
function Iskljuci {
    if ($null -eq (Schtasks @('/change', '/s', $Server, '/tn', $Zadatak, '/disable'))) { Greska ("zadatak nije iskljucen (3 pokusaja): " + $script:SchtasksGreska + ". Nista nije menjano na serveru.") }
    $script:IskljucioSam = $true
}
function Ukljuci {
    if ($null -eq (Schtasks @('/change', '/s', $Server, '/tn', $Zadatak, '/enable'))) {
        Write-Host ("    GRESKA  zadatak NIJE ponovo ukljucen (" + $script:SchtasksGreska + ") - ukljuciti rucno (Task Scheduler) i javiti Claude-u") -ForegroundColor Red; exit 1
    }
    $script:IskljucioSam = $false
}
function Pokreni { if ($null -eq (Schtasks @('/run', '/s', $Server, '/tn', $Zadatak))) { Paznja ("jedan prolaz nije pokrenut odmah (" + $script:SchtasksGreska + ") - sledeci prolaz za najvise 2 min") } }
function Zauzet($f) { if (-not (Test-Path $f)) { return $false }; try { $s = [IO.File]::Open($f, 'Open', 'ReadWrite', 'None'); $s.Close(); return $false } catch { return $true } }
function Hes($f) { (Get-FileHash $f -Algorithm SHA256).Hash }
function Verzija($f) { if (Test-Path $f) { (Get-Item $f).VersionInfo.ProductVersion } else { '-' } }
function UVremenuArhiviranja { $m = (Get-Date).Hour * 60 + (Get-Date).Minute; foreach ($a in 430, 910) { if ([Math]::Abs($m - $a) -le 5) { return $true } }; return $false }

# fajlovi izvora koji se razlikuju od servera (relativne putanje)
function Razlike($izvor) {
    $l = @()
    foreach ($f in Get-ChildItem $izvor -Recurse -File) {
        $rel = $f.FullName.Substring($izvor.TrimEnd('\').Length + 1)
        if ($Iskljuceno | Where-Object { $f.Name -like $_ }) { continue }
        if ($rel -match '^(logs|stanje|arhiva|Analiza|_Paket|ponovna_obrada|backup-pre-[^\\]+)\\') { continue }
        $s = Join-Path $Folder $rel
        if (-not (Test-Path $s) -or (Hes $f.FullName) -ne (Hes $s)) { $l += $rel }
    }
    return $l
}

function CekajKrajProlaza {
    $rok = (Get-Date).AddMinutes(10)
    while ((Zauzet $Exe) -or (Zauzet (Join-Path $Folder 'Saobracaj.Agent.CimProvera.Jezgro.dll'))) {
        if ((Get-Date) -gt $rok) { return $false }
        Info ((Get-Date).ToString('HH:mm:ss') + ' prolaz agenta jos radi (program je zauzet) - ceka se ...')
        Start-Sleep -Seconds 10
    }
    return $true
}

function ProveriPrviProlaz($pocetak, $ocekivanaVerzija, $nultaPre) {
    $log = Join-Path $Folder ('logs\CimProvera-' + $pocetak.ToString('yyyyMMdd') + '.log')
    $rok = (Get-Date).AddMinutes(5)
    do {
        Start-Sleep -Seconds 15
        $redovi = @()
        if (Test-Path $log) {
            $redovi = @(Get-Content $log -Encoding UTF8 | Where-Object { $_ -match '^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})' -and [DateTime]::ParseExact($Matches[1], 'yyyy-MM-dd HH:mm:ss', $null) -ge $pocetak.AddSeconds(-5) })
        }
        $kraj = $redovi | Where-Object { $_ -match 'Kraj: obra' } | Select-Object -First 1
    } while (-not $kraj -and (Get-Date) -lt $rok)
    if (-not $kraj) { Paznja "prvi prolaz se nije zavrsio za 5 min (nema reda 'Kraj: obradjeno' u $log) - javiti Claude-u"; return $false }
    $dobro = $true
    $prog = $redovi | Where-Object { $_ -match 'Program (\S+?),' } | Select-Object -First 1
    if ($prog -and $prog -match 'Program (\S+?),') { if ($ocekivanaVerzija -like "$($Matches[1])*") { Ok "verzija u logu: $($Matches[1])" } else { Paznja "u logu je verzija $($Matches[1]), ocekivano $ocekivanaVerzija"; $dobro = $false } } else { Paznja 'red sa verzijom programa nije nadjen'; $dobro = $false }
    if ($redovi | Where-Object { $_ -match 'Test' -and $_ -match 'Preki' }) { Ok 'rezim Test (prekidac: slanje iskljucivo na agenti@)' } else { Paznja 'red o rezimu Test nije nadjen'; $dobro = $false }
    $api = $redovi | Where-Object { $_ -match 'API-ja: ' } | Select-Object -First 1
    if ($api) { Info ('API: ' + ($api -replace '^.*API-ja:\s*', '')) }
    $nul = $redovi | Where-Object { $_ -match 'Nulta ta' } | Select-Object -First 1
    if ($nul -and $nul -match 'UID (\d+)') { if ($Matches[1] -eq $nultaPre -or -not $nultaPre) { Ok "nulta tacka ista: UID $($Matches[1])" } else { Paznja "nulta tacka UID $($Matches[1]) (pre azuriranja $nultaPre)"; $dobro = $false } }
    foreach ($r in $redovi | Where-Object { $_ -match 'novih poruka' }) { Info ($r -replace '^\S+ \S+ \S+ \w+\s+', '') }
    Info ($kraj -replace '^\S+ \S+ \S+ \w+\s+', '')
    $err = @($redovi | Where-Object { $_ -match '^\S+ \S+ \S+ (ERROR|FATAL)' })
    if ($err.Count -eq 0) { Ok 'u prvom prolazu nema ERROR' } else { Paznja ("ERROR u prvom prolazu: " + $err.Count); $err | Select-Object -First 5 | ForEach-Object { Info $_ }; $dobro = $false }
    return $dobro
}

# ------------------------------------------------------------------------------------------- 0. provere
$izvor = if ($Vrati) { $Vrati } else { $Build }
if (-not $izvor) { Greska 'zadati -Build <bin folder> ili -Vrati <backup folder>' }
if (-not (Test-Path $izvor)) { Greska "nema foldera $izvor" }
if (-not (Test-Path $Exe)) { Greska "nema $Exe (share \\$Server\Cloude nije dostupan?)" }
Korak ("Agent na serveru: " + $Folder)
$verzijaSad = Verzija $Exe
$verzijaNova = Verzija (Join-Path $izvor 'Saobracaj.Agent.CimProvera.exe')
Info "na serveru: $verzijaSad"
Info ($(if ($Vrati) { 'vraca se:  ' } else { 'novi build: ' }) + $verzijaNova)
if (UVremenuArhiviranja) { Greska 'sada je 5 min oko arhiviranja (07:10 / 15:10) - pokrenuti posle 07:15 / 15:15. Nista nije menjano.' }
Ok 'van termina arhiviranja'

# v3.3.0 (PROMPT_v3.3.0 tacka L2): postavljanje samo posle prolaza jedinicnih testova (Proveri-Testove.ps1) i zlatnog skupa (Proveri-ZlatniSkup.ps1)
# za ovaj build; -PreskociTestove "<razlog>" preskace proveru samo uz upisan razlog (log na serveru i lokalno)
if (-not $Vrati) {
    $exeBuild = Get-Item (Join-Path $Build 'Saobracaj.Agent.CimProvera.exe')
    $tr = Join-Path $PSScriptRoot 'TestResults'
    function DokazTesta($ime, $polje) {
        $f = Join-Path $tr $ime
        if (-not (Test-Path $f)) { return "nema $ime (pokrenuti " + $(if ($ime -like 'zlatni*') { 'Proveri-ZlatniSkup.ps1' } else { 'Proveri-Testove.ps1' }) + ")" }
        $j = Get-Content $f -Raw -Encoding UTF8 | ConvertFrom-Json
        if (-not $j.prosao) { return "$ime : NIJE PROSAO (palo " + $j.palo + ")" }
        $v = [DateTime]::ParseExact($j.vreme, 'yyyy-MM-dd HH:mm:ss', $null)
        if ($v -lt $exeBuild.LastWriteTime) { return "$ime : rezultat (" + $j.vreme + ") je stariji od build-a (" + $exeBuild.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss') + ")" }
        return $null
    }
    $problemi = @((DokazTesta 'jedinicni_poslednji.json'), (DokazTesta 'zlatni_skup_poslednji.json') | Where-Object { $_ })
    if ($problemi.Count -gt 0) {
        if (-not $PreskociTestove) { foreach ($p in $problemi) { Info $p }; Greska 'testovi ili zlatni skup nisu prosli za ovaj build - postavljanje odbijeno (ili -PreskociTestove "<razlog>"). Nista nije menjano.' }
        $red = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss') + '  POSTAVLJANJE BEZ TESTOVA (' + $env:USERNAME + '): ' + $PreskociTestove + ' | ' + ($problemi -join ' | ')
        New-Item -ItemType Directory -Force $tr | Out-Null
        Add-Content -Path (Join-Path $tr 'preskoceni_testovi.log') -Value $red -Encoding UTF8
        if (-not $Suvo -and -not $ProveriKorake) { try { Add-Content -Path (Join-Path $Folder 'logs\azuriranje.log') -Value $red -Encoding UTF8 } catch { Paznja ('red u logs\azuriranje.log nije upisan: ' + $_.Exception.Message) } }
        Paznja ('testovi se preskacu: ' + $PreskociTestove)
    } else { Ok 'jedinicni testovi i zlatni skup prosli za ovaj build' }
}
$stanje = StanjeZadatka
Info "zadatak obrade '$Zadatak': $stanje"
$bioUkljucen = $stanje -ne 'Disabled'
if (-not $bioUkljucen) { Paznja 'zadatak obrade je vec iskljucen - posle kopiranja se NE ukljucuje (ukljucuje se kao do sada, Ukljuci-TestRezim.ps1)' }
$nulta = ''
$nt = Join-Path $Folder 'nulta_tacka.txt'
if (Test-Path $nt) { $red = Get-Content $nt -Encoding UTF8 | Where-Object { $_ -match 'UID (\d+)' } | Select-Object -Last 1; if ($red -match 'INBOX UID (\d+)') { $nulta = $Matches[1] } }
Info ("nulta tacka (nulta_tacka.txt): " + $(if ($nulta) { "INBOX UID $nulta" } else { 'nije procitana' }))
$lista = @(Razlike $izvor)
if ($lista.Count -eq 0) { Ok 'nema fajlova koji se razlikuju od servera - nista za kopiranje'; exit 0 }
Korak ("Fajlovi koji se menjaju: " + $lista.Count)
$lista | ForEach-Object { Info $_ }
if ($Sql) { foreach ($s in $Sql) { if (-not (Test-Path $s)) { Greska "nema SQL skripte $s" }; Info "SQL: $s" } }
if ($Suvo) {
    Info ("zauzet exe sada: " + (Zauzet $Exe))
    Write-Host ''
    Write-Host 'SUVO - nista nije promenjeno.' -ForegroundColor Green
    exit 0
}
if ($ProveriKorake) {
    Korak '1. (provera) Pauza: zadatak se NE iskljucuje; citanje stanja kao posle iskljucivanja'
    Info ('bilo bi pozvano: schtasks /change /s ' + $Server + ' /tn "' + $Zadatak + '" /disable' + $(if (-not $bioUkljucen) { ' (preskace se - zadatak je vec iskljucen)' } else { '' }))
    foreach ($i in 1..3) { Ok ('citanje ' + $i + '/3: zadatak ' + (StanjeZadatka)) }
    Korak '2. (provera) Zauzetost programa na serveru (bez cekanja)'
    Info ('exe zauzet: ' + (Zauzet $Exe) + '; Jezgro.dll zauzet: ' + (Zauzet (Join-Path $Folder 'Saobracaj.Agent.CimProvera.Jezgro.dll')) + ' (zauzet = prolaz agenta upravo radi; pravo pokretanje bi cekalo do 10 min)')
    Korak '3. (provera) Citanje fajlova za rezervnu kopiju i hes (bez pisanja)'
    foreach ($rel in $lista) { $s = Join-Path $Folder $rel; if (Test-Path $s) { Ok ('{0,-48} {1}' -f $rel, (Hes $s).Substring(0, 16)) } else { Info ('{0,-48} nov fajl (nema ga na serveru)' -f $rel) } }
    Write-Host ''
    Write-Host 'PROVERA KORAKA - nista nije promenjeno (zadatak nije iskljucivan).' -ForegroundColor Green
    exit 0
}

# ------------------------------------------------------------------------------------------- 1. pauza i 2. cekanje
Korak '1. Pauza: zadatak obrade se iskljucuje (Disable); nulta tacka i stanje agenta se ne diraju'
if ($bioUkljucen) { Iskljuci; Ok ('zadatak: ' + (StanjeZadatka)) } else { Ok 'zadatak je vec iskljucen' }
$pauza = Get-Date
Korak '2. Cekanje da tekuci prolaz zavrsi (najvise 10 min)'
if (-not (CekajKrajProlaza)) {
    if ($bioUkljucen) { Ukljuci }
    Greska 'prolaz nije zavrsio za 10 min - zadatak je vracen u Enabled, nista nije kopirano. Javiti Claude-u.'
}
Ok 'program nije zauzet'

# ------------------------------------------------------------------------------------------- 3. rezervna kopija
$oznaka = if ($Vrati) { 'pre-vracanja' } else { 'pre-' + ($verzijaNova -replace '\+.*$', '') }
$bk = Join-Path $Folder ('backup-' + $oznaka + '-' + (Get-Date -Format 'yyyyMMdd-HHmm'))
Korak "3. Rezervna kopija: $bk"
try {
    foreach ($rel in $lista) { $s = Join-Path $Folder $rel; if (Test-Path $s) { $c = Join-Path $bk $rel; New-Item -ItemType Directory -Force (Split-Path $c) | Out-Null; Copy-Item $s $c; if ((Hes $s) -ne (Hes $c)) { throw "hes kopije se ne slaze: $rel" } } }
    $cfg = Join-Path $Folder 'Saobracaj.Agent.CimProvera.exe.config'; New-Item -ItemType Directory -Force $bk | Out-Null; Copy-Item $cfg (Join-Path $bk 'Saobracaj.Agent.CimProvera.exe.config')
} catch { if ($bioUkljucen) { Ukljuci }; Greska ("rezervna kopija nije napravljena: " + $_.Exception.Message + " - zadatak je vracen u Enabled, nista nije kopirano.") }
Ok ("rezervna kopija: " + (Get-ChildItem $bk -Recurse -File).Count + " fajlova, hes proveren")

# ------------------------------------------------------------------------------------------- 4. kopiranje
Korak '4. Kopiranje (config, *.dpapi, stanje, nulta tacka, logovi i arhiva se ne diraju)'
$hesCfg = Hes (Join-Path $Folder 'Saobracaj.Agent.CimProvera.exe.config')
try {
    foreach ($rel in $lista) {
        $s = Join-Path $izvor $rel; $c = Join-Path $Folder $rel
        New-Item -ItemType Directory -Force (Split-Path $c) | Out-Null
        Copy-Item $s $c -Force
        if ((Hes $s) -ne (Hes $c)) { throw "hes se ne slaze: $rel" }
        Ok ("{0,-48} {1}" -f $rel, (Hes $c).Substring(0, 16))
    }
} catch {
    Paznja ("kopiranje nije uspelo: " + $_.Exception.Message + " - vraca se rezervna kopija")
    foreach ($f in Get-ChildItem $bk -Recurse -File) { $rel = $f.FullName.Substring($bk.Length + 1); if ($rel -ne 'Saobracaj.Agent.CimProvera.exe.config') { Copy-Item $f.FullName (Join-Path $Folder $rel) -Force } }
    if ($bioUkljucen) { Ukljuci }
    Greska 'rezervna kopija je vracena i zadatak ukljucen. Javiti Claude-u.'
}
if ((Hes (Join-Path $Folder 'Saobracaj.Agent.CimProvera.exe.config')) -eq $hesCfg) { Ok 'config servera nije menjan' }
Ok ("verzija na serveru: " + (Verzija $Exe))

# ------------------------------------------------------------------------------------------- 5. SQL
# v3.2.6 (F, 27.11.: "Unable to complete login process due to delay in opening server connection"): svaki SQL skript ima 3 pokusaja na 10 s i login
# timeout 60 s (-l 60). Skriptovi za -Sql su ponovljivi (OP_9xx: "moze vise puta"). Ako ne prodje: jasna poruka da se pokrene rucno u SSMS, a zadatak se
# vraca u Enabled kao i inace (program radi i bez SQL-a - izmene baze su samo kompatibilne).
function SqlSkript([string]$s) {
    $poslednji = ''
    for ($i = 1; $i -le 3; $i++) {
        $eap = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
        try { $out = & sqlcmd -S "$Server\SQLEXPRESS2008K" -d Perftech_Beograd -E -b -l 60 -f 65001 -i $s 2>&1; $kod = $LASTEXITCODE }
        catch { $out = @($_.Exception.Message); $kod = -1 }
        finally { $ErrorActionPreference = $eap }
        if ($kod -eq 0) { return @{ Ok = $true; Izlaz = $out } }
        $poslednji = (@($out) | ForEach-Object { "$_" }) -join ' '
        Paznja ("SQL $s - pokusaj $i od 3 nije uspeo (kod $kod): " + $poslednji)
        if ($i -lt 3) { Start-Sleep -Seconds 10 }
    }
    return @{ Ok = $false; Izlaz = $poslednji }
}
$sqlNijePokrenut = @()
if ($Sql) {
    Korak '5. SQL (samo kompatibilne izmene: nove kolone NULL, ogranicenja samo prosirena)'
    foreach ($s in $Sql) {
        $r = SqlSkript $s
        if ($r.Ok) { Ok "SQL $s"; @($r.Izlaz) | Select-Object -Last 6 | ForEach-Object { Info $_ } }
        else { $sqlNijePokrenut += $s; Paznja ("SQL nije pokrenut - pokreni rucno u SSMS: $s") }
    }
} else { Korak '5. SQL: nema (ova verzija ne menja bazu)' }

# ------------------------------------------------------------------------------------------- 6. ukljucivanje i 7. provera prvog prolaza
# v3.8.0 (R4): zadatak je bio iskljucen (pauza obrade) - red POSTAVLJANJE se upisuje i tada (3.7.0, 22.12. 00:53: skripta je izasla pre upisa reda)
if (-not $bioUkljucen) {
    $redI = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss') + '  ' + $(if ($Vrati) { 'VRACANJE' } else { 'POSTAVLJANJE' }) + ' (' + $env:USERNAME + '): ' + $verzijaSad + ' -> ' + (Verzija $Exe) + '; rezervna kopija ' + $bk + '; zadatak obrade je bio iskljucen (pauza) i ostaje iskljucen - prvi prolaz posle ukljucivanja'
    try { Add-Content -Path (Join-Path $Folder 'logs\azuriranje.log') -Value $redI -Encoding UTF8 } catch { Paznja ('red u logs\azuriranje.log nije upisan: ' + $_.Exception.Message) }
}
if (-not $bioUkljucen) { foreach ($s in $sqlNijePokrenut) { Write-Host ('PAZNJA: SQL nije pokrenut - pokreni rucno u SSMS: ' + $s) -ForegroundColor Yellow }; Write-Host ''; Write-Host ("GOTOVO. Program je zamenjen (pauza " + [int]((Get-Date) - $pauza).TotalSeconds + " s). Zadatak obrade je bio iskljucen i ostaje iskljucen.") -ForegroundColor Green; exit 0 }
Korak '6. Ukljucivanje zadatka obrade (Enable) i jedan prolaz odmah'
Ukljuci
$start = Get-Date
Pokreni
Ok ('zadatak: ' + (StanjeZadatka) + '; pauza je trajala ' + [int]($start - $pauza).TotalSeconds + ' s')
Korak '7. Provera prvog prolaza u logu (do 5 min)'
$ok = ProveriPrviProlaz $start $verzijaNova $nulta
# v3.3.7 (G4): red u logs\azuriranje.log za svako pravo postavljanje i vracanje (do 3.3.6 red se upisivao samo uz -PreskociTestove, zato od 3.3.5 nije bilo reda)
$redA = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss') + '  ' + $(if ($Vrati) { 'VRACANJE' } else { 'POSTAVLJANJE' }) + ' (' + $env:USERNAME + '): ' + $verzijaSad + ' -> ' + (Verzija $Exe) + '; rezervna kopija ' + $bk + '; prvi prolaz: ' + $(if ($ok) { 'u redu' } else { 'PAZNJA' })
try { Add-Content -Path (Join-Path $Folder 'logs\azuriranje.log') -Value $redA -Encoding UTF8 } catch { Paznja ('red u logs\azuriranje.log nije upisan: ' + $_.Exception.Message) }
Write-Host ''
foreach ($s in $sqlNijePokrenut) { Write-Host ("PAZNJA: SQL nije pokrenut - pokreni rucno u SSMS: $s") -ForegroundColor Yellow }
if ($ok) { Write-Host ("GOTOVO. Agent radi sa programom " + (Verzija $Exe) + "; mailovi iz pauze su u prvom prolazu. Rezervna kopija: $bk") -ForegroundColor Green }
else { Write-Host ("PAZNJA: proveriti izlaz iznad i javiti Claude-u. Vracanje: Azuriraj-Agenta.ps1 -Vrati `"$bk`"") -ForegroundColor Yellow; exit 2 }
