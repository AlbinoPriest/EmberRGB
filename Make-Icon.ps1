$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$folder = Join-Path $PSScriptRoot 'assets'
New-Item -ItemType Directory -Force $folder | Out-Null
$images = foreach ($size in @(16,32,48,64)) {
 $bitmap = [Drawing.Bitmap]::new($size,$size)
 $graphics = [Drawing.Graphics]::FromImage($bitmap)
 $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
 $graphics.Clear([Drawing.Color]::Transparent)
 $graphics.ScaleTransform($size/64.0,$size/64.0)
 $shape = [Drawing.Drawing2D.GraphicsPath]::new()
 $shape.AddArc(2,2,24,24,180,90)
 $shape.AddArc(38,2,24,24,270,90)
 $shape.AddArc(38,38,24,24,0,90)
 $shape.AddArc(2,38,24,24,90,90)
 $shape.CloseFigure()
 $coral = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(243,148,133))
 $graphics.FillPath($coral,$shape)
 $letter = [Drawing.Drawing2D.GraphicsPath]::new()
 $letter.AddLine(19,33,44,33)
 $letter.AddBezier(44,33,44,12,18,13,18,33)
 $letter.AddBezier(18,33,17,53,39,53,46,43)
 $pen = [Drawing.Pen]::new([Drawing.Color]::FromArgb(36,27,27),5)
 $pen.StartCap = $pen.EndCap = [Drawing.Drawing2D.LineCap]::Round
 $pen.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
 $graphics.DrawPath($pen,$letter)
 $memory = [IO.MemoryStream]::new()
 $bitmap.Save($memory,[Drawing.Imaging.ImageFormat]::Png)
 [pscustomobject]@{Size=$size;Bytes=$memory.ToArray()}
 $memory.Dispose(); $pen.Dispose(); $letter.Dispose(); $coral.Dispose(); $shape.Dispose(); $graphics.Dispose(); $bitmap.Dispose()
}
$file = [IO.File]::Create((Join-Path $folder 'EmberRGB.ico'))
$writer = [IO.BinaryWriter]::new($file)
try {
 $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$images.Count)
 $offset = 6 + 16*$images.Count
 foreach ($entry in $images) {
  $writer.Write([byte]$entry.Size); $writer.Write([byte]$entry.Size); $writer.Write([byte]0); $writer.Write([byte]0)
  $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]$entry.Bytes.Length); $writer.Write([uint32]$offset)
  $offset += $entry.Bytes.Length
 }
 foreach ($entry in $images) { $writer.Write([byte[]]$entry.Bytes) }
} finally { $writer.Dispose(); $file.Dispose() }
