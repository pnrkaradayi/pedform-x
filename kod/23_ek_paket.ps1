# Builds the supplementary material package promised in the paper's
# "Data and code availability" section. Run from anywhere; paths are absolute.
#
# Three of the eight promised items live only inside the source code
# (the MedDRA groupings, the negative control list and the excipient class
# dictionary), so this script exports them as standalone tables.

# Project root: this script lives in kod\, one level below it.
$kok = Split-Path $PSScriptRoot -Parent
$out = "$kok\ek_dosyalar"
$enc = New-Object System.Text.UTF8Encoding $false   # UTF-8 without BOM

Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$out\kod"      | Out-Null
New-Item -ItemType Directory -Force "$out\tablolar" | Out-Null
New-Item -ItemType Directory -Force "$out\sonuclar" | Out-Null

# ---------------------------------------------------------------- table 1
# MedDRA preferred-term groupings. Role records whether a domain is one of
# the six that make up the 18 primary tests, the specificity control, or a
# grouping that is defined in the code but not used in the reported analysis.
$dom = [ordered]@{
  'TAT'       = @('primary outcome domain', @('Product taste abnormal','Product after taste','Product odour abnormal','Product palatability issue'))
  'OGURME'    = @('primary outcome domain', @('Retching'))
  'UYGULAMA'  = @('primary outcome domain', @('Wrong technique in product usage process','Wrong technique in drug usage process','Wrong technique in device usage process','Product administration error','Drug administration error','Incorrect route of product administration','Incorrect route of drug administration','Drug administered in wrong device','Wrong device used','Product administered at inappropriate site','Drug administered at inappropriate site','Device use error','Device use issue','Product use complaint','Product administration interrupted','Incorrect product formulation administered','Incorrect dosage form administered','Wrong dosage form'))
  'DOZ'       = @('primary outcome domain', @('Incorrect dose administered','Incorrect dosage administered','Incorrect dose administered by device','Incorrect dose administered by product','Accidental overdose','Accidental underdose','Underdose','Overdose','Extra dose administered','Wrong dose','Medication overdose'))
  'URUN'      = @('primary outcome domain', @('Product physical issue','Product physical consistency issue','Liquid product physical issue','Product colour issue','Product deposit','Product residue present','Product leakage','Product container issue','Product container seal issue','Product closure issue','Product dropper issue','Product formulation issue','Product adhesion issue','Product dosage form issue','Product coating issue','Product contamination physical','Product gel formation','Product measured potency issue'))
  'HAZIRLAMA' = @('primary outcome domain', @('Product preparation error','Product preparation issue','Intercepted product preparation error','Product reconstitution quality issue','Product reconstitution issue','Product solubility abnormal'))
  'DISGEZI'   = @('specificity control, excluded from the 18 tests', @('Dysgeusia','Taste disorder','Ageusia','Hypogeusia','Parageusia'))
  'YUTMA'     = @('defined in code, not used in the reported analysis', @('Product size issue','Product shape issue','Choking','Choking sensation','Foreign body in throat','Foreign body in gastrointestinal tract','Foreign body in respiratory tract','Foreign body aspiration','Sensation of foreign body','Oesophageal obstruction'))
  'CIHAZ'     = @('defined in code, not used in the reported analysis', @('Device leakage','Device malfunction','Device breakage','Device failure','Device defective','Device issue','Device occlusion','Device mechanical issue','Device delivery system issue','Drug delivery system malfunction','Drug delivery system issue','Needle issue','Syringe issue','Drug dose omission by device'))
  'KONTROL'   = @('lumped pilot control, superseded by the 26 separate negative controls', @('Pyrexia','Nasopharyngitis','Upper respiratory tract infection','Headache','Cough','Influenza','Ear infection','Rhinorrhoea'))
}
$en = @{ 'TAT'='Palatability'; 'OGURME'='Retching'; 'UYGULAMA'='Administration'; 'DOZ'='Dosing';
         'URUN'='Product quality'; 'HAZIRLAMA'='Preparation'; 'DISGEZI'='Taste disorder';
         'YUTMA'='Swallowing'; 'CIHAZ'='Device'; 'KONTROL'='Lumped control' }
$rows = @('domain_code;domain_label;role;meddra_preferred_term')
foreach ($k in $dom.Keys) {
  foreach ($pt in $dom[$k][1]) { $rows += "$k;$($en[$k]);$($dom[$k][0]);$pt" }
}
[IO.File]::WriteAllLines("$out\tablolar\meddra_pt_groupings.csv", $rows, $enc)
"meddra_pt_groupings.csv        $($rows.Count - 1) satir"

# ---------------------------------------------------------------- table 2
# Negative controls. 28 candidates were specified in advance; those with
# fewer than the required number of cases in the cohort were dropped,
# leaving the 26 that form the empirical null.
$counts = @{}
Get-Content "$kok\sonuclar\v2_kohort.txt" -Encoding UTF8 |
  Where-Object { $_ -match '^\s+(.+?)\s+\((\d+)\)\s*$' } |
  ForEach-Object { if ($_ -match '^\s+(.+?)\s+\((\d+)\)\s*$') { $counts[$Matches[1]] = $Matches[2] } }

