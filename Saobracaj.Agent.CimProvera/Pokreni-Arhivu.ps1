param(
  [Parameter(Mandatory=$true)][string]$Bin,
  [string]$Izlaz = '',
  [string]$Naziv = 'v0',
  [int]$Deo = 300,
  [int]$Radnika = 4,
  [int]$ApiLimit = 100,
  [string]$Arhiva = 'S:\Agenti\CimProvera\arhiva\INBOX',
  [string]$Osnova = '',
  [int]$MaxUid = 0,
  [int]$MinUid = 0,
  [switch]$ObrisiBin
)
# Arhiva na suvo (offline, bez upisa u bazu) po delovima od najnovijeg UID-a ka starijem.
# Svaki deo: kopija eml u lokalni folder, pa --proveri-folder --offline. Deo koji je zavrsen (gotovo.txt) se preskace.
# v3.8.2 (G4): izlaz je lokalno, C:\CimProvera_rad\arhiva\<Naziv> (CIMPROVERA_RAD). Mailovi jednog dela se privremeno kopiraju (agent cita UID_<n>.eml
#   iz foldera, a veza sa serverom ume da pukne) i brisu cim je deo gotov; -Osnova vise ne treba. Kopiju programa brise -ObrisiBin.
$ErrorActionPreference = 'Continue'
if (-not $Izlaz) { $Izlaz = Join-Path $(if ($env:CIMPROVERA_RAD) { $env:CIMPROVERA_RAD } else { 'C:\CimProvera_rad' }) ('arhiva\' + $Naziv) }
New-Item -ItemType Directory -Force $Izlaz | Out-Null
$exe = Join-Path $Bin 'Saobracaj.Agent.CimProvera.exe'
$sve = Get-ChildItem $Arhiva -Filter *.eml | Where-Object { $_.BaseName -match '^\d+$' -and ($MaxUid -le 0 -or [int]$_.BaseName -le $MaxUid) -and [int]$_.BaseName -ge $MinUid } | Sort-Object { [int]$_.BaseName } -Descending
$log = Join-Path $Izlaz 'tok.log'
"start $(Get-Date -f s) bin=$Bin mailova=$($sve.Count)" | Add-Content $log
for ($i = 0; $i -lt $sve.Count; $i += $Deo) {
  $grupa = $sve[$i..([math]::Min($i + $Deo, $sve.Count) - 1)]
  $od = [int]$grupa[-1].BaseName; $do = [int]$grupa[0].BaseName
  $ime = 'deo_{0:D5}_{1:D5}' -f $od, $do
  $dir = Join-Path $Izlaz $ime
  if (Test-Path (Join-Path $dir 'gotovo.txt')) { continue }
  $ulaz = Join-Path $dir 'ulaz'
  New-Item -ItemType Directory -Force $ulaz | Out-Null
  foreach ($f in $grupa) { $c = Join-Path $ulaz ('UID_' + $f.BaseName + '.eml'); if (-not (Test-Path $c)) { $lok = if ($Osnova) { Join-Path (Join-Path (Join-Path $Osnova $ime) 'ulaz') ('UID_' + $f.BaseName + '.eml') } else { '' }; if ($lok -and (Test-Path $lok)) { Copy-Item $lok $c } else { Copy-Item $f.FullName $c } } }
  "deo $ime start $(Get-Date -f s)" | Add-Content $log
  $sw = [Diagnostics.Stopwatch]::StartNew()
  & $exe --proveri-folder $ulaz --izlaz (Join-Path $dir 'izlaz') --offline --api --api-limit $ApiLimit --radnika $Radnika *> (Join-Path $dir 'konzola.txt')
  "deo $ime kraj $(Get-Date -f s) kod=$LASTEXITCODE trajanje=$([int]$sw.Elapsed.TotalMinutes) min" | Add-Content $log
  "kod=$LASTEXITCODE $(Get-Date -f s)" | Set-Content (Join-Path $dir 'gotovo.txt')
  Remove-Item $ulaz -Recurse -Force -ErrorAction SilentlyContinue
}
"kraj $(Get-Date -f s)" | Add-Content $log
# samo kopija programa pod C:\CimProvera_rad (nikad bin iz repoa)
if ($ObrisiBin -and (Resolve-Path $Bin).Path -like 'C:\CimProvera_rad\*') { Remove-Item $Bin -Recurse -Force }

