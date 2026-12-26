param(
    [Parameter(Mandatory=$true)][string]$Matrica,
    [Parameter(Mandatory=$true)][string]$Stanice,
    [switch]$Potvrdi
)
# Upisuje matricu puteva (izlaz matrica_puteva.py) i mesta stanica (izlaz pripremi_stanice.py) u planiranje.tmpPlanPutAuto i tmpPlanPutStanica.
# Bez -Potvrdi je proba (ROLLBACK). Menja samo te dve tabele, u jednoj transakciji. Konekcija je iz Konekcija.dpapi i ne ispisuje se.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$n = [Globalization.CultureInfo]::InvariantCulture

function Read-Csv2([string]$put, [string[]]$kolone, [type[]]$tipovi) {
    $t = New-Object System.Data.DataTable
    for ($i = 0; $i -lt $kolone.Count; $i++) { [void]$t.Columns.Add($kolone[$i], $tipovi[$i]) }
    $prvi = $true; $mesto = @()
    foreach ($red in [IO.File]::ReadLines((Resolve-Path $put).Path, [Text.Encoding]::UTF8)) {
        $d = $red.Split(';')
        if ($prvi) { $prvi = $false; $mesto = foreach ($k in $kolone) { $j = [Array]::IndexOf($d, $(if ($k -eq 'StanicaID') { 'ID' } else { $k })); if ($j -lt 0) { throw "Nema kolone $k" }; $j }; continue }
        if (-not $red.Trim()) { continue }
        $r = $t.NewRow()
        for ($i = 0; $i -lt $kolone.Count; $i++) { $r[$i] = [Convert]::ChangeType($d[$mesto[$i]], $tipovi[$i], $n) }
        $t.Rows.Add($r)
    }
    return ,$t
}

$putevi = Read-Csv2 $Matrica @('OdID','DoID','Km','Min','MinGrad') @([int],[int],[decimal],[decimal],[decimal])
$mesta = Read-Csv2 $Stanice @('StanicaID','Lat','Lon') @([int],[double],[double])
if ($putevi.Rows.Count -lt 1000 -or $mesta.Rows.Count -lt 30) { throw 'Premalo redova - fajl nije dobar.' }

$b64 = (Get-Content (Join-Path $env:LOCALAPPDATA 'Saobracaj\CimProvera\Konekcija.dpapi') -Raw).Trim()
$ent = [Text.Encoding]::UTF8.GetBytes('Saobracaj.Agent.CimProvera')
$kon = $null
foreach ($op in 'CurrentUser','LocalMachine') {
    try { $kon = [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([Convert]::FromBase64String($b64), $ent, $op)); break } catch {}
}
if (-not $kon) { throw 'Konekcija nije desifrovana' }
$c = New-Object System.Data.SqlClient.SqlConnection $kon
$c.Open()
$tx = $c.BeginTransaction()
try {
    foreach ($x in @(@('tmpPlanPutAuto', $putevi, 'OdID >= 0'), @('tmpPlanPutStanica', $mesta, 'StanicaID >= 0'))) {
        $cmd = $c.CreateCommand(); $cmd.Transaction = $tx; $cmd.CommandTimeout = 300
        $cmd.CommandText = "DELETE FROM planiranje.$($x[0]) WHERE $($x[2])"
        $staro = $cmd.ExecuteNonQuery()
        $b = New-Object System.Data.SqlClient.SqlBulkCopy($c, [System.Data.SqlClient.SqlBulkCopyOptions]::CheckConstraints, $tx)
        $b.DestinationTableName = "planiranje.$($x[0])"; $b.BulkCopyTimeout = 300; $b.BatchSize = 20000
        foreach ($k in $x[1].Columns) { [void]$b.ColumnMappings.Add($k.ColumnName, $k.ColumnName) }
        $b.WriteToServer($x[1])
        $cmd.CommandText = "SELECT COUNT(*) FROM planiranje.$($x[0])"
        $novo = $cmd.ExecuteScalar()
        "$($x[0]): bilo $staro, sada $novo redova"
        if ($novo -ne $x[1].Rows.Count) { throw 'Broj redova se ne slaze.' }
    }
    if ($Potvrdi) { $tx.Commit(); 'COMMIT' } else { $tx.Rollback(); 'PROBA - ROLLBACK' }
} catch { if ($tx.Connection) { $tx.Rollback() }; throw } finally { $c.Close() }
