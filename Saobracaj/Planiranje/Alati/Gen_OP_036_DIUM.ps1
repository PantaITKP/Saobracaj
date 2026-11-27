# Upisuje podatke DIUM RS(72) iz CSV-a u OP_036_KomercijalnaRastojanja.sql, između oznaka /* <DIUM> */ i /* </DIUM> */.
# Pokretanje (iz foldera Planiranje):
#   powershell -ExecutionPolicy Bypass -File Alati\Gen_OP_036_DIUM.ps1
#   powershell -ExecutionPolicy Bypass -File Alati\Gen_OP_036_DIUM.ps1 -Csv docs\ulaz\DIUM_RS72_2021-07-01_rastojanja.csv -Sql SQL\OP_036_KomercijalnaRastojanja.sql
# Pre upisa proverava: 115 redova, 11 graničnih tačaka, km celi brojevi, nula na sopstvenoj granici
# i simetriju između graničnih tačaka (Km(A→B) = Km(B→A)). Na grešku staje i ne menja skriptu.
param(
    [string]$Csv = (Join-Path $PSScriptRoot '..\docs\ulaz\DIUM_RS72_2021-07-01_rastojanja.csv'),
    [string]$Sql = (Join-Path $PSScriptRoot '..\SQL\OP_036_KomercijalnaRastojanja.sql')
)
$ErrorActionPreference = 'Stop'

# Granične tačke: šifra, naziv, susedna uprava, susedna stanica (DORADA_KOMERCIJALNI_KM.md, odeljak 2).
$granice = @(
    @('711', 'Subotica granica', 'HU', 'Kelebia'),
    @('712', 'Horgoš granica', 'HU', 'Röszke'),
    @('660', 'Kikinda granica', 'RO', 'Jimbolia'),
    @('661', 'Vršac granica', 'RO', 'Stamora Moravita'),
    @('620', 'Dimitrovgrad granica', 'BG', 'Dragoman'),
    @('676', 'Preševo granica', 'MK', 'Tabanovci'),
    @('678', 'Đeneral Janković granica', 'MK', 'Volkovo'),
    @('671', 'Prijepolje teretna granica', 'ME', 'Bijelo Polje'),
    @('591', 'Brasina granica', 'BA', 'Zvornik Novi'),
    @('501', 'Šid granica', 'HR', 'Tovarnik'),
    @('502', 'Bogojevo granica', 'HR', 'Erdut'))
$sifre = $granice | ForEach-Object { $_[0] }

$utf8 = New-Object Text.UTF8Encoding($true)
$redovi = [IO.File]::ReadAllLines((Resolve-Path $Csv), $utf8) | Where-Object { $_.Trim().Length -gt 0 }
$zaglavlje = $redovi[0].TrimStart([char]0xFEFF).Split(';')
$ocekivano = @('UIC', 'Naziv', 'JeGranica') + ($sifre | ForEach-Object { 'G' + $_ })
if (($zaglavlje -join ';') -ne ($ocekivano -join ';')) { throw "Zaglavlje CSV-a nije očekivano: $($zaglavlje -join ';')" }

$greske = New-Object Collections.Generic.List[string]
$podaci = @()
foreach ($red in $redovi[1..($redovi.Count - 1)]) {
    $p = $red.Split(';')
    if ($p.Count -ne $ocekivano.Count) { $greske.Add("Red '$red' ima $($p.Count) polja."); continue }
    $uic = $p[0].Trim(); $naziv = $p[1].Trim(); $jeGr = $p[2].Trim()
    if ($jeGr -eq '1') { if ($sifre -notcontains $uic) { $greske.Add("Granična tačka $uic nije na spisku granica.") } }
    elseif ($jeGr -eq '0') { if ($uic -notmatch '^\d{5}-\d$') { $greske.Add("UIC '$uic' ($naziv) nije oblika 12345-6.") } }
    else { $greske.Add("JeGranica '$jeGr' ($naziv) nije 0 ni 1.") }
    $km = @{}
    for ($i = 0; $i -lt $sifre.Count; $i++) {
        $v = $p[3 + $i].Trim()
        if ($v -eq '') { $km[$sifre[$i]] = $null }
        elseif ($v -match '^\d+$') { $km[$sifre[$i]] = [int]$v }
        else { $greske.Add("Km '$v' ($naziv, G$($sifre[$i])) nije ceo broj.") }
    }
    $podaci += [pscustomobject]@{ UIC = $uic; Naziv = $naziv; JeGranica = $jeGr; Km = $km }
}

