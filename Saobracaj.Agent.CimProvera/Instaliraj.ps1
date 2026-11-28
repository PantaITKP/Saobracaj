# Instalacija agenta Saobracaj.Agent.CimProvera na serveru (pokrenuti NA SERVERU, kao administrator):
#
#   powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Instaliraj.ps1"
#
# Po obrascu TelegramiImport: provera .NET-a, portova i OCR-a, servisni nalog (lozinka se generise sama), prava na
# folder, sifrovanje lozinke maila (DPAPI pod servisnim nalogom), test, probno pokretanje i zadatak u Task
# Scheduler-u na 2 minuta. Moze da se pokrene vise puta (i za promenu lozinke). Bez API kljuceva: dokumenti se
# citaju lokalno (tekst iz PDF-a + Tesseract OCR), nista ne izlazi iz firme.
# Stanje i kes procitanih dokumenata su lokalno na serveru (C:\ProgramData\Saobracaj\CimProvera), dostupni samo servisnom
# nalogu i administratorima. v2.9.0: upis u privremene tabele planiranje.tmp* (Konekcija.dpapi, Windows prijava servisnog
# naloga; prava daje OP_913_tmp_Prava.sql).
# Skripta je namerno bez slova sa kvacicama (PowerShell 5.1 cita .ps1 bez BOM-a kao ANSI).
#
# v3.0.3 (arhiviranje, PROMPT_v3.0.3 tacka 3): -ObradaIskljucena
#   powershell -ExecutionPolicy Bypass -File "\\192.168.1.6\Cloude\Agenti\CimProvera\Instaliraj.ps1" -ObradaIskljucena
#   - sve kao gore (nova lozinka servisnog naloga, DPAPI vrednosti iznova, test veza), ALI:
#   - bez prvog pokretanja agenta (--once ne obradjuje postu),
#   - zadatak za obradu poste 'Saobracaj\Agent CimProvera' se pravi sa novom lozinkom i ostaje ISKLJUCEN (Disabled),
#   - pravi se zadatak 'Saobracaj\Arhiva CimProvera' pod servisnim nalogom (ne SYSTEM): samo arhiviranje sanduceta
#     ("arhiviraj": IMAP samo citanje, upis u arhiva\, SMTP se ne inicijalizuje), svaki dan u 07:10 i 15:10,
#   - zadatak arhiviranja se odmah pokrece jednom; izvestaj: arhiva\izvestaj.txt.
#   Iz sanduceta se nista ne brise.
#   v3.0.5: -ObradaIskljucena -SaSyncfusion - isto, ali se unosi i Syncfusion kljuc (Word prilozi -> PDF), npr. pre Ukljuci-TestRezim.ps1
#   v3.1: -PostaviApiKljuc (Claude API kljuc, DPAPI pod servisnim nalogom, bez nove lozinke naloga), -UkljuciApi / -IskljuciApi (prekidac CitanjeApi)
param([switch]$ObradaIskljucena, [switch]$SaSyncfusion, [switch]$PostaviApiKljuc, [switch]$UkljuciApi, [switch]$IskljuciApi)

$ErrorActionPreference = 'Stop'
$SqlInstanca = 'SQLEXPRESS2008K'
$SqlBaza     = 'Perftech_Beograd'
$Nalog   = 'svc_cimprovera'
$Zadatak = 'Saobracaj\Agent CimProvera'
$Stanje  = 'C:\ProgramData\Saobracaj\CimProvera\stanje'

