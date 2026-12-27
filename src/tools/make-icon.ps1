# Genereert wheel.ico (16-256 px, PNG-in-ICO) voor Roos Works Command Wheel.
# Gebruik: pwsh -File tools\make-icon.ps1   (vanuit de src-map)
param([string]$Out = (Join-Path $PSScriptRoot '..\wheel.ico'))

Add-Type -AssemblyName System.Drawing

function New-WheelPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [Math]::Max(1, $size * 0.04)
    $outer = $size - 2 * $pad
    $bg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 24, 26, 32))
    $g.FillEllipse($bg, $pad, $pad, $outer, $outer)

    $seg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 58, 63, 75))
    $hot = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 59, 130, 246))
    $inset = $size * 0.12
    $rect = New-Object System.Drawing.RectangleF ($inset, $inset, ($size - 2 * $inset), ($size - 2 * $inset))
    $gapDeg = if ($size -le 24) { 10 } else { 7 }
    for ($i = 0; $i -lt 8; $i++) {
        $start = -90 - 22.5 + $i * 45 + $gapDeg / 2
        $brush = if ($i -eq 1) { $hot } else { $seg }
        $g.FillPie($brush, $rect, $start, 45 - $gapDeg)
    }

    $c = $size * 0.31
    $g.FillEllipse($bg, ($size - 2 * $c) / 2, ($size - 2 * $c) / 2, 2 * $c, 2 * $c)
    $dot = $size * 0.10
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 229, 231, 235))
    $g.FillEllipse($white, ($size - 2 * $dot) / 2, ($size - 2 * $dot) / 2, 2 * $dot, 2 * $dot)

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = foreach ($s in $sizes) { , (New-WheelPng $s) }

$fs = [System.IO.File]::Create((Resolve-Path -LiteralPath (Split-Path $Out) | Join-Path -ChildPath (Split-Path $Out -Leaf)))
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$len); $w.Write([uint32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Dispose()
Write-Host "Icoon geschreven: $Out"