$stanica = @($podaci | Where-Object { $_.JeGranica -eq '0' })
$granicnih = @($podaci | Where-Object { $_.JeGranica -eq '1' })
if ($podaci.Count -ne 115) { $greske.Add("Redova je $($podaci.Count), očekivano 115.") }
if ($stanica.Count -ne 104) { $greske.Add("Stanica je $($stanica.Count), očekivano 104.") }
if ($granicnih.Count -ne 11) { $greske.Add("Graničnih tačaka je $($granicnih.Count), očekivano 11.") }
$dupli = $podaci | Group-Object UIC | Where-Object { $_.Count -gt 1 }
foreach ($d in $dupli) { $greske.Add("UIC $($d.Name) se ponavlja.") }

# Simetrija i nula na sopstvenoj granici.
$poGranici = @{}
foreach ($g in $granicnih) { $poGranici[$g.UIC] = $g }
$nesimetricno = 0
foreach ($a in $granicnih) {
    if ($a.Km[$a.UIC] -ne 0) { $greske.Add("$($a.Naziv): rastojanje do sopstvene granice nije 0.") }
    foreach ($b in $granicnih) {
        if ([string]$a.UIC -ge [string]$b.UIC) { continue }
        if ($a.Km[$b.UIC] -ne $b.Km[$a.UIC]) {
            $nesimetricno++
            $greske.Add("Nesimetrično: $($a.UIC)→$($b.UIC) = $($a.Km[$b.UIC]), $($b.UIC)→$($a.UIC) = $($b.Km[$a.UIC]).")
        }
    }
}
if ($greske.Count -gt 0) { $greske | ForEach-Object { Write-Host $_ -ForegroundColor Red }; throw "CSV ima $($greske.Count) grešaka; skripta nije menjana." }

function Q([string]$s) { "N'" + $s.Replace("'", "''") + "'" }
$sb = New-Object Text.StringBuilder
[void]$sb.AppendLine('/* <DIUM> */')
[void]$sb.AppendLine("-- Iz $([IO.Path]::GetFileName($Csv)): $($stanica.Count) stanica, $($granicnih.Count) graničnih tačaka, $($podaci.Count * $sifre.Count) rastojanja.")
[void]$sb.AppendLine('INSERT #granica (Sifra, Naziv, Drzava, SusednaStanica) VALUES')
[void]$sb.AppendLine((($granice | ForEach-Object { "    ('$($_[0])', $(Q $_[1]), $(Q $_[2]), $(Q $_[3]))" }) -join (",`r`n")) + ';')

# Najviše 1000 redova u jednom VALUES (SQL Server 2008); ovde po jedna stanica u redu, po 200 redova u jednom INSERT.
$vrednosti = @()
foreach ($r in $podaci) {
    foreach ($s in $sifre) {
        $v = if ($r.Km[$s] -eq $null) { 'NULL' } else { [string]$r.Km[$s] }
        $vrednosti += "    ($(Q $r.UIC), $(Q $r.Naziv), $($r.JeGranica), '$s', $v)"
    }
}
for ($i = 0; $i -lt $vrednosti.Count; $i += 200) {
    $deo = $vrednosti[$i..([Math]::Min($i + 199, $vrednosti.Count - 1))]
    [void]$sb.AppendLine('INSERT #dium (UIC, Naziv, JeGranica, GranicaSifra, Km) VALUES')
    [void]$sb.AppendLine(($deo -join ",`r`n") + ';')
}
[void]$sb.Append('/* </DIUM> */')

$tekst = [IO.File]::ReadAllText((Resolve-Path $Sql), $utf8)
$obrazac = '(?s)/\* <DIUM> \*/.*?/\* </DIUM> \*/'
if (-not [Text.RegularExpressions.Regex]::IsMatch($tekst, $obrazac)) { throw "U $Sql nema oznaka /* <DIUM> */ i /* </DIUM> */." }
$novo = [Text.RegularExpressions.Regex]::Replace($tekst, $obrazac, { param($m) $sb.ToString() })
$novo = $novo -replace "(?<!`r)`n", "`r`n"
[IO.File]::WriteAllText((Resolve-Path $Sql), $novo, $utf8)
"Upisano: $($podaci.Count) redova CSV-a, $($vrednosti.Count) rastojanja, simetrija granica u redu ($($granicnih.Count * ($granicnih.Count - 1) / 2) parova)."
