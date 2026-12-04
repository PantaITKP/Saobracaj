param(
    [Parameter(Mandatory=$true)][string]$Registar,
    [string]$Exe = '',
    [string]$Izlaz = ''
)
$ovde = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Exe) { $Exe = Join-Path $ovde '..\..\bin\x86\Debug\Saobracaj.exe' }
if (-not $Izlaz) { $Izlaz = Join-Path $ovde 'OP_045_Registar_Uvoz.sql' }
# POMOCNA SKRIPTA - NE MENJA BAZU (samo SELECT za povezivanje mesta sa stanicama).
# Pravi OP_045_Registar_Uvoz.sql iz Registar.xlsx istim citacem kao program (RegistarCitac,
# PovezivanjeRegistra iz Saobracaj.exe), ali sa ISTIM ID-jevima kao pre OP_900:
#   OP_RegistarVerzija ID 2 (VAZECA), OP_Pruga ID 99-189 redom iz Registra (M1-M32, R1-R22, L1-L24, MP1-MP13).
# Za razliku od programa (RegistarRepo.Potvrdi) ne menja OP_Stanice ni OP_MrezaVeza i ne pravi nove stanice.
# Pokretanje (32-bitni PowerShell, jer je Saobracaj.exe x86):
#   C:\Windows\SysWOW64\WindowsPowerShell\v1.0\powershell.exe -ExecutionPolicy Bypass -File Napravi-OP045-Registar.ps1 -Registar <putanja>\Registar.xlsx
$ErrorActionPreference = 'Stop'
if ([IntPtr]::Size -ne 4) { throw 'Pokrenuti 32-bitni PowerShell (SysWOW64), jer je Saobracaj.exe x86.' }
$inv = [Globalization.CultureInfo]::InvariantCulture
$bf = [Reflection.BindingFlags]'NonPublic,Public,Instance,Static'
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
function Tip([string]$n) { $t = $asm.GetType($n); if (-not $t) { throw "Nema tipa $n u Saobracaj.exe" }; $t }
function P($o, [string]$n) { $o = B $o; $f = $o.GetType().GetField($n, $bf); if ($f) { return $f.GetValue($o) }; $p = $o.GetType().GetProperty($n, $bf); return $p.GetValue($o, $null) }
function S($o, [string]$n, $v) { $o = B $o; $o.GetType().GetField($n, $bf).SetValue($o, (B $v)) }
# Zarez sprecava da PowerShell razmota listu pri vracanju iz funkcije.
function B($x) { if ($x -is [System.Management.Automation.PSObject]) { return ,($x.psobject.BaseObject) } else { return ,$x } }
function Q($v) {
    if ($null -eq $v) { return 'NULL' }
    if ($v -is [bool]) { if ($v) { return '1' } else { return '0' } }
    if ($v -is [int] -or $v -is [byte] -or $v -is [long]) { return $v.ToString($inv) }
    if ($v -is [decimal] -or $v -is [double]) { return $v.ToString($inv) }
    return "N'" + ([string]$v).Replace("'", "''") + "'"
}
function Skrati($s, [int]$n) { if ($null -ne $s -and $s.Length -gt $n) { $s.Substring(0, $n) } else { $s } }

# --- konekcija (samo citanje) ---
Add-Type -AssemblyName System.Security
$b64 = (Get-Content (Join-Path $env:LOCALAPPDATA 'Saobracaj\CimProvera\Konekcija.dpapi') -Raw).Trim()
$ent = [Text.Encoding]::UTF8.GetBytes('Saobracaj.Agent.CimProvera')
$kon = $null
foreach ($op in 'CurrentUser','LocalMachine') { try { $kon = [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([Convert]::FromBase64String($b64), $ent, $op)); break } catch {} }
if (-not $kon) { throw 'Konekcija nije desifrovana' }
function Citaj([string]$sql) {
    if ($sql -notmatch '^\s*SELECT\b') { throw 'Samo SELECT.' }
    $c = New-Object System.Data.SqlClient.SqlConnection $kon; $c.Open()
    $da = New-Object System.Data.SqlClient.SqlDataAdapter($sql, $c); $t = New-Object System.Data.DataTable; [void]$da.Fill($t); $c.Close(); return ,$t
}

