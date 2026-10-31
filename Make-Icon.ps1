$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$folder = Join-Path $PSScriptRoot 'assets'
$brand = Join-Path $folder 'brand'
New-Item -ItemType Directory -Force $brand | Out-Null
$master = [IO.File]::ReadAllText((Join-Path $folder 'Lantern.svg'))
$coral = $master.Replace('#272521','#F39485').Replace('#C97854','#F39485')
$light = $master.Replace('#272521','#F1EDE8').Replace('#C97854','#F39485')
$mono = $master.Replace('#C97854','#272521')
foreach ($entry in @{ 'Lantern-coral.svg'=$coral; 'Lantern-light.svg'=$light; 'Lantern-monochrome.svg'=$mono; 'Lantern-white.svg'=$mono.Replace('#272521','#F1EDE8') }.GetEnumerator()) {
 [IO.File]::WriteAllText((Join-Path $brand $entry.Key),$entry.Value,[Text.UTF8Encoding]::new($false))
}
$sourceSvg = [xml]$master
$lockup = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 440 110" role="img" aria-label="EmberRGB"><g transform="translate(0 5)">' + $sourceSvg.DocumentElement.InnerXml + '</g><text x="119" y="76" fill="#272521" font-family="Georgia,serif" font-size="58">EmberRGB</text></svg>'
[IO.File]::WriteAllText((Join-Path $brand 'Lantern-lockup.svg'),$lockup,[Text.UTF8Encoding]::new($false))
function Render-Mark([int]$Size,[string]$Markup,[bool]$Tile) {
 $visual = [Windows.Media.DrawingVisual]::new()
 $drawing = $visual.RenderOpen()
 try {
  if ($Tile) { $drawing.DrawRoundedRectangle([Windows.Media.BrushConverter]::new().ConvertFromString('#17191C'),$null,[Windows.Rect]::new(0,0,$Size,$Size),$Size*.22,$Size*.22) }
  $scale = if($Tile){$Size*.72/100}else{$Size*.90/100}
  $inset = if($Tile){$Size*.14}else{$Size*.05}
  $drawing.PushTransform([Windows.Media.TranslateTransform]::new($inset,$inset))
  $drawing.PushTransform([Windows.Media.ScaleTransform]::new($scale,$scale))
  $svg = [xml]$Markup
  foreach($path in $svg.DocumentElement.ChildNodes | Where-Object { $_.LocalName -eq 'path' }) {
   $drawing.DrawGeometry([Windows.Media.BrushConverter]::new().ConvertFromString($path.GetAttribute('fill')),$null,[Windows.Media.Geometry]::Parse($path.GetAttribute('d')))
  }
  $drawing.Pop();$drawing.Pop()
 } finally { $drawing.Close() }
 $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size,$Size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
 $bitmap.Render($visual)
 $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
 $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
 $memory=[IO.MemoryStream]::new()
 try { $encoder.Save($memory);return ,$memory.ToArray() } finally { $memory.Dispose() }
}
function Write-Icon([string]$Path,$Images) {
 $file=[IO.File]::Create($Path);$writer=[IO.BinaryWriter]::new($file)
 try {
  $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$Images.Count)
  $offset=6+16*$Images.Count
  foreach($entry in $Images) {
   $dimension=if($entry.Size -eq 256){0}else{$entry.Size}
   $writer.Write([byte]$dimension);$writer.Write([byte]$dimension);$writer.Write([byte]0);$writer.Write([byte]0)
   $writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([uint32]$entry.Bytes.Length);$writer.Write([uint32]$offset)
   $offset+=$entry.Bytes.Length
  }
  foreach($entry in $Images){$writer.Write([byte[]]$entry.Bytes)}
 } finally {$writer.Dispose();$file.Dispose()}
}
$small=[IO.File]::ReadAllText((Join-Path $folder 'Lantern-small.svg'))
foreach($kind in @('app','tray')) {
 $images=@(foreach($size in @(16,20,24,32,48,64,128,256)) {
  $markup=if($kind -eq 'app'){if($size -le 24){$small.Replace('#F39485','#F1EDE8')}else{$light}}elseif($size -le 24){$small}else{$coral}
  $bytes=Render-Mark $size $markup ($kind -eq 'app')
  [IO.File]::WriteAllBytes((Join-Path $brand ("lantern-$kind-$size.png")),$bytes)
  [pscustomobject]@{Size=$size;Bytes=$bytes}
 })
 $name=if($kind -eq 'app'){'EmberRGB.ico'}else{'EmberRGB.Tray.ico'}
 Write-Icon (Join-Path $folder $name) $images
}
[IO.File]::WriteAllBytes((Join-Path $brand 'lantern-coral-512.png'),(Render-Mark 512 $coral $false))