$cand = @('Pyrexia','Nasopharyngitis','Upper respiratory tract infection','Headache','Cough','Influenza',
          'Ear infection','Rhinorrhoea','Otitis media','Sinusitis','Pharyngitis','Bronchitis',
          'Conjunctivitis','Gastroenteritis viral','Urinary tract infection','Pneumonia','Fall',
          'Contusion','Arthralgia','Back pain','Pain in extremity','Epistaxis','Insomnia','Anxiety',
          'Dizziness','Fatigue','Seizure','Nasal congestion')
$nc = @('meddra_preferred_term;cases_in_cohort;status')
foreach ($c in $cand) {
  if ($counts.ContainsKey($c)) { $nc += "$c;$($counts[$c]);retained" }
  else                         { $nc += "$c;;dropped, below the minimum case count" }
}
[IO.File]::WriteAllLines("$out\tablolar\negative_controls.csv", $nc, $enc)
"negative_controls.csv          $($cand.Count) aday, $($counts.Count) kullanildi"

# ---------------------------------------------------------------- table 3
# Excipient class dictionary. A term is ignored when it names the product's
# own active ingredient, so that e.g. macrogol 3350 is not counted as an
# excipient of the macrogol product itself.
$cls = [ordered]@{
  'Intense sweetener'     = @('ASPARTAME','SUCRALOSE','SACCHARIN','ACESULFAME','NEOTAME','STEVIOL','STEVIA','THAUMATIN','CYCLAMATE')
  'Polyol'                = @('SORBITOL','XYLITOL','MALTITOL','ISOMALT','ERYTHRITOL','MANNITOL')
  'Sugar'                 = @('SUCROSE','FRUCTOSE','DEXTROSE','GLUCOSE','CORN SYRUP','MALTODEXTRIN','HONEY')
  'Preservative'          = @('SODIUM BENZOATE','BENZOIC ACID','METHYLPARABEN','PROPYLPARABEN','BUTYLPARABEN','POTASSIUM SORBATE','SORBIC ACID','BENZYL ALCOHOL','BENZALKONIUM','PARABEN')
  'Solvent or surfactant' = @('PROPYLENE GLYCOL','POLYETHYLENE GLYCOL','MACROGOL','POLYSORBATE','POLOXAMER','SODIUM LAURYL SULFATE','DEHYDRATED ALCOHOL')
  'Colourant'             = @('FD&C','D&C','TITANIUM DIOXIDE','FERRIC OXIDE','IRON OXIDE','ALUMINUM LAKE','ALUMINIUM LAKE','CARMINE')
  'Suspending agent'      = @('XANTHAN','CARBOXYMETHYLCELLULOSE','CARMELLOSE','CARRAGEENAN','GUAR','ACACIA','TRAGACANTH','ALGINATE')
}
$ex = @('excipient_class;match_term;counts_as_sweetening_agent;counts_as_taste_masking')
foreach ($k in $cls.Keys) {
  $sweet = if ($k -in @('Intense sweetener','Polyol','Sugar')) { 'yes' } else { 'no' }
  $mask  = if ($k -eq 'Intense sweetener') { 'yes' } else { 'no' }
  foreach ($t in $cls[$k]) { $ex += "$k;$t;$sweet;$mask" }
}
[IO.File]::WriteAllLines("$out\tablolar\excipient_class_dictionary.csv", $ex, $enc)
"excipient_class_dictionary.csv $($ex.Count - 1) terim"

# ------------------------------------------------- copies, English filenames
Copy-Item "$kok\sonuclar\denetim_sekil_gruplama.csv" "$out\tablolar\dosage_form_mapping.csv"
Copy-Item "$kok\sonuclar\gruplanamayan_sekiller.csv" "$out\tablolar\unmapped_form_strings.csv"
Copy-Item "$kok\sonuclar\yardimci_madde_profil.csv"  "$out\tablolar\product_level_linkage.csv"

