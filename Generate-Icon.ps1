param([Parameter(Mandatory=$true)][string] $OutputPath)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$bitmap = New-Object System.Drawing.Bitmap 64,64
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.Clear([System.Drawing.Color]::Transparent)
$blue = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(75,125,247))
$green = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(45,211,137))
$white = New-Object System.Drawing.Pen ([System.Drawing.Color]::White),4
$graphics.FillEllipse($blue,1,1,62,62)
$graphics.DrawRectangle($white,12,19,36,26)
$graphics.FillRectangle($green,16,23,28,18)
$graphics.FillRectangle($green,49,27,4,10)
$font = New-Object System.Drawing.Font -ArgumentList @('Segoe UI',12,[System.Drawing.FontStyle]::Bold,[System.Drawing.GraphicsUnit]::Pixel)
$graphics.DrawString('LQ',$font,[System.Drawing.Brushes]::White,21,25)
$handle = $bitmap.GetHicon()
$icon = [System.Drawing.Icon]::FromHandle($handle).Clone()
$stream = [System.IO.File]::Create($OutputPath)
$icon.Save($stream)
$stream.Dispose()
$icon.Dispose()
$graphics.Dispose()
$bitmap.Dispose()
