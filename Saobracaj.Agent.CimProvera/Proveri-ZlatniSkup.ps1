# Zlatni skup (regresija) agenta CimProvera - v3.3.0 (PROMPT_v3.3.0 tacka L1).
# Mailovi iz arhive sa ocekivanim rezultatom (posao, grupe, stanice, kola, mase, CIT 7, spajanje) se obradjuju u rezimu Provera (bez slanja,
# Izvor = 'Provera', redovi se brisu posle provere), pa se poslovi porede sa ocekivano.json. Izlaz: tabela "ocekivano / dobijeno" i
# <repo>\Saobracaj.Agent.CimProvera\TestResults\zlatni_skup_poslednji.json (Azuriraj-Agenta.ps1 odbija postavljanje ako nije prosao).
#
#   powershell -ExecutionPolicy Bypass -File Proveri-ZlatniSkup.ps1 -Build "<repo>\Saobracaj.Agent.CimProvera\bin\x86\Debug\net462"
#   [-Skup "S:\Agenti\CimProvera\Testiranje\_ZlatniSkup"] [-BezApi]
# v3.8.2 (G4): ulaz i ocekivanja su samo na serveru (koren: CIMPROVERA_TESTIRANJE, podrazumevano S:\Agenti\CimProvera\Testiranje); izlaz je lokalno
#   (CIMPROVERA_RAD, podrazumevano C:\CimProvera_rad\zlatni). Posle uspesnog kruga ostaju 2 poslednja izlaza, a zbir ide u S:\...\Merenje\zlatni.
#
# Skup: <Skup>\ulaz\*.eml (UID_<n>.eml) i <Skup>\ocekivano.json:
#   [ { "naziv": "...", "trazi": { "OtpravnaID": 480, "UputnaID": 328 }, "ocekivano": { "BrojKola1": 28, "Tara1": 593.4 }, "nema": false }, ... ]
#   "trazi" - polja po kojima se nalazi posao (sva moraju biti jednaka); "ocekivano" - polja koja se porede (broj: +-0.01);
#   "nema": true - takav posao NE sme da postoji (npr. posao iz CMR-a, phishing). "broj_poslova" na vrhu: { "broj_poslova": N, "poslovi": [...] }.
#   v3.3.1: "dokument": "11302026Scan103031*" - dokument(i) tog imena (tmpDokument.ImeFajla, -like) moraju biti vezani za posao iz "trazi" (C: overeni sken / kopija).
#   v3.3.1: <Skup>\rucno.json - simulirane rucne izmene pre zadatog maila (A): [ { "Pre": "UID_1628", "Trazi": {...}, "Kolone": {...} } ] -> --rucno.
# Skripta je namerno bez slova sa kvacicama (PowerShell 5.1 cita .ps1 bez BOM-a kao ANSI).
# v3.3.4: -Izvor Alat - provera sa redovima Izvor = 'Alat' (moze istovremeno sa ponovnom obradom arhive, koja koristi 'Provera')
param([Parameter(Mandatory = $true)][string]$Build, [string]$Skup = '', [switch]$BezApi, [string]$Izvor = 'Provera', [string]$CekajServer = '\\192.168.1.6\Cloude\Agenti\CimProvera\logs', [string]$SamoOceni = '')

