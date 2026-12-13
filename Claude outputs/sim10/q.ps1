param([string]$sqlFile, [string]$sql, [string]$out)
$cs = "Data Source=192.168.1.6\SQLEXPRESS2008K;Initial Catalog=Perftech_Beograd;User ID=sa;Password=duki7990;"
if ($sqlFile) { $sql = Get-Content -Raw -Encoding UTF8 $sqlFile }
$c = New-Object System.Data.SqlClient.SqlConnection $cs
$c.Open()
$cmd = $c.CreateCommand(); $cmd.CommandText = $sql; $cmd.CommandTimeout = 600
$da = New-Object System.Data.SqlClient.SqlDataAdapter $cmd
$ds = New-Object System.Data.DataSet
[void]$da.Fill($ds)
$c.Close()
$i = 0
foreach ($t in $ds.Tables) {
  if ($out) { $t | Export-Csv -Path ($out -replace '\.txt$', "_$i.txt") -NoTypeInformation -Delimiter ';' -Encoding UTF8 }
  else { $t | Format-Table -AutoSize | Out-String -Width 400 }
  $i++
}
