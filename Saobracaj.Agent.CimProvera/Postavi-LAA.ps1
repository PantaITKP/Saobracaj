param([Parameter(Mandatory=$true)][string]$Exe)
# v3.3.6 (A2): oznaka IMAGE_FILE_LARGE_ADDRESS_AWARE (0x20) u PE zaglavlju x86 exe-a agenta.
# Na 64-bitnom Windows-u 32-bitni proces tada dobija 4 GB adresnog prostora umesto 2 GB (UID 1973 / 2250 - nestanak memorije pri OCR-u).
# Menja samo jedan bajt zaglavlja (Characteristics u COFF zaglavlju); idempotentno.
$ErrorActionPreference = 'Stop'
$b = [IO.File]::ReadAllBytes($Exe)
if ($b[0] -ne 0x4D -or $b[1] -ne 0x5A) { throw "Nije PE fajl: $Exe" }
$pe = [BitConverter]::ToInt32($b, 0x3C)
if ($b[$pe] -ne 0x50 -or $b[$pe+1] -ne 0x45) { throw "Nema PE potpisa: $Exe" }
$mach = [BitConverter]::ToUInt16($b, $pe + 4)
$off = $pe + 4 + 18
$ch = [BitConverter]::ToUInt16($b, $off)
if ($mach -ne 0x014C) { Write-Output "LAA: nije x86 (0x{0:X4}) - bez izmene" -f $mach; return }
if ($ch -band 0x20) { Write-Output "LAA: vec postavljeno ($Exe)"; return }
$ch = $ch -bor 0x20
$nb = [BitConverter]::GetBytes([uint16]$ch)
$b[$off] = $nb[0]; $b[$off+1] = $nb[1]
[IO.File]::WriteAllBytes($Exe, $b)
Write-Output "LAA: postavljeno ($Exe)"