$ErrorActionPreference = 'Stop'
if (-not $Skup) { $Skup = Join-Path $(if ($env:CIMPROVERA_TESTIRANJE) { $env:CIMPROVERA_TESTIRANJE } else { 'S:\Agenti\CimProvera\Testiranje' }) '_ZlatniSkup' }
# drugi skup (npr. _ZlatniSkup382) ima svoj folder izlaza i svoj dokaz (zlatni_skup_<ime>.json) - moze istovremeno sa glavnim (drugi -Izvor)
$sufiks = if ((Split-Path $Skup -Leaf) -eq '_ZlatniSkup') { '' } else { '_' + ((Split-Path $Skup -Leaf) -replace '^_ZlatniSkup', '') }
$rad = Join-Path $(if ($env:CIMPROVERA_RAD) { $env:CIMPROVERA_RAD } else { 'C:\CimProvera_rad' }) ('zlatni' + $sufiks)
New-Item -ItemType Directory -Force $rad | Out-Null
$exe = Join-Path $Build 'Saobracaj.Agent.CimProvera.exe'
if (-not (Test-Path $exe)) { Write-Host "GRESKA  nema $exe" -ForegroundColor Red; exit 2 }
$ulaz = Join-Path $Skup 'ulaz'
$ocekivanoF = Join-Path $Skup 'ocekivano.json'
if (-not (Test-Path $ulaz) -or -not (Test-Path $ocekivanoF)) { Write-Host "GRESKA  nema $ulaz ili $ocekivanoF" -ForegroundColor Red; exit 2 }
# v3.4.0 (F0.3): -SamoOceni <izlaz_...> - ponovna ocena postojeceg izlaza (bez obrade); dokaz za postavljanje se tada ne upisuje
if ($SamoOceni) { $izlaz = $SamoOceni } else {
$izlaz = Join-Path $rad ('izlaz_' + (Get-Date).ToString('yyyyMMdd_HHmm'))
# v3.8.3 (B9): obrada iz lokalne kopije ulaza, proverene po hesu; ako kopija ne uspe, cita se direktno sa servera
$ulazObrade = $ulaz
try { $ulazObrade = & (Join-Path $PSScriptRoot 'Ulaz-Lokalno.ps1') -Ulaz $ulaz -Kes (Join-Path (Split-Path $rad -Parent) ('ulaz_kes\' + (Split-Path $Skup -Leaf))) }
catch { Write-Host "UPOZORENJE  lokalna kopija ulaza nije uspela ($($_.Exception.Message)) - cita se sa servera" -ForegroundColor Yellow }
$arg = @('--proveri-folder', $ulazObrade, '--izlaz', $izlaz)
if (-not $BezApi) { $arg += '--api' }
if ($Izvor -eq 'Alat') { $arg += @('--izvor', 'Alat') }
# v3.4.0 (F0.6): pre svakog maila ceka kraj prolaza servera (log servera); -CekajServer '' iskljucuje
if ($CekajServer) { $arg += @('--cekaj-server', $CekajServer) }
$rucnoF = Join-Path $Skup 'rucno.json'
if (Test-Path $rucnoF) { $arg += @('--rucno', $rucnoF) }
Write-Host "=== Obrada zlatnog skupa (Provera, bez slanja): $ulaz" -ForegroundColor Cyan
& $exe @arg | Out-File (Join-Path $rad 'poslednja_obrada.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { Write-Host "GRESKA  obrada nije uspela (izlazni kod $LASTEXITCODE)" -ForegroundColor Red }
}

$posloviF = Join-Path $izlaz 'poslovi_provera.json'
if (-not (Test-Path $posloviF)) { Write-Host "GRESKA  nema $posloviF" -ForegroundColor Red; exit 2 }
$poslovi = @((Get-Content $posloviF -Raw -Encoding UTF8 | ConvertFrom-Json))
$dokumenti = @(); $dogadjaji = @()
if ($poslovi.Count -eq 1 -and $poslovi[0].poslovi) { $dokumenti = @($poslovi[0].dokumenti); $dogadjaji = @($poslovi[0].dogadjaji); $poslovi = @($poslovi[0].poslovi) }
$cfg = Get-Content $ocekivanoF -Raw -Encoding UTF8 | ConvertFrom-Json
$stanja = @(); $sf0 = Join-Path $izlaz 'stanje_po_mailu.jsonl'
if (Test-Path $sf0) { $stanja = @(Get-Content $sf0 -Encoding UTF8 | Where-Object { $_ } | ForEach-Object { $_ | ConvertFrom-Json }) }
# v3.3.3 (I): rezultati provere po mailu (nalazi, pecat) iz <izlaz>\_Analiza\<verzija>\rezultati.jsonl
$rezultati = @(Get-ChildItem (Join-Path $izlaz '_Analiza') -Recurse -Filter rezultati.jsonl -ErrorAction SilentlyContinue | ForEach-Object { Get-Content $_.FullName -Encoding UTF8 } | Where-Object { $_.Trim().Length -gt 0 } | ForEach-Object { $_ | ConvertFrom-Json })

function Vrednost($o, $k) { if ($null -eq $o) { return $null }; $p = $o.PSObject.Properties[$k]; if ($p) { $p.Value } else { $null } }
function Jednako($a, $b) {
    if ($null -eq $a -and $null -eq $b) { return $true }
    if ($null -eq $a -or $null -eq $b) { return $false }
    $da = 0.0; $db = 0.0
    if ([double]::TryParse([string]$a, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$da) -and
        [double]::TryParse([string]$b, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$db)) { return [Math]::Abs($da - $db) -le 0.01 }
    return ([string]$a).Trim() -eq ([string]$b).Trim()
}

function Oceni($cfg) {
$stavke = if ($cfg.poslovi) { @($cfg.poslovi) } else { @($cfg) }
$rez = @(); $palo = 0
foreach ($s in $stavke) {
    # v3.4.0 (F0.3, S1): "tip_dokumenta": { "dokument": "CIT23*", "TipDokumenta": "SPISAK_KOLA" } - svi dokumenti tog imena imaju taj tip
    if ($s.tip_dokumenta) {
        $docs = @($dokumenti | Where-Object { $_.ImeFajla -like $s.tip_dokumenta.dokument })
        $dobro = @($docs | Where-Object { Jednako $_.TipDokumenta $s.tip_dokumenta.TipDokumenta })
        $st = if ($docs.Count -gt 0 -and $dobro.Count -eq $docs.Count) { 'OK' } else { 'PALO' }
        if ($st -eq 'PALO') { $palo++ }
        $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = "tip $($s.tip_dokumenta.dokument)"; Ocekivano = $s.tip_dokumenta.TipDokumenta; Dobijeno = (($docs | ForEach-Object { $_.TipDokumenta }) -join ', '); Ishod = $st; Status = $s.status }
        continue
    }
    # v3.3.11: "dogadjaj": { "Tip": "ETD", "MestoTekst": "Vrsac", "Vreme": null } - dogadjaj sa tim poljima (null = polje prazno) mora da postoji,
    #   "nema": true - ne sme da postoji; "uz_dokument": "048eee02*" - samo dogadjaji dokumenta tog imena (tmpDokument.ImeFajla, -like)
    if ($s.dogadjaj) {
        $ids = if ($s.uz_dokument) { @($dokumenti | Where-Object { $_.ImeFajla -like $s.uz_dokument } | ForEach-Object { $_.ID }) } else { $null }
        $d = @($dogadjaji | Where-Object { $g = $_; $ok = $true; foreach ($t in $s.dogadjaj.PSObject.Properties) { if (-not (Jednako (Vrednost $g $t.Name) $t.Value)) { $ok = $false } }
                                           if ($null -ne $ids -and -not ($ids -contains (Vrednost $g 'DokumentID'))) { $ok = $false }; $ok })
        $st = if (($d.Count -gt 0) -ne [bool]$s.nema -and ($null -eq $ids -or $ids.Count -gt 0)) { 'OK' } else { 'PALO' }
        if ($st -eq 'PALO') { $palo++ }
        $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = "dogadjaj $(($s.dogadjaj.PSObject.Properties | ForEach-Object { $_.Name + '=' + $_.Value }) -join ', ')"; Ocekivano = $(if ($s.nema) { 'nema' } else { 'postoji' }); Dobijeno = "$($d.Count)"; Ishod = $st; Status = $s.status }
        continue
    }
    # v3.8.4 (A4): "posle": "UID_5318", "trazi": { "KljucPosiljke": "..." }, "grupa": 1, "stanje": { "teretnica": 1, "kola": 24, "tara": 773.4 } -
    #   aktivne teretnice te grupe odmah posle tog maila (stanje_po_mailu.jsonl), ne samo na kraju niza
    if ($s.posle) {
        $zadnje = $null; $stigao = $false
        foreach ($m in $stanja) {
            foreach ($g in @($m.grupe)) { if ($g.kljuc -eq $s.trazi.KljucPosiljke -and [int]$g.grupa -eq [int]$s.grupa) { $zadnje = $g } }
            if ($m.mail -like "*$($s.posle)*") { $stigao = $true; break }
        }
        foreach ($o in $s.stanje.PSObject.Properties) {
            $d = if ($stigao -and $zadnje) { Vrednost $zadnje $o.Name } else { $null }
            $st = if (Jednako $d $o.Value) { 'OK' } else { 'PALO' }
            if ($st -eq 'PALO') { $palo++ }
            $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = "posle $($s.posle), grupa $($s.grupa): $($o.Name)"; Ocekivano = $o.Value; Dobijeno = $(if ($stigao) { $d } else { 'mail nije obradjen' }); Ishod = $st; Status = $s.status }
        }
        continue
    }
    $nadjeni = @($poslovi | Where-Object { $p = $_; $ok = $true; foreach ($t in $s.trazi.PSObject.Properties) { if (-not (Jednako (Vrednost $p $t.Name) $t.Value)) { $ok = $false } }; $ok })
    if ($s.nema -and -not $s.message_id) {
        $st = if ($nadjeni.Count -eq 0) { 'OK' } else { 'PALO' }
        if ($st -eq 'PALO') { $palo++ }
        $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = '(posao ne sme da postoji)'; Ocekivano = 'nema'; Dobijeno = "$($nadjeni.Count) posla"; Ishod = $st; Status = $s.status }
        continue
    }
    if ($s.dokument) {
        $docs = @($dokumenti | Where-Object { $_.ImeFajla -like $s.dokument })
        $jid = if ($nadjeni.Count -eq 1) { $nadjeni[0].ID } else { $null }
        $vezani = @($docs | Where-Object { $null -ne $jid -and $_.JobID -eq $jid })
        $st = if ($docs.Count -gt 0 -and $vezani.Count -eq $docs.Count) { 'OK' } else { 'PALO' }
        if ($st -eq 'PALO') { $palo++ }
        $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = "dokument $($s.dokument)"; Ocekivano = "posao $jid"; Dobijeno = (($docs | ForEach-Object { if ($null -eq $_.JobID) { 'bez posla' } else { "posao $($_.JobID)" } }) -join ', '); Ishod = $st; Status = $s.status }
        continue
    }
    # v3.3.3 (I): provera rezultata maila (Message-ID) - nalaz pravila sa tezinom (npr. KP7-NIJE-PLATILAC = error, ne samo interno) i pecat lista
    if ($s.message_id) {
        $r = @($rezultati | Where-Object { $_.poruka.message_id -eq $s.message_id })
        $listovi = @($r | ForEach-Object { @($_.provera.listovi) } | Where-Object { $null -ne $_ -and (-not $s.fajl -or $_.fajl -like "*$($s.fajl)*") })
        if ($s.nalaz) {
            $n = @($listovi | ForEach-Object { @($_.nalazi) } | Where-Object { $_.pravilo -eq $s.nalaz -and (-not $s.tezina -or $_.tezina -eq $s.tezina) -and ($null -eq $s.samo_interno -or [bool]$_.samo_interno -eq [bool]$s.samo_interno) })
            # "nema": true - takav nalaz ne sme da postoji (npr. NIJE-KP za list koji prolazi kroz Srbiju)
            $st = if (($n.Count -gt 0) -ne [bool]$s.nema -and $r.Count -gt 0) { 'OK' } else { 'PALO' }
            if ($st -eq 'PALO') { $palo++ }
            $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = "nalaz $($s.nalaz)"; Ocekivano = $(if ($s.nema) { 'nema' } else { "$($s.tezina)$(if ($null -ne $s.samo_interno) { ', interno=' + $s.samo_interno })" }); Dobijeno = "$($n.Count) nalaza (mail $($r.Count), listova $($listovi.Count))"; Ishod = $st; Status = $s.status }
        }
        # v3.4.0 (F0.3, S2): "rubrika": "r4", "sadrzi": "United Minerals" - tekst rubrike bar jednog lista sadrzi vrednost (velika slova, bez razmaka i . , - /); "nema": true - nijedan
        if ($s.rubrika) {
            function Norm($t) { ([string]$t).ToUpperInvariant() -replace '[\s\.,\-/]', '' }
            $tekstovi = @($listovi | ForEach-Object { $l = $_; $t = [string](Vrednost (Vrednost (Vrednost $l 'rubrike') $s.rubrika) 'tekst'); if ($s.rubrika -eq 'r62') { $t += ' ' + [string](Vrednost $l 'r62') }; $t })
            $ima = @($tekstovi | Where-Object { (Norm $_).Contains((Norm $s.sadrzi)) }).Count -gt 0
            # v3.8.2 (A3, 3876): r62 u kucicama (cifre razdvojene razmacima i crticama, 'o' izmedju) - porede se samo cifre, sa kontrolnom cifrom stanice
            if (-not $ima -and $s.rubrika -eq 'r62' -and ($s.sadrzi -replace '\D', '').Length -ge 12) { $ima = @($tekstovi | Where-Object { ($_ -replace '\D', '').Contains(($s.sadrzi -replace '\D', '')) }).Count -gt 0 }
            $st = if ($r.Count -gt 0 -and $ima -ne [bool]$s.nema) { 'OK' } else { 'PALO' }
            if ($st -eq 'PALO') { $palo++ }
            $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = "rubrika $($s.rubrika)"; Ocekivano = $(if ($s.nema) { "nema $($s.sadrzi)" } else { $s.sadrzi }); Dobijeno = (($tekstovi | ForEach-Object { ([string]$_).Trim() }) -join ' | '); Ishod = $st; Status = $s.status }
        }
        # v3.5.0 (D3.1, S1): "klasa": "FAKTURA", "fajl": "Invoice*.pdf", "strana": 2 (neobavezno) - klasifikator (klasifikacija.klase) daje tu klasu
        #   svim stranama tog fajla (ili toj strani); "nema": true - nijedna strana nema tu klasu
        if ($s.klasa) {
            $kl = @($r | ForEach-Object { @(Vrednost (Vrednost $_ 'klasifikacija') 'klase') } | Where-Object { $null -ne $_ -and (-not $s.fajl -or ([string]$_.fajl) -like $s.fajl) -and (-not $s.strana -or [int]$_.strana -eq [int]$s.strana) })
            $dobre = @($kl | Where-Object { $_.klasa -eq $s.klasa })
            $ok = if ($s.nema) { $kl.Count -gt 0 -and $dobre.Count -eq 0 } else { $kl.Count -gt 0 -and $dobre.Count -eq $kl.Count }
            $st = if ($r.Count -gt 0 -and $ok) { 'OK' } else { 'PALO' }
            if ($st -eq 'PALO') { $palo++ }
            $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = "klasa $($s.fajl)$(if ($s.strana) { ' str.' + $s.strana })"; Ocekivano = $(if ($s.nema) { "nije $($s.klasa)" } else { $s.klasa }); Dobijeno = (($kl | ForEach-Object { "$($_.strana):$($_.klasa)" }) -join ', '); Ishod = $st; Status = $s.status }
        }
        # v3.5.0 (R-L561): "listova": 1, "fajl": "NL CIM*" - tacan broj tovarnih listova procitanih iz fajla (primerci nisu novi list)
        if ($null -ne $s.listova) {
            $st = if ($r.Count -gt 0 -and $listovi.Count -eq [int]$s.listova) { 'OK' } else { 'PALO' }
            if ($st -eq 'PALO') { $palo++ }
            $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = "listova $($s.fajl)"; Ocekivano = "$($s.listova)"; Dobijeno = "$($listovi.Count)"; Ishod = $st; Status = $s.status }
        }
        if ($s.pecat) {
            $p =@($listovi | Where-Object { ([string]$_.pecat).StartsWith($s.pecat) })
            $st = if ($p.Count -gt 0) { 'OK' } else { 'PALO' }
            if ($st -eq 'PALO') { $palo++ }
            $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = 'pecat'; Ocekivano = $s.pecat; Dobijeno = (($listovi | ForEach-Object { $_.pecat }) -join ' | '); Ishod = $st; Status = $s.status }
        }
        continue
    }
    if ($nadjeni.Count -ne 1) {
        $palo++
        $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = '(posao)'; Ocekivano = '1 posao'; Dobijeno = "$($nadjeni.Count) posla"; Ishod = 'PALO'; Status = $s.status }
        continue
    }
    foreach ($o in $s.ocekivano.PSObject.Properties) {
        $d = Vrednost $nadjeni[0] $o.Name
        $st = if (Jednako $d $o.Value) { 'OK' } else { 'PALO' }
        if ($st -eq 'PALO') { $palo++ }
        $rez += [pscustomobject]@{ Stavka = $s.naziv; Polje = $o.Name; Ocekivano = $o.Value; Dobijeno = $d; Ishod = $st; Status = $s.status }
    }
}
if ($cfg.broj_poslova) {
    $st = if ($poslovi.Count -eq [int]$cfg.broj_poslova) { 'OK' } else { 'PALO' }
    if ($st -eq 'PALO') { $palo++ }
    $rez += [pscustomobject]@{ Stavka = '(ukupno)'; Polje = 'broj poslova'; Ocekivano = $cfg.broj_poslova; Dobijeno = $poslovi.Count; Ishod = $st; Status = $null }
}
return [pscustomobject]@{ Rez = $rez; Palo = $palo }
}

