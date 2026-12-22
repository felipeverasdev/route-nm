param(
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\src\RouteNm.App\Assets\RouteNm.ico")
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

$resolvedOut = [System.IO.Path]::GetFullPath($OutputPath)
$outDir = Split-Path -Parent $resolvedOut
if (-not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

function Render-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        $pad = [Math]::Max(1.0, $size * 0.06)
        $w = $size - (2.0 * $pad)
        $radius = [Math]::Max(2.0, $w * 0.22)

        # Rounded badge background (#005A9E -> #003D6B gradient)
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = $radius * 2.0
        $path.AddArc($pad, $pad, $d, $d, 180, 90)
        $path.AddArc($pad + $w - $d, $pad, $d, $d, 270, 90)
        $path.AddArc($pad + $w - $d, $pad + $w - $d, $d, $d, 0, 90)
        $path.AddArc($pad, $pad + $w - $d, $d, $d, 90, 90)
        $path.CloseFigure()

        $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            [System.Drawing.PointF]::new(0, 0),
            [System.Drawing.PointF]::new($size, $size),
            [System.Drawing.Color]::FromArgb(255, 0, 108, 186),
            [System.Drawing.Color]::FromArgb(255, 0, 62, 114))
        $g.FillPath($bgBrush, $path)
        $bgBrush.Dispose()
        $path.Dispose()

        # Subtle compass ring
        $ringPad = $size * 0.20
        $ringSize = $size - (2.0 * $ringPad)
        $ringPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(140, 255, 255, 255), [Math]::Max(1.0, $size * 0.045))
        $g.DrawEllipse($ringPen, [float]$ringPad, [float]$ringPad, [float]$ringSize, [float]$ringSize)
        $ringPen.Dispose()

        # Great-circle route arc + endpoints
        $arcPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 124, 224, 255), [Math]::Max(1.2, $size * 0.07))
        $arcPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $arcPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $p1 = [System.Drawing.PointF]::new([float]($size * 0.27), [float]($size * 0.67))
        $ctrl = [System.Drawing.PointF]::new([float]($size * 0.45), [float]($size * 0.25))
        $p2 = [System.Drawing.PointF]::new([float]($size * 0.74), [float]($size * 0.33))
        $g.DrawBezier($arcPen, $p1, $ctrl, $ctrl, $p2)
        $arcPen.Dispose()

        # Endpoints + center plane/compass triangle
        $dotR = [Math]::Max(1.5, $size * 0.065)
        $whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
        $g.FillEllipse($whiteBrush, [float]($p1.X - $dotR), [float]($p1.Y - $dotR), [float]($dotR * 2), [float]($dotR * 2))
        $g.FillEllipse($whiteBrush, [float]($p2.X - $dotR), [float]($p2.Y - $dotR), [float]($dotR * 2), [float]($dotR * 2))
        $whiteBrush.Dispose()
    }
    finally {
        $g.Dispose()
    }

    $ms = New-Object System.IO.MemoryStream
    try {
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bytes = $ms.ToArray()
        return ,$bytes
    }
    finally {
        $ms.Dispose()
        $bmp.Dispose()
    }
}

$sizes = @(16, 32, 48, 256)
$images = @()
foreach ($s in $sizes) {
    $images += [PSCustomObject]@{
        Size = $s
        Bytes = Render-IconPng $s
    }
}

# Write multi-size PNG-in-ICO container
$fs = [System.IO.File]::Create($resolvedOut)
$bw = New-Object System.IO.BinaryWriter($fs)
try {
    # ICONDIR: Reserved (2), Type=1 (2), Count (2)
    $bw.Write([UInt16]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]$images.Count)

    $offset = 6 + (16 * $images.Count)
    foreach ($img in $images) {
        $dimByte = if ($img.Size -ge 256) { [byte]0 } else { [byte]$img.Size }
        $bw.Write($dimByte)                 # bWidth
        $bw.Write($dimByte)                 # bHeight
        $bw.Write([byte]0)                  # bColorCount
        $bw.Write([byte]0)                  # bReserved
        $bw.Write([UInt16]1)                # wPlanes
        $bw.Write([UInt16]32)               # wBitCount
        $bw.Write([UInt32]$img.Bytes.Length)# dwBytesInRes
        $bw.Write([UInt32]$offset)          # dwImageOffset
        $offset += $img.Bytes.Length
    }

    foreach ($img in $images) {
        $bw.Write($img.Bytes)
    }
}
finally {
    $bw.Dispose()
    $fs.Dispose()
}

$info = Get-Item $resolvedOut
Write-Host "Generated icon: $($info.FullName) ($($info.Length) bytes)"
