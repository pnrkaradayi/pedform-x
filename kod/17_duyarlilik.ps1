# Project root: this script lives in kod\, one level below it.
$kok = Split-Path $PSScriptRoot -Parent
Add-Type -Path "$kok\kod\03_analiz.cs","$kok\kod\07_pilot_hibrit.cs","$kok\kod\15_pedformx2.cs" -ReferencedAssemblies System.Core
$r=[PedFormX]::Sens("$kok\veri\temiz","$kok\sonuclar",[double[]]@(0.0,0.5,0.5,0.0),60,300,20261222)
$r | Out-File "$kok\sonuclar\v2_duyarlilik_log.txt" -Encoding utf8
'BITTI'