# ------------------------------------------------- code and derived results
# JADER files are left out: that database produces no number in the paper.
Get-ChildItem "$kok\kod" -File | Where-Object { $_.Name -notmatch 'jader' } |
  ForEach-Object { Copy-Item $_.FullName "$out\kod\" }
Get-ChildItem "$kok\sonuclar" -File | Where-Object { $_.Name -notmatch 'jader' } |
  ForEach-Object { Copy-Item $_.FullName "$out\sonuclar\" }

# ---------------------------------------------------------------- readme
$readme = @'
SUPPLEMENTARY MATERIAL

Calibrated hybrid learning with contrastive attribution for dosage form
effects on medicine acceptability in young children

This package contains everything the paper's "Data and code availability"
section promises, so that every number in the paper can be regenerated from
the public source files.


WHAT THE PAPER PROMISES, AND WHERE IT IS HERE

  the complete analysis code ................ kod/
  the dosage form mapping table ............. tablolar/dosage_form_mapping.csv
  the excipient class dictionary ............ tablolar/excipient_class_dictionary.csv
  the product-level linkage table ........... tablolar/product_level_linkage.csv
  the list of unmapped form strings ......... tablolar/unmapped_form_strings.csv
  the MedDRA preferred-term groupings ....... tablolar/meddra_pt_groupings.csv
  the negative control list ................. tablolar/negative_controls.csv
  all derived result tables ................. sonuclar/


SOURCE DATA (not redistributed here; all are public)

  FAERS quarterly ASCII files      US Food and Drug Administration
  Canada Vigilance extracts        Health Canada
  National Drug Code directory     openFDA, retrieved 22 December 2026
  Structured product labels        openFDA, retrieved 22 December 2026


RUNNING THE CODE

The analysis is written in C# 5 compiled at run time by Windows PowerShell,
with no external packages, no Python and no R. Files are numbered by the stage
of the analysis they belong to, from downloading the source files (01) to
rendering the figures (16, 22). Scripts with a .ps1 extension are run directly.

Several files depend on classes defined in earlier ones, so they must be
compiled together in one Add-Type call. The combinations below were each
verified to compile; $fw is the .NET Framework directory, normally
C:\Windows\Microsoft.NET\Framework64\v4.0.30319.

  files to compile together                  -ReferencedAssemblies
  ------------------------------------------ ------------------------------
  01_indir.cs                                System.Core, $fw\System.IO.Compression.dll,
                                             $fw\System.IO.Compression.FileSystem.dll
  02_temizle.cs                              System.Core
  03_analiz.cs                               System.Core
  03 + 04_saglamlik.cs                       System.Core
  03 + 05_ozet_tablo.cs                      System.Core
  03 + 07_pilot_hibrit.cs                    System.Core
  03 + 08_ilac_listesi.cs                    System.Core
  03 + 10_kanada.cs                          System.Core
  03 + 07 + 11_molekul_dogrulama.cs          System.Core
  12_xlsx_oku.cs                             System.Core, $fw\System.Xml.dll,
                                             $fw\System.IO.Compression.dll,
                                             $fw\System.IO.Compression.FileSystem.dll
  13_acilik_eslestir.cs                      System.Core
  03 + 07 + 15_pedformx2.cs                  System.Core
  03 + 07 + 15 + 16_makale_sekil.cs          System.Core, System.Drawing
  03 + 07 + 18_yardimci_madde.cs             System.Core
  03 + 07 + 20_genisletme.cs                 System.Core
  22_grafik_ozet.cs                          System.Core, System.Drawing

So the main estimator is loaded as:

    Add-Type -Path @("kod\03_analiz.cs", "kod\07_pilot_hibrit.cs",
                     "kod\15_pedformx2.cs") -ReferencedAssemblies System.Core

followed by a call to the entry point of the class it defines.

Some comments and column headings in the code and in the derived tables are
in Turkish, the working language of the analysis. The dosage form groups are
"Klasik kati" (conventional solid, the reference), "Esnek kati" (flexible
solid), "Oral sivi" (oral liquid) and "Oral toz" (oral powder). The outcome
domains are listed with their English labels in meddra_pt_groupings.csv.


NOTES ON THE THREE EXPORTED DICTIONARIES

meddra_pt_groupings.csv
  Six domains make up the 18 primary tests (six domains x three dosage form
  contrasts). DISGEZI is the specificity control described in the Results and
  is deliberately not one of the 18. Two further groupings are defined in the
  code but are not used in the reported analysis, and are included here only
  so that the code can be read against a complete listing.

negative_controls.csv
  Twenty-eight control outcomes were specified in advance. Those falling below
  the minimum case count in the analysis cohort were dropped, leaving the 26
  that form the empirical null distribution reported in the paper.

excipient_class_dictionary.csv
  Matching is on the declared ingredient strings of the structured product
  labels. A term is ignored when it names the product's own active ingredient,
  so that, for example, macrogol 3350 is not counted as an excipient of the
  macrogol product itself. Only the intense sweetener class is treated as
  evidence of deliberate taste masking.
'@
[IO.File]::WriteAllText("$out\README.txt", $readme, $enc)

# ---------------------------------------------------------------- zip
$zip = "$kok\ek_dosyalar.zip"
Remove-Item $zip -Force -ErrorAction SilentlyContinue
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($out, $zip)

''
"kod       : $((Get-ChildItem "$out\kod").Count) dosya"
"tablolar  : $((Get-ChildItem "$out\tablolar").Count) dosya"
"sonuclar  : $((Get-ChildItem "$out\sonuclar").Count) dosya"
"ek_dosyalar.zip: $([math]::Round((Get-Item $zip).Length/1KB)) KB"
