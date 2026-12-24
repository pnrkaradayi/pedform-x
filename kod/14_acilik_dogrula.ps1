# Confirms the formula-based candidate pairs. Each BitterPredict structure is resolved to a PubChem CID,
# then both sides are compared on PubChem's connectivity SMILES, so stereochemistry or salt form does not
# break a true match and a same-formula different-molecule pair cannot pass.
param([string]$Klasor)
[Net.ServicePointManager]::SecurityProtocol = 'Tls12'
$a = Join-Path $Klasor 'veri\acilik'
$rows = Import-Csv "$a\eslesme_adaylar.csv" -Delimiter ';'
$ourCid = @{}; Import-Csv "$Klasor\veri\molekul\pubchem.csv" -Delimiter ';' | ForEach-Object { if ($_.cid) { $ourCid[$_.ad] = [string]$_.cid } }

$cid = @{}; $fail = @()
$uniq = @($rows.bitterdb_smiles | Sort-Object -Unique)
foreach ($s in $uniq) {
  for ($try = 0; $try -lt 2; $try++) {
    try {
      $j = Invoke-RestMethod 'https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/smiles/cids/JSON' -Method Post -Body @{ smiles = $s } -TimeoutSec 25
      $v = @($j.IdentifierList.CID)[0]
      if ($v -and "$v" -ne '0') { $cid[$s] = "$v" }; break
    } catch { if ($try -eq 1) { $fail += $s } else { Start-Sleep -Milliseconds 700 } }
  }
  Start-Sleep -Milliseconds 150
}
"PubChem'de bulunan yapi: $($cid.Count) / $($uniq.Count) (bulunamayan $($fail.Count))"

# connectivity SMILES for every CID on both sides, in batches
function Get-Conn($ids) {
  $r = @{}
  for ($i = 0; $i -lt $ids.Count; $i += 100) {
    $batch = $ids[$i..([math]::Min($i + 99, $ids.Count - 1))] -join ','
    try {
      $j = Invoke-RestMethod 'https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/cid/property/ConnectivitySMILES/JSON' -Method Post -Body @{ cid = $batch } -TimeoutSec 60
      foreach ($p in $j.PropertyTable.Properties) { $r["$($p.CID)"] = $p.ConnectivitySMILES }
    } catch { "baglanti SMILES alinamadi: $($_.Exception.Message)" }
    Start-Sleep -Milliseconds 250
  }
  $r
}
$conn = Get-Conn @(@($cid.Values) + @($ourCid.Values) | Sort-Object -Unique)
"baglanti SMILES alinan CID: $($conn.Count)"

$out = foreach ($r in $rows) {
  $bc = $cid[$r.bitterdb_smiles]; $oc = $ourCid[$r.ilac]
  $same = if ($bc -and $oc -and ($bc -eq $oc -or ($conn[$bc] -and $conn[$bc] -eq $conn[$oc]))) { 'EVET' } else { 'hayir' }
  [pscustomobject]@{ ilac = $r.ilac; etiket = $r.etiket; bitterdb_cid = $bc; bizim_cid = $oc; ayni = $same; bitterdb_ad = $r.bitterdb_ad; bitterdb_smiles = $r.bitterdb_smiles }
}
$out | Export-Csv "$a\eslesme_dogrulanmis.csv" -Delimiter ';' -NoTypeInformation -Encoding UTF8
$ok = @($out | Where-Object ayni -eq 'EVET')
"DOGRULANAN ILAC: $(@($ok.ilac | Sort-Object -Unique).Count)"
$lab = @{}
$ok | Group-Object ilac | ForEach-Object {
  $e = @($_.Group.etiket | Sort-Object -Unique)
  $v = if ($e.Count -gt 1) { 'celiskili' } elseif ($e[0] -eq 'aci') { 'aci' } else { 'aci degil' }
  $lab[$_.Name] = $v; "$($_.Name) = $v  [$($e -join ' / ')]"
}
$lab.GetEnumerator() | ForEach-Object { [pscustomobject]@{ ad = $_.Key; etiket = $_.Value } } | Sort-Object ad |
  Export-Csv "$Klasor\veri\molekul\acilik_etiket.csv" -Delimiter ';' -NoTypeInformation -Encoding UTF8
"aci: $(@($lab.Values | Where-Object { $_ -eq 'aci' }).Count); aci degil: $(@($lab.Values | Where-Object { $_ -eq 'aci degil' }).Count); celiskili: $(@($lab.Values | Where-Object { $_ -eq 'celiskili' }).Count)"