# --- 1. citanje Registra ---
$bajtovi = [IO.File]::ReadAllBytes((Resolve-Path $Registar).Path)
$sha = (New-Object Security.Cryptography.SHA256Managed).ComputeHash($bajtovi) | ForEach-Object { $_.ToString('x2') }
$sha = -join $sha
$fi = Get-Item $Registar
$citac = Tip 'Saobracaj.Planiranje.Pravila.RegistarCitac'
$ms = New-Object IO.MemoryStream (,$bajtovi)
$sadrzaj = $citac.GetMethod('Procitaj', $bf).Invoke($null, [object[]]@((B $ms)))
$pruge = @(P $sadrzaj 'Pruge')
Write-Output ("Registar: {0} pruga, {1} redova, {2} problema; SHA256 {3}" -f $pruge.Count, (P $sadrzaj 'BrojRedova'), (P $sadrzaj 'Problemi').Count, $sha)

# --- 2. ID-jevi kao pre OP_900: 99 + redosled u Registru, i on mora biti M1-M32, R1-R22, L1-L24, MP1-MP13 ---
$ocekivano = @(); foreach ($k in @(@('M',32), @('R',22), @('L',24), @('MP',13))) { for ($i = 1; $i -le $k[1]; $i++) { $ocekivano += ($k[0] + $i) } }
$sifre = @($pruge | ForEach-Object { P $_ 'Sifra' })
if ($sifre.Count -ne 91 -or (Compare-Object $sifre $ocekivano -SyncWindow 0)) {
    throw ("Redosled pruga u Registru nije M1-M32, R1-R22, L1-L24, MP1-MP13 (" + $sifre.Count + " pruga) - ID-jevi 99-189 ne bi odgovarali OP_MrezaVeza. Ovo nije isti Registar.")
}

# --- 3. povezivanje mesta sa stanicama (isto kao RegistarRepo.StaniceZaVezu) i pruga sa dbo.Pruga (verzija 1) ---
$pov = Tip 'Saobracaj.Planiranje.Pravila.PovezivanjeRegistra'
$tS = Tip 'Saobracaj.Planiranje.Pravila.PovezivanjeRegistra+StanicaZaVezu'
$lS = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($tS))
foreach ($r in (Citaj "SELECT ID, Naziv, UIC, SifraIZS, RegKljuc, NazivRegistar, AltNazivi FROM planiranje.OP_Stanice WHERE (Aktivna = 1 OR RegKljuc IS NOT NULL) AND DuplikatOd IS NULL ORDER BY ID").Rows) {
    $o = [Activator]::CreateInstance($tS, $true)
    S $o 'ID' ([int]$r.ID); S $o 'Naziv' ([string]$r.Naziv)
    S $o 'UIC' $(if ($r.IsNull('UIC')) { $null } else { ([string]$r.UIC).Trim() })
    S $o 'SifraIZS' $(if ($r.IsNull('SifraIZS')) { $null } else { [Nullable[int]][int]$r.SifraIZS })
    S $o 'RegKljuc' $(if ($r.IsNull('RegKljuc')) { $null } else { [string]$r.RegKljuc })
    S $o 'NazivRegistar' $(if ($r.IsNull('NazivRegistar')) { $null } else { [string]$r.NazivRegistar })
    S $o 'AltNazivi' $(if ($r.IsNull('AltNazivi')) { $null } else { [string]$r.AltNazivi })
    [void]$lS.GetType().GetMethod('Add').Invoke((B $lS), [object[]]@((B $o)))
}
[void]$pov.GetMethod('PoveziMesta', $bf).Invoke($null, [object[]]@((B $sadrzaj), (B $lS)))
$tP = Tip 'Saobracaj.Planiranje.Pravila.PovezivanjeRegistra+PrugaZaVezu'
$lP = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($tP))
foreach ($r in (Citaj "SELECT p.IzvorniID, p.Naziv, p.IdentBroj, p.Elektrificirana FROM planiranje.OP_Pruga p WHERE p.RegistarVerzijaID = 1 AND p.IzvorniID IS NOT NULL").Rows) {
    $o = [Activator]::CreateInstance($tP, $true)
    S $o 'IzvorniID' ([int]$r.IzvorniID); S $o 'Naziv' ([string]$r.Naziv)
    S $o 'IdentBroj' $(if ($r.IsNull('IdentBroj')) { $null } else { [string]$r.IdentBroj })
    S $o 'Elektrificirana' $(if ($r.IsNull('Elektrificirana')) { $null } else { [Nullable[bool]][bool]$r.Elektrificirana })
    [void]$lP.GetType().GetMethod('Add').Invoke((B $lP), [object[]]@((B $o)))
}
if ($lP.Count -eq 0) { throw 'Nema verzije 1 (OP_044) - pruge se ne mogu povezati sa dbo.Pruga.' }
[void]$pov.GetMethod('PoveziPruge', $bf).Invoke($null, [object[]]@((B $sadrzaj), (B $lP)))