function Korak($t) { Write-Host ''; Write-Host "=== $t" -ForegroundColor Cyan }
function Ok($t)    { Write-Host "    OK  $t" -ForegroundColor Green }
function Stop-Greska($t) { Write-Host "    GRESKA  $t" -ForegroundColor Red; Write-Host ''; Read-Host 'Enter za izlaz'; exit 1 }
function Obican([Security.SecureString]$s) {
    $p = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
    try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($p) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($p) }
}
function Port($h, $p) {
    try {
        $tcp = New-Object Net.Sockets.TcpClient
        $ar = $tcp.BeginConnect($h, $p, $null, $null)
        if (-not $ar.AsyncWaitHandle.WaitOne(8000) -or -not $tcp.Connected) { throw 'timeout' }
        $tcp.Close(); Ok "${h}:$p dostupan"
    } catch { Stop-Greska "Server ne moze da se poveze na ${h}:$p (firewall?)." }
}

# Spoljni alati (takeown, icacls, secedit, schtasks): poruke na stderr ne prekidaju skriptu; uspeh = izlazni kod.
function Alat($exe, [string[]]$argumenti) {
    $stari = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try { & $exe @argumenti 2>$null | Out-Null; return $LASTEXITCODE } finally { $ErrorActionPreference = $stari }
}
# ------------------------------------------------------------------ 0. administrator i lokalni folder
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Stop-Greska 'Pokrenite PowerShell kao administrator (desni klik > Run as administrator).'
}
$share = Get-WmiObject Win32_Share -Filter "Name='Cloude'"
if ($share -eq $null) { Stop-Greska 'Share Cloude ne postoji na ovom racunaru. Skripta se pokrece na serveru 192.168.1.6.' }
$Folder = Join-Path $share.Path 'Agenti\CimProvera'
$Exe    = Join-Path $Folder 'Saobracaj.Agent.CimProvera.exe'
$Cfg    = $Exe + '.config'
if (-not (Test-Path $Exe)) { Stop-Greska "Nema $Exe" }
$Racunar = $env:COMPUTERNAME
$PunNalog = "$Racunar\$Nalog"
Korak "Folder agenta: $Folder"

# ------------------------------------------------------------------ v3.1: Claude API kljuc i prekidac (samostalno, bez nove lozinke naloga)
# -PostaviApiKljuc: kljuc se unosi skriveno (Read-Host -AsSecureString) i upisuje u privremeni fajl api_kljuc.zahtev (citaju ga samo
# administratori i servisni nalog); pokrece se zadatak arhiviranja (radi pod svc_cimprovera), agent kljuc sifruje DPAPI-jem u
# ApiKljuc.dpapi i odmah brise zahtev. Lozinka servisnog naloga, ostale tajne i stanje zadataka se NE menjaju.
# -UkljuciApi / -IskljuciApi: kljuc CitanjeApi u config-u (Ukljuceno / Iskljuceno). Podrazumevano je iskljuceno.
if ($PostaviApiKljuc -or $UkljuciApi -or $IskljuciApi) {
    if ($PostaviApiKljuc) {
        Korak 'Claude API kljuc (DPAPI pod servisnim nalogom)'
        $zahtev = Join-Path (Split-Path $Stanje) 'api_kljuc.zahtev'
        $k = Obican (Read-Host '    API kljuc (desni klik = nalepi; ne prikazuje se)' -AsSecureString)
        if ([string]::IsNullOrWhiteSpace($k) -or $k.Trim().Length -lt 20) { Stop-Greska 'Kljuc nije unet.' }
        [IO.File]::WriteAllText($zahtev, $k.Trim(), (New-Object Text.UTF8Encoding($false))); $k = $null
        if ((Alat 'icacls' @($zahtev, '/inheritance:r', '/grant:r', '*S-1-5-32-544:F', "${Nalog}:M", '/Q')) -ne 0) { Remove-Item $zahtev -Force; Stop-Greska 'prava na api_kljuc.zahtev nisu postavljena - zahtev obrisan.' }
        Start-ScheduledTask -TaskPath '\Saobracaj\' -TaskName 'Arhiva CimProvera'
        $rok = (Get-Date).AddMinutes(30)
        do { Start-Sleep -Seconds 10 } while ((Test-Path $zahtev) -and (Get-Date) -lt $rok)
        if (Test-Path $zahtev) { Remove-Item $zahtev -Force; Stop-Greska 'agent nije preuzeo zahtev za 30 min - zahtev obrisan, kljuc nije upisan.' }
        if (-not (Test-Path (Join-Path $Folder 'ApiKljuc.dpapi'))) { Stop-Greska 'ApiKljuc.dpapi nije napravljen (log agenta).' }
        [void](Alat 'icacls' @((Join-Path $Folder 'ApiKljuc.dpapi'), '/inheritance:r', '/grant:r', '*S-1-5-32-544:F', "${Nalog}:R", '/Q'))
        Ok 'kljuc sifrovan u ApiKljuc.dpapi (citaju ga samo administratori i servisni nalog); privremeni zahtev je obrisan'
    }
    if ($UkljuciApi -or $IskljuciApi) {
        $xml = New-Object Xml.XmlDocument; $xml.PreserveWhitespace = $true; $xml.Load($Cfg)
        $app = $xml.SelectSingleNode('/configuration/appSettings')
        $red = $app.SelectSingleNode("add[@key='CitanjeApi']")
        if ($red -eq $null) { $red = $xml.CreateElement('add'); $red.SetAttribute('key', 'CitanjeApi'); [void]$app.AppendChild($red) }
        $vr = if ($UkljuciApi) { 'Ukljuceno' } else { 'Iskljuceno' }
        if ($UkljuciApi -and -not (Test-Path (Join-Path $Folder 'ApiKljuc.dpapi'))) { Stop-Greska 'nema ApiKljuc.dpapi - prvo -PostaviApiKljuc.' }
        $red.SetAttribute('value', $vr); $xml.Save($Cfg)
        Ok "CitanjeApi = $vr (vazi od sledeceg prolaza agenta)"
    }
    Write-Host ''; Read-Host 'Enter za izlaz'; exit 0
}