$o = Oceni $cfg
$rez = @($o.Rez); $palo = $o.Palo
# v3.4.0 (F0.3): segmenti S1-S9 (<Skup>\segmenti\S*\ocekivano.json) nad istim izlazom - ulaze u merenje, ne odlucuju o postavljanju
$segmenti = @()
# v3.8.1 (C2.5): stavke "necitljivo i za coveka" (pregled originala) - segmenti\necitljivo.json {"S2": ["naziv stavke", ...]}; ocekivanja se ne menjaju
$necSve = $null; $nf = Join-Path $Skup 'segmenti\necitljivo.json'
if (Test-Path $nf) { $necSve = Get-Content $nf -Raw -Encoding UTF8 | ConvertFrom-Json }
foreach ($sf in @(Get-ChildItem (Join-Path $Skup 'segmenti') -Directory -ErrorAction SilentlyContinue | Sort-Object Name)) {
    $f = Join-Path $sf.FullName 'ocekivano.json'
    if (-not (Test-Path $f)) { continue }
    $os = Oceni (Get-Content $f -Raw -Encoding UTF8 | ConvertFrom-Json)
    $sr = @($os.Rez)
    $stv = @((Get-Content $f -Raw -Encoding UTF8 | ConvertFrom-Json).poslovi)
    $nec = @(); if ($necSve -and $necSve.($sf.Name)) { $nec = @($necSve.($sf.Name)) }
    $cit = @($sr | Where-Object { $nec -notcontains $_.Stavka })
    $pcit = $null; if ($necSve -and $cit.Count) { $pcit = [Math]::Round(100.0 * ($cit.Count - @($cit | Where-Object { $_.Ishod -eq 'PALO' }).Count) / $cit.Count, 1) }
    $segmenti += [pscustomobject]@{ segment = $sf.Name; stavki = $stv.Count; potvrdjeno = @($stv | Where-Object { $_.status -like 'potvr*' }).Count; provera = $sr.Count; palo = $os.Palo;
                                    palo_potvrdjeno = @($sr | Where-Object { $_.Ishod -eq 'PALO' -and $_.Status -like 'potvr*' }).Count; prolaz_procenat = $(if ($sr.Count) { [Math]::Round(100.0 * ($sr.Count - $os.Palo) / $sr.Count, 1) } else { $null }); necitljivo = ($sr.Count - $cit.Count); prolaz_bez_necitljivih = $pcit }
    $sr | Export-Csv (Join-Path $izlaz ('zlatni_skup_' + $sf.Name + '.csv')) -NoTypeInformation -Delimiter ';' -Encoding UTF8
}
if ($segmenti.Count) { $segmenti | Format-Table -AutoSize | Out-String -Width 200 | Write-Host }
$rez | Format-Table -AutoSize | Out-String -Width 250 | Write-Host
$prosao = $palo -eq 0
$nal = @($rez | Where-Object { $_.Polje -like 'nalaz *' }); $ocek = @($nal | Where-Object { $_.Ocekivano -ne 'nema' })
$zapis = [pscustomobject]@{ vreme = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'); build = (Get-Item $exe).VersionInfo.ProductVersion; exe_vreme = (Get-Item $exe).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'); stavki = $rez.Count; palo = $palo; prosao = $prosao; izlaz = $izlaz;
    laznih_gresaka = @($nal | Where-Object { $_.Ocekivano -eq 'nema' -and $_.Ishod -eq 'PALO' }).Count; ocekivanih_nalaza = $ocek.Count; ocekivanih_ok = @($ocek | Where-Object { $_.Ishod -eq 'OK' }).Count; segmenti = $segmenti }
