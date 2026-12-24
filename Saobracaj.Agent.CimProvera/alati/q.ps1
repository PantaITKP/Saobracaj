param([string]$Sql, [string]$Fajl, [int]$Timeout = 600, [switch]$Csv)
# SELECT / skripta nad Perftech_Beograd preko Konekcija.dpapi (vrednost se nigde ne ispisuje).
# Skripta iz fajla: linije GO se dele na serije; ARITHABORT ON se salje posebno pre prve serije.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
Add-Type -AssemblyName System.Data
$f = Join-Path $env:LOCALAPPDATA 'Saobracaj\CimProvera\Konekcija.dpapi'
$b = [Convert]::FromBase64String((Get-Content $f -Raw).Trim())
$k = [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect($b, [Text.Encoding]::UTF8.GetBytes('Saobracaj.Agent.CimProvera'), 'CurrentUser'))
$c = New-Object System.Data.SqlClient.SqlConnection $k
$k = $null
$poruke = New-Object System.Collections.Generic.List[string]
$c.add_InfoMessage({ param($s, $e) $poruke.Add($e.Message) })
$c.Open()
$x = $c.CreateCommand(); $x.CommandText = 'SET ARITHABORT ON; SET NOCOUNT ON;'; [void]$x.ExecuteNonQuery()
if ($Fajl) { $Sql = Get-Content $Fajl -Raw -Encoding UTF8 }
$serije = [regex]::Split($Sql, '(?im)^\s*GO\s*$') | Where-Object { $_.Trim() }
try {
  foreach ($s in $serije) {
    $x = $c.CreateCommand(); $x.CommandText = $s; $x.CommandTimeout = $Timeout
    $a = New-Object System.Data.SqlClient.SqlDataAdapter $x
    $ds = New-Object System.Data.DataSet
    [void]$a.Fill($ds)
    foreach ($t in $ds.Tables) {
      if ($Csv) { $t | ConvertTo-Csv -NoTypeInformation -Delimiter ';' } else { $t | Format-Table -AutoSize | Out-String -Width 500 }
    }
  }
} finally {
  $poruke | ForEach-Object { "MSG: $_" }
  $c.Close()
}
