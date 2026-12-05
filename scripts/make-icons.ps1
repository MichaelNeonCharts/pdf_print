<#
.SYNOPSIS
    Regenerates the app icon (PdfPrint.ico) and the package logo PNGs.
    Output is committed; only re-run this if the design changes.
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$repo = Split-Path -Parent $PSScriptRoot
$icoPath = Join-Path $repo 'src\PdfPrint.App\PdfPrint.ico'
$assets = Join-Path $repo 'src\PdfPrint.Shell\Package\Assets'
New-Item -ItemType Directory -Force $assets | Out-Null

function New-IconBitmap([int] $size, [bool] $background = $true) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 32.0

    if ($background) {
        # Rounded blue square
        $r = 7 * $s
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $w = $size - 1
        $path.AddArc(0, 0, 2 * $r, 2 * $r, 180, 90)
        $path.AddArc($w - 2 * $r, 0, 2 * $r, 2 * $r, 270, 90)
        $path.AddArc($w - 2 * $r, $w - 2 * $r, 2 * $r, 2 * $r, 0, 90)
        $path.AddArc(0, $w - 2 * $r, 2 * $r, 2 * $r, 90, 90)
        $path.CloseFigure()
        $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 43, 87, 151))), $path)
    }

    # Open booklet: two pages meeting at a fold
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $shade = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 214, 226, 243))
    $left = @(
        (New-Object System.Drawing.PointF (5 * $s), (9 * $s)),
        (New-Object System.Drawing.PointF (15.5 * $s), (10.5 * $s)),
        (New-Object System.Drawing.PointF (15.5 * $s), (26 * $s)),
        (New-Object System.Drawing.PointF (5 * $s), (24.5 * $s)))
    $right = @(
        (New-Object System.Drawing.PointF (16.5 * $s), (10.5 * $s)),
        (New-Object System.Drawing.PointF (27 * $s), (9 * $s)),
        (New-Object System.Drawing.PointF (27 * $s), (24.5 * $s)),
        (New-Object System.Drawing.PointF (16.5 * $s), (26 * $s)))
    $g.FillPolygon($shade, $left)
    $g.FillPolygon($white, $right)

    # Text lines (only where they'll be visible)
    if ($size -ge 24) {
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 43, 87, 151)), ([Math]::Max(1, 1.1 * $s))
        foreach ($y in 14, 17.5, 21) {
            $g.DrawLine($pen, 7.5 * $s, ($y - 0.8) * $s, 13.5 * $s, $y * $s)
            $g.DrawLine($pen, 18.5 * $s, $y * $s, 24.5 * $s, ($y - 0.8) * $s)
        }
    }

    # Top sheet edge (printer hint)
    $g.FillRectangle($white, 9 * $s, 4 * $s, 14 * $s, 3 * $s)
    $g.Dispose()
    return $bmp
}

function Save-Png([System.Drawing.Bitmap] $bmp, [string] $path) {
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
}

# ICO with PNG-compressed entries (supported since Vista)
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = foreach ($sz in $sizes) {
    $ms = New-Object System.IO.MemoryStream
    $b = New-IconBitmap $sz
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $b.Dispose()
    , $ms.ToArray()
}
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$pngs[$i].Length); $bw.Write([UInt32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close()

# Package logos
Save-Png (New-IconBitmap 50) (Join-Path $assets 'StoreLogo.png')
Save-Png (New-IconBitmap 150) (Join-Path $assets 'Square150x150Logo.png')
Save-Png (New-IconBitmap 44) (Join-Path $assets 'Square44x44Logo.png')

Write-Host "Wrote $icoPath and logos in $assets"
