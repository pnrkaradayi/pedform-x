# Forest plot of tablo1_ana_sonuc.csv. Run: & ([scriptblock]::Create([IO.File]::ReadAllText('...\06_sekil.ps1'))) -Klasor '...'
param([string]$Klasor)
Add-Type -AssemblyName System.Drawing
$ic = [Globalization.CultureInfo]::InvariantCulture
$d = Import-Csv "$Klasor\sonuclar\tablo1_ana_sonuc.csv" -Delimiter ';' -Encoding UTF8
$formlar = [ordered]@{ 'Esnek kati' = 'Çiğneme / ağızda dağılan tablet'; 'Oral sivi' = 'Oral sıvı (şurup, süspansiyon, çözelti)'; 'Oral toz' = 'Oral toz / granül' }
$sorunlar = [ordered]@{ 'TAT' = 'Kötü tat veya koku'; 'OGURME' = 'Öğürme'; 'UYGULAMA' = 'Yanlış uygulama'; 'DOZ' = 'Doz hatası'; 'URUN' = 'Ürün kusuru'; 'HAZIRLAMA' = 'Hazırlama hatası'; 'KONTROL' = 'Kontrol: ateş, nezle vb.' }
$W = 2100; $satir = 54; $H = 330 + 3 * (62 + 7 * $satir) + 190
$bmp = New-Object Drawing.Bitmap $W, $H; $bmp.SetResolution(200, 200)
$g = [Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.Clear([Drawing.Color]::White)
function C([string]$h) { [Drawing.ColorTranslator]::FromHtml($h) }
function Fnt([single]$px, $st = 'Regular') { New-Object Drawing.Font 'Segoe UI', $px, ([Drawing.FontStyle]$st), ([Drawing.GraphicsUnit]::Pixel) }
$ink = New-Object Drawing.SolidBrush (C '#191919'); $sec = New-Object Drawing.SolidBrush (C '#666666')
$mavi = C '#257de0'; $gri = C '#9c9c9c'
$fB = Fnt 40 'Bold'; $fA = Fnt 27; $fG = Fnt 30 'Bold'; $fR = Fnt 28; $fS = Fnt 25
$sol = New-Object Drawing.StringFormat; $sol.LineAlignment = 'Center'
$ort = New-Object Drawing.StringFormat; $ort.Alignment = 'Center'; $ort.LineAlignment = 'Center'
$sag = New-Object Drawing.StringFormat; $sag.Alignment = 'Far'; $sag.LineAlignment = 'Center'
$x0 = 560; $x1 = 1520; $lo = [math]::Log(0.25); $hi = [math]::Log(32)
function X([double]$v) { [single]($x0 + ([math]::Log($v) - $lo) / ($hi - $lo) * ($x1 - $x0)) }
$g.DrawString('Aynı ilacın çocuk dostu şekilleri klasik tablet/kapsüle göre ne kadar farklı?', $fB, $ink, 50, 34)
$g.DrawString('0–11 yaş, FAERS 2014–2026. Oran 1''den büyükse sorun, o şekilde klasik tablet/kapsüle göre daha sık bildirilmiş.', $fA, $sec, 52, 92)
# legend
$ly = 168
$g.DrawEllipse((New-Object Drawing.Pen $gri, 4), 56, $ly - 9, 18, 18); $g.DrawString('Ham karşılaştırma (bütün ilaçlar karışık)', $fA, $ink, 88, $ly, $sol)
$g.FillEllipse((New-Object Drawing.SolidBrush $mavi), 720, $ly - 11, 22, 22); $g.DrawString('Aynı ilaç içinde karşılaştırma (yaş, raporlayan, ülke, dönem eşit)', $fA, $ink, 754, $ly, $sol)
$top = 262; $bot = $top + 3 * (62 + 7 * $satir)
$g.DrawString('Oran (%95 GA), aynı ilaç', $fS, $sec, 1800, $top - 24, $ort); $g.DrawString('Vaka', $fS, $sec, 2030, $top - 24, $ort)
foreach ($v in 0.25, 0.5, 1, 2, 4, 8, 16, 32) {
    $px = X $v; $pen = if ($v -eq 1) { New-Object Drawing.Pen (C '#666666'), 3 } else { New-Object Drawing.Pen (C '#e7e7e7'), 2 }
    $g.DrawLine($pen, $px, [single]$top, $px, [single]$bot)
    $g.DrawString(($v.ToString([Globalization.CultureInfo]'tr-TR')), $fS, $sec, $px, $bot + 26, $ort)
}
$g.DrawString([string][char]0x2190 + ' klasik şekilde daha sık', $fS, $sec, (X 1) - 14, $bot + 66, $sag); $g.DrawString('bu şekilde daha sık ' + [char]0x2192, $fS, $sec, (X 1) + 14, $bot + 66, $sol)
$tr = [Globalization.CultureInfo]'tr-TR'
function N([double]$v) { if ($v -ge 10) { $v.ToString('0', $tr) } else { $v.ToString('0.0', $tr) } }
$y = $top
foreach ($f in $formlar.Keys) {
    $g.DrawString($formlar[$f], $fG, $ink, 50, $y + 34, $sol); $y += 62
    foreach ($s in $sorunlar.Keys) {
        $r = $d | Where-Object { $_.sekil -eq $f -and $_.sorun -eq $s }; $m = $y + $satir / 2
        $br = if ($s -eq 'KONTROL') { $sec } else { $ink }
        $g.DrawString($sorunlar[$s], $fR, $br, 86, $m, $sol)
        $h0 = [double]::Parse($r.ham_OR, $ic)
        $o = [double]::Parse($r.kume_tek_OR, $ic); $a = [double]::Parse($r.kume_alt, $ic); $b = [double]::Parse($r.kume_ust, $ic)
        $pen = New-Object Drawing.Pen $mavi, 4
        $g.DrawLine($pen, (X ([math]::Max($a, 0.25))), [single]$m, (X ([math]::Min($b, 32))), [single]$m)
        $hx = X $h0
        $g.FillEllipse([Drawing.Brushes]::White, $hx - 13, $m - 13, 26, 26); $g.DrawEllipse((New-Object Drawing.Pen $gri, 4), $hx - 9, $m - 9, 18, 18)
        $ox = X $o
        $g.FillEllipse([Drawing.Brushes]::White, $ox - 14, $m - 14, 28, 28); $g.FillEllipse((New-Object Drawing.SolidBrush $mavi), $ox - 11, $m - 11, 22, 22)
        $sure = $a -gt 1 -or $b -lt 1
        $g.DrawString("$(N $o)  ($(N $a)–$(N $b))", $(if ($sure) { Fnt 28 'Bold' } else { $fR }), $(if ($sure) { $ink } else { $sec }), 1800, $m, $ort)
        $g.DrawString("$($r.kume_x_vaka) / $($r.kume_ref_vaka)", $fS, $sec, 2030, $m, $ort)
        $y += $satir
    }
}
$g.DrawString('Kalın: %95 güven aralığı 1''i içermiyor. Vaka: bu şekil / klasik şekil. Aynı gün gelen toplu bildirimler teke indirildi. Bildirim oranıdır, gerçek sıklık değildir.', $fS, $sec, 50, $bot + 130, $sol)
$g.Dispose(); $bmp.Save("$Klasor\sonuclar\sekil1_ana_sonuc.png", [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
'kaydedildi'