$tr = Join-Path $PSScriptRoot 'TestResults'
New-Item -ItemType Directory -Force $tr | Out-Null
# -SamoOceni ne menja dokaz za postavljanje (zlatni_skup_poslednji.json) - pise zlatni_skup_ocena.json
$zapis | ConvertTo-Json -Depth 4 | Out-File (Join-Path $tr $(if ($SamoOceni) { "zlatni_skup_ocena$sufiks.json" } else { "zlatni_skup_poslednji$sufiks.json" })) -Encoding UTF8
$rez | Export-Csv (Join-Path $izlaz 'zlatni_skup_tabela.csv') -NoTypeInformation -Delimiter ';' -Encoding UTF8
# v3.8.2 (G4.4): zbir na server (bez greske ako server ne odgovara), pa brisanje starijih izlaza - samo folderi izlaz_* koje pravi ova skripta
if (-not $SamoOceni) {
    try {
        $mz = 'S:\Agenti\CimProvera\Merenje\zlatni'; New-Item -ItemType Directory -Force $mz | Out-Null
        $im = "zlatni_skup_$((Split-Path $izlaz -Leaf) -replace '^izlaz_', '')_$($(if ($prosao) { 'prosao' } else { 'palo' }))"
        Copy-Item (Join-Path $tr "zlatni_skup_poslednji$sufiks.json") (Join-Path $mz "$im.json") -Force
        Copy-Item (Join-Path $izlaz 'zlatni_skup_tabela.csv') (Join-Path $mz "$im.csv") -Force
        if ($prosao) { Get-ChildItem $rad -Directory -Filter 'izlaz_*' | Sort-Object Name -Descending | Select-Object -Skip 2 | Remove-Item -Recurse -Force }
    } catch { Write-Host "UPOZORENJE  zbir ili ciscenje: $($_.Exception.Message)" -ForegroundColor Yellow }
}
if ($prosao) { Write-Host "ZLATNI SKUP: PROSAO ($($rez.Count) provera)" -ForegroundColor Green; exit 0 }
Write-Host "ZLATNI SKUP: PALO $palo od $($rez.Count) provera" -ForegroundColor Red; exit 1