# --- 4. SQL ---
$o = New-Object Text.StringBuilder
function W([string]$s) { [void]$o.AppendLine($s) }
$sablon = [IO.File]::ReadAllText((Join-Path $ovde 'OP_045_sablon.sqlt'), [Text.Encoding]::UTF8)
$delovi = $sablon -split '(?m)^--@@PODACI@@\s*$'
if ($delovi.Count -ne 2) { throw 'OP_045_sablon.sqlt mora imati tacno jedan red --@@PODACI@@' }
$zag = $delovi[0].Replace('@@FAJL@@', $fi.Name).Replace('@@VELICINA@@', [string]$fi.Length).Replace('@@DATUM@@', $fi.LastWriteTime.ToString('yyyy-MM-dd HH:mm')).Replace('@@SHA@@', $sha).Replace('@@NAPRAVLJENO@@', (Get-Date -Format 'yyyy-MM-dd HH:mm'))
W $zag.TrimEnd()

W "/* ---------- 1. Verzija 2 (VAZECA) ---------- */"
W "SET IDENTITY_INSERT planiranje.OP_RegistarVerzija ON;"
W ("INSERT planiranje.OP_RegistarVerzija (ID, Naziv, OriginalniNaziv, Sha256, Sadrzaj, Status, BrojRedova, Izvor, Uvezao, Potvrdio, Potvrdjeno, Napomena) VALUES (2, " +
   (Q ([IO.Path]::GetFileNameWithoutExtension($fi.Name))) + ", " + (Q $fi.Name) + ", '" + $sha + "', 0x" + [BitConverter]::ToString($bajtovi).Replace('-', '') + ", N'VAZECA', " + (Q ([int](P $sadrzaj 'BrojRedova'))) +
   ", N'EXCEL', N'OP_045', N'OP_045', SYSDATETIME(), N'Ponovni uvoz posle OP_900 (03.12.2026), isti ID-jevi kao prvi uvoz.');")
W "PRINT N'1. OP_RegistarVerzija: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' red (ID 2, VAZECA).';"
W "SET IDENTITY_INSERT planiranje.OP_RegistarVerzija OFF;"
W "GO"

$cele = 'M1 M2 M3 M4 M7 M11 M12 M13 M14 M15 M16 M17 M18 M19 M20 M24 M25 M26 M27 M28 M29 M30 M31 R1 R13 R14 L18' -split ' '
$delimicno = 'M5 M6 R5 R11 R15' -split ' '
W "/* ---------- 2. Pruge 99-189 (RegistarRepo.Potvrdi; Elektrificirana po OP_019) ---------- */"
W "SET IDENTITY_INSERT planiranje.OP_Pruga ON;"
$redovi = New-Object Collections.Generic.List[string]
$id = 99
foreach ($p in $pruge) {
    $sif = P $p 'Sifra'
    $el = if ($cele -contains $sif) { $true } elseif ($delimicno -contains $sif) { $null } else { $false }
    $redovi.Add('(' + ((@($id, 2, (P $p 'RedniBroj'), (P $p 'IdentBroj'), (Skrati (P $p 'Naziv') 300), (Skrati (P $p 'NazivCir') 300), (P $p 'Kategorija'), $el, (P $p 'IzvorniID'), $sif, [bool](P $p 'KiM')) | ForEach-Object { Q $_ }) -join ', ') + ')')
    $id++
}
W ("INSERT planiranje.OP_Pruga (ID, RegistarVerzijaID, RedniBroj, IdentBroj, Naziv, NazivCir, Kategorija, Elektrificirana, IzvorniID, Sifra, KiM) VALUES`r`n" + ($redovi -join ",`r`n") + ";")
W "PRINT N'2. OP_Pruga: ' + CAST(@@ROWCOUNT AS nvarchar(10)) + N' redova (ID 99-189).';"
W "SET IDENTITY_INSERT planiranje.OP_Pruga OFF;"
W "GO"

