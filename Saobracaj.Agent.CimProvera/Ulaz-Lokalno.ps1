# v3.8.3 (B9, N88): lokalna kopija ulaza zlatnog skupa - prvih 10 minuta svakog kruga odlazilo je na kopiranje mailova sa S:\ preko VPN-a.
# Original ostaje samo na serveru; kopija je u <CIMPROVERA_RAD>\ulaz_kes\<skup>. Fajl se ponovo kopira kada se na serveru promeni velicina ili datum,
# a pre svakog kruga SHA-256 svakog lokalnog fajla mora da bude jednak hesu zapisanom pri kopiranju (inace se ponovo kopira). Vraca putanju kopije.
param([Parameter(Mandatory = $true)][string]$Ulaz, [Parameter(Mandatory = $true)][string]$Kes)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Kes | Out-Null
$zapisF = Join-Path (Split-Path $Kes -Parent) ((Split-Path $Kes -Leaf) + '.hes.csv')
$zapis = @{}
if (Test-Path $zapisF) { foreach ($r in (Import-Csv $zapisF)) { $zapis[$r.Ime] = $r } }
$server = @(Get-ChildItem $Ulaz -Filter *.eml -File)
if ($server.Count -eq 0) { throw "nema .eml u $Ulaz" }
$sha = [Security.Cryptography.SHA256]::Create()
function Get-Hes([string]$f) { $s = [IO.File]::OpenRead($f); try { [BitConverter]::ToString($sha.ComputeHash($s)) -replace '-', '' } finally { $s.Dispose() } }
$novi = @(); $kopirano = 0
foreach ($f in $server) {
    $cilj = Join-Path $Kes $f.Name; $z = $zapis[$f.Name]; $dat = $f.LastWriteTimeUtc.ToString('yyyyMMddHHmmss')
    $ok = $z -and $z.Velicina -eq "$($f.Length)" -and $z.Datum -eq $dat -and (Test-Path $cilj) -and (Get-Hes $cilj) -eq $z.Hes
    if (-not $ok) {
        Copy-Item $f.FullName $cilj -Force; $kopirano++
        if ((Get-Item $cilj).Length -ne $f.Length) { throw "kopija nije potpuna: $($f.Name)" }
        $hes = Get-Hes $cilj
    } else { $hes = $z.Hes }
    $novi += [pscustomobject]@{ Ime = $f.Name; Velicina = $f.Length; Datum = $dat; Hes = $hes }
}
# mail kojeg vise nema na serveru ne sme da ostane u kopiji (kopija je nas izlaz, original je na serveru)
$imena = @{}; $server | ForEach-Object { $imena[$_.Name] = 1 }
Get-ChildItem $Kes -Filter *.eml -File | Where-Object { -not $imena.ContainsKey($_.Name) } | Remove-Item -Force
$novi | Export-Csv $zapisF -NoTypeInformation -Encoding UTF8
Write-Host "=== Ulaz: $($server.Count) mailova, iz lokalne kopije $($server.Count - $kopirano), kopirano $kopirano" -ForegroundColor Cyan
$Kes
