# Draws the app icon: Electron.ico, and docs\icon.png for the website.
Add-Type -AssemblyName PresentationCore, WindowsBase
function Draw([int]$n) {
  $v = New-Object Windows.Media.DrawingVisual; $dc = $v.RenderOpen()
  $g = { param($a, $b) $x = New-Object Windows.Media.LinearGradientBrush ([Windows.Media.ColorConverter]::ConvertFromString($a)), ([Windows.Media.ColorConverter]::ConvertFromString($b)), 90; $x }
  $small = $n -le 32
  $dc.PushTransform((New-Object Windows.Media.ScaleTransform ($n / 256), ($n / 256)))
  $m = if ($small) { 0 } else { 10 }; $w = 256 - 2 * $m
  $dc.DrawRoundedRectangle((& $g '#33373F' '#08090B'), $null, (New-Object Windows.Rect $m, $m, $w, $w), 58, 58)
  if (!$small) { $dc.DrawRoundedRectangle($null, (New-Object Windows.Media.Pen (& $g '#66FFFFFF' '#0DFFFFFF'), 3), (New-Object Windows.Rect ($m + 1.5), ($m + 1.5), ($w - 3), ($w - 3)), 56.5, 56.5) }
  $k = if ($small) { 1.2 } else { 1 } # bolder where there are few pixels
  $dc.PushTransform((New-Object Windows.Media.ScaleTransform $k, $k, 128, 122))
  # the bar, its water pulled up in the middle
  $bar = [Windows.Media.Geometry]::Parse('M60,146 L104,146 C130,146 139,136 147,119 C153,106 173,106 179,119 C185,133 188,146 200,148 A28,28 0 0 1 196,202 L60,202 A28,28 0 0 1 60,146 Z')
  $dc.DrawGeometry((& $g '#FFFFFF' '#C3CAD6'), $null, $bar)
  # the drop that has just left it
  $drop = New-Object Windows.Media.RadialGradientBrush; $drop.GradientOrigin = '0.35,0.28'; $drop.Center = '0.5,0.5'
  foreach ($s in @('#FFFFFF', 0), @('#DCEBFF', .55), @('#7DB4FF', 1)) { $drop.GradientStops.Add((New-Object Windows.Media.GradientStop ([Windows.Media.ColorConverter]::ConvertFromString($s[0])), $s[1])) }
  $dc.DrawEllipse($drop, $null, (New-Object Windows.Point 163, 68), 27, 27)
  if ($n -gt 24) { foreach ($x in 66, 102, 138) { $dc.DrawRoundedRectangle((& $g '#30343C' '#15171B'), $null, (New-Object Windows.Rect ($x - 11), 163, 22, 22), 7, 7) } } # apps
  $dc.Pop(); $dc.Pop(); $dc.Close()
  $r = New-Object Windows.Media.Imaging.RenderTargetBitmap $n, $n, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32); $r.Render($v)
  if ($n -lt 256) { # the classic format, which every program can read: header, rows from the bottom up, empty mask
    $f = New-Object Windows.Media.Imaging.FormatConvertedBitmap $r, ([Windows.Media.PixelFormats]::Bgra32), $null, 0
    $px = New-Object byte[] ($n * $n * 4); $f.CopyPixels($px, $n * 4, 0); $s = New-Object IO.MemoryStream; $q = New-Object IO.BinaryWriter $s
    foreach ($x in 40, $n, (2 * $n)) { $q.Write([int]$x) }; $q.Write([uint16]1); $q.Write([uint16]32); $q.Write((New-Object byte[] 24))
    for ($y = $n - 1; $y -ge 0; $y--) { $q.Write($px, $y * $n * 4, $n * 4) }
    $q.Write((New-Object byte[] ([Math]::Ceiling($n / 32) * 4 * $n))); return , $s.ToArray()
  }
  $e = New-Object Windows.Media.Imaging.PngBitmapEncoder; $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($r)); $s = New-Object IO.MemoryStream; $e.Save($s)
  , $s.ToArray()
}
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256; $pics = $sizes | ForEach-Object { , (Draw $_) }
$o = New-Object IO.MemoryStream; $b = New-Object IO.BinaryWriter $o
$b.Write([uint16]0); $b.Write([uint16]1); $b.Write([uint16]$sizes.Count); $at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) { $n = $sizes[$i] % 256; $b.Write([byte]$n); $b.Write([byte]$n); $b.Write([uint16]0); $b.Write([uint16]1); $b.Write([uint16]32); $b.Write([uint32]$pics[$i].Length); $b.Write([uint32]$at); $at += $pics[$i].Length }
foreach ($p in $pics) { $b.Write([byte[]]$p) }
[IO.File]::WriteAllBytes("$PSScriptRoot\Electron.ico", $o.ToArray()); [IO.File]::WriteAllBytes("$PSScriptRoot\docs\icon.png", $pics[8])
