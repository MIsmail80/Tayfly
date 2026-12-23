# Draws the package logos from one large transparent picture of src/Tayfly/Assets/icon.svg.
param([Parameter(Mandatory)][string]$Master)
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$Out = "$PSScriptRoot\Assets"
$source = [Drawing.Image]::FromFile((Resolve-Path $Master))
function Draw([int]$w, [int]$h, [double]$part, [string]$name) {
    $b = New-Object Drawing.Bitmap $w, $h
    $g = [Drawing.Graphics]::FromImage($b)
    $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
    $size = [Math]::Round([Math]::Min($w, $h) * $part)
    $g.DrawImage($source, [Drawing.Rectangle]::new(($w - $size) / 2, ($h - $size) / 2, $size, $size))
    $g.Dispose(); $b.Save("$Out\$name.png", [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
}
foreach ($scale in 100, 125, 150, 200, 400) {
    $f = $scale / 100
    function Px($n) { [int][Math]::Ceiling($n * $f) }
    Draw (Px 44) (Px 44) 1 "Square44x44Logo.scale-$scale"
    Draw (Px 50) (Px 50) 1 "StoreLogo.scale-$scale"
    Draw (Px 71) (Px 71) 0.66 "Square71x71Logo.scale-$scale"
    Draw (Px 150) (Px 150) 0.5 "Square150x150Logo.scale-$scale"
    Draw (Px 310) (Px 310) 0.4 "Square310x310Logo.scale-$scale"
    Draw (Px 310) (Px 150) 0.5 "Wide310x150Logo.scale-$scale"
}
foreach ($n in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
    Draw $n $n 1 "Square44x44Logo.targetsize-$n"
    Draw $n $n 1 "Square44x44Logo.targetsize-${n}_altform-unplated"
    Draw $n $n 1 "Square44x44Logo.targetsize-${n}_altform-lightunplated"
}
$source.Dispose()
