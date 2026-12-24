# Looks up molecular descriptors for the drugs in ilac_listesi.csv. Only public drug names are sent.
# -Kaynak chembl  : structure and calculated logP from ChEMBL (batched)
# -Kaynak pubchem : CID and computed properties from PubChem, plus HSDB experimental taste notes
param([string]$Klasor, [string]$Kaynak)
[Net.ServicePointManager]::SecurityProtocol = 'Tls12'
$m = Join-Path $Klasor 'veri\molekul'
$es = @{ 'VALPROATE'='VALPROIC ACID'; 'DIVALPROEX'='VALPROIC ACID'; 'CLAVULANATE'='CLAVULANIC ACID'; 'TRAMETINIB DIMETHYL SULFOXIDE'='TRAMETINIB'; 'ELTROMBOPAG OLAMINE'='ELTROMBOPAG'
  'CYSTEAMINE BITARTRATE'='CYSTEAMINE'; 'ESCITALOPRAM OXALATE'='ESCITALOPRAM'; 'OXYBUTYNIN CHLORIDE'='OXYBUTYNIN'; 'HYDROCODONE BITARTRATE'='HYDROCODONE'; 'MYCOPHENOLATE'='MYCOPHENOLATE MOFETIL'
  'CEFUROXIME'='CEFUROXIME AXETIL'; 'CEFPODOXIME'='CEFPODOXIME PROXETIL'; 'PHENYLBUTYRATE'='4-PHENYLBUTYRIC ACID' }
# no single defined small molecule: polymer, enzymes, allergen, plant mixtures, inorganic salt
$disi = 'POLYETHYLENE GLYCOL 3350','PEANUT','HOMEOPATHICS','PANCRELIPASE','PANCRELIPASE AMYLASE','PANCRELIPASE LIPASE','PANCRELIPASE PROTEASE','ATROPA BELLADONNA','CHAMOMILE','COFFEA ARABICA FRUIT','BICARBONATE'
$ad = Import-Csv "$m\ilac_listesi.csv" -Delimiter ';' | ForEach-Object { $_.etken -split '\\' } | Where-Object { $disi -notcontains $_ } | ForEach-Object { if ($es[$_]) { $es[$_] } else { $_ } } | Sort-Object -Unique
if ($Kaynak -eq 'chembl') {
  $al = @{ '4-PHENYLBUTYRIC ACID'='PHENYLBUTYRIC ACID' }
  $q = @($ad | ForEach-Object { if ($al[$_]) { $al[$_] } else { $_ } }); $s = @()
  for ($i = 0; $i -lt $q.Count; $i += 40) {
    $u = 'https://www.ebi.ac.uk/chembl/api/data/molecule.json?limit=200&pref_name__in=' + [uri]::EscapeDataString(($q[$i..([math]::Min($i + 39, $q.Count - 1))] -join ','))
    $r = Invoke-RestMethod $u -TimeoutSec 50
    foreach ($x in $r.molecules) { if ($x.molecule_structures) { $p = $x.molecule_properties; $s += [pscustomobject]@{ ad=$x.pref_name; chembl=$x.molecule_chembl_id; smiles=$x.molecule_structures.canonical_smiles; mw=$p.mw_freebase; alogp=$p.alogp; psa=$p.psa; hbd=$p.hbd; hba=$p.hba; rtb=$p.rtb; agir_atom=$p.heavy_atoms; arom_halka=$p.aromatic_rings } } }
  }
  $s | Sort-Object ad, chembl | Export-Csv "$m\chembl.csv" -Delimiter ';' -NoTypeInformation -Encoding UTF8
  "ChEMBL: $(@($s.ad | Select-Object -Unique).Count) / $($q.Count) bulundu; eksik: " + (($q | Where-Object { $s.ad -notcontains $_ }) -join ', ')
}
else {
  $t = Invoke-RestMethod 'https://pubchem.ncbi.nlm.nih.gov/rest/pug_view/annotations/heading/JSON?heading=Taste&heading_type=Compound&page=1' -TimeoutSec 50
  $tat = foreach ($a in $t.Annotations.Annotation) { $y = @($a.Data | ForEach-Object { $_.Value.StringWithMarkup.String }) -join ' | '; foreach ($c in @($a.LinkedRecords.CID)) { [pscustomobject]@{ cid=$c; hsdb_ad=$a.Name; tat=$y } } }
  $tat | Export-Csv "$m\hsdb_tat.csv" -Delimiter ';' -NoTypeInformation -Encoding UTF8
  $s = @(); $yok = @()
  foreach ($n in $ad) {
    try { $p = (Invoke-RestMethod ('https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/name/' + [uri]::EscapeDataString($n.ToLower()) + '/property/Title,MolecularWeight,XLogP,TPSA,Charge/JSON') -TimeoutSec 20).PropertyTable.Properties[0]
      $h = @($tat | Where-Object { $_.cid -eq $p.CID -or $_.hsdb_ad -eq $n -or $_.hsdb_ad -like "$n *" } | Select-Object -ExpandProperty tat -Unique) -join ' | '
      $s += [pscustomobject]@{ ad=$n; cid=$p.CID; baslik=$p.Title; mw=$p.MolecularWeight; xlogp=$p.XLogP; tpsa=$p.TPSA; hsdb_tat=$h } } catch { $yok += $n }
    Start-Sleep -Milliseconds 60
  }
  $s | Export-Csv "$m\pubchem.csv" -Delimiter ';' -NoTypeInformation -Encoding UTF8
  "PubChem: $($s.Count) / $($ad.Count) bulundu; eksik: $($yok -join ', ')"
  "HSDB tat notu olan: $(@($s | Where-Object { $_.hsdb_tat }).Count)"
  $s | Where-Object { $_.hsdb_tat } | ForEach-Object { "$($_.ad): $($_.hsdb_tat)" }
}