# ------------------------------------------------------------------ 1. .NET, mail server, Claude API
Korak '1. Provera servera'
$rel = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue).Release
if ($rel -eq $null -or $rel -lt 394802) { Stop-Greska ".NET Framework 4.6.2 ili noviji nije instaliran (Release=$rel)." }
Ok ".NET Framework (Release $rel)"
Port 'mail.kprevoz.co.rs' 993
Port 'mail.kprevoz.co.rs' 465
# Tesseract OCR (lokalno, bez interneta) trazi Visual C++ 2015-2022 Redistributable (x86)
$vc = Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\x86' -ErrorAction SilentlyContinue
if ($vc -eq $null) { $vc = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x86' -ErrorAction SilentlyContinue }
if ($vc -eq $null -or $vc.Installed -ne 1 -or $vc.Minor -lt 20) {
    Stop-Greska 'Nije instaliran Visual C++ 2015-2022 Redistributable (x86), potreban za OCR. Instalirajte vc_redist.x86.exe (Microsoft, besplatno) i ponovo pokrenite skriptu.'
}
Ok "Visual C++ Redistributable x86 ($($vc.Version))"
if (-not (Test-Path (Join-Path $Folder 'tessdata\eng.traineddata'))) { Stop-Greska "Nema OCR jezika u $Folder\tessdata (pokrenuti tessdata\Preuzmi.ps1)." }
Ok 'OCR jezici (tessdata)'

# ------------------------------------------------------------------ 2. servisni nalog
Korak "2. Servisni nalog $PunNalog"
$znakovi = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!#%+=-_'
$bajtovi = New-Object byte[] 24
(New-Object Security.Cryptography.RNGCryptoServiceProvider).GetBytes($bajtovi)
$SvcLozinka = 'Aa1!' + (-join ($bajtovi | ForEach-Object { $znakovi[$_ % $znakovi.Length] }))

$racunarAdsi = [ADSI]"WinNT://$Racunar,computer"
$postoji = @(Get-WmiObject Win32_UserAccount -Filter "LocalAccount=True AND Name='$Nalog'").Count -gt 0
if ($postoji) {
    $u = [ADSI]"WinNT://$Racunar/$Nalog,user"
    $u.SetPassword($SvcLozinka)
    Ok 'nalog postoji, lozinka je nova (zadatak i sifrovane vrednosti se prave ponovo)'
} else {
    $u = $racunarAdsi.Create('User', $Nalog)
    $u.SetPassword($SvcLozinka)
    $u.SetInfo()
    $u.Put('Description', 'Agent Saobracaj CimProvera (Task Scheduler)')
    $u.SetInfo()
    Ok 'nalog napravljen'
    $u = [ADSI]"WinNT://$Racunar/$Nalog,user"
}
$u.UserFlags.Value = $u.UserFlags.Value -bor 0x10000   # lozinka ne istice
$u.SetInfo()
$imeUsers = (New-Object Security.Principal.SecurityIdentifier('S-1-5-32-545')).Translate([Security.Principal.NTAccount]).Value.Split('\')[-1]
$grupa = [ADSI]"WinNT://$Racunar/$imeUsers,group"
$clan = $false
foreach ($m in @($grupa.psbase.Invoke('Members'))) { if ($m.GetType().InvokeMember('Name', 'GetProperty', $null, $m, $null) -eq $Nalog) { $clan = $true } }
if (-not $clan) { $grupa.Add("WinNT://$Racunar/$Nalog,user") }
Ok "clan grupe $imeUsers, lozinka ne istice"

if ((Alat 'icacls' @($Folder, '/grant', "${Nalog}:(OI)(CI)M", '/T', '/C', '/Q')) -ne 0) { Stop-Greska 'icacls nije uspeo (folder agenta)' }
Ok 'pravo izmene na folder agenta (logovi, istorija pravila)'

New-Item -ItemType Directory -Force $Stanje | Out-Null
$StanjeKoren = Split-Path $Stanje
# Fajlove je pri ranijem pokretanju pravio servisni nalog (vlasnik): administratori prvo preuzimaju vlasnistvo,
# zatim se zakljucava samo koren foldera, a sve ispod nasledjuje ista prava.

[void](Alat 'takeown' @('/F', $StanjeKoren, '/A', '/R', '/D', 'Y'))   # vlasnik = Administrators (i fajlovi bez ikakvih prava)
if ((Alat 'icacls' @($StanjeKoren, '/inheritance:r', '/grant:r', '*S-1-5-32-544:(OI)(CI)F', '*S-1-5-18:(OI)(CI)F', "${Nalog}:(OI)(CI)M", '/Q')) -ne 0) {
    Stop-Greska 'icacls nije uspeo (folder stanja)'
}
if (Get-ChildItem $StanjeKoren -Force) {
    if ((Alat 'icacls' @((Join-Path $StanjeKoren '*'), '/reset', '/T', '/C', '/Q')) -ne 0) {
        # Poslednja mera: kes i stanje mogu da se naprave iznova (stanje.json se cuva ako je dostupan).
        Write-Host '    PAZNJA  neki fajlovi u folderu stanja ne mogu da se otkljucaju; kes se brise i pravi iznova' -ForegroundColor Yellow
        Get-ChildItem $StanjeKoren -Recurse -Force -File | Where-Object { $_.Name -ne 'stanje.json' } | Remove-Item -Force -ErrorAction SilentlyContinue
    }
}
Ok "lokalno stanje i kes: $Stanje (samo administratori i $Nalog)"

# Pravo "Log on as a batch job" (SeBatchLogonRight): bez njega Task Scheduler ne pokrece zadatak pod ovim nalogom
# kada niko nije prijavljen. Postojeci nalozi sa tim pravom se zadrzavaju.
$sid = (New-Object Security.Principal.NTAccount($PunNalog)).Translate([Security.Principal.SecurityIdentifier]).Value
$tmpDir = Join-Path $env:TEMP ('cimprovera_secedit_' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $tmpDir | Out-Null
try {
    $izvoz = Join-Path $tmpDir 'izvoz.inf'
    [void](Alat 'secedit' @('/export', '/cfg', $izvoz, '/areas', 'USER_RIGHTS', '/quiet'))
    $red = (Get-Content $izvoz -Encoding Unicode | Where-Object { $_ -match '^\s*SeBatchLogonRight\s*=' } | Select-Object -First 1)
    $postojeci = if ($red) { ($red -split '=', 2)[1].Trim() } else { '' }
    if ($postojeci -match [regex]::Escape($sid)) {
        Ok 'pravo "Log on as a batch job" vec postoji'
    } else {
        $novi = if ($postojeci) { "$postojeci,*$sid" } else { "*$sid" }
        $uvoz = Join-Path $tmpDir 'uvoz.inf'
        @('[Unicode]', 'Unicode=yes', '[Version]', 'signature="$CHICAGO$"', 'Revision=1', '[Privilege Rights]', "SeBatchLogonRight = $novi") |
            Set-Content $uvoz -Encoding Unicode
        if ((Alat 'secedit' @('/configure', '/db', (Join-Path $tmpDir 'secedit.sdb'), '/cfg', $uvoz, '/areas', 'USER_RIGHTS', '/quiet')) -ne 0) { Stop-Greska 'Pravo "Log on as a batch job" nije dodeljeno (secedit). Dodelite ga rucno: secpol.msc > Local Policies > User Rights Assignment.' }
        Ok 'dodeljeno pravo "Log on as a batch job"'
    }
} finally { Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue }

# ------------------------------------------------------------------ 3. tajne (DPAPI pod servisnim nalogom)
$xml = New-Object Xml.XmlDocument
$xml.PreserveWhitespace = $true
$xml.Load($Cfg)
$app = $xml.SelectSingleNode('/configuration/appSettings')
$cs = $app.SelectSingleNode("add[@key='CitajSanduce']")   # v2.7.1: CitajSanduce (stari kljuc: Nalog)
if ($cs -ne $null -and $cs.GetAttribute('value').Trim().Length -gt 0) { $mail = $cs.GetAttribute('value').Trim() } else { $mail = $app.SelectSingleNode("add[@key='Nalog']").GetAttribute('value') }

Korak "3. Lozinka sanduceta $mail"
$loz = Obican (Read-Host "    Lozinka za $mail" -AsSecureString)
if ([string]::IsNullOrEmpty($loz)) { Stop-Greska 'Lozinka nije uneta.' }
if ($loz.Contains('"')) { Stop-Greska 'Lozinka sadrzi znak navodnika (") koji skripta ne podrzava.' }

$svcCred = New-Object Management.Automation.PSCredential($PunNalog, (ConvertTo-SecureString $SvcLozinka -AsPlainText -Force))
$sl = Get-WmiObject Win32_Service -Filter "Name='seclogon'"
if ($sl.StartMode -eq 'Disabled') { Set-Service seclogon -StartupType Manual }
if ($sl.State -ne 'Running') { Start-Service seclogon }

$GreskaFajl = Join-Path $Folder 'greska.tmp'
function KaoServis($argumenti, $izlaz) {
    $p = Start-Process -FilePath $Exe -ArgumentList $argumenti -Credential $svcCred -LoadUserProfile -WorkingDirectory $Folder `
        -RedirectStandardOutput $izlaz -RedirectStandardError $GreskaFajl -NoNewWindow -Wait -PassThru
    if (Test-Path $GreskaFajl) {
        $g = Get-Content $GreskaFajl -Encoding UTF8
        Remove-Item $GreskaFajl -Force -ErrorAction SilentlyContinue
        if ($g) { Write-Host '    --- poruke agenta ---' -ForegroundColor DarkGray; $g | Select-Object -Last 25 | ForEach-Object { Write-Host "    $_" } }
    }
    return $p.ExitCode
}
function Zastiti($vrednost) {
    $tmp = Join-Path $Folder 'zastiti.tmp'
    try {
        $kod = KaoServis @('--zastiti', ('"' + $vrednost + '"')) $tmp
        $d = ((Get-Content $tmp) -join '').Trim()
    } finally { Remove-Item $tmp -Force -ErrorAction SilentlyContinue }
    if (($kod -ne $null -and $kod -ne 0) -or $d -notmatch '^[A-Za-z0-9+/=]{100,}$') { Stop-Greska "Sifrovanje nije uspelo (exit $kod)." }
    return $d
}
function Postavi($kljucCfg, $vrednost) {
    $red = $app.SelectSingleNode("add[@key='$kljucCfg']")
    if ($red -eq $null) { $red = $xml.CreateElement('add'); $red.SetAttribute('key', $kljucCfg); [void]$app.AppendChild($red) }
    $red.SetAttribute('value', $vrednost)
}
Postavi 'Lozinka.dpapi' (Zastiti $loz); $loz = $null
Postavi 'StanjeFolder' $Stanje
$xml.Save($Cfg)
Ok 'sifrovana lozinka i StanjeFolder upisani u Saobracaj.Agent.CimProvera.exe.config'

if ($ObradaIskljucena -and -not $SaSyncfusion) {
    # v3.0.3: arhiviranju Word -> PDF nije potreban; kljuc se unosi pri ukljucivanju obrade poste (Instaliraj.ps1 bez -ObradaIskljucena)
    Korak '3b. Syncfusion kljuc se preskace (-ObradaIskljucena: arhiviranje ne pretvara Word u PDF)'
} else {
# Syncfusion licencni kljuc (Word -> PDF): DPAPI pod servisnim nalogom, poseban fajl Syncfusion.dpapi (ne config, ne log).
# Servisni nalog je gore dobio novu lozinku, pa stari Syncfusion.dpapi vise ne moze da se desifruje: kljuc se unosi svaki put.
Korak '3b. Syncfusion licencni kljuc (Word prilozi -> PDF)'
$SfFajl = Join-Path $Folder 'Syncfusion.dpapi'
# Kljuc je dugacak: moze i iz fajla syncfusion_kljuc.txt - u C:\ProgramData\Saobracaj\CimProvera ili u folderu agenta
# (isti kljuc kao u aplikaciji Saobracaj, RegisterLicense); fajl se brise odmah posle citanja.
$SfUlaz = @((Join-Path (Split-Path $Stanje) 'syncfusion_kljuc.txt'), (Join-Path $Folder 'syncfusion_kljuc.txt')) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $SfUlaz) { $SfUlaz = Join-Path (Split-Path $Stanje) 'syncfusion_kljuc.txt' }
if (Test-Path $SfUlaz) {
    $sf = ((Get-Content $SfUlaz -Raw) -replace '\s', '')
    Remove-Item $SfUlaz -Force
    if (Test-Path $SfUlaz) { Stop-Greska "Fajl $SfUlaz ne moze da se obrise - obrisite ga rucno." }
    Ok "kljuc procitan iz $SfUlaz (fajl je obrisan)"
} else {
    Write-Host "    (kljuc moze i iz fajla $SfUlaz - skripta ga cita i brise)"
    $sf = Obican (Read-Host '    Syncfusion kljuc (desni klik = nalepi; Enter = bez kljuca, Word prilozi tada idu na rucnu proveru)' -AsSecureString)
}
if ([string]::IsNullOrWhiteSpace($sf)) {
    Remove-Item $SfFajl -Force -ErrorAction SilentlyContinue
    Write-Host '    PAZNJA  kljuc nije unet: Word prilozi se ne pretvaraju u PDF (rucna provera).' -ForegroundColor Yellow
} else {
    if ($sf.Contains('"')) { Stop-Greska 'Kljuc sadrzi znak navodnika (") koji skripta ne podrzava.' }
    $sifra = Zastiti $sf.Trim(); $sf = $null
    [IO.File]::WriteAllText($SfFajl, $sifra, (New-Object Text.UTF8Encoding($false)))
    $sifra = $null
    if ((Alat 'icacls' @($SfFajl, '/inheritance:r', '/grant:r', '*S-1-5-32-544:F', "${Nalog}:R", '/Q')) -ne 0) { Write-Host '    PAZNJA  prava na Syncfusion.dpapi nisu suzena (icacls).' -ForegroundColor Yellow }
    Ok 'sifrovan kljuc upisan u Syncfusion.dpapi (citaju ga samo administratori i servisni nalog)'
}

}
# v2.9.0: upis u privremene tabele planiranje.tmp* pod servisnim nalogom (Windows prijava, bez lozinke).
# Konekcija je LOKALNA (.\SQLEXPRESS2008K): Windows prijava lokalnog naloga preko IP adrese ne prolazi (server nije u domenu).
# Connection string se cuva samo sifrovan (Konekcija.dpapi, DPAPI pod servisnim nalogom) – servisni nalog je gore dobio novu
# lozinku, pa se sifruje ponovo pri svakoj instalaciji. Prava u bazi daje OP_913_tmp_Prava.sql (pokrece administrator baze).
Korak '3c. Upis u bazu (UpisUBazu, Konekcija.dpapi)'
$xml = New-Object Xml.XmlDocument; $xml.PreserveWhitespace = $true; $xml.Load($Cfg)
$app = $xml.SelectSingleNode('/configuration/appSettings')
$otvoreno = $app.SelectSingleNode("add[@key='Konekcija']")
if ($otvoreno -ne $null) { [void]$app.RemoveChild($otvoreno); Ok 'kljuc Konekcija u otvorenom tekstu uklonjen (koristi se samo Konekcija.dpapi)' }
Postavi 'Konekcija.dpapi' (Zastiti "Data Source=.\$SqlInstanca;Initial Catalog=$SqlBaza;Integrated Security=True;Application Name=Saobracaj.Agent.CimProvera")
if ($app.SelectSingleNode("add[@key='UpisUBazu']") -eq $null) { Postavi 'UpisUBazu' 'true' }
$xml.Save($Cfg)
Ok "Konekcija.dpapi: lokalno .\$SqlInstanca, baza $SqlBaza, Windows prijava $PunNalog; UpisUBazu = $($app.SelectSingleNode("add[@key='UpisUBazu']").GetAttribute('value'))"
Write-Host "    Prava u bazi: OP_913_tmp_Prava.sql (login $PunNalog, SELECT/INSERT/UPDATE/DELETE samo na planiranje.tmp*). Bez njih agent radi, a upis javlja gresku (jednom na 6 h)."

# ------------------------------------------------------------------ 4. test veza i prvo pokretanje
Korak '4. Test (pravila, sablon, OCR, Syncfusion kljuc, IMAP, SMTP) pod servisnim nalogom'
$out = Join-Path $Folder 'test_veze.txt'
$kod = KaoServis @('--test-veze') $out
Get-Content $out -Encoding UTF8 -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "    $_" }
Remove-Item $out -Force -ErrorAction SilentlyContinue
if ($kod -ne $null -and $kod -ne 0) { Stop-Greska 'Test veza nije prosao (vidi gore).' }
Ok 'veze rade'

if ($ObradaIskljucena) {
    Korak '5. Prvo pokretanje agenta se preskace (-ObradaIskljucena: posta se ne obradjuje)'
} else {
Korak '5. Prvo pokretanje agenta (rezim iz config-a; u rezimu Test izvestaji idu samo na IzvestajAdresa)'
$out = Join-Path $Folder 'prvo_pokretanje.txt'
$kod = KaoServis @('--once') $out
Remove-Item $out -Force -ErrorAction SilentlyContinue
if ($kod -ne $null -and $kod -ne 0) { Stop-Greska "Agent je zavrsio sa greskom (exit $kod). Log: $Folder\logs" }
Ok 'agent radi'
}

# ------------------------------------------------------------------ 6. Task Scheduler
Korak "6. Zadatak '$Zadatak' na 2 minuta"
$tr = '"' + $Exe + '" --once'
if ((Alat 'schtasks' @('/Create', '/TN', $Zadatak, '/RU', $PunNalog, '/RP', $SvcLozinka, '/SC', 'MINUTE', '/MO', '2', '/TR', $tr, '/F')) -ne 0) { Stop-Greska 'schtasks /Create nije uspeo' }
if ($ObradaIskljucena) {
    if ((Alat 'schtasks' @('/Change', '/TN', $Zadatak, '/DISABLE')) -ne 0) { Stop-Greska "Zadatak '$Zadatak' nije iskljucen - iskljucite ga rucno u Task Scheduler-u ODMAH." }
    Ok "zadatak '$Zadatak' napravljen sa novom lozinkom i ISKLJUCEN (posta se ne obradjuje)"
    # ---------------------------------------------------------------- 6b. zadatak arhiviranja (v3.0.3)
    $ZadArhiva = 'Saobracaj\Arhiva CimProvera'
    Korak "6b. Zadatak '$ZadArhiva' (samo arhiviranje, 07:10 i 15:10, pod $PunNalog)"
    $akcija = New-ScheduledTaskAction -Execute $Exe -Argument 'arhiviraj' -WorkingDirectory $Folder
    $okidaci = @((New-ScheduledTaskTrigger -Daily -At '07:10'), (New-ScheduledTaskTrigger -Daily -At '15:10'))
    $podes = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 2) -StartWhenAvailable
    Register-ScheduledTask -TaskName 'Arhiva CimProvera' -TaskPath '\Saobracaj\' -Action $akcija -Trigger $okidaci -Settings $podes `
        -User $PunNalog -Password $SvcLozinka -RunLevel Limited -Description 'Arhiviranje sanduceta (IMAP samo citanje, bez obrade i bez slanja) - CimProvera v3.0.3' -Force | Out-Null
    $SvcLozinka = $null
    Ok 'zadatak arhiviranja napravljen'
    [void](Alat 'schtasks' @('/Run', '/TN', $ZadArhiva))
    Write-Host '    prvo arhiviranje je pokrenuto (traje nekoliko minuta); izvestaj: arhiva\izvestaj.txt'
    Write-Host ''
    Write-Host 'GOTOVO. Obrada poste je ISKLJUCENA; arhiviranje radi u 07:10 i 15:10.' -ForegroundColor Green
    Write-Host ''
    Read-Host 'Enter za izlaz'
    exit 0
}
$SvcLozinka = $null
Ok 'zadatak napravljen (radi i kada niko nije prijavljen; nova instanca se ne pokrece dok prethodna radi)'

# Provera da Task Scheduler stvarno moze da pokrene zadatak pod servisnim nalogom
[void](Alat 'schtasks' @('/Run', '/TN', $Zadatak))
Start-Sleep -Seconds 20
$info = & schtasks /Query /TN $Zadatak /V /FO CSV | ConvertFrom-Csv | Select-Object -First 1
$rez = $info.'Last Result'
if ($rez -eq '0' -or $rez -eq '267009' -or $rez -eq '267011') { Ok "zadatak se pokrece (Last Result: $rez)" }
else { Write-Host "    PAZNJA  zadatak je vratio Last Result = $rez. Proverite Task Scheduler > Saobracaj > Agent CimProvera > History." -ForegroundColor Yellow }

Write-Host ''
Write-Host 'GOTOVO. Agent proverava sanduce na svaka 2 minuta.' -ForegroundColor Green
Write-Host "Log: $Folder\logs"
Write-Host ''
Read-Host 'Enter za izlaz'
