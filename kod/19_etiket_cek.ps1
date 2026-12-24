# Pull inactive-ingredient text from the openFDA label API for the cohort's products.
# Resumable: keeps its place in ilerleme.txt, stops at the time budget, run it again to continue.
# No personal data is sent: generic User-Agent only.
param([int]$ButceSn = 420)

# Project root: this script lives in kod\, one level below it.
$kok = Split-Path $PSScriptRoot -Parent
$cikti = "$kok\veri\etiket_yardimci.csv"
$ilerle = "$kok\veri\etiket_ilerleme.txt"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

# NDCs we care about
$ndcSet = New-Object 'System.Collections.Generic.HashSet[string]'
Import-Csv "$kok\veri\ndc_urun.csv" -Delimiter ';' | ForEach-Object { $null = $ndcSet.Add($_.product_ndc) }

# query terms: the primary substance of each cohort ingredient
$terim = Import-Csv "$kok\veri\kohort_etken.csv" -Delimiter ';' |
         ForEach-Object { ($_.anahtar -split ' ')[0] } |
         Where-Object { $_.Length -gt 2 } | Sort-Object -Unique

$bas = 0
if (Test-Path $ilerle) { $bas = [int](Get-Content $ilerle -TotalCount 1) }
if (-not (Test-Path $cikti)) { 'product_ndc;yardimci_madde' | Set-Content $cikti -Encoding UTF8 }

$gorulen = New-Object 'System.Collections.Generic.HashSet[string]'
Get-Content $cikti | Select-Object -Skip 1 | ForEach-Object { $null = $gorulen.Add(($_ -split ';', 2)[0]) }

$sw = [Diagnostics.Stopwatch]::StartNew()
$istek = 0; $yeni = 0; $i = $bas
$tampon = New-Object 'System.Collections.Generic.List[string]'

while ($i -lt $terim.Count -and $sw.Elapsed.TotalSeconds -lt $ButceSn) {
    $t = $terim[$i]
    for ($sayfa = 0; $sayfa -lt 16; $sayfa++) {
        $skip = $sayfa * 100
        $q = 'openfda.substance_name:"' + $t + '"+AND+openfda.route:"ORAL"+AND+_exists_:spl_product_data_elements'
        $u = "https://api.fda.gov/drug/label.json?search=$q&limit=100&skip=$skip"
        try {
            $r = Invoke-RestMethod -Uri $u -Headers @{'User-Agent' = 'ResearchScript/1.0' } -TimeoutSec 45
            $istek++
        } catch {
            $msg = $_.Exception.Message
            if ($msg -match '404') { break }          # no more records
            if ($msg -match '429') { Start-Sleep -Seconds 20; $sayfa--; continue }
            Write-Host "HATA $t sayfa$sayfa : $msg"; break
        }
        if (-not $r.results -or $r.results.Count -eq 0) { break }
        foreach ($it in $r.results) {
            $txt = ($it.spl_product_data_elements -join ' ') -replace '[\r\n;]', ' '
            if ([string]::IsNullOrWhiteSpace($txt)) { continue }
            foreach ($n in $it.openfda.product_ndc) {
                if ($ndcSet.Contains($n) -and $gorulen.Add($n)) { $tampon.Add("$n;$txt"); $yeni++ }
            }
        }
        if ($r.results.Count -lt 100) { break }
        Start-Sleep -Milliseconds 200
    }
    $i++
    if ($tampon.Count -ge 200) { Add-Content $cikti $tampon -Encoding UTF8; $tampon.Clear() }
}
if ($tampon.Count -gt 0) { Add-Content $cikti $tampon -Encoding UTF8 }
"$i" | Set-Content $ilerle -Encoding UTF8

$kalan = $terim.Count - $i
"terim $i/$($terim.Count) islendi, kalan=$kalan | istek=$istek | yeni urun=$yeni | toplam urun=$($gorulen.Count) | sure=$([math]::Round($sw.Elapsed.TotalSeconds))sn"
if ($kalan -le 0) { 'TAMAMLANDI' }
