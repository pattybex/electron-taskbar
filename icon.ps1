# Draws the app icon with icon.cs: Electron.ico, and docs\icon.png for the website.
Add-Type -AssemblyName PresentationCore, WindowsBase; Add-Type -Path "$PSScriptRoot\icon.cs"
function Draw([int]$n) {
  $px = [Ico]::Draw($n)
  if ($n -lt 256) { # the classic format, which every program can read: header, rows from the bottom up, empty mask
    $s = New-Object IO.MemoryStream; $q = New-Object IO.BinaryWriter $s
    foreach ($x in 40, $n, (2 * $n)) { $q.Write([int]$x) }; $q.Write([uint16]1); $q.Write([uint16]32); $q.Write((New-Object byte[] 24))
    for ($y = $n - 1; $y -ge 0; $y--) { $q.Write($px, $y * $n * 4, $n * 4) }
    $q.Write((New-Object byte[] ([Math]::Ceiling($n / 32) * 4 * $n))); return , $s.ToArray()
  }
  $r = [Windows.Media.Imaging.BitmapSource]::Create($n, $n, 96, 96, [Windows.Media.PixelFormats]::Bgra32, $null, $px, $n * 4)
  $e = New-Object Windows.Media.Imaging.PngBitmapEncoder; $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($r)); $s = New-Object IO.MemoryStream; $e.Save($s)
  , $s.ToArray()
}
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256; $pics = $sizes | ForEach-Object { , (Draw $_) }
$o = New-Object IO.MemoryStream; $b = New-Object IO.BinaryWriter $o
$b.Write([uint16]0); $b.Write([uint16]1); $b.Write([uint16]$sizes.Count); $at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) { $n = $sizes[$i] % 256; $b.Write([byte]$n); $b.Write([byte]$n); $b.Write([uint16]0); $b.Write([uint16]1); $b.Write([uint16]32); $b.Write([uint32]$pics[$i].Length); $b.Write([uint32]$at); $at += $pics[$i].Length }
foreach ($p in $pics) { $b.Write([byte[]]$p) }
[IO.File]::WriteAllBytes("$PSScriptRoot\Electron.ico", $o.ToArray()); [IO.File]::WriteAllBytes("$PSScriptRoot\docs\icon.png", $pics[8])
