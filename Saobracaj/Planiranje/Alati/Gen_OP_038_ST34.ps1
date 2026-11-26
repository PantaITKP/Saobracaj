# Upisuje očišćen ST 34 iz CSV-a u OP_038_KomercijalnaST34.sql, između oznaka /* <ST34> */ i /* </ST34> */.
# Pokretanje (iz foldera Planiranje):
#   powershell -ExecutionPolicy Bypass -File Alati\Gen_OP_038_ST34.ps1
# CSV (separator ;, UTF-8): Pruga;Strana;Duzina;Km;Vrsta;Granica;NazivOCR;Naziv;Kod;Napomena (napomena sme da ima ;).
# Proverava vrstu reda, km (0 do dužine pruge), šifru granice, šifru stanice (5 cifara) i dupliran red; na grešku staje.
param(
    [string]$Csv = (Join-Path $PSScriptRoot '..\docs\ulaz\STP34_2001_ociscen.csv'),
    [string]$Sql = (Join-Path $PSScriptRoot '..\SQL\OP_038_KomercijalnaST34.sql')
)
$ErrorActionPreference = 'Stop'
$granice = '711', '712', '660', '661', '620', '676', '678', '671', '591', '501', '502'
$utf8 = New-Object Text.UTF8Encoding($true)
$redovi = [IO.File]::ReadAllLines((Resolve-Path $Csv), $utf8) | Where-Object { $_.Trim().Length -gt 0 }
$ocekivano = 'Pruga;Strana;Duzina;Km;Vrsta;Granica;NazivOCR;Naziv;Kod;Napomena'
if ($redovi[0].TrimStart([char]0xFEFF) -ne $ocekivano) { throw "Zaglavlje CSV-a nije očekivano: $($redovi[0])" }

$greske = New-Object Collections.Generic.List[string]
$kljucevi = @{}
$vrednosti = New-Object Collections.Generic.List[string]
function Q([string]$s) { if ($s -eq $null -or $s.Trim() -eq '') { 'NULL' } else { "N'" + $s.Trim().Replace("'", "''") + "'" } }
foreach ($red in $redovi[1..($redovi.Count - 1)]) {
    $p = $red.Split(';', 10)
    if ($p.Count -lt 9) { $greske.Add("Red '$red' ima manje od 9 polja."); continue }
    $pruga = $p[0].Trim(); $naziv = $p[7].Trim(); $vrsta = $p[4].Trim(); $gr = $p[5].Trim(); $kod = $p[8].Trim()
    $napomena = if ($p.Count -ge 10) { $p[9].Trim() } else { '' }
    $ocr = $p[6].Trim().Trim('"')
    [int]$strana = 0; [int]$duzina = 0; [int]$km = 0
    if (-not [int]::TryParse($p[1], [ref]$strana) -or -not [int]::TryParse($p[2], [ref]$duzina) -or -not [int]::TryParse($p[3], [ref]$km)) { $greske.Add("$pruga / $naziv : strana, dužina i km moraju biti celi brojevi."); continue }
    if ($km -lt 0 -or $km -gt $duzina) { $greske.Add("$pruga / $naziv : km $km nije između 0 i $duzina.") }
    if (@('OK', 'KRAJ', 'SIDRO', 'IZVEDENO') -notcontains $vrsta) { $greske.Add("$pruga / $naziv : vrsta '$vrsta' nije OK, KRAJ, SIDRO ni IZVEDENO.") }
    if ($gr -ne '' -and $granice -notcontains $gr) { $greske.Add("$pruga / $naziv : granica '$gr' nije granična tačka DIUM.") }
    if ($kod -ne '' -and $kod -notmatch '^\d{5}$') { $greske.Add("$pruga / $naziv : šifra '$kod' nije pet cifara.") }
    if ($naziv -eq '') { $greske.Add("$pruga, km $km : nema naziva.") }
    $k = "$pruga|$duzina|$km|$naziv"
    if ($kljucevi.ContainsKey($k)) { $greske.Add("Dupliran red: $k") } else { $kljucevi[$k] = 1 }
    $vrednosti.Add("    ($(Q $pruga), $strana, $duzina, $km, $(Q $vrsta), $(if ($gr -eq '') { 'NULL' } else { "'$gr'" }), $(Q $ocr), $(Q $naziv), $(Q $kod), $(Q $napomena))")
}
if ($greske.Count -gt 0) { $greske | ForEach-Object { Write-Host $_ -ForegroundColor Red }; throw "CSV ima $($greske.Count) grešaka; skripta nije menjana." }

$sb = New-Object Text.StringBuilder
[void]$sb.AppendLine('/* <ST34> */')
[void]$sb.AppendLine("-- Iz $([IO.Path]::GetFileName($Csv)): $($vrednosti.Count) redova.")
for ($i = 0; $i -lt $vrednosti.Count; $i += 200) {
    $deo = $vrednosti[$i..([Math]::Min($i + 199, $vrednosti.Count - 1))]
    [void]$sb.AppendLine('INSERT #st34 (Pruga, Strana, Duzina, Km, Vrsta, GranicaSifra, NazivOCR, Naziv, Kod, Napomena) VALUES')
    [void]$sb.AppendLine(($deo -join ",`r`n") + ';')
}
[void]$sb.Append('/* </ST34> */')

$tekst = [IO.File]::ReadAllText((Resolve-Path $Sql), $utf8)
$obrazac = '(?s)/\* <ST34> \*/.*?/\* </ST34> \*/'
if (-not [Text.RegularExpressions.Regex]::IsMatch($tekst, $obrazac)) { throw "U $Sql nema oznaka /* <ST34> */ i /* </ST34> */." }
$novo = [Text.RegularExpressions.Regex]::Replace($tekst, $obrazac, { param($m) $sb.ToString() })
$novo = $novo -replace "(?<!`r)`n", "`r`n"
[IO.File]::WriteAllText((Resolve-Path $Sql), $novo, $utf8)
"Upisano: $($vrednosti.Count) redova ST 34."
