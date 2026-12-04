param(
    [Parameter(Mandatory=$true)][string]$Fajl,
    [switch]$Potvrdi
)
# Pokrece SQL skriptu planiranja (OP_044 i dalje) na bazi iz Konekcija.dpapi i pise izlaz u <skripta>.log.
# - Skripta se deli po redovima GO; svi delovi idu kroz istu konekciju (transakcija i #tabele traju).
# - Bez -Potvrdi skripta radi probu: red "INSERT #Cfg VALUES (0); -- POTVRDI" ostaje 0 (ROLLBACK).
#   Sa -Potvrdi taj red postaje 1 (COMMIT, ako provere u skripti prodju).
# - Odbija skriptu sa DROP TABLE (osim privremenih #tabela)/DATABASE/SCHEMA, TRUNCATE, RESTORE, ALTER DATABASE, DROP COLUMN
#   i DELETE bez WHERE (zabrane koraka 2). Komentari se ne proveravaju.
# - Konekcioni string se nikad ne ispisuje.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$tekst = [IO.File]::ReadAllText((Resolve-Path $Fajl), [Text.Encoding]::UTF8)
$bez = [regex]::Replace($tekst, '(?s)/\*.*?\*/', '')
$bez = [regex]::Replace($bez, '(?m)--.*$', '')
$bez = [regex]::Replace($bez, "(?s)N?'(?:[^']|'')*'", "''")
$zabrane = @('\bDROP\s+TABLE\s+(?!#)','\bDROP\s+DATABASE\b', '\bDROP\s+SCHEMA\b', '\bTRUNCATE\b', '\bRESTORE\b', '\bALTER\s+DATABASE\b', '\bDROP\s+COLUMN\b')
foreach ($z in $zabrane) { if ($bez -match "(?i)$z") { throw "Skripta sadrzi zabranjenu naredbu ($z) - ne pokrece se." } }
foreach ($m in [regex]::Matches($bez, '(?is)\bDELETE\b(.*?)(;|\bGO\b|$)')) {
    if ($m.Groups[1].Value -notmatch '(?i)\bWHERE\b') { throw 'Skripta sadrzi DELETE bez WHERE - ne pokrece se.' }
}
if ($tekst -notmatch '(?m)^INSERT #Cfg VALUES \(0\); -- POTVRDI') { throw 'Skripta nema red "INSERT #Cfg VALUES (0); -- POTVRDI".' }
if ($Potvrdi) { $tekst = $tekst -replace '(?m)^INSERT #Cfg VALUES \(0\); -- POTVRDI', 'INSERT #Cfg VALUES (1); -- POTVRDI' }

$put = Join-Path $env:LOCALAPPDATA 'Saobracaj\CimProvera\Konekcija.dpapi'
$b64 = (Get-Content $put -Raw).Trim()
$ent = [Text.Encoding]::UTF8.GetBytes('Saobracaj.Agent.CimProvera')
$kon = $null
foreach ($op in 'CurrentUser','LocalMachine') {
    try { $kon = [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([Convert]::FromBase64String($b64), $ent, $op)); break } catch {}
}
if (-not $kon) { throw 'Konekcija nije desifrovana' }

$log = [IO.Path]::ChangeExtension((Resolve-Path $Fajl).Path, $null) + $(if ($Potvrdi) { 'log' } else { 'proba.log' })
$izlaz = New-Object System.Collections.Generic.List[string]
function Upisi([string]$s) { $izlaz.Add($s); Write-Output $s }

$c = New-Object System.Data.SqlClient.SqlConnection $kon
$c.FireInfoMessageEventOnUserErrors = $true
$c.add_InfoMessage({ param($s, $e) foreach ($er in $e.Errors) { $script:izlaz.Add($(if ($er.Class -gt 10) { "GRESKA $($er.Number) (nivo $($er.Class)): $($er.Message)" } else { $er.Message })) } })
$c.Open()
Upisi ("=== " + (Split-Path $Fajl -Leaf) + " | " + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + " | baza " + $c.Database + " | rezim " + $(if ($Potvrdi) { 'POTVRDI (1)' } else { 'PROBA (0)' }) + " ===")
$delovi = [regex]::Split($tekst, '(?im)^\s*GO\s*$')
$n = 0
foreach ($d in $delovi) {
    if (-not $d.Trim()) { continue }
    $n++
    $cmd = $c.CreateCommand(); $cmd.CommandText = $d; $cmd.CommandTimeout = 1800
    try {
        $r = $cmd.ExecuteReader()
        do {
            if ($r.FieldCount -gt 0) {
                $t = New-Object System.Data.DataTable
                for ($i = 0; $i -lt $r.FieldCount; $i++) { [void]$t.Columns.Add($r.GetName($i)) }
                while ($r.Read()) { $red = $t.NewRow(); for ($i = 0; $i -lt $r.FieldCount; $i++) { $red[$i] = [string]$r.GetValue($i) }; $t.Rows.Add($red) }
                $izlaz.Add((($t | Format-Table -AutoSize | Out-String -Width 400).TrimEnd()))
                $izlaz.Add("($($t.Rows.Count) redova)")
            }
        } while ($r.NextResult())
        $r.Close()
    } catch {
        $izlaz.Add("GRESKA u delu ${n}: " + $_.Exception.Message)
    }
}
$cmd = $c.CreateCommand(); $cmd.CommandText = 'SELECT @@TRANCOUNT'
$tc = $cmd.ExecuteScalar()
if ($tc -gt 0) { $cmd.CommandText = 'IF @@TRANCOUNT > 0 ROLLBACK'; [void]$cmd.ExecuteNonQuery(); $izlaz.Add("SIGURNOSNI ROLLBACK: transakcija je ostala otvorena ($tc).") }
$c.Close()
$izlaz.Add("=== kraj: $n delova ===")
[IO.File]::WriteAllLines($log, $izlaz, (New-Object Text.UTF8Encoding $true))
Write-Output "Log: $log"
$izlaz | Select-Object -Last 40
