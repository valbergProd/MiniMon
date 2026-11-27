<#
.SYNOPSIS
  Regenerates src\MiniMon\MiniMon.ico: "mM" drawn as one graph line over a chart grid on a dark
  rounded tile. The small m is green, the big M's first peak yellow and its second red: the app's own
  under 50 / 50–80 / over 80 colors. Sizes 16, 20, 24, 32, 40, 48, 64 and 256 px. Each size is drawn
  on its own at 4x and scaled down, so small sizes stay crisp; the line gets relatively thicker as
  the icon gets smaller, and details (grid, edge, end dot) are left out where they'd only add noise.
#>
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\src\MiniMon\MiniMon.ico'

function C([string]$hex, [int]$alpha = 255) { $c = [Drawing.ColorTranslator]::FromHtml($hex); [Drawing.Color]::FromArgb($alpha, $c) }

function RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); $p
}

function Render([int]$n) {
    $k = 4; $m = $n * $k
    $u = $m / 64.0 # the design is laid out on a 64-unit grid
    $big = New-Object Drawing.Bitmap $m, $m
    $g = [Drawing.Graphics]::FromImage($big)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([Drawing.Color]::Transparent)

    # Tile: dark rounded square (the minimal design's background), subtle edge for dark taskbars.
    $tile = RoundedRect (2 * $u) (2 * $u) (60 * $u) (60 * $u) (14 * $u)
    $g.FillPath((New-Object Drawing.SolidBrush (C '#1C1F26')), $tile)
    if ($n -ge 24) {
        $edge = New-Object Drawing.Pen (C '#4A505C' 150), ([Math]::Max($k, 1.2 * $u))
        $g.DrawPath($edge, $tile)
    }

    # Chart grid (left out where it would only be noise).
    $gridPen = New-Object Drawing.Pen (C '#2E333D'), (1.5 * $u)
    $gridRows = if ($n -ge 32) { 16, 31, 46 } elseif ($n -ge 24) { , 46 } else { @() }
    foreach ($y in $gridRows) { $g.DrawLine($gridPen, 8 * $u, $y * $u, 56 * $u, $y * $u) }

    # "mM" drawn as one graph: a small m (green), then a big M whose first peak is yellow and whose
    # second is red — the app's own under 50 / 50–80 / over 80 colors.
    $width = if ($n -le 16) { 6.5 * $u } elseif ($n -le 24) { 5 * $u } else { 4 * $u }
    $segments = @(
        @('#6BD36B', @(@(8, 46), @(12, 46), @(15, 33), @(19, 40), @(23, 33), @(26, 46))),
        @('#E8C15A', @(@(26, 46), @(29, 46), @(37, 16), @(44, 33))),
        @('#FF6B6B', @(@(44, 33), @(51, 16), @(55, 40)))
    )
    foreach ($seg in $segments) {
        $pen = New-Object Drawing.Pen (C $seg[0]), $width
        $pen.LineJoin = 'Round'; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $pts = $seg[1] | ForEach-Object { [Drawing.PointF]::new($_[0] * $u, $_[1] * $u) }
        $g.DrawLines($pen, [Drawing.PointF[]]$pts)
    }

    # "Live" dot at the end of the line.
    if ($n -ge 24) {
        $r = 3.5 * $u
        $g.FillEllipse((New-Object Drawing.SolidBrush (C '#D6E4FF')), 55 * $u - $r, 40 * $u - $r, 2 * $r, 2 * $r)
    }
    $g.Dispose()

    $bmp = New-Object Drawing.Bitmap $n, $n
    $g2 = [Drawing.Graphics]::FromImage($bmp)
    $g2.InterpolationMode = 'HighQualityBicubic'; $g2.PixelOffsetMode = 'HighQuality'; $g2.CompositingQuality = 'HighQuality'
    $g2.DrawImage($big, 0, 0, $n, $n); $g2.Dispose(); $big.Dispose()
    $bmp
}

function Encode([Drawing.Bitmap]$bmp) {
    $n = $bmp.Width
    $ms = New-Object IO.MemoryStream
    if ($n -ge 256) {
        $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    }
    else {
        # Classic DIB entry (32-bit BGRA, bottom-up, followed by an all-zero AND mask): readable by every icon loader.
        $bw = New-Object IO.BinaryWriter $ms
        $bw.Write([UInt32]40); $bw.Write([Int32]$n); $bw.Write([Int32]($n * 2)); $bw.Write([UInt16]1); $bw.Write([UInt16]32)
        $bw.Write([UInt32]0); $bw.Write([UInt32]0); $bw.Write([Int32]0); $bw.Write([Int32]0); $bw.Write([UInt32]0); $bw.Write([UInt32]0)
        for ($y = $n - 1; $y -ge 0; $y--) {
            for ($x = 0; $x -lt $n; $x++) { $c = $bmp.GetPixel($x, $y); $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A) }
        }
        $maskRow = [int]([Math]::Ceiling($n / 32.0) * 4)
        $bw.Write((New-Object byte[] ($maskRow * $n)))
        $bw.Flush()
    }
    , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$images = foreach ($n in $sizes) { $b = Render $n; , (Encode $b); $b.Dispose() }
$fs = [IO.File]::Create($out); $bw = New-Object IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $n = $sizes[$i]; $len = $images[$i].Length
    $bw.Write([byte]($n % 256)); $bw.Write([byte]($n % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32); $bw.Write([UInt32]$len); $bw.Write([UInt32]$offset)
    $offset += $len
}
foreach ($img in $images) { $bw.Write($img) }
$bw.Close()
"Wrote $out"