W "/* ---------- 3. Mesta (RegistarRepo.UpisiMesto); ID dodeljuje IDENTITY, na njega niko ne upucuje ---------- */"
$kol = 'PrugaID, RB, StanicaID, NazivOriginal, Naziv, UIC, VrstaMesta, StacionazaKM, StacionazaM, RastojanjeDoSledecegM, Kolosecnost, Klasa, Kategorija, VmaxDesni, VmaxLevi, MaxDuzinaVozaAB, KoloseciAB, MaxDuzinaVozaBA, KoloseciBA, NacinRegulisanja, NacinOsiguranja, Vaga, Rampa, Posednutost, OtvorenoZa, MinPoluprecnikM, NagibStanice, MerodavniUspon, MerodavniPad, MerodavniOtporUspon, MerodavniOtporPad, TovarniProfil, NadmorskaVisina, Aktivno, Promena, OpisPromene, PovezanoPo, RegKljuc, VrstaKod'
$mesta = New-Object Collections.Generic.List[string]
$id = 99; $bezVeze = 0
foreach ($p in $pruge) {
    foreach ($m in @(P $p 'Mesta')) {
        $st = P $m 'StacionazaM'
        if ($null -eq (P $m 'StanicaID') -and -not (P $m 'JeOznaka') -and -not (P $m 'Inostranstvo')) { $bezVeze++ }
        $vr = @($id, (P $m 'RB'), (P $m 'StanicaID'), (P $m 'NazivOriginal'), (P $m 'Naziv'), (P $m 'UIC'), (Skrati (P $m 'VrstaMesta') 40),
            $(if ($null -ne $st) { [decimal]$st / 1000 } else { $null }), $st, (P $m 'RastojanjeDoSledecegM'), (P $m 'Kolosecnost'), (P $m 'Klasa'), (P $m 'Kategorija'),
            (P $m 'VmaxDesni'), (P $m 'VmaxLevi'), (P $m 'MaxDuzinaVozaAB'), (P $m 'KoloseciAB'), (P $m 'MaxDuzinaVozaBA'), (P $m 'KoloseciBA'), (P $m 'NacinRegulisanja'), (P $m 'NacinOsiguranja'),
            (P $m 'Vaga'), (P $m 'Rampa'), (P $m 'Posednutost'), (P $m 'OtvorenoZa'), (P $m 'MinPoluprecnikM'), (P $m 'NagibStanice'), (P $m 'MerodavniUspon'), (P $m 'MerodavniPad'),
            (P $m 'MerodavniOtporUspon'), (P $m 'MerodavniOtporPad'), (P $m 'TovarniProfil'), (P $m 'NadmorskaVisina'), [bool](P $m 'Aktivno'), (P $m 'Promena'), (P $m 'OpisPromene'),
            (Skrati (P $m 'PovezanoPo') 10), (Skrati (P $m 'Kljuc') 80), (P $m 'VrstaKod'))
        $mesta.Add('(' + (($vr | ForEach-Object { Q $_ }) -join ', ') + ')')
    }
    $id++
}
for ($i = 0; $i -lt $mesta.Count; $i += 500) {
    $kraj = [Math]::Min($i + 500, $mesta.Count)
    W ("INSERT planiranje.OP_PrugaMesto ($kol) VALUES`r`n" + ($mesta.GetRange($i, $kraj - $i) -join ",`r`n") + ";")
}
W ("PRINT N'3. OP_PrugaMesto: " + $mesta.Count + " redova.';")
W "GO"
W ("/* Problemi citanja Registra (" + (P $sadrzaj 'Problemi').Count + "):")
foreach ($pr in (P $sadrzaj 'Problemi')) { W ("   - " + ([string]$pr).Replace('*/', '* /')) }
W "*/"
W $delovi[1].TrimEnd()
[IO.File]::WriteAllText($Izlaz, $o.ToString(), (New-Object Text.UTF8Encoding $true))
Write-Output ("Napravljeno: {0} ({1} pruga, {2} mesta, {3} mesta bez stanice)" -f $Izlaz, $pruge.Count, $mesta.Count, $bezVeze)
