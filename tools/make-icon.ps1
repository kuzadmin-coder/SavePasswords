# Generates a gray padlock app icon (Assets/app.ico + Assets/app.png).
# Pure System.Drawing (GDI+) so it runs on Windows with no external tools.
Add-Type -AssemblyName System.Drawing

$ErrorActionPreference = 'Stop'

$assetsDir = Join-Path $PSScriptRoot '..\src\PasswordManager.App\Assets'
$assetsDir = [System.IO.Path]::GetFullPath($assetsDir)
if (-not (Test-Path $assetsDir)) { New-Item -ItemType Directory -Path $assetsDir | Out-Null }

function New-PadlockBitmap([int]$S) {
    $bmp = New-Object System.Drawing.Bitmap($S, $S, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    # --- Shackle (inverted U, light-medium gray) ---
    $shacklePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255,140,146,151), [single]($S*0.12))
    $shacklePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $shacklePen.EndCap   = [System.Drawing.Drawing2D.LineCap]::Round
    $arcL = [single]($S*0.30); $arcT = [single]($S*0.16); $arcW = [single]($S*0.40); $arcH = [single]($S*0.40)
    $g.DrawArc($shacklePen, $arcL, $arcT, $arcW, $arcH, 180, 180)   # ∩ top half
    $legTop = [single]($S*0.36); $legBot = [single]($S*0.50)
    $g.DrawLine($shacklePen, $arcL, $legTop, $arcL, $legBot)        # left leg
    $g.DrawLine($shacklePen, ($arcL+$arcW), $legTop, ($arcL+$arcW), $legBot) # right leg

    # --- Body (rounded rectangle, vertical gray gradient) ---
    $bx = [single]($S*0.16); $by = [single]($S*0.44)
    $bw = [single]($S*0.68); $bh = [single]($S*0.48)
    $r  = [single]($S*0.10)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r*2
    $path.AddArc($bx, $by, $d, $d, 180, 90)
    $path.AddArc($bx+$bw-$d, $by, $d, $d, 270, 90)
    $path.AddArc($bx+$bw-$d, $by+$bh-$d, $d, $d, 0, 90)
    $path.AddArc($bx, $by+$bh-$d, $d, $d, 90, 90)
    $path.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF($bx, $by, $bw, $bh)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255,128,134,140),
        [System.Drawing.Color]::FromArgb(255,92,97,102),
        [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $g.FillPath($brush, $path)

    # --- Keyhole (dark gray): circle + tapering slot ---
    $kh = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255,58,61,64))
    $cx = [single]($S*0.50); $cyc = [single]($S*0.60); $cr = [single]($S*0.065)
    $g.FillEllipse($kh, $cx-$cr, $cyc-$cr, $cr*2, $cr*2)
    $slot = New-Object 'System.Drawing.PointF[]' 3
    $slot[0] = New-Object System.Drawing.PointF(($cx-$S*0.035), $cyc)
    $slot[1] = New-Object System.Drawing.PointF(($cx+$S*0.035), $cyc)
    $slot[2] = New-Object System.Drawing.PointF($cx, ($cyc+$S*0.14))
    $g.FillPolygon($kh, $slot)

    $g.Dispose()
    return $bmp
}

# PNG reference (256px)
$png = New-PadlockBitmap 256
$png.Save((Join-Path $assetsDir 'app.png'), [System.Drawing.Imaging.ImageFormat]::Png)

# Build a multi-resolution .ico with PNG-encoded entries (Vista+ format).
$sizes = 16,24,32,48,64,128,256
$pngBlobs = @()
foreach ($s in $sizes) {
    $b = New-PadlockBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBlobs += ,($ms.ToArray())
    $b.Dispose(); $ms.Dispose()
}

$icoPath = Join-Path $assetsDir 'app.ico'
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)            # reserved
$bw.Write([uint16]1)            # type: icon
$bw.Write([uint16]$sizes.Count) # image count

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngBlobs[$i].Length
    $dim = [byte]($(if ($s -ge 256) { 0 } else { $s }))   # 0 means 256
    $bw.Write($dim)             # width
    $bw.Write($dim)             # height
    $bw.Write([byte]0)          # palette count
    $bw.Write([byte]0)          # reserved
    $bw.Write([uint16]1)        # color planes
    $bw.Write([uint16]32)       # bits per pixel
    $bw.Write([uint32]$len)     # size of PNG data
    $bw.Write([uint32]$offset)  # offset
    $offset += $len
}
foreach ($blob in $pngBlobs) { $bw.Write($blob) }
$bw.Flush(); $bw.Dispose(); $fs.Dispose()

Write-Host "Wrote $icoPath ($((Get-Item $icoPath).Length) bytes) and app.png"