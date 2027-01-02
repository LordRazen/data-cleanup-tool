# Self test. Works only with generated pictures in a new temp folder and shows no window, except briefly in the full screen test.
# Normally started by Check.ps1. -Part: All, Core, Ui or names of Ui sections with commas between them, for example Keys,Tidy.
# Every section starts with the same state (picture folder open, six folders with keys), needs no other section and can run at the same time as the others.
param([string]$VideoFolder, [string]$ShotFolder, [string]$Part = 'All', [string]$Exe = (Join-Path $PSScriptRoot '..\bin\PhotoSorter.exe'))
$sections = 'Basics', 'Folders', 'Keys', 'Similar', 'Dissolve', 'Cleanup', 'Reference', 'View', 'Tidy'
$parts = $Part -split ','; if ($parts | Where-Object { $_ -notin (@('All', 'Core', 'Ui') + $sections) }) { throw "Unknown part: $Part" }
function Test-Section($Name) { [bool]($parts | Where-Object { $_ -in 'All', 'Ui', $Name }) }
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
$script:failed = 0
function Assert-That($Name, $Condition) {
    if ($Condition) { Write-Output "PASS  $Name" } else { $script:failed++; Write-Output "FAIL  $Name"; if ($w -is [Windows.Window]) { Write-Output ("      message: " + $w.FindName("ToastText").Text) } }
}
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Drawing
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$root = Join-Path ([IO.Path]::GetTempPath()) ('PhotoSorterTest_' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$photos = Join-Path $root 'Fotos'
New-Item -ItemType Directory $photos, (Join-Path $photos 'Urlaub 2024'), (Join-Path $photos 'Handy') | Out-Null
[PhotoSorter.Core.Settings]::DataFolder = Join-Path $root 'data'

function New-Picture($Path, $W, $H, $Seed) {
    $r = New-Object Random $Seed
    $b = New-Object Drawing.Bitmap $W, $H
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
    $sky = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Rectangle 0, 0, $W, $H), ([Drawing.Color]::FromArgb($r.Next(40, 120), $r.Next(90, 170), $r.Next(170, 240))), ([Drawing.Color]::FromArgb(250, $r.Next(170, 220), $r.Next(120, 180))), 90
    $g.FillRectangle($sky, 0, 0, $W, $H)
    $g.FillEllipse([Drawing.Brushes]::LightYellow, $r.Next(0, [int]($W * .7)), [int]($H * .15), [int]($H * .15), [int]($H * .15))
    for ($i = 0; $i -lt 4; $i++) {
        $c = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(40 + 18 * (3 - $i), 70 + 22 * (3 - $i), 60 + 20 * (3 - $i)))
        $y = $H * (.5 + .12 * $i)
        $pts = @([Drawing.PointF]::new(0, $H)) + (0..6 | ForEach-Object { [Drawing.PointF]::new($W * $_ / 6, $y - $r.Next(0, [int]($H * .2))) }) + @([Drawing.PointF]::new($W, $H))
        $g.FillPolygon($c, [Drawing.PointF[]]$pts)
    }
    $g.FillRectangle([Drawing.Brushes]::Red, 0, 0, [int]($W / 10), [int]($H / 10)) # marks top left
    $g.Dispose(); $fmt = 'Jpeg'; if ($Path -like '*.png') { $fmt = 'Png' }
    $b.Save($Path, [Drawing.Imaging.ImageFormat]::$fmt); $b.Dispose()
}
# A house and a level horizon, photographed so that the picture has to be turned clockwise by $Deg
function New-Tilted($Path, $Deg) {
    $b = New-Object Drawing.Bitmap 1000, 700; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::SkyBlue)
    $g.TranslateTransform(500, 350); $g.RotateTransform(-$Deg)
    $g.FillRectangle([Drawing.Brushes]::SeaGreen, -900, 60, 1800, 900); $g.FillRectangle([Drawing.Brushes]::Beige, -200, -180, 330, 300)
    foreach ($x in -160, -50, 60) { $g.FillRectangle([Drawing.Brushes]::DarkSlateGray, $x, -120, 40, 70) }
    $g.Dispose(); $b.Save($Path, [Drawing.Imaging.ImageFormat]::Jpeg); $b.Dispose()
}
function Get-RedCorner($Path) {
    $b = [PhotoSorter.Core.ImageTools]::Load($Path, 4000)
    $f = New-Object Windows.Media.Imaging.FormatConvertedBitmap $b, ([Windows.Media.PixelFormats]::Bgra32), $null, 0
    foreach ($c in @(@('TL', 5, 5), @('TR', ($f.PixelWidth - 6), 5), @('BR', ($f.PixelWidth - 6), ($f.PixelHeight - 6)), @('BL', 5, ($f.PixelHeight - 6)))) {
        $px = New-Object byte[] 4
        $f.CopyPixels((New-Object Windows.Int32Rect $c[1], $c[2], 1, 1), $px, 4, 0)
        if ($px[2] -gt 200 -and $px[1] -lt 60 -and $px[0] -lt 60) { return $c[0] }
    }
    'none'
}
function Get-Pixels($Path) {
    $b = [PhotoSorter.Core.ImageTools]::Load($Path, 9000); $n = $b.PixelWidth * $b.Format.BitsPerPixel / 8; $px = New-Object byte[] ($n * $b.PixelHeight); $b.CopyPixels($px, $n, 0); [Convert]::ToBase64String($px)
}
# Reads without disturbing the program: a file that is open the usual way cannot be moved.
function Read-Shared($Path) {
    $fs = New-Object IO.FileStream $Path, 'Open', 'Read', 'ReadWrite, Delete'
    try { $ms = New-Object IO.MemoryStream; $fs.CopyTo($ms); [BitConverter]::ToString($ms.ToArray()) } finally { $fs.Close() }
}
function Get-Bytes($Path) { [Convert]::ToBase64String([IO.File]::ReadAllBytes($Path)) }
function Save-Oriented($From, $To, [int]$Orientation) {
    $src = [Windows.Media.Imaging.BitmapFrame]::Create([Uri]$From, 'None', 'OnLoad'); $m = New-Object Windows.Media.Imaging.BitmapMetadata 'jpg'
    $m.DateTaken = '2023-07-08 09:10:11'; $m.CameraModel = 'TestCam'; if ($Orientation) { $m.SetQuery('/app1/ifd/{ushort=274}', [uint16]$Orientation) }
    $enc = New-Object Windows.Media.Imaging.JpegBitmapEncoder; $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($src, $null, $m, $null))
    $fs = [IO.File]::Create($To); $enc.Save($fs); $fs.Close()
}
function List([string[]]$Items) { , [string[]]$Items }

$tools = [PhotoSorter.Core.ImageTools]; $ops = [PhotoSorter.Core.FileOps]
try {
    if ($parts | Where-Object { $_ -in 'All', 'Core' }) {
    # --- default order: date taken, oldest first. Files of older versions always held the old default, a later choice is kept
    $sf = Join-Path $root 'data\settings.json'; New-Item -ItemType Directory (Split-Path $sf) -Force | Out-Null
    $s = [PhotoSorter.Core.Settings]::Load(); Assert-That 'New settings: date taken, ascending' ($s.SortBy -eq 1 -and -not $s.SortDescending)
    [IO.File]::WriteAllText($sf, '{"LastFolder":"C:\\x","SortDescending":false,"SortIndex":0}'); $s = [PhotoSorter.Core.Settings]::Load()
    Assert-That 'Older settings get the new order and keep the rest' ($s.SortBy -eq 1 -and -not $s.SortDescending -and $s.LastFolder -eq 'C:\x')
    $s.SortBy = 0; $s.SortDescending = $true; $s.Save(); $s = [PhotoSorter.Core.Settings]::Load(); Assert-That 'A chosen order is kept' ($s.SortBy -eq 0 -and $s.SortDescending); Remove-Item $sf

    # --- rotation: only the display is turned, never the file
    $views = [PhotoSorter.Core.ViewTurns]; $a = Join-Path $root 'a.jpg'; New-Picture $a 640 400 1; $old = [DateTime]'2020-05-06 07:08:09'
    (Get-Item $a).LastWriteTime = $old; (Get-Item $a).CreationTime = $old; $orig = Get-Bytes $a
    Assert-That 'JPEG start: marker top left' ((Get-RedCorner $a) -eq 'TL')
    foreach ($c in 'TR', 'BR', 'BL', 'TL', 'TR') { $op = $ops::Rotate((List $a), 1); $d = $tools::ReadDetails($a); Assert-That "Shown clockwise -> $c" ((Get-RedCorner $a) -eq $c -and ($d.Width -eq 400) -eq ($c -in 'TR', 'BL')) }
    Assert-That 'File untouched by turning' ((Get-Bytes $a) -eq $orig -and (Get-Item $a).LastWriteTime -eq $old -and (Get-Item $a).CreationTime -eq $old)
    Copy-Item $a (Join-Path $root 'a-copy.jpg'); Assert-That 'Turned view survives copy and new name' ((Get-RedCorner (Join-Path $root 'a-copy.jpg')) -eq 'TR')
    Assert-That 'Turned view is saved' (@(Get-Content (Join-Path $root 'data\views.txt')).Count -eq 1)
    [void]$ops::Undo($op); Assert-That 'Undo turns the view back' ((Get-RedCorner $a) -eq 'TL' -and $views::Get($a) -eq 0)
    $op = $ops::Rotate((List $a), 3); Assert-That 'Shown counterclockwise -> BL' ((Get-RedCorner $a) -eq 'BL'); [void]$ops::Undo($op)

    # --- straightening: found from lines or the sensor of an iPhone, as a copy
    $hz = [PhotoSorter.Core.Horizon]; $t = Join-Path $root 't.jpg'; $off = @()
    foreach ($deg in -6, -2.5, 0, 1.3, 4) { New-Tilted $t $deg; $r = $hz::Find($t); $off += if ($null -eq $r.Angle) { 'none' } else { [Math]::Round([Math]::Abs($r.Angle - $deg), 2) } }
    Assert-That "Tilt is found to 0.3 degrees: $off" (-not ($off | Where-Object { $_ -is [string] -or $_ -gt 0.3 }))
    New-Tilted "$root\t0.jpg" 4; Save-Oriented "$root\t0.jpg" $t 6; (Get-Item $t).LastWriteTime = $old; $was = Get-Bytes $t; $wide = $tools::Load($t, 2000); $r0 = $hz::Find($t).Angle; $op = $ops::Straighten((List $t)); $made = "$root\t (rotated).jpg"
    $now = $tools::Load($made, 2000); $again = $hz::Find($made).Angle; $md = $tools::ReadDetails($made)
    Assert-That "Straightened copy is level, smaller and of the same shape: $r0 $again $($op.Errors)" ([Math]::Abs($again) -lt 0.3 -and $now.PixelWidth -lt $wide.PixelWidth -and $now.PixelHeight -gt $now.PixelWidth -and [Math]::Abs($now.PixelWidth / $now.PixelHeight - $wide.PixelWidth / $wide.PixelHeight) -lt 0.02)
    Assert-That 'Original untouched, copy keeps camera and dates and is stored upright' ((Get-Bytes $t) -eq $was -and $md.Camera -eq 'TestCam' -and $md.Taken -eq [DateTime]'2023-07-08 09:10:11' -and (Get-Item $made).LastWriteTime -eq $old -and $tools::StoredOrientation($made) -eq 1 -and $op.Label -like 'Kopie*t (rotated).jpg*nach *')
    # a colour profile of its own, although EXIF says sRGB
    $ps = (New-Object Windows.Media.ColorContext ([Windows.Media.PixelFormats]::Bgr24)).OpenProfileStream(); $pm = New-Object IO.MemoryStream; $ps.CopyTo($pm); $ps.Close(); $l1 = [Text.Encoding]::GetEncoding(28591); [IO.File]::WriteAllBytes("$root\x.icc", $l1.GetBytes($l1.GetString($pm.ToArray()).Replace('sRGB', 'xRGB')))
    $cs = [Windows.Media.Imaging.BitmapFrame]::Create([Uri]::new("$root\t0.jpg"), 'None', 'OnLoad'); $cm = New-Object Windows.Media.Imaging.BitmapMetadata 'jpg'; $cm.SetQuery('/app1/ifd/exif/{ushort=40961}', [uint16]1)
    $cl = New-Object 'Collections.Generic.List[Windows.Media.ColorContext]'; $cl.Add((New-Object Windows.Media.ColorContext ([Uri]::new("$root\x.icc")))); $ce = New-Object Windows.Media.Imaging.JpegBitmapEncoder; $ce.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($cs, $null, $cm, (New-Object 'Collections.ObjectModel.ReadOnlyCollection[Windows.Media.ColorContext]' (, $cl))))
    $cf = [IO.File]::Create("$root\icc.jpg"); $ce.Save($cf); $cf.Close(); [void]$ops::Straighten((List "$root\icc.jpg")); Assert-That 'The colour profile is kept' ($l1.GetString([IO.File]::ReadAllBytes("$root\icc.jpg")).Contains('xRGB') -and $l1.GetString([IO.File]::ReadAllBytes("$root\icc (rotated).jpg")).Contains('xRGB'))
    $two = $ops::Straighten((List $t)); Assert-That 'A second copy gets a number' ((Test-Path "$root\t (rotated)_2.jpg") -and (Test-Path $made)); [void]$ops::Undo($two)
    [IO.File]::AppendAllText($made, 'x'); $kept = $ops::Undo($op); Assert-That 'Undo keeps a copy that was changed' ((Test-Path $made) -and $kept.Errors.Count -eq 1); Remove-Item -LiteralPath $made
    $op = $ops::Straighten((List $t)); [void]$ops::Undo($op); Assert-That 'Undo removes the copy only' (-not (Test-Path $made) -and -not (Test-Path "$root\t (rotated)_2.jpg") -and (Get-Bytes $t) -eq $was)
    $pn = Join-Path $root 'p.png'; $bm = [Drawing.Image]::FromFile("$root\t0.jpg"); $bm.Save($pn, [Drawing.Imaging.ImageFormat]::Png); $bm.Dispose(); [void]$ops::Straighten((List $pn)); Assert-That 'PNG stays PNG' ([IO.File]::ReadAllBytes("$root\p (rotated).png")[1] -eq 80); New-Tilted $t 4
    $white = New-Object byte[] 120000; for ($i = 0; $i -lt 120000; $i++) { $white[$i] = 255 }; $flatPic = [Windows.Media.Imaging.BitmapSource]::Create(400, 300, 96, 96, [Windows.Media.PixelFormats]::Gray8, $null, $white, 400)
    $cut = New-Object Windows.Media.Imaging.FormatConvertedBitmap ($hz::Straighten($flatPic, 7)), ([Windows.Media.PixelFormats]::Gray8), $null, 0; $px = New-Object byte[] ($cut.PixelWidth * $cut.PixelHeight); $cut.CopyPixels($px, $cut.PixelWidth, 0)
    Assert-That 'No empty corners' (($px | Measure-Object -Minimum).Minimum -ge 250)
    Assert-That 'Without lines and sensor nothing is guessed' ($null -eq $hz::Find($flatPic, $null).Angle -and $hz::Find($flatPic, 2).Angle -eq 2 -and $null -eq $hz::Find($flatPic, 9).Angle)
    # the note of an iPhone with the direction of gravity: 0.05, -1, 0.02
    $be = { param([int64]$v, $n) for ($i = $n - 1; $i -ge 0; $i--) { [byte](($v -shr (8 * $i)) -band 255) } }; $asc = { param($s) [Text.Encoding]::ASCII.GetBytes($s) }
    $note = [byte[]]((& $asc "Apple iOS`0") + 0, 1 + (& $asc 'MM') + (& $be 1 2) + (& $be 8 2) + (& $be 10 2) + (& $be 3 4) + (& $be 32 4) + (& $be 0 4)) + [byte[]]((& $be 5 4) + (& $be 100 4) + (& $be -1 4) + (& $be 1 4) + (& $be 2 4) + (& $be 100 4))
    $tiff = [byte[]]((& $asc 'MM') + (& $be 42 2) + (& $be 8 4) + (& $be 1 2) + (& $be 0x8769 2) + (& $be 4 2) + (& $be 1 4) + (& $be 26 4) + (& $be 0 4) + (& $be 1 2) + (& $be 0x927C 2) + (& $be 7 2) + (& $be $note.Length 4) + (& $be 44 4) + (& $be 0 4)) + $note
    $jpg = [IO.File]::ReadAllBytes($t); [IO.File]::WriteAllBytes("$root\note.jpg", [byte[]]($jpg[0..1] + 0xFF, 0xE1 + (& $be ($tiff.Length + 8) 2) + (& $asc "Exif`0`0") + $tiff + $jpg[2..($jpg.Length - 1)]))
    $gv = [PhotoSorter.Core.ExifTools]::Gravity("$root\note.jpg"); Assert-That "Sensor of an iPhone: $gv" ($gv -and [Math]::Abs($gv[0] - 0.05) -lt 0.001 -and $gv[1] -eq -1 -and [Math]::Abs($hz::Find("$root\note.jpg").Sensor - 2.86) -lt 0.02 -and $null -eq [PhotoSorter.Core.ExifTools]::Gravity($t))
    $op = $ops::Straighten((List "$root\note.jpg")); Assert-That 'The copy does not carry the old sensor value' ($op.Steps.Count -eq 1 -and $null -eq [PhotoSorter.Core.ExifTools]::Gravity("$root\note (rotated).jpg") -and [Math]::Abs($hz::Find("$root\note (rotated).jpg").Angle) -lt 0.3)

    $e = Join-Path $root 'e.jpg'; $seen = @(); $good = $true
    foreach ($o in 1..8) {
        Save-Oriented $a $e $o; $before = Get-Bytes $e; $d = $tools::ReadDetails($e); $seen += "$o=$(Get-RedCorner $e)"
        $good = $good -and $tools::StoredOrientation($e) -eq $o -and ($d.Width -eq 400) -eq ($o -ge 5) -and $d.Camera -eq 'TestCam' -and $d.Taken -eq [DateTime]'2023-07-08 09:10:11' -and (Get-Bytes $e) -eq $before
    }
    Assert-That 'All orientations are shown upright' ("$seen" -eq '1=TL 2=TR 3=BR 4=BL 5=TL 6=TR 7=BR 8=BL')
    Assert-That 'Displayed size, date and camera fit, file untouched' $good
    Save-Oriented $a $e 6; [void]$ops::Rotate((List $e), 1); Assert-That 'Own turn is added to the one of the camera' ((Get-RedCorner $e) -eq 'BR')
    Save-Oriented $a $e 0; Assert-That 'EXIF without orientation: shown as stored' ((Get-RedCorner $e) -eq 'TL')

    # similar pictures: the time between two pictures counts
    function New-Hash([uint64]$Bits, $Time) { $x = New-Object PhotoSorter.Core.PictureHash; $x.Right = $Bits; if ($Time) { $x.Taken = [DateTime]$Time }; $x }
    $h0 = New-Hash 0 '2024-05-01 12:00:00'; $bits = [uint64]0x3FFFFFFF # 30 of 128 places differ
    $diff = @('2024-05-01 12:00:02', '2024-05-01 11:59:00', '2024-05-01 12:10:00', '2024-05-01 13:00:00', '2025-01-01', $null | ForEach-Object { $h0.Difference((New-Hash $bits $_)) }) -join ','
    Assert-That 'Closer in time counts as more similar, unknown time is neutral' ($diff -eq '18,24,30,38,46,30')
    Assert-That 'Same picture never gets below zero' ($h0.Difference((New-Hash 0 '2024-05-01 12:00:01')) -eq 0); Assert-That 'Capture time is read' ([PhotoSorter.Core.PictureHash]::Of($e).Taken -eq [DateTime]'2023-07-08 09:10:11')

    $p = Join-Path $root 'p.png'; New-Picture $p 300 200 2; $before = Get-Bytes $p
    [void]$ops::Rotate((List $p), 1); Assert-That 'PNG shown turned, file untouched' ((Get-RedCorner $p) -eq 'TR' -and (Get-Bytes $p) -eq $before)
    $bad = Join-Path $root 'bad.jpg'; [IO.File]::WriteAllText($bad, 'this is not a picture')

    # --- real format of files with a wrong extension
    function New-Head($Name, [byte[]]$Bytes) { $f = Join-Path $root $Name; $b = New-Object byte[] 1200; [Array]::Copy($Bytes, $b, $Bytes.Length); [IO.File]::WriteAllBytes($f, $b); $f }
    $latin = [Text.Encoding]::GetEncoding(28591); $ts = New-Object byte[] 1000; 0..4 | ForEach-Object { $ts[$_ * 188] = 0x47 }
    foreach ($c in @(@('mp4', "`0`0`0$([char]0x18)ftypisom"), @('mov', "`0`0`0$([char]0x14)ftypqt  "), @('avi', 'RIFF1234AVI LIST'), @('3gp', "`0`0`0$([char]0x18)ftyp3gp4"), @('heic', "`0`0`0$([char]0x18)ftypheic"), @('mov', "`0`0`0$([char]0x8)wide`0`0`0`0mdat"))) {
        $f = New-Head 'fake.jpg' ($latin.GetBytes($c[1])); Assert-That "Content $($c[0]) recognized" ([PhotoSorter.Core.FileType]::BetterExtension($f) -eq ".$($c[0])")
    }
    Assert-That 'Content mts recognized' ([PhotoSorter.Core.FileType]::BetterExtension((New-Head 'fake.jpg' $ts)) -eq '.mts')
    Assert-That 'Content mkv recognized' ([PhotoSorter.Core.FileType]::BetterExtension((New-Head 'fake.jpg' ([byte[]](0x1A, 0x45, 0xDF, 0xA3)))) -eq '.mkv')
    Assert-That 'No suggestion for real, damaged and empty pictures' (-not [PhotoSorter.Core.FileType]::BetterExtension($a) -and -not [PhotoSorter.Core.FileType]::BetterExtension($bad) -and -not [PhotoSorter.Core.FileType]::BetterExtension((New-Head 'zero.jpg' ([byte[]]@(0)))))

    # --- move, conflict, undo
    $dst = Join-Path $root 'Ziel'; New-Item -ItemType Directory $dst | Out-Null
    [IO.File]::WriteAllText((Join-Path $dst 'x.jpg'), 'old'); $x = Join-Path $root 'x.jpg'; [IO.File]::WriteAllText($x, 'new')
    $op = $ops::MoveTo((List $x), $dst, 'test')
    Assert-That 'Conflict becomes _2, nothing overwritten' ([IO.File]::ReadAllText((Join-Path $dst 'x.jpg')) -eq 'old' -and [IO.File]::ReadAllText((Join-Path $dst 'x_2.jpg')) -eq 'new')
    [void]$ops::Undo($op); Assert-That 'Undo move' ([IO.File]::ReadAllText($x) -eq 'new' -and -not (Test-Path (Join-Path $dst 'x_2.jpg')))

    # --- everything back into the main folder
    $flat = Join-Path $root 'Flach'; New-Item -ItemType Directory (Join-Path $flat 'A\B\C'), (Join-Path $flat 'Leer\Leer2'), (Join-Path $flat '__ToDelete\Doublets'), (Join-Path $flat 'Mit\.versteckt') | Out-Null
    foreach ($f in 'x.jpg', 'A\x.jpg', 'A\B\C\x.jpg', '__ToDelete\Doublets\d.jpg', 'Mit\m.jpg', 'Mit\.versteckt\h.txt') { [IO.File]::WriteAllText((Join-Path $flat $f), $f) }
    [IO.File]::SetAttributes((Join-Path $flat 'Mit\.versteckt'), 'Directory,Hidden')
    $out = Join-Path $root 'Ausserhalb'; New-Item -ItemType Directory $out | Out-Null; [IO.File]::WriteAllText((Join-Path $out 'o.txt'), 'o'); cmd /c mklink /J (Join-Path $flat 'Link') $out | Out-Null
    function Get-Tree { try { (Get-ChildItem $flat -Recurse -Force | Sort-Object FullName | ForEach-Object { $_.FullName + '|' + $(if (-not $_.PSIsContainer) { Read-Shared $_.FullName }) }) -join "`n" } catch { "moving" } }
    $before = Get-Tree; $op = $ops::Flatten($flat)
    Assert-That 'Flatten moves all files, same names get a number' (((Get-ChildItem $flat -File | Sort-Object Name).Name -join ',') -eq 'd.jpg,m.jpg,x.jpg,x_2.jpg,x_3.jpg' -and [IO.File]::ReadAllText((Join-Path $flat 'x.jpg')) -eq 'x.jpg' -and $op.Errors.Count -eq 0)
    Assert-That 'Flatten keeps only links and folders with hidden folders' (((Get-ChildItem $flat -Directory | Sort-Object Name).Name -join ',') -eq 'Link,Mit' -and (Test-Path (Join-Path $flat 'Mit\.versteckt\h.txt')) -and (Test-Path (Join-Path $out 'o.txt')) -and $op.Label -match '1 Ordner bleibt')
    $back = $ops::Undo($op); Assert-That 'Undo flatten restores every folder and file' ((Get-Tree) -eq $before -and $back.Errors.Count -eq 0)
    [IO.Directory]::Delete((Join-Path $flat 'Link'))

    # --- rename: swap two names, then undo
    $n1 = Join-Path $dst '1.jpg'; $n2 = Join-Path $dst '2.jpg'; [IO.File]::WriteAllText($n1, 'one'); [IO.File]::WriteAllText($n2, 'two')
    $op = $ops::Rename((List $n1, $n2), (List '2.jpg', '1.jpg'))
    Assert-That 'Batch rename swaps names' ([IO.File]::ReadAllText($n1) -eq 'two' -and [IO.File]::ReadAllText($n2) -eq 'one')
    [void]$ops::Undo($op); Assert-That 'Undo batch rename' ([IO.File]::ReadAllText($n1) -eq 'one' -and [IO.File]::ReadAllText($n2) -eq 'two')
    $op = $ops::Rename((List $n1), (List '1.JPG')); Assert-That 'Rename case only' ((Get-ChildItem $dst).Name -ccontains '1.JPG')
    # video header with a rotation matrix: ftyp, mdat, moov(trak(tkhd, mdia(hdlr)))
    function New-Box([string]$Type, [byte[]]$Data) { $n = $Data.Length + 8; , [byte[]](@(($n -shr 24), (($n -shr 16) -band 255), (($n -shr 8) -band 255), ($n -band 255)) + [Text.Encoding]::ASCII.GetBytes($Type) + $Data) }
    foreach ($version in 0, 1) {
        $ok = $true; $skip = if ($version) { 52 } else { 40 }; $mp4 = Join-Path $root "v$version.mp4"
        foreach ($turn in 0..3) {
            $tk = New-Object byte[] ($skip + 44); $tk[0] = $version; $tk[$skip + 32] = 0x40; $tk[$skip + 36] = 2; $tk[$skip + 37] = 0x80; $tk[$skip + 40] = 1; $tk[$skip + 41] = 0x68
            # a, b, c, d of the matrix as 16.16 numbers
            $k = 0; foreach ($v in @(@(1, 0, 0, 1), @(0, 1, -1, 0), @(-1, 0, 0, -1), @(0, -1, 1, 0))[$turn]) { $at = $skip + (0, 4, 12, 16)[$k++]; if ($v -eq 1) { $tk[$at + 1] = 1 } elseif ($v -eq -1) { $tk[$at] = 255; $tk[$at + 1] = 255 } }
            $hd = [byte[]]((New-Object byte[] 8) + [Text.Encoding]::ASCII.GetBytes('vide') + (New-Object byte[] 13))
            $trak = New-Box 'trak' ([byte[]]((New-Box 'tkhd' $tk) + (New-Box 'mdia' (New-Box 'hdlr' $hd))))
            [IO.File]::WriteAllBytes($mp4, [byte[]]((New-Box 'ftyp' (New-Object byte[] 8)) + (New-Box 'mdat' (New-Object byte[] 50)) + (New-Box 'moov' $trak)))
            $d = $tools::ReadDetails($mp4); $ok = $ok -and $tools::ShownTurns($mp4) -eq $turn -and $d.Width -eq (640, 360)[$turn % 2]
        }
        Assert-That "Video header v$version is shown upright" $ok
    }
    # iPhone videos: pairs by number, only of the same kind, checked with the time Apple writes into the file
    function New-Clip($Name, $Time, $Format = 'avc1') { $bytes = { param($s) [Text.Encoding]::ASCII.GetBytes($s) }
        $stsd = New-Box 'stsd' ([byte[]]((New-Object byte[] 12) + (& $bytes $Format) + (New-Object byte[] 20))); $trak = New-Box 'trak' (New-Box 'mdia' (New-Box 'minf' (New-Box 'stbl' $stsd)))
        [IO.File]::WriteAllBytes((Join-Path $root $Name), [byte[]]((New-Box 'ftyp' (New-Object byte[] 8)) + (New-Box 'moov' ([byte[]]($trak + (New-Box 'meta' (& $bytes "com.apple.quicktime.creationdate $Time"))))))); Join-Path $root $Name }
    $c1 = New-Clip 'IMG_3001.MOV' '2026-10-19T17:55:31+0900' 'hvc1'; $c2 = New-Clip 'IMG_E3001.MOV' '2026-10-19T17:55:31+0900'; $c3 = New-Clip 'IMG_E3002.MOV' '2024-01-02T03:04:05+0900'
    $ep = [PhotoSorter.Core.EditedPairs]; Assert-That 'Edited videos: same capture time fits, another one does not' ($ep::Fits($c1, $c2) -and -not $ep::Fits($c1, $c3))
    Assert-That 'Edited pairs are of the same kind' ((($ep::In((List 'a\IMG_1.x', 'a\IMG_3001.MOV', 'a\IMG_E3001.JPG', 'a\IMG_3001.HEIC', 'a\IMG_3002.MOV', 'a\IMG_E3002.mov')) | ForEach-Object { "$($_.Key)>$($_.Value)" }) -join ',') -eq 'a\IMG_3001.HEIC>a\IMG_E3001.JPG,a\IMG_3002.MOV>a\IMG_E3002.mov')
    Assert-That 'HEVC is recognized' ([PhotoSorter.Core.VideoFile]::IsHevc($c1) -and -not [PhotoSorter.Core.VideoFile]::IsHevc($c2))
    Assert-That 'Only pictures can be turned' (-not $tools::CanRotate('x.MOV') -and -not $tools::CanRotate('x.avi') -and -not $tools::CanRotate('x.pdf') -and $tools::CanRotate('x.jpg') -and $tools::CanRotate('x.heic') -and $tools::CanRotate('x.arw'))
    Assert-That 'Invalid names rejected' ($ops::CheckName('a:b') -and $ops::CheckName('CON') -and $ops::CheckName('') -and -not $ops::CheckName('Oma am See'))

    }
    if ($Part -ne 'Core') {
    # --- user interface, rendered without a visible window
    1..40 | ForEach-Object { $s = @(@(900, 600), @(600, 900), @(1000, 560))[$_ % 3]; New-Picture (Join-Path $photos ('IMG_{0:0000}.jpg' -f $_)) $s[0] $s[1] $_ }
    # Not PhotoSorter.App: its start would open a second, real window that overwrites the settings of the tested one.
    $app = New-Object Windows.Application; $app.ShutdownMode = 'OnExplicitShutdown'
    $app.Resources.MergedDictionaries.Add([Windows.Application]::LoadComponent([Uri]::new('/PhotoSorter;component/src/Theme.xaml', [UriKind]::Relative)))
    # An unexpected error is a failed test, not a message box that nobody closes.
    $app.add_DispatcherUnhandledException({ $_.Handled = $true; $script:failed++; Write-Host "FAIL  Unexpected error"; ("$($_.Exception)" -split '\r?\n' | Select-Object -First 12) | ForEach-Object { Write-Host "      $_" } })
    function Wait-Ui([int]$Ms) {
        $frame = New-Object Windows.Threading.DispatcherFrame
        $timer = New-Object Windows.Threading.DispatcherTimer; $timer.Interval = [TimeSpan]::FromMilliseconds($Ms)
        $timer.add_Tick({ $timer.Stop(); $frame.Continue = $false }.GetNewClosure()); $timer.Start()
        [Windows.Threading.Dispatcher]::PushFrame($frame)
    }
    # Without this, code after an await would continue on a worker thread.
    [Threading.SynchronizationContext]::SetSynchronizationContext((New-Object Windows.Threading.DispatcherSynchronizationContext))
    function Wait-For([scriptblock]$Condition) {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        while (-not (& $Condition) -and $clock.ElapsedMilliseconds -lt 6000) { Wait-Ui 30 }
        Wait-Ui 150
    }
    function Get-Count($Path) { if (Test-Path $Path) { @(Get-ChildItem $Path -Recurse -File).Count } else { 0 } }
    function Save-Shot($Window, $Name) {
        if (-not $ShotFolder) { return }
        $v = $Window.Content; $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap ([int]$v.ActualWidth), ([int]$v.ActualHeight), 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
        $dv = New-Object Windows.Media.DrawingVisual; $dc = $dv.RenderOpen()
        $rect = New-Object Windows.Rect 0, 0, $v.ActualWidth, $v.ActualHeight
        $dc.DrawRectangle($Window.Background, $null, $rect); $dc.DrawRectangle((New-Object Windows.Media.VisualBrush $v), $null, $rect); $dc.Close()
        $bmp.Render($dv); $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder; $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
        $fs = [IO.File]::Create((Join-Path $ShotFolder $Name)); $enc.Save($fs); $fs.Close()
    }
    function Show-Hidden($Window) { $Window.ShowActivated = $false; $Window.ShowInTaskbar = $false; $Window.WindowStartupLocation = 'Manual'; $Window.Left = -6000; $Window.Top = 0; $Window.Show() }

    $w = New-Object PhotoSorter.MainWindow; Show-Hidden $w; Wait-Ui 300
    # The other tests count on the order by name: their files are written within milliseconds, by date the order would be random.
    $sortBox = $w.FindName('SortBox'); $sortAtStart = $sortBox.SelectedIndex; $sortBox.SelectedIndex = 0
    if (Test-Section 'Basics') { Save-Shot $w '1-start.png' }
    $w.OpenRoot($photos); 
    $grid = $w.FindName('PhotoGrid')
    Wait-For { $grid.Items.Count -eq 40 }; Wait-For { $grid.Items[11].Thumb -and $w.FindName('Preview').Source }
    Assert-That 'Grid lists 40 pictures' ($grid.Items.Count -eq 40)
    if (Test-Section 'Basics') { Save-Shot $w '2-grid.png' }
    $none = [Windows.Input.ModifierKeys]::None
    function Get-Keys { ($w.FindName('Tree').Items[0].Children | Where-Object { $_.Key -match '^\d' } | Sort-Object { [int]$_.Key } | ForEach-Object { $_.Name }) -join ',' }
    Assert-That 'Folders get no keys by themselves' (-not (Get-Keys) -and @(Get-ChildItem $photos -Directory).Count -eq 2)
    $set = $w.GetType().GetField('settings', [Reflection.BindingFlags]'NonPublic,Instance').GetValue($w)
    [void]$w.HandleKey('D1', $none); Wait-Ui 200; Assert-That 'Key 1 without target does nothing' ($grid.Items.Count -eq 40)
    # --- shared by all sections
    # the delete key would take the open folder, not files
    function Test-FolderKeys { $w.GetType().GetProperty('CanDeleteOpenFolder', [Reflection.BindingFlags]'Instance,NonPublic,Public').GetValue($w) }
    $ctrl = [Windows.Input.ModifierKeys]::Control
    $link = $w.FindName('OriginalLink'); $pressLink = { $link.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
    $flags = [Reflection.BindingFlags]'Instance,NonPublic'
    function Find-Star($Node) {
        for ($i = 0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($Node); $i++) {
            $c = [Windows.Media.VisualTreeHelper]::GetChild($Node, $i)
            if ($c -is [Windows.Controls.Button]) { return $c }
            $hit = Find-Star $c; if ($hit) { return $hit }
        }
    }
    function Push-Star($Button) { $Button.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
    function Invoke-Handler($Name, $Source, $Arg) { [void]$w.GetType().GetMethod($Name, $flags).Invoke($w, [object[]]@($Source.PSObject.BaseObject, $Arg.PSObject.BaseObject)) }
    function New-Drop($Format, $Data, $Source) {
        $ctor = [Windows.DragEventArgs].GetConstructors($flags)[0]
        $e = $ctor.Invoke([object[]]@([Windows.DataObject]::new($Format, [object]$Data), [Windows.DragDropKeyStates]::None, [Windows.DragDropEffects]::Move, $Source.PSObject.BaseObject, [Windows.Point]::new(1, 1)))
        $e.RoutedEvent = [Windows.DragDrop]::DropEvent; $e.Source = $Source; $e
    }
    function Get-Node($Name) { $w.FindName('Tree').Items[0].Loaded() | Where-Object { $_.Name -eq $Name } | Select-Object -First 1 }
    # With a main folder only its first level opens by itself. Tests that need a folder further down open the tree like the menu does.
    function Open-All { [void]$w.GetType().GetMethod('OpenBelow', [Reflection.BindingFlags]'NonPublic,Instance').Invoke($w, [object[]]@(,$w.FindName('Tree').Items[0])); Wait-Ui 200 }
    function Get-Visual($Node) { $v = New-Object Windows.Controls.TextBlock; $v.DataContext = $Node; $v }
    $tree = $w.FindName('Tree'); $strip = $w.FindName('Strip'); $shift = [Windows.Input.ModifierKeys]::Shift
    function Push-Folder($Name, $Clicks = 1) {
        # The program reads the real keyboard: someone typing meanwhile would make this a click with Ctrl.
        Wait-For { [Windows.Input.Keyboard]::Modifiers -eq $none }
        $visual = Get-Visual (Get-Node $Name)
        foreach ($step in 'Down', 'Up') {
            $m = New-Object Windows.Input.MouseButtonEventArgs ([Windows.Input.InputManager]::Current.PrimaryMouseDevice), 0, 'Left'
            [Windows.Input.MouseButtonEventArgs].GetField('_count', [Reflection.BindingFlags]'NonPublic,Instance').SetValue($m, $Clicks)
            $m.RoutedEvent = [Windows.UIElement]::"PreviewMouseLeftButton${step}Event"; $m.Source = $visual; Invoke-Handler "OnTreeMouse$step" $tree $m
        }
    }
    function Confirm-Delete($Path, $Button) { $script:asked = ''; $ct = New-Object Windows.Threading.DispatcherTimer; $ct.Interval = [TimeSpan]::FromMilliseconds(30)
        $ct.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.ConfirmDialog] -and $_.IsLoaded } | Select-Object -First 1; if ($d) { $ct.Stop(); $script:asked = "$($d.FindName('Yes').Content)/$($d.FindName('No').Content)/$($d.FindName('No').IsDefault)"; Save-Shot $d '44-delete-forever.png'; $d.FindName($Button).RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); if ($Button -eq 'No') { $d.Close() } } })
        $ct.Start(); $w.DeleteFolder($Path); Wait-Ui 300; $ct.Stop() }
    # Answers the question for favourites. $fav.Text stays empty if nothing was asked.
    $fav = @{ Text = '' }
    function Use-FavoriteQuestion($Button, [scriptblock]$Do) { $fav.Text = ''; $qt = New-Object Windows.Threading.DispatcherTimer; $qt.Interval = [TimeSpan]::FromMilliseconds(30)
        $qt.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.ConfirmDialog] -and $_.IsLoaded } | Select-Object -First 1; if ($d) { $qt.Stop(); $fav.Text = "$($d.FindName('Heading').Text) $($d.FindName('Explanation').Text)"; $fav.Chosen = $d.FindName('Yes').IsDefault -and -not $d.FindName('No').IsDefault -and $d.FindName('No').IsCancel -and [Windows.Input.FocusManager]::GetFocusedElement($d) -eq $d.FindName('Yes'); Save-Shot $d '45-delete-favourite.png'; if ($Button -eq 'No') { $d.Close() } else { $d.FindName('Yes').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) } } })
        $qt.Start(); & $Do; Wait-Ui 200; $qt.Stop() }
    $state = @{ Ok = $null }
    function Use-Dialog([string]$Text, [scriptblock]$Open) {
        $state.Ok = $null
        $timer = New-Object Windows.Threading.DispatcherTimer; $timer.Interval = [TimeSpan]::FromMilliseconds(30)
        $timer.add_Tick({
            $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.NewFolderDialog] -and $_.IsLoaded } | Select-Object -First 1
            if (-not $d) { return }
            $timer.Stop(); $in = $d.FindName('Input'); $ok = $d.FindName('Ok'); $state.Marked = $in.SelectedText; $state.Enter = $ok.IsDefault; if ($Text) { $in.Text = $Text } else { Save-Shot $d '52-group-name.png' } $state.Ok = $ok.IsEnabled
            if ($state.Ok) { $ok.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) } else { $d.Close() }
        })
        $timer.Start(); & $Open; Wait-Ui 300
    }
    $renameFolder = $w.GetType().GetMethod('RenameFolder', $flags); $newFolder = $w.GetType().GetMethod('NewFolderIn', $flags)
    function New-Blocks($Path, $Seed, $Variant) {
        $r = New-Object Random $Seed; $v = New-Object Random ($Seed * 100 + $Variant); $s = 240 + 40 * $Variant; $b = New-Object Drawing.Bitmap $s, $s; $g = [Drawing.Graphics]::FromImage($b)
        for ($y = 0; $y -lt 9; $y++) { for ($x = 0; $x -lt 9; $x++) { $c = $r.Next(20, 220) + 4 * $Variant; $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb($c, $c, $c))), [single]($x * $s / 9), [single]($y * $s / 9), [single]($s / 9 + 1), [single]($s / 9 + 1)) } }
        $g.FillRectangle([Drawing.Brushes]::Gray, $v.Next(0, [int]($s * .8)), $v.Next(0, [int]($s * .8)), [int]($s / 7), [int]($s / 7)); $g.Dispose(); $b.Save($Path, [Drawing.Imaging.ImageFormat]::Jpeg); $b.Dispose()
    }
    function Invoke-Button($Name) { $w.FindName($Name).RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
    $names = 'Familie', 'Freunde', 'Memes', 'Natur', 'Rezepte', 'Urlaub'

    if (Test-Section 'Basics') {
    $names | ForEach-Object { [void]$w.AddTarget($photos, $_) }; Assert-That 'New folders have no keys either' (-not (Get-Keys)); $num = 0; $names | ForEach-Object { $num++; $w.AssignKey((Join-Path $photos $_), $num) }
    Assert-That 'Created folders are direct subfolders' ((Get-Keys) -eq ($names -join ',') -and (Test-Path (Join-Path $photos 'Urlaub')))
    function Get-Sorted { $n = 0; foreach ($f in $names + '__ToDelete') { $n += Get-Count (Join-Path $photos $f) }; $n }
    [void]$w.HandleKey('Down', $none); Assert-That 'Arrow down moves one row' ($grid.SelectedIndex -gt 1)
    [void]$w.HandleKey('End', $none); Wait-Ui 400; Assert-That 'End selects the last picture' ($grid.SelectedIndex -eq 39)
    Assert-That 'Last tile was created by scrolling' ($null -ne $grid.ItemContainerGenerator.ContainerFromIndex(39))
    Assert-That 'Tiles far away are not kept' ($null -eq $grid.ItemContainerGenerator.ContainerFromIndex(0))
    [void]$w.HandleKey('Home', $none); [void]$w.HandleKey('Right', [Windows.Input.ModifierKeys]::Shift); [void]$w.HandleKey('Right', [Windows.Input.ModifierKeys]::Shift)
    Assert-That 'Shift selects a range' ($grid.SelectedItems.Count -eq 3)
    [void]$w.HandleKey('D6', $none)
    $urlaub = Join-Path $photos 'Urlaub'
    Wait-For { (Get-Count $urlaub) -eq 3 }
    Assert-That 'Key 6 moves the selection' ($grid.Items.Count -eq 37 -and @(Get-ChildItem $urlaub).Count -eq 3)
    Assert-That 'Next picture is selected' ($grid.SelectedItem.Name -eq 'IMG_0004.jpg')
    Save-Shot $w '3-moved.png'
    [void]$w.HandleKey('Z', [Windows.Input.ModifierKeys]::Control); Wait-For { $grid.Items.Count -eq 40 }
    Assert-That 'Ctrl+Z brings them back' ($grid.Items.Count -eq 40 -and @(Get-ChildItem $urlaub).Count -eq 0 -and $grid.SelectedItems.Count -eq 3)
    [void]$w.HandleKey('Home', $none); [void]$w.HandleKey('Enter', $none); Wait-Ui 500
    [void]$w.HandleKey('R', [Windows.Input.ModifierKeys]::Control); [void]$w.HandleKey('R', [Windows.Input.ModifierKeys]::Control); [void]$w.HandleKey('R', [Windows.Input.ModifierKeys]::Control); Wait-For { (Get-RedCorner (Join-Path $photos 'IMG_0001.jpg')) -eq 'BL' }; Wait-Ui 400
    Assert-That 'Three quick turns add up' ((Get-RedCorner (Join-Path $photos 'IMG_0001.jpg')) -eq 'BL')
    Save-Shot $w '4-single.png'
    # fast sorting: many keys without waiting, then undo everything
    1..6 | ForEach-Object { [void]$w.HandleKey("D$_", $none) }; [void]$w.HandleKey('Delete', $none); Wait-For { (Get-Sorted) -eq 7 }
    Assert-That 'Seven quick moves' ($grid.Items.Count -eq 33 -and (Get-Sorted) -eq 7)
    1..7 | ForEach-Object { [void]$w.HandleKey('Z', [Windows.Input.ModifierKeys]::Control) }; Wait-For { $grid.Items.Count -eq 40 }
    Assert-That 'Seven quick undos' ($grid.Items.Count -eq 40)
    Assert-That 'Undo removes the automatically created folder only' (-not (Test-Path (Join-Path $photos '__ToDelete')) -and (Test-Path (Join-Path $photos 'Familie')))
    [void]$w.HandleKey('Escape', $none); $w.FindName('Search').Text = '0017'; Wait-Ui 300
    Assert-That 'Search filters' ($grid.Items.Count -eq 1); $w.FindName('Search').Text = ''; Wait-Ui 200

    # --- favourites
    $best = Join-Path $photos '_BestOf'; $ctrl = [Windows.Input.ModifierKeys]::Control
    $del = Join-Path $photos '__ToDelete'
    Assert-That '_BestOf does not exist before the first star' (-not (Test-Path $best))
    [void]$w.HandleKey('Home', $none); Wait-Ui 100
    $six = Join-Path $photos 'IMG_0006.jpg'; $sixHash = (Get-FileHash $six).Hash
    Push-Star (Find-Star ($grid.ItemContainerGenerator.ContainerFromIndex(5))); Wait-For { $grid.Items[5].IsFavorite }
    Assert-That 'Star copies exactly this picture, original stays' ((Get-FileHash (Join-Path $best 'IMG_0006.jpg')).Hash -eq $sixHash -and (Test-Path $six) -and (Get-Count $best) -eq 1 -and $grid.Items.Count -eq 40)
    Assert-That 'Only the original of the copy has a filled star' (@($grid.Items | Where-Object { $_.IsFavorite }).Count -eq 1 -and $grid.SelectedItem.Name -eq 'IMG_0001.jpg')
    Save-Shot $w '8-star.png'
    # favourites filter
    $ft = $w.FindName('FavoritesToggle'); $ft.IsChecked = $true; Wait-Ui 200
    Assert-That 'Favourites filter shows only starred files' ($grid.Items.Count -eq 1 -and $grid.Items[0].Name -eq 'IMG_0006.jpg')
    Wait-For { (Get-Node 'Fotos').CountText -eq ' (1)' }; Assert-That 'Favourites filter counts favourites per folder, highlighted' ((Get-Node 'Fotos').CountText -eq ' (1)' -and (Get-Node 'Fotos').HasHits -and (Get-Node '_BestOf').CountText -eq ' (1)' -and (Get-Node 'Familie').CountText -eq ' (0)' -and -not (Get-Node 'Familie').HasHits); Save-Shot $w '8-star-filter.png'
    $w.FindName('Search').Text = '0007'; Wait-For { (Get-Node 'Fotos').CountText -eq ' (0)' }; Assert-That 'Search and favourites filter count together' ((Get-Node 'Fotos').CountText -eq ' (0)' -and $grid.Items.Count -eq 0); $w.FindName('Search').Text = ''; Wait-For { (Get-Node 'Fotos').CountText -eq ' (1)' }
    $w.FindName('FilterVideos').IsChecked = $true; Wait-Ui 100; Assert-That 'Favourites filter works together with the type filter' ($grid.Items.Count -eq 0); $w.FindName('FilterAll').IsChecked = $true; Wait-Ui 100
    # the opposite: everything without a star
    $nt = $w.FindName('OthersToggle'); $nt.IsChecked = $true; Wait-For { (Get-Node 'Fotos').CountText -eq ' (39)' }
    Assert-That 'Filter for files that are no favourites, also in the tree' (-not $ft.IsChecked -and $grid.Items.Count -eq 39 -and @($grid.Items | Where-Object IsFavorite).Count -eq 0 -and (Get-Node 'Fotos').CountText -eq ' (39)' -and (Get-Node 'Fotos').HasHits -and (Get-Node '_BestOf').CountText -eq ' (0)'); Save-Shot $w '8-no-star-filter.png'
    $w.SelectIndex(0); [void]$w.HandleKey('Insert', $none); Wait-For { $grid.Items.Count -eq 38 }; Assert-That 'Insert works like B: a new star takes the picture out of this view, the next one is selected' ($grid.Items.Count -eq 38 -and $grid.SelectedItem.Name -eq 'IMG_0002.jpg')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 39 }; $ft.IsChecked = $true; Wait-Ui 200; Assert-That 'Only one star filter at a time' (-not $nt.IsChecked -and $grid.Items.Count -eq 1)
    [void]$w.HandleKey('B', $none); Wait-For { $grid.Items.Count -eq 0 }
    Wait-For { (Get-Node 'Fotos').CountText -eq ' (0)' }; Assert-That 'The number follows the star' ((Get-Node 'Fotos').CountText -eq ' (0)' -and -not (Get-Node 'Fotos').HasHits)
    Assert-That 'Without its star a picture leaves the filtered view' ($grid.Items.Count -eq 0 -and (Test-Path $six) -and $w.FindName('EmptyText').Text -like '*keine Favoriten*')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 1 }; Assert-That 'Undo brings it back into the filtered view' ($grid.Items.Count -eq 1 -and $grid.Items[0].IsFavorite)
    (Get-Node 'Handy').IsSelected = $true; Wait-For { $grid.Items.Count -eq 0 }; Assert-That 'Favourites filter stays on in the next folder' ($ft.IsChecked -and $grid.Items.Count -eq 0)
    $w.FindName('Tree').Items[0].IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }; $ft.IsChecked = $false; Wait-Ui 200; $w.SelectIndex(0); Wait-Ui 100
    Wait-For { (Get-Node 'Fotos').CountText -eq ' (40)' }; Assert-That 'Favourites filter off shows everything again' ($grid.Items.Count -eq 40 -and (Get-Node 'Fotos').CountText -eq ' (40)' -and -not (Get-Node 'Fotos').HasHits)
    $w.FindName('ViewSingle').IsChecked = $true; Wait-Ui 300
    1..2 | ForEach-Object { [void]$w.HandleKey('B', $none) }; Wait-For { $grid.SelectedItem.IsFavorite }
    Assert-That 'Pressing F twice quickly makes one copy' ((Get-Count $best) -eq 2 -and $grid.SelectedItem.Name -eq 'IMG_0001.jpg')
    Save-Shot $w '9-star-single.png'
    [void]$w.HandleKey('R', [Windows.Input.ModifierKeys]::Control); Wait-For { (Get-RedCorner (Join-Path $photos 'IMG_0001.jpg')) -eq 'TL' }; Wait-Ui 200
    Assert-That 'Star stays filled after turning the original' $grid.SelectedItem.IsFavorite
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-RedCorner (Join-Path $photos 'IMG_0001.jpg')) -eq 'BL' }
    Push-Star $w.FindName('BigStar'); Wait-For { (Get-Count $best) -eq 1 }; Wait-Ui 100
    Assert-That 'Second click: copy to __ToDelete, original stays' ((Test-Path (Join-Path $del 'IMG_0001.jpg')) -and (Test-Path (Join-Path $photos 'IMG_0001.jpg')) -and -not $grid.SelectedItem.IsFavorite)
    $w.FindName('ViewGrid').IsChecked = $true
    # deleting a favourite removes its copy, one undo brings both back
    $fv = Join-Path $root 'favdel'; New-Item -ItemType Directory "$fv\Sub" | Out-Null; 1..3 | ForEach-Object { New-Picture "$fv\f$_.jpg" 300 200 $_; (Get-Item "$fv\f$_.jpg").LastWriteTime = [DateTime]"2021-01-0$_" }; New-Picture "$fv\Sub\s.jpg" 300 200 9; (Get-Item "$fv\Sub\s.jpg").LastWriteTime = [DateTime]'2021-02-01'; Copy-Item "$fv\f3.jpg" "$fv\f3b.jpg"
    function Get-Fv { try { (Get-ChildItem $fv -Recurse -File | ForEach-Object { $_.FullName.Substring($fv.Length + 1) } | Sort-Object) -join ',' } catch { "moving" } }
    $w.OpenRoot($fv); Wait-For { $grid.Items.Count -eq 4 }; $grid.SelectAll(); [void]$grid.SelectedItems.Remove($grid.Items[3]); [void]$w.HandleKey('B', $none); Wait-For { @($grid.Items | Where-Object IsFavorite).Count -eq 4 }; $fvAll = Get-Fv; $copyHash = (Get-FileHash "$fv\_BestOf\f1.jpg").Hash
    $w.SelectIndex(0); Use-FavoriteQuestion 'No' { [void]$w.HandleKey('Delete', $none) }; Assert-That "Deleting a favourite asks, cancel keeps everything: $($fav.Text)" ($fav.Text -like 'Favorit l*f1.jpg*' -and $fav.Chosen -and (Get-Fv) -eq $fvAll -and $grid.Items.Count -eq 4)
    $grid.SelectAll(); Use-FavoriteQuestion 'No' { [void]$w.HandleKey('Delete', $none) }; Assert-That "Deleting several favourites asks once: $($fav.Text)" ($fav.Text -like '4 Favoriten*' -and (Get-Fv) -eq $fvAll)
    $w.SelectIndex(0); Use-FavoriteQuestion 'Yes' { [void]$w.HandleKey('Delete', $none) }; Wait-For { (Test-Path "$fv\__ToDelete\f1.jpg") -and -not (Test-Path "$fv\_BestOf\f1.jpg") }; Wait-Ui 200
    Assert-That "Deleting a favourite: original to __ToDelete, copy is gone: $(Get-Fv)" ((Get-Fv) -eq '__ToDelete\f1.jpg,_BestOf\f2.jpg,_BestOf\f3.jpg,f2.jpg,f3.jpg,f3b.jpg,Sub\s.jpg' -and $w.FindName('ToastText').Text -like '*Favorit entfernt')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Fv) -eq $fvAll }; Wait-Ui 200; Assert-That 'One undo brings original, copy and star back' ((Get-Fv) -eq $fvAll -and (Get-FileHash "$fv\_BestOf\f1.jpg").Hash -eq $copyHash -and $grid.Items[0].IsFavorite)
    [void]$w.HandleKey('Y', $ctrl); Wait-For { (Test-Path "$fv\__ToDelete\f1.jpg") -and -not (Test-Path "$fv\_BestOf\f1.jpg") }; Wait-Ui 300; $again = (Get-Fv) -eq '__ToDelete\f1.jpg,_BestOf\f2.jpg,_BestOf\f3.jpg,f2.jpg,f3.jpg,f3b.jpg,Sub\s.jpg' -and $grid.Items.Count -eq 3
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Fv) -eq $fvAll }; Wait-For { $grid.Items.Count -eq 4 }; Assert-That 'Redo deletes the favourite with its copy again, undo brings both back' ($again -and (Get-Fv) -eq $fvAll -and $grid.Items[0].IsFavorite)
    $w.SelectIndex(3); Use-FavoriteQuestion 'Yes' { [void]$w.HandleKey('Delete', $none) }; Wait-For { Test-Path "$fv\__ToDelete\f3b.jpg" }; Wait-Ui 200; Assert-That 'The same picture beside it keeps its star' ((Test-Path "$fv\_BestOf\f3.jpg") -and $grid.Items[2].IsFavorite); [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 4 }
    $fb = [IO.File]::ReadAllBytes("$fv\_BestOf\f2.jpg"); $fb[$fb.Length - 3] = $fb[$fb.Length - 3] -bxor 1; [IO.File]::WriteAllBytes("$fv\_BestOf\f2.jpg", $fb); (Get-Item "$fv\_BestOf\f2.jpg").LastWriteTime = [DateTime]'2021-01-02'
    $w.SelectIndex(1); Use-FavoriteQuestion 'Yes' { [void]$w.HandleKey('Delete', $none) }; Wait-For { Test-Path "$fv\__ToDelete\f2_2.jpg" }; Wait-Ui 200; Assert-That 'An edited copy is not lost, it goes to __ToDelete' ((Test-Path "$fv\__ToDelete\f2_2.jpg") -and (Test-Path "$fv\__ToDelete\f2.jpg") -and -not (Test-Path "$fv\_BestOf\f2.jpg")); [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Fv) -eq $fvAll }
    (Get-Node 'Sub').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }; [void]$w.HandleKey('B', $none); Wait-For { Test-Path "$fv\_BestOf\s.jpg" }; Wait-Ui 200; Use-FavoriteQuestion 'No' { $w.DeleteFolder("$fv\Sub") }; Assert-That "Deleting a folder with a favourite asks: $($fav.Text)" ($fav.Text -like '*Sub*1 Favorit.*' -and (Test-Path "$fv\Sub\s.jpg")); Use-FavoriteQuestion 'Yes' { $w.DeleteFolder("$fv\Sub") }; Wait-For { (Test-Path "$fv\__ToDelete\Sub\s.jpg") -and -not (Test-Path "$fv\_BestOf\s.jpg") }; Wait-Ui 300
    Assert-That 'Deleting a folder removes the copies of its favourites' ((Test-Path "$fv\__ToDelete\Sub\s.jpg") -and -not (Test-Path "$fv\_BestOf\s.jpg") -and (Test-Path "$fv\_BestOf\f1.jpg")); [void]$w.HandleKey('Z', $ctrl); Wait-For { (Test-Path "$fv\Sub\s.jpg") -and (Test-Path "$fv\_BestOf\s.jpg") }; Assert-That 'Undo of the folder brings the copy back' ((Test-Path "$fv\Sub\s.jpg") -and (Test-Path "$fv\_BestOf\s.jpg"))
    # deleted for good: undo has nothing to copy from and must not complain
    $fo = [PhotoSorter.Core.Operation]::new(); $fs1 = [PhotoSorter.Core.Step]::new(); $fs1.From = "$fv\q.jpg"; $fs1.To = "$fv\__ToDelete\q.jpg"; $fs2 = [PhotoSorter.Core.Step]::new(); $fs2.From = "$fv\__ToDelete\q.jpg"; $fs2.To = "$fv\_BestOf\q.jpg"; $fs2.IsCopyRemoved = $true; $fo.Steps.Add($fs1); $fo.Steps.Add($fs2)
    $ops::Forget([PhotoSorter.Core.Operation[]]@($fo), "$fv\__ToDelete"); Assert-That 'Steps of favourites deleted for good are forgotten' ($fo.Steps.Count -eq 0)
    1..2 | ForEach-Object { [void]$w.HandleKey('Z', $ctrl) }; Wait-For { @(Get-ChildItem "$fv\_BestOf").Count -eq 1 }; Assert-That "Undoing the stars keeps only the edited copy" (((Get-ChildItem "$fv\_BestOf").Name -join ",") -eq "f2.jpg")
    # in _BestOf: the delete key asks, the star does not; without a star nothing asks
    (Get-Node '_BestOf').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 -and $grid.Items[0].FilePath -like '*_BestOf*' }; Use-FavoriteQuestion 'No' { [void]$w.HandleKey('Delete', $none) }; $askedBest = $fav.Text
    Use-FavoriteQuestion 'No' { [void]$w.HandleKey('B', $none) }; Wait-For { $grid.Items.Count -eq 0 }; Assert-That "In _BestOf the delete key asks, the star does not: $askedBest" ($askedBest -like '*Das Original bleibt*' -and $fav.Text -eq '' -and $grid.Items.Count -eq 0)
    (Get-Node 'favdel').IsSelected = $true; Wait-For { $grid.Items.Count -eq 4 }; $w.SelectIndex(0); Use-FavoriteQuestion 'No' { [void]$w.HandleKey('Delete', $none) }; Wait-For { $grid.Items.Count -eq 3 }; Assert-That 'Other files are deleted without a question' ($fav.Text -eq '' -and (Test-Path "$fv\__ToDelete\f1.jpg"))
    $w.OpenRoot($photos); Wait-For { $grid.Items.Count -eq 40 }; $w.SelectIndex(0); Wait-Ui 300
    1..2 | ForEach-Object { [void]$w.GetType().GetField('history', $flags).GetValue($w).Pop() }

    # from a subfolder: _BestOf still belongs to the top folder; same name as another favourite
    New-Picture (Join-Path $photos 'Handy\IMG_0006.jpg') 300 200 99; $bestBefore = Get-Count $best; $copy = Join-Path $best 'IMG_0006.jpg'; $clash = Test-Path $copy; if ($clash) { $copy = Join-Path $best 'IMG_0006_2.jpg' }
    $top = $w.FindName('Tree').Items[0]; $hn = $top.Children | Where-Object { $_.Name -eq 'Handy' }
    $hn.IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    Assert-That 'Same name but other picture is no favourite' (-not $grid.Items[0].IsFavorite)
    [void]$w.HandleKey('B', $none); Wait-For { Test-Path $copy }; Wait-Ui 100
    Assert-That 'Star in a subfolder copies to _BestOf at the top' ((Test-Path $copy) -and $grid.Items[0].IsFavorite -and (Get-Count $best) -eq $bestBefore + 1 -and -not (Test-Path (Join-Path $photos 'Handy\_BestOf')))
    ($top.Children | Where-Object { $_.Name -eq '_BestOf' }).IsSelected = $true; Wait-For { $grid.Items.Count -eq $bestBefore + 1 -and $grid.Items[0].FilePath -like '*_BestOf*' }
    Assert-That 'Pictures in _BestOf have a filled star' ($grid.Items[0].IsFavorite)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { -not (Test-Path $copy) }; Wait-Ui 200; $hn.IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 -and $grid.Items[0].FilePath -notlike '*_BestOf*' }
    Assert-That 'Undo a copy while _BestOf is open' (-not (Test-Path $copy) -and $grid.Items[0].FilePath -eq (Join-Path $photos 'Handy\IMG_0006.jpg') -and -not $grid.Items[0].IsFavorite)
    $top.IsSelected = $true; Wait-For { $grid.Items.Count -eq 40 }
    1..3 | ForEach-Object { [void]$w.HandleKey('Z', $ctrl) }; Wait-For { -not (Test-Path $best) -and -not (Test-Path $del) }; Wait-Ui 200
    Assert-That 'Undo all stars, empty folders removed' (-not (Test-Path $best) -and -not (Test-Path $del) -and (Get-FileHash $six).Hash -eq $sixHash -and @($grid.Items | Where-Object { $_.IsFavorite }).Count -eq 0)
    $c = $ops::CopyTo((List $six), $best, 'x'); [IO.File]::AppendAllText((Join-Path $best 'IMG_0006.jpg'), 'changed')
    $u = $ops::Undo($c); Assert-That 'Undo keeps a changed copy' ($u.Errors.Count -eq 1 -and (Test-Path (Join-Path $best 'IMG_0006.jpg')))
    Remove-Item $best -Recurse; Remove-Item (Join-Path $photos 'Handy\IMG_0006.jpg')

    # --- several files in single view, dragged onto a folder
    [void]$w.HandleKey('Home', $none); $w.FindName('ViewSingle').IsChecked = $true; Wait-Ui 300
    Assert-That 'Strip is off by default' ($strip.Visibility -eq 'Collapsed'); $tog = $w.FindName('StripToggle'); $tog.IsChecked = $true; $tog.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui 300
    $strip.SelectedItems.Add($strip.Items[2]); $strip.SelectedItems.Add($strip.Items[4]); Wait-Ui 100
    Assert-That 'Film strip: several files selected' ($strip.SelectedItems.Count -eq 3 -and $grid.SelectedItems.Count -eq 3)
    $down = New-Object Windows.Input.MouseButtonEventArgs ([Windows.Input.InputManager]::Current.PrimaryMouseDevice), 0, 'Left'
    $down.RoutedEvent = [Windows.UIElement]::PreviewMouseLeftButtonDownEvent
    $strip.ItemContainerGenerator.ContainerFromIndex(2).RaiseEvent($down)
    Assert-That 'Pressing the mouse keeps the selection for dragging' ($strip.SelectedItems.Count -eq 3)
    Save-Shot $w '12-strip.png'
    Invoke-Handler 'OnTreeDrop' $tree (New-Drop 'PhotoSorterItems' 'x' (Get-Visual (Get-Node 'Urlaub'))); Wait-For { (Get-Count $urlaub) -eq 3 }
    Assert-That 'Drop moves all selected files' ((Get-Count $urlaub) -eq 3 -and $grid.Items.Count -eq 37)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 40 }
    [void]$w.HandleKey('Home', $none); [void]$w.HandleKey('Right', $shift); [void]$w.HandleKey('Right', $shift)
    Assert-That 'Shift+arrow extends in single view' ($strip.SelectedItems.Count -eq 3)
    [void]$w.HandleKey('Right', $none); Assert-That 'Arrow returns to one picture' ($strip.SelectedItems.Count -eq 1 -and $grid.SelectedItem.Name -eq 'IMG_0004.jpg')
    $w.FindName('ViewGrid').IsChecked = $true

    # --- folders: open, move, rename, delete
    [void]$w.HandleKey('Home', $none); [void]$w.HandleKey('D1', $none); Wait-For { (Get-Count (Join-Path $photos 'Familie')) -eq 1 }
    (Get-Node 'Familie').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    Assert-That 'Click on a folder shows only its files, keys stay' ($grid.Items[0].Name -eq 'IMG_0001.jpg' -and (Get-Keys) -eq ($names -join ','))
    foreach ($name in 'Freunde', 'Familie', 'Familie') {
        $w.FindName('ViewSingle').IsChecked = $true; Wait-Ui 150; Push-Folder $name; Wait-Ui 300
        Assert-That "Click on $name in single view leads to the grid" ($grid.Visibility -eq 'Visible' -and $w.FindName('ViewGrid').IsChecked -and (Get-Node $name).IsSelected)
    }
    Wait-For { $grid.Items.Count -eq 1 }; Save-Shot $w '13-folder.png'
    [void]$w.HandleKey('E', $none); Wait-For { [PhotoSorter.Core.Settings]::Load().DoneFolders -contains (Join-Path $photos 'Familie') }; Save-Shot $w '37-done.png'
    Assert-That 'E marks the open folder as finished' ((Get-Node 'Familie').IsDone -and -not (Get-Node 'Freunde').IsDone -and [PhotoSorter.Core.Settings]::Load().DoneFolders -contains (Join-Path $photos 'Familie'))
    Invoke-Handler 'OnTreeDrop' $tree (New-Drop 'PhotoSorterFolder' (Join-Path $photos 'Familie') (Get-Visual (Get-Node 'Handy'))); Wait-For { Test-Path (Join-Path $photos 'Handy\Familie\IMG_0001.jpg') }; Wait-Ui 300
    Assert-That 'Folder dragged into another folder, view follows' ((Test-Path (Join-Path $photos 'Handy\Familie\IMG_0001.jpg')) -and -not (Test-Path (Join-Path $photos 'Familie')) -and $grid.Items.Count -eq 1)
    Assert-That 'Finished mark follows a moved folder' (Get-Node 'Familie').IsDone
    Invoke-Handler 'OnTreeDrop' $tree (New-Drop 'PhotoSorterFolder' (Join-Path $photos 'Handy') (Get-Visual (Get-Node 'Familie'))); Wait-Ui 300
    Assert-That 'Folder cannot go into itself' (Test-Path (Join-Path $photos 'Handy\Familie'))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path (Join-Path $photos 'Familie\IMG_0001.jpg') }; Wait-Ui 300
    # E in the single view: grid, and the arrows are about folders. Taking the mark away changes neither.
    (Get-Node 'Freunde').IsSelected = $true; Wait-Ui 200; (Get-Node 'Familie').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }; $w.SelectIndex(0); if ((Get-Node 'Familie').IsDone) { [void]$w.HandleKey('E', $none) }
    $w.FindName('ViewSingle').IsChecked = $true; Wait-Ui 300; [void]$w.HandleKey('Left', $none); [void]$w.HandleKey('E', $none); Wait-Ui 300
    $e1 = $w.FindName('ViewGrid').IsChecked -and $grid.SelectedItems.Count -eq 0 -and (Get-Node 'Familie').IsDone; [void]$w.HandleKey('Down', $none); Wait-Ui 300
    Assert-That 'E leads to the grid and to the folders, the next arrow opens the next folder' ($e1 -and (Get-Node 'Freunde').IsSelected); (Get-Node 'Familie').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    $w.FindName('ViewSingle').IsChecked = $true; Wait-Ui 300; [void]$w.HandleKey('E', $none); Wait-Ui 200; Assert-That 'Removing the mark with E stays in the single view' ($w.FindName('ViewSingle').IsChecked -and -not (Get-Node 'Familie').IsDone)
    [void]$w.HandleKey('E', $none); Wait-Ui 300
    Assert-That 'Undo folder move' (Test-Path (Join-Path $photos 'Familie\IMG_0001.jpg'))
    Assert-That 'Finished mark follows undo' (Get-Node 'Familie').IsDone; $w.ToggleDone((Join-Path $photos 'Familie')); Assert-That 'Finished mark is removed' (-not (Get-Node 'Familie').IsDone)
    $op = $ops::RenameFolder((Join-Path $photos 'Natur'), 'NATUR'); Assert-That 'Rename folder, case only' ((Get-ChildItem $photos).Name -ccontains 'NATUR')
    [void]$ops::Undo($op); Assert-That 'Undo folder rename' ((Get-ChildItem $photos).Name -ccontains 'Natur')
    Assert-That 'Keys are unchanged after moving a folder and undo' ((Get-Keys) -eq ($names -join ','))
    $w.FindName('Tree').Items[0].IsSelected = $true; Wait-For { $grid.Items.Count -eq 39 }; [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 40 }
    $del = Join-Path $photos '__ToDelete'
    [void]$w.AddTarget($photos, 'Weg'); [IO.File]::WriteAllText((Join-Path $photos 'Weg\x.txt'), 'x')
    (Get-Node 'Weg').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    $w.DeleteFolder((Join-Path $photos 'Weg')); Wait-For { Test-Path (Join-Path $del 'Weg\x.txt') }; Wait-For { $grid.Items.Count -eq 40 }
    Assert-That 'Deleted folder goes to __ToDelete, view to the parent' ((Test-Path (Join-Path $del 'Weg\x.txt')) -and -not (Test-Path (Join-Path $photos 'Weg')) -and $grid.Items.Count -eq 40)
    # __ToDelete itself: asks first, "Nein" keeps it
    Confirm-Delete $del 'No'; Assert-That '__ToDelete: asks, "Nein" keeps everything' ($asked -eq 'Ja/Nein/True' -and (Test-Path (Join-Path $del 'Weg\x.txt')))
    [void]$w.HandleKey('Home', $none); [void]$w.HandleKey('Delete', $none); Wait-For { (Get-Count $del) -eq 2 }
    Assert-That 'Deleted file goes to __ToDelete' (Test-Path (Join-Path $del 'IMG_0001.jpg')); Save-Shot $w '14-delete.png'
    1..2 | ForEach-Object { [void]$w.HandleKey('Z', $ctrl) }; Wait-For { (Test-Path (Join-Path $photos 'Weg\x.txt')) -and $grid.Items.Count -eq 40 }; Wait-Ui 300
    Assert-That 'Undo brings file and folder back' ((Test-Path (Join-Path $photos 'Weg\x.txt')) -and (Test-Path (Join-Path $photos 'IMG_0001.jpg')) -and -not (Test-Path $del))
    [void]$ops::MoveFolder((Join-Path $photos 'Weg'), (Join-Path $root 'Ziel')); [void]$w.HandleKey('F5', $none); Wait-Ui 300
    $photosTargets = $w.GetType().GetField('settings', $flags).GetValue($w).TargetsOf($photos); [void]$photosTargets.Remove(($photosTargets | Where-Object { $_.Name -eq 'Weg' }))
    }
    else {
        # the state every other section starts with
        $num = 0; foreach ($name in $names) { $num++; [void]$w.AddTarget($photos, $name); $w.AssignKey((Join-Path $photos $name), $num) }
    }

    if (Test-Section 'Folders') {
    # the real dialogs: a timer types the name and presses the button
    $dlgDir = Join-Path $root 'dlg'; New-Item -ItemType Directory $dlgDir | Out-Null; New-Picture (Join-Path $dlgDir 'p.jpg') 300 200 6
    $w.OpenRoot($dlgDir); Wait-For { $grid.Items.Count -eq 1 }
    Use-Dialog 'Eins' { [void]$newFolder.Invoke($w, [object[]]@("$dlgDir".PSObject.BaseObject, $true)) }
    Assert-That 'Dialog creates a folder' (Test-Path (Join-Path $dlgDir 'Eins'))
    Use-Dialog 'Zwei' { [void]$renameFolder.Invoke($w, [object[]]@("$dlgDir\Eins".PSObject.BaseObject)) }; Wait-For { Test-Path (Join-Path $dlgDir 'Zwei') }
    $w.AssignKey("$dlgDir\Zwei", 1); Push-Folder 'Zwei'; Wait-Ui 300; Use-Dialog 'Drei' { [void]$w.HandleKey('F2', $none) }; Wait-For { Test-Path (Join-Path $dlgDir 'Drei') }; Wait-Ui 300
    Assert-That 'F2 renames the clicked folder' ((Test-Path (Join-Path $dlgDir 'Drei')) -and (Get-Node 'Drei').IsSelected)
    Use-Dialog 'Zwei' { [void]$w.HandleKey('F2', $none) }; Wait-For { Test-Path (Join-Path $dlgDir 'Zwei') }; Wait-Ui 300; Assert-That 'F2 again renames the same folder' (-not (Test-Path (Join-Path $dlgDir 'Drei')))
    Push-Folder 'dlg'; Wait-For { $grid.Items.Count -eq 1 }; [void]$w.HandleKey('F2', $none); Assert-That 'F2 on the top folder explains itself' ($w.FindName('ToastText').Text -like 'Der oberste Ordner*')
    $w.GetType().GetMethod('SetClickedFolder', $flags).Invoke($w, [object[]]@($null)); $w.SelectIndex(0)
    $rt = New-Object Windows.Threading.DispatcherTimer; $rt.Interval = [TimeSpan]::FromMilliseconds(30); $rt.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.RenameDialog] -and $_.IsLoaded } | Select-Object -First 1; if ($d) { $rt.Stop(); $state.File = $true; $d.Close() } })
    $state.File = $false; $rt.Start(); [void]$w.HandleKey('F2', $none); Wait-For { $state.File }; $rt.Stop(); Assert-That 'F2 with a selected file renames the file' $state.File
    Assert-That 'Dialog renames a folder' ((Test-Path (Join-Path $dlgDir 'Zwei')) -and -not (Test-Path (Join-Path $dlgDir 'Eins')) -and (Get-Node 'Zwei').Key -eq '1')
    Use-Dialog 'zwei' { [void]$newFolder.Invoke($w, [object[]]@("$dlgDir".PSObject.BaseObject, $true)) }; Assert-That 'Existing name is refused' (-not $state.Ok)
    Remove-Item (Join-Path $dlgDir 'Zwei')
    Use-Dialog 'Zwei' { [void]$newFolder.Invoke($w, [object[]]@("$dlgDir".PSObject.BaseObject, $true)) }
    Assert-That 'Name of a folder deleted elsewhere is free again' ($state.Ok -and (Test-Path (Join-Path $dlgDir 'Zwei')))

    # N with several selected files moves them into the new folder
    $many = Join-Path $root 'many'; New-Item -ItemType Directory $many | Out-Null; 1..4 | ForEach-Object { New-Picture (Join-Path $many "m$_.jpg") 300 200 $_ }
    $w.OpenRoot($many); Wait-For { $grid.Items.Count -eq 4 }; $grid.UnselectAll(); 0..2 | ForEach-Object { [void]$grid.SelectedItems.Add($grid.Items[$_]) }
    Use-Dialog 'Neu' { [void]$w.HandleKey('N', $none) }; Wait-For { @(Get-ChildItem (Join-Path $many 'Neu') -File).Count -eq 3 }
    Assert-That 'N moves all selected files into the new folder' (@(Get-ChildItem (Join-Path $many 'Neu') -File).Count -eq 3 -and $grid.Items.Count -eq 1)
    [void]$w.HandleKey('Z', [Windows.Input.ModifierKeys]::Control); Wait-For { $grid.Items.Count -eq 4 }; Assert-That 'Undo brings them back' (@(Get-ChildItem $many -File).Count -eq 4)
    # Enter at once: the name counts up. An empty text leaves the suggestion.
    foreach ($g in 'Gruppe-01', 'Gruppe-02') { $grid.UnselectAll(); 0..1 | ForEach-Object { [void]$grid.SelectedItems.Add($grid.Items[$_]) }; Use-Dialog '' { [void]$w.HandleKey('N', $none) }; Wait-For { @(Get-ChildItem "$many\$g" -File -EA SilentlyContinue).Count -eq 2 }
        Assert-That "N and Enter with several files: $g" ($state.Marked -eq $g -and $state.Enter -and @(Get-ChildItem "$many\$g" -File -EA SilentlyContinue).Count -eq 2) }
    1..2 | ForEach-Object { [void]$w.HandleKey('Z', $ctrl) }; Wait-For { $grid.Items.Count -eq 4 }
    $grid.UnselectAll(); $grid.SelectedIndex = 0; Use-Dialog 'Einzeln' { [void]$w.HandleKey('N', $none) }
    Assert-That 'N with one selected file only creates' ($state.Marked -eq 'Gruppe-03' -and (Test-Path (Join-Path $many 'Einzeln')) -and @(Get-ChildItem $many -File).Count -eq 4)

    # a second N takes the suggested name, but only as long as nothing was typed
    function Send-N([string]$Text) { $script:closed = $null; $nt = New-Object Windows.Threading.DispatcherTimer; $nt.Interval = [TimeSpan]::FromMilliseconds(30)
        $nt.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.NewFolderDialog] -and $_.IsLoaded } | Select-Object -First 1; if (-not $d) { return }; $nt.Stop(); $in = $d.FindName('Input'); if ($Text) { $in.Text = $Text } else { $in.SelectAll() }
            $k = New-Object Windows.Input.KeyEventArgs ([Windows.Input.Keyboard]::PrimaryDevice), ([Windows.PresentationSource]::FromVisual($d)), 0, ([Windows.Input.Key]::N); $k.RoutedEvent = [Windows.Input.Keyboard]::PreviewKeyDownEvent; $in.RaiseEvent($k); $script:closed = -not $d.IsVisible; if ($d.IsVisible) { $d.Close() } })
        $nt.Start(); [void]$w.HandleKey('N', $none); Wait-Ui 300 }
    Send-N 'Ita'; $typed = $script:closed; $grid.UnselectAll(); 0..1 | ForEach-Object { [void]$grid.SelectedItems.Add($grid.Items[$_]) }; Send-N ''; Wait-For { @(Get-ChildItem "$many\Gruppe-03" -File -EA SilentlyContinue).Count -eq 2 }
    Assert-That 'N, N moves the files into the suggested folder' ($typed -eq $false -and $script:closed -and @(Get-ChildItem "$many\Gruppe-03" -File -EA SilentlyContinue).Count -eq 2); [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 4 }

    # Group-key: space does the same at once, also with a single file
    $grid.UnselectAll(); 0..1 | ForEach-Object { [void]$grid.SelectedItems.Add($grid.Items[$_]) }; $sp = [PhotoSorter.Dialogs.NewFolderDialog].GetMethod('Suggestion', [Reflection.BindingFlags]'Static,NonPublic').Invoke($null, @(,[Collections.Generic.List[string]]@(Get-ChildItem $many -Directory | ForEach-Object Name))); [void]$w.HandleKey('Space', $none) # Group-key
    Wait-For { $grid.Items.Count -eq 2 -and @(Get-ChildItem "$many\$sp" -File -EA SilentlyContinue).Count -eq 2 }; Assert-That "Space moves the files into a new folder at once: $sp" ($w.FindName('ViewGrid').IsChecked -and @(Get-ChildItem "$many\$sp" -File -EA SilentlyContinue).Count -eq 2)
    $dirs = @(Get-ChildItem $many -Directory).Count; $grid.UnselectAll(); [void]$w.HandleKey('Space', $none); Wait-Ui 200; $noFile = @(Get-ChildItem $many -Directory).Count -eq $dirs # Group-key
    $grid.SelectedIndex = 0; [void]$w.HandleKey('Space', $none); Wait-For { @(Get-ChildItem $many -File).Count -eq 1 }; Assert-That 'Space also moves a single file, but does nothing without one' ($noFile -and @(Get-ChildItem $many -File).Count -eq 1 -and @(Get-ChildItem $many -Directory).Count -eq $dirs + 1) # Group-key
    1..2 | ForEach-Object { [void]$w.HandleKey('Z', $ctrl) }; Wait-For { $grid.Items.Count -eq 4 }; Assert-That 'Undo brings them back after space' ($grid.Items.Count -eq 4)

    # new folders are always made inside the open one
    New-Item -ItemType Directory (Join-Path $many 'Tag\x1\x2\x3') -Force | Out-Null; 1..3 | ForEach-Object { New-Picture (Join-Path $many "Neben$_.jpg") 300 200 $_; }
    New-Item -ItemType Directory (Join-Path $many 'Blatt') | Out-Null; Get-ChildItem $many -Filter 'Neben*' | Move-Item -Destination (Join-Path $many 'Blatt')
    $w.OpenRoot($dlgDir); $w.OpenRoot($many); Wait-For { Get-Node 'x3' }
    Assert-That 'The whole tree is open from the start' ((Get-Node 'x3') -and (Get-Node 'Tag').IsExpanded -and (Get-Node 'x2').IsExpanded)
    (Get-Node 'Tag').IsExpanded = $false; [void]$w.HandleKey('F5', $none); Wait-Ui 300; Assert-That 'A folder closed by the user stays closed' (-not (Get-Node 'Tag').IsExpanded)
    # a click opens a closed folder and never closes one, a double click closes an open one
    Push-Folder 'Tag'; $one = (Get-Node 'Tag').IsExpanded; Push-Folder 'Tag' 2; Wait-Ui 200; $two = (Get-Node 'Tag').IsExpanded; Push-Folder 'Tag'; $three = (Get-Node 'Tag').IsExpanded; Push-Folder 'Tag' 2; Wait-Ui 200; $four = (Get-Node 'Tag').IsExpanded
    Assert-That "A click opens a closed folder, a double click on an open one closes it: $one $two $three $four" ($one -and $two -and $three -and -not $four -and (Get-Node 'Tag').IsSelected)
    Push-Folder 'Tag'; Assert-That 'A click also opens the closed folder that is shown already' (Get-Node 'Tag').IsExpanded; Push-Folder 'Tag'; Push-Folder 'Tag' 2; Wait-Ui 200
    Push-Folder 'Blatt' 2; Assert-That 'A double click on a folder without subfolders only shows it' (-not (Get-Node 'Blatt').IsExpanded -and (Get-Node 'Blatt').IsSelected)
    (Get-Node 'Blatt').IsSelected = $true; Wait-For { $grid.Items.Count -eq 3 }; $grid.UnselectAll(); $grid.SelectedIndex = 0
    Use-Dialog 'Daneben' { [void]$w.HandleKey('N', $none) }; Assert-That 'New folder is made inside the open one' ((Test-Path (Join-Path $many 'Blatt\Daneben')) -and -not (Test-Path (Join-Path $many 'Daneben')))
    $grid.SelectAll(); Use-Dialog 'Drin' { [void]$w.HandleKey('N', $none) }; Wait-For { @(Get-ChildItem (Join-Path $many 'Blatt\Drin') -File -EA SilentlyContinue).Count -eq 3 }
    Assert-That 'Several files: folder inside their folder' (@(Get-ChildItem (Join-Path $many 'Blatt\Drin') -File).Count -eq 3 -and -not (Test-Path (Join-Path $many 'Drin')) -and (Get-Node 'Drin'))

    # the delete key after a click on a folder takes the folder, after any work on files the files
    # up and down walk through the visible folders after a click on one, left and right go back to the files
    $sd = Join-Path $root 'schritt'; New-Item -ItemType Directory "$sd\A\A1", "$sd\B", "$sd\C" | Out-Null; 1..3 | ForEach-Object { [IO.File]::WriteAllText("$sd\B\$_.txt", $_) }
    function Get-Open { ($tree.SelectedItem.FullPath -split '\\')[-1] }
    $w.OpenRoot($sd); Wait-For { Get-Node 'A1' }; Push-Folder 'schritt'; Wait-Ui 200; $walk = @()
    [void]$w.HandleKey('Up', $none); $walk += Get-Open; foreach ($k in 'Down', 'Down', 'Down', 'Down', 'Down', 'Up') { [void]$w.HandleKey($k, $none); $walk += Get-Open }
    (Get-Node 'A').IsExpanded = $false; [void]$w.HandleKey('Up', $none); $walk += Get-Open
    Assert-That 'Up and down walk through the visible folders' (($walk -join ',') -eq 'schritt,A,A1,B,C,C,B,A')
    [void]$w.HandleKey('Down', $none); Wait-For { $grid.Items.Count -eq 3 }; [void]$w.HandleKey('Right', $none); $s0 = $grid.SelectedIndex; [void]$w.HandleKey('Up', $none); Wait-Ui 100
    Assert-That 'After left or right the arrows are about files again' ((Get-Open) -eq 'B' -and $s0 -eq 1 -and -not (Test-FolderKeys))
    # Esc: single view, grid, folder
    [void]$w.HandleKey('Enter', $none); [void]$w.HandleKey('Escape', $none); Wait-Ui 100; $e1 = $w.FindName('ViewGrid').IsChecked -and $grid.SelectedItems.Count -eq 1 -and -not (Test-FolderKeys)
    [void]$w.HandleKey('Escape', $none); Wait-Ui 100; $e2 = $grid.SelectedItems.Count -eq 0 -and (Test-FolderKeys); [void]$w.HandleKey('Right', $none); $e3 = $grid.SelectedIndex -eq 0
    [void]$w.HandleKey('Escape', $none); [void]$w.HandleKey('Down', $none); Assert-That 'Esc in the grid goes to the open folder, right goes back to the files' ($e1 -and $e2 -and $e3 -and (Get-Open) -eq 'C')
    $w.OpenRoot($many); Wait-For { Get-Node 'Tag' }
    Push-Folder 'Tag'; Wait-Ui 200; New-Item -ItemType Directory (Join-Path $many 'Voller') | Out-Null; 1..2 | ForEach-Object { New-Picture (Join-Path $many "Voller\v$_.jpg") 300 200 $_ }; [void]$w.HandleKey('F5', $none); Wait-For { Get-Node 'Voller' }
    Push-Folder 'Voller'; Wait-For { $grid.Items.Count -eq 2 }; Assert-That 'After a click on a folder the delete key is about it' ((Test-FolderKeys))
    [void]$w.HandleKey('Right', $none); Assert-That 'After an arrow key it is about files' (-not (Test-FolderKeys))
    [void]$w.HandleKey('Delete', $none); Wait-For { $grid.Items.Count -eq 1 }; Assert-That 'Delete takes the picture' ((Test-Path (Join-Path $many 'Voller\v1.jpg')) -and (Test-Path (Join-Path $many '__ToDelete\v2.jpg')))
    Push-Folder 'Voller'; Wait-Ui 100; [void]$w.HandleKey('Delete', $none); Wait-For { Test-Path (Join-Path $many '__ToDelete\Voller\v1.jpg') }; Wait-Ui 200
    Assert-That 'Delete after a click takes the folder with its pictures' ((Test-Path (Join-Path $many '__ToDelete\Voller\v1.jpg')) -and -not (Test-Path (Join-Path $many 'Voller')))
    Push-Folder 'many'; Wait-Ui 200; Assert-That 'The top folder is never offered' (-not (Test-FolderKeys))

    # deleting folders: empty ones vanish, others go to __ToDelete
    $w.OpenRoot($dlgDir); Wait-For { $grid.Items.Count -eq 1 }
    New-Item -ItemType Directory (Join-Path $dlgDir 'Zwei\leer\tief') -Force | Out-Null
    [void]$w.AddTarget($dlgDir, 'Voll'); $w.AssignKey("$dlgDir\Voll", 2); New-Item -ItemType Directory (Join-Path $dlgDir 'Voll\sub') | Out-Null; [IO.File]::WriteAllText((Join-Path $dlgDir 'Voll\sub\x.txt'), 'x')
    Wait-For { (Get-Node 'dlg').CountText -eq ' (1)' -and (Get-Node 'Zwei').CountText -eq ' (0)' }
    Assert-That 'File counts in the tree' ((Get-Node 'dlg').CountText -eq ' (1)' -and (Get-Node 'Zwei').CountText -eq ' (0)')
    [void]$w.HandleKey('Delete', $none); Wait-For { (Get-Node '__ToDelete').CountText -eq ' (1)' }
    Assert-That 'Count follows a move' ((Get-Node 'dlg').CountText -eq ' (0)' -and (Get-Node '__ToDelete').CountText -eq ' (1)')
    [void]$w.HandleKey('Delete', $none); Wait-Ui 200
    Assert-That 'Nothing selected: honest message, main folder stays' ($w.FindName('ToastText').Text -eq 'Keine Datei ausgewählt.' -and (Test-Path $dlgDir))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 1 }
    (Get-Node 'Zwei').IsSelected = $true; Wait-For { $grid.Items.Count -eq 0 -and (Test-FolderKeys) }; Save-Shot $w '15-empty.png'
    [void]$w.HandleKey('Delete', $none); Wait-For { $grid.Items.Count -eq 1 }
    Assert-That 'Delete key removes an open empty folder with empty subfolders' (-not (Test-Path (Join-Path $dlgDir 'Zwei')) -and -not (Test-Path (Join-Path $dlgDir '__ToDelete')))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Node 'Zwei').Key -eq '1' }
    Assert-That 'Undo restores empty folders and number' ((Test-Path (Join-Path $dlgDir 'Zwei\leer\tief')) -and (Get-Node 'Zwei').Key -eq '1' -and (Get-Node 'Voll').Key -eq '2')
    $w.DeleteFolder("$dlgDir\Voll"); Wait-For { Test-Path (Join-Path $dlgDir '__ToDelete\Voll\sub\x.txt') }; Wait-Ui 200
    Assert-That 'Folder with a file only in a subfolder goes to __ToDelete' ((Test-Path (Join-Path $dlgDir '__ToDelete\Voll\sub\x.txt')) -and -not (Test-Path (Join-Path $dlgDir 'Voll')))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path (Join-Path $dlgDir 'Voll\sub\x.txt') }; Wait-Ui 200
    # the last picture was deleted by key: the next press must not take the folder
    [void]$w.HandleKey('D2', $none); Wait-For { Test-Path (Join-Path $dlgDir 'Voll\p.jpg') }
    (Get-Node 'Voll').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    1..3 | ForEach-Object { [void]$w.HandleKey('Delete', $none); Wait-Ui 150 }
    Assert-That 'Pressing Delete too often keeps the folder' ((Test-Path (Join-Path $dlgDir 'Voll')) -and (Test-Path (Join-Path $dlgDir '__ToDelete\p.jpg')) -and -not (Test-Path (Join-Path $dlgDir 'Voll\__ToDelete')))
    (Get-Node '__ToDelete').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    [void]$w.HandleKey('Delete', $none); Wait-Ui 200
    Assert-That 'No __ToDelete inside __ToDelete' ((Test-Path (Join-Path $dlgDir '__ToDelete\p.jpg')) -and -not (Test-Path (Join-Path $dlgDir '__ToDelete\__ToDelete')))
    $w.DeleteFolder("$dlgDir\Voll"); Wait-For { Get-Node 'Voll' }; (Get-Node '__ToDelete').IsExpanded = $true; Wait-Ui 100; (Get-Node 'Voll').IsExpanded = $true; Assert-That 'Folders inside __ToDelete are grey on all levels' ((Get-Node 'Voll').IsSortedOut -and (Get-Node 'sub').IsSortedOut -and -not $w.FindName('Tree').Items[0].IsSortedOut); (Get-Node 'sub').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 -and $grid.Items[0].Name -eq 'x.txt' }
    [void]$w.HandleKey('Delete', $none); Wait-Ui 200; Assert-That 'Files of a deleted folder stay in it' (Test-Path (Join-Path $dlgDir '__ToDelete\Voll\sub\x.txt'))


    # a video named .jpg gets a button, a damaged picture does not
    $fix = Join-Path $root 'fix'; New-Item -ItemType Directory $fix | Out-Null
    $video = New-Object byte[] 5000; [Array]::Copy([Text.Encoding]::ASCII.GetBytes('RIFF1234AVI LIST'), $video, 16); [IO.File]::WriteAllBytes((Join-Path $fix 'a.jpg'), $video)
    [IO.File]::WriteAllText((Join-Path $fix 'b.jpg'), 'this is a damaged picture'); New-Picture (Join-Path $fix 'c.jpg') 300 200 7
    $panel2 = $w.FindName('FixPanel'); $hash = (Get-FileHash (Join-Path $fix 'a.jpg')).Hash
    $w.OpenRoot($fix); Wait-For { $grid.Items.Count -eq 3 -and $panel2.Visibility -eq 'Visible' }; Save-Shot $w '16-fix.png'
    Assert-That 'Video named .jpg: button is offered' ($panel2.Visibility -eq 'Visible' -and $w.FindName('FixButton').Tag -eq '.avi')
    [void]$w.HandleKey('Right', $none); Wait-Ui 500; Assert-That 'Damaged picture: no button' ($panel2.Visibility -eq 'Collapsed' -and $w.FindName('PreviewHint').Visibility -eq 'Visible')
    [void]$w.HandleKey('Right', $none); Wait-Ui 400; Assert-That 'Real picture: no button' ($panel2.Visibility -eq 'Collapsed' -and $w.FindName('Preview').Source)
    [void]$w.HandleKey('Home', $none); Wait-For { $panel2.Visibility -eq 'Visible' }; Push-Star $w.FindName('FixButton'); Wait-For { $grid.SelectedItem.Name -eq 'a.avi' }
    Assert-That 'Button changes only the extension' ((Get-FileHash (Join-Path $fix 'a.avi')).Hash -eq $hash -and -not (Test-Path (Join-Path $fix 'a.jpg')) -and $grid.SelectedItem.IsVideo -and $panel2.Visibility -eq 'Collapsed')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path (Join-Path $fix 'a.jpg') }; Wait-Ui 200; Assert-That 'Undo the extension' (Test-Path (Join-Path $fix 'a.jpg'))

    # function folders are created at the top, not in the selected folder
    $deep = Join-Path $root 'deep'; New-Item -ItemType Directory $deep | Out-Null; New-Picture (Join-Path $deep 'p.jpg') 300 200 8
    $w.OpenRoot($deep); $w.MarkBase($deep); Wait-For { $grid.Items.Count -eq 1 }; [void]$w.AddTarget($deep, 'Reise')
    foreach ($f in 'v.mp4', 'r.cr2', 's.pdf') { [IO.File]::WriteAllText((Join-Path $deep "Reise\$f"), $f) }
    (Get-Node 'Reise').IsSelected = $true; Wait-For { $grid.Items.Count -eq 3 }
    foreach ($b in 'TidyVideos', 'TidyRaw', 'TidyOther') { $w.FindName($b).RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui 200 }
    Wait-For { $grid.Items.Count -eq 0 }
    Assert-That 'Function folders at the top' ((Test-Path (Join-Path $deep '_Videos\v.mp4')) -and (Test-Path (Join-Path $deep '_RAW\r.cr2')) -and (Test-Path (Join-Path $deep '__ToDelete\Sonstiges\s.pdf')))
    Assert-That 'Nothing created in the selected folder' (@(Get-ChildItem (Join-Path $deep 'Reise') -Directory).Count -eq 0)
    (Get-Node '_Videos').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    Assert-That 'No _Videos inside _Videos' (-not $w.FindName('TidyVideos').IsEnabled)

    }

    if (Test-Section 'Keys') {
    # only the user gives numbers, they never change by themselves
    $abc = Join-Path $root 'abc'; New-Item -ItemType Directory $abc | Out-Null; New-Picture (Join-Path $abc 'p.jpg') 300 200 5
    $w.OpenRoot($abc); Wait-For { $grid.Items.Count -eq 1 }
    'c', 'a' | ForEach-Object { [void]$w.AddTarget($abc, $_) }; $w.AssignKey("$abc\c", 1); $w.AssignKey("$abc\a", 2); Assert-That 'c=1, a=2' ((Get-Node 'c').Key -eq '1' -and (Get-Node 'a').Key -eq '2')
    [void]$w.AddTarget($abc, 'b'); $w.AssignKey("$abc\b", 3); Assert-That 'b added: b=3, others keep theirs' ((Get-Node 'c').Key -eq '1' -and (Get-Node 'a').Key -eq '2' -and (Get-Node 'b').Key -eq '3')
    [void]$w.HandleKey('D3', $none); Wait-For { Test-Path (Join-Path $abc 'b\p.jpg') }; Assert-That 'Key 3 moves to b' (Test-Path (Join-Path $abc 'b\p.jpg'))
    $w.DeleteFolder("$abc\c"); Wait-For { -not (Get-Node 'c') }
    Assert-That 'Deleting 1 leaves the other numbers' ((Get-Node 'a').Key -eq '2' -and (Get-Node 'b').Key -eq '3')
    [void]$w.HandleKey('D1', $none); [void]$w.AddTarget($abc, 'd'); Assert-That 'New folder gets no number' (-not (Get-Node 'd').Key); $w.AssignKey("$abc\d", 4)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Node 'c').Key -eq '1' }; Assert-That 'Undo gives the old number back' ((Get-Node 'c').Key -eq '1' -and (Get-Node 'd').Key -eq '4')
    $w.AssignKey("$abc\d", 2); Assert-That 'A key in use moves to the other folder' ((Get-Node 'd').Key -eq '2' -and -not (Get-Node 'a').Key -and $w.FindName('ToastText').Text -like '*bisher*a*')
    $w.AssignKey("$abc\d", 0); Assert-That 'A key can be removed' (-not (Get-Node 'd').Key); $w.AssignKey("$abc\d", 4); $w.AssignKey("$abc\a", 1); $w.AssignKey("$abc\b", 2); $w.AssignKey("$abc\c", 3)
    $menu = New-Object Windows.Controls.ContextMenu; $w.GetType().GetMethod('AddKeyMenu', $flags).Invoke($w, [object[]]@($menu.PSObject.BaseObject, "$abc\a".PSObject.BaseObject)); $sub = $menu.Items[0].Items
    Assert-That 'Menu offers 1 to 9 and shows who has them' ($sub.Count -eq 10 -and -not $sub[0].IsEnabled -and $sub[1].InputGestureText -eq 'b' -and $sub[4].InputGestureText -eq 'frei')
    $w.GetType().GetField('settings', $flags).GetValue($w).TargetsOf($abc) | Where-Object { $_.Name -eq 'd' } | ForEach-Object { $_.Number = 12 }; [void]$w.HandleKey('F5', $none); Wait-Ui 300; Assert-That 'Old entries without a key stay without' (-not (Get-Node 'd').Key); $w.AssignKey("$abc\d", 4)

    # keys belong to the open folder if it has subfolders, otherwise to its parent
    'x', 'y' | ForEach-Object { New-Item -ItemType Directory (Join-Path $abc "a\$_") | Out-Null; Start-Sleep -Milliseconds 30 }
    [void]$w.HandleKey('F5', $none); Wait-Ui 300; $w.AssignKey("$abc\a\x", 1); $w.AssignKey("$abc\a\y", 2); (Get-Node 'a').IsExpanded = $true; (Get-Node 'a').IsSelected = $true; Wait-For { (Get-Node 'x').Key -eq '1' }
    Assert-That 'Open folder with subfolders: their keys' ((Get-Node 'x').Key -eq '1' -and (Get-Node 'y').Key -eq '2' -and -not (Get-Node 'b').Key)
    (Get-Node 'y').IsSelected = $true; Wait-Ui 300; Assert-That 'Folder without subfolders keeps the keys around it' ((Get-Node 'x').Key -eq '1' -and (Get-Node 'y').Key -eq '2')
    $w.OpenRoot($abc); Wait-Ui 300; Assert-That 'Back on top: the old keys' ((Get-Node 'a').Key -eq '1' -and (Get-Node 'b').Key -eq '2' -and (Get-Node 'd').Key -eq '4')

    # with a main folder the keys are shared by all folders below it, at any depth
    $kt = Join-Path $root 'tief'; New-Item -ItemType Directory "$kt\H\A\B\C", "$kt\H\D", "$kt\H\_BestOf\s", "$kt\Neben" | Out-Null; 1..3 | ForEach-Object { [IO.File]::WriteAllText("$kt\H\$_.txt", $_) }
    $w.OpenRoot($kt); $w.MarkBase("$kt\H"); Open-All; (Get-Node 'H').IsSelected = $true; Wait-For { $grid.Items.Count -eq 3 -and (Get-Node 'C') }
    $can = $w.GetType().GetMethod('CanHaveKey', $flags); $may = "$kt\H\A\B\C", "$kt\H\D", "$kt\H\_BestOf\s", "$kt\H\_BestOf", "$kt\Neben", "$kt\H" | ForEach-Object { [int]$can.Invoke($w, [object[]]@($_.PSObject.BaseObject)) }
    Assert-That 'Keys: all folders in the main folder except those with a function' (($may -join '') -eq '110000')
    $w.AssignKey("$kt\H\A\B\C", 1); $w.AssignKey("$kt\H\D", 2); $w.SelectIndex(0); [void]$w.HandleKey('D1', $none); Wait-For { Test-Path "$kt\H\A\B\C\1.txt" }; Wait-Ui 200
    (Get-Node 'D').IsSelected = $true; Wait-Ui 300; Assert-That 'Keys: a deep folder has one, also while another folder is open' ((Test-Path "$kt\H\A\B\C\1.txt") -and (Get-Node 'C').Key -eq '1' -and (Get-Node 'D').Key -eq '2')
    $w.DeleteFolder("$kt\H\A"); Wait-For { -not (Test-Path "$kt\H\A") }; Wait-Ui 300; $w.AssignKey("$kt\H\D", 1); [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path "$kt\H\A\B\C" }; Wait-Ui 400; Open-All
    Assert-That 'Keys: a folder that comes back does not take a key away' ((Get-Node 'D').Key -eq '1' -and -not (Get-Node 'C').Key)
    $w.AssignKey("$kt\H\A\B\C", 1); Assert-That 'Keys: a key moves between levels' ((Get-Node 'C').Key -eq '1' -and -not (Get-Node 'D').Key -and $w.FindName('ToastText').Text -like '*bisher*D*')
    $w.DeleteFolder("$kt\H\A"); Wait-For { -not (Test-Path "$kt\H\A") }; Wait-Ui 300; [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path "$kt\H\A\B\C" }; Wait-Ui 400; Open-All; Assert-That 'Keys: undo gives the key of a deep folder back' ((Get-Node 'C').Key -eq '1')

    # a digit after a click on a folder gives it the key and moves no file
    [IO.File]::WriteAllText("$kt\H\D\d.txt", 'd'); Push-Folder 'D'; [void]$w.HandleKey('F5', $none); Wait-For { $grid.Items.Count -eq 1 }; [void]$w.HandleKey('D1', $none); Wait-Ui 200
    Assert-That 'Keys: click and digit gives the key, also if another folder had it' ((Get-Node 'D').Key -eq '1' -and -not (Get-Node 'C').Key -and (Test-Path "$kt\H\D\d.txt"))
    [void]$w.HandleKey('NumPad4', $none); $n4 = (Get-Node 'D').Key; [void]$w.HandleKey('D4', $none); Assert-That 'Keys: another digit changes it, the same one takes it away' ($n4 -eq '4' -and -not (Get-Node 'D').Key)
    $w.AssignKey("$kt\H\A\B\C", 5); [void]$w.HandleKey('Right', $none); [void]$w.HandleKey('D5', $none); Wait-For { Test-Path "$kt\H\A\B\C\d.txt" }; Assert-That 'Keys: at the files a digit moves them' (Test-Path "$kt\H\A\B\C\d.txt")
    Push-Folder 'H'; Wait-For { $grid.Items.Count -eq 2 }; [void]$w.HandleKey('D5', $none); Wait-For { @(Get-ChildItem "$kt\H" -File).Count -eq 1 }; Assert-That 'Keys: at the main folder a digit moves files' (@(Get-ChildItem "$kt\H" -File).Count -eq 1)

    # from one date folder to another the mark comes along
    $dt = Join-Path $root 'tage'; '2024-07-15\Sub', '2024-07-16 Geburtstag', 'Ausflug 2024-07-17', '2024-13-45', 'Ohne', '__ToDelete\2024-07-18' | ForEach-Object { New-Item -ItemType Directory (Join-Path $dt $_) -Force | Out-Null }
    $w.OpenRoot($dt); Wait-For { (Get-Node '2024-07-18') -and (Get-Node 'Sub') }; function Get-Marked { @('tage', '2024-07-15', 'Sub', '2024-07-16 Geburtstag', 'Ausflug 2024-07-17', '2024-13-45', 'Ohne', '2024-07-18' | Where-Object { (Get-Node $_).IsBase }) -join ',' }
    Push-Folder '2024-07-15'; Wait-Ui 300; $m0 = Get-Marked; [void]$w.HandleKey('H', $none); Wait-Ui 400; $m1 = Get-Marked; Assert-That 'Date folders: without a main folder only H sets it' ($m0 -eq '' -and $m1 -eq '2024-07-15')
    Push-Folder '2024-07-16 Geburtstag'; Wait-Ui 400; $m2 = Get-Marked; $note = $w.FindName('ToastText').Text; Push-Folder 'Ausflug 2024-07-17'; Wait-Ui 400; $m3 = Get-Marked; Save-Shot $w '91-date-main.png'
    Assert-That "Date folders: another one becomes the main folder by a click: $m2, $m3" ($m2 -eq '2024-07-16 Geburtstag' -and $m3 -eq 'Ausflug 2024-07-17' -and $note -eq 'Hauptordner: 2024-07-16 Geburtstag' -and (Get-Node 'Ausflug 2024-07-17').IsSelected -and (Get-Node '2024-07-15').IsOutside -and (Get-Node '2024-07-15').IsExpanded)
    $left = 'Ohne', '2024-13-45', '2024-07-18' | ForEach-Object { Push-Folder $_; Wait-Ui 300; Get-Marked }; Assert-That "Date folders: one without a real date and deleted ones change nothing" (-not ($left | Where-Object { $_ -ne 'Ausflug 2024-07-17' }))
    Push-Folder 'Sub'; Wait-Ui 400; Assert-That 'Date folders: a folder inside another one marks the date folder around it' ((Get-Marked) -eq '2024-07-15' -and (Get-Node 'Sub').IsSelected -and $w.FindName('ToastText').Text -eq 'Hauptordner: 2024-07-15')
    Push-Folder 'Ausflug 2024-07-17'; Wait-Ui 400; Push-Folder '2024-07-15'; Wait-Ui 400; [void]$w.HandleKey('Down', $none); Wait-Ui 300; $m4 = Get-Marked; [void]$w.HandleKey('Down', $none); Wait-Ui 400; $m5 = Get-Marked; Assert-That "Date folders: arrows do the same: $m4, $m5" ($m4 -eq '2024-07-15' -and $m5 -eq '2024-07-16 Geburtstag')
    Push-Folder 'Ohne'; Wait-Ui 300; [void]$w.HandleKey('H', $none); Wait-Ui 400; $m6 = Get-Marked; Push-Folder '2024-07-15'; Wait-Ui 400; $m7 = Get-Marked; [void]$w.HandleKey('H', $none); Wait-Ui 400; Assert-That 'Date folders: H always replaces it, from a folder without a date nothing comes along' ($m6 -eq 'Ohne' -and $m7 -eq 'Ohne' -and (Get-Marked) -eq '2024-07-15')
    # only on the same level, not below or above
    $lv = Join-Path $root 'ebenen'; 'A\2024-08-01\2024-08-02', 'A\2024-08-03', 'B\2024-08-04', '2024-08-05' | ForEach-Object { New-Item -ItemType Directory (Join-Path $lv $_) -Force | Out-Null }
    $w.OpenRoot($lv); Wait-For { (Get-Node '2024-08-02') -and (Get-Node '2024-08-04') }; $w.MarkBase("$lv\A\2024-08-01"); Wait-Ui 400; (Get-Node 'B').IsExpanded = $true; Wait-For { Get-Node '2024-08-04' }
    function Get-Day { @(1..5 | ForEach-Object { "2024-08-0$_" } | Where-Object { (Get-Node $_).IsBase }) -join ',' }
    $days = '2024-08-02', '2024-08-05', '2024-08-03', '2024-08-04', '2024-08-05', '2024-08-02' | ForEach-Object { Push-Folder $_; Wait-Ui 400; Get-Day }
    Assert-That "Date folders: only on the same level, beside it or in another folder: $days" (($days -join ' ') -eq '2024-08-01 2024-08-01 2024-08-03 2024-08-04 2024-08-04 2024-08-01')
    Push-Folder '2024-08-02'; Wait-Ui 300; [void]$w.HandleKey('H', $none); Wait-Ui 400; $d1 = Get-Day; Push-Folder '2024-08-01'; Wait-Ui 400; Assert-That 'Date folders: H works on every level, the folder above does not take over' ($d1 -eq '2024-08-02' -and (Get-Day) -eq '2024-08-02')
    $w.OpenRoot($dt); Wait-For { Get-Node '2024-07-16 Geburtstag' }; Wait-Ui 300
    $w.MarkReference("$dt\2024-07-16 Geburtstag"); Push-Folder '2024-07-16 Geburtstag'; Wait-Ui 400; Assert-That 'Date folders: the reference folder keeps its mark' ((Get-Marked) -eq '2024-07-15' -and (Get-Node '2024-07-16 Geburtstag').IsReference); $w.MarkReference($null)

    # marking opens only the first level
    $fl = Join-Path $root 'stufen'; 'X\X1\X2\X3', 'Y\Y1\Y2' | ForEach-Object { New-Item -ItemType Directory (Join-Path $fl $_) -Force | Out-Null }
    function Get-Opened2 { @('X', 'X1', 'X2', 'Y', 'Y1' | Where-Object { $x = Get-Node $_; $x -and $x.IsExpanded }) -join ',' }
    $w.OpenRoot($fl); Wait-For { Get-Node 'Y2' }; $w.MarkBase("$fl\Y"); Wait-Ui 300; $w.OpenRoot($photos); Wait-Ui 300; $w.OpenRoot($fl); Wait-For { Get-Node 'Y1' }; Wait-Ui 300; $o0 = Get-Opened2
    Push-Folder 'X'; [void]$w.HandleKey('H', $none); Wait-Ui 500; $o1 = Get-Opened2; [void]$w.HandleKey('F5', $none); Wait-Ui 500; $o2 = Get-Opened2
    Assert-That "Marking opens only the first level, also after F5: $o0 / $o1 / $o2" ($o0 -eq 'Y' -and $o1 -eq 'X' -and $o2 -eq 'X' -and (Get-Node 'X').IsBase)
    [void]$w.HandleKey('H', $none); Wait-Ui 500; $o3 = Get-Opened2; Assert-That "Without the mark only the folders it closed open again: $o3" ($o3 -eq 'X,Y'); [void]$w.HandleKey('H', $none); Wait-Ui 300
    Push-Folder 'X1'; Push-Folder 'X2'; Push-Folder 'X3'; Wait-Ui 300; [void]$w.AddTarget("$fl\X\X1\X2\X3", 'Erster'); Wait-Ui 400; Assert-That 'The first subfolder of the shown folder is visible at once' ((Get-Node 'X3').IsExpanded -and (Get-Node 'Erster'))

    # marked main folder: keys and all functions belong to it, wherever the user is
    $mb = Join-Path $root 'base'; 'Reise\Tag1', 'Reise\Tag2', 'Andere\innen' | ForEach-Object { New-Item -ItemType Directory (Join-Path $mb $_) -Force | Out-Null; Start-Sleep -Milliseconds 30 }
    $rs = Join-Path $mb 'Reise'; 1..3 | ForEach-Object { New-Picture (Join-Path $rs "Tag1\$_.jpg") 300 200 $_ }; New-Picture (Join-Path $mb 'Andere\o.jpg') 300 200 9; [IO.File]::WriteAllText((Join-Path $rs 'Tag1\v.mp4'), 'v')
    $w.OpenRoot($mb); Wait-Ui 300; (Get-Node 'Reise').IsExpanded = $true; Wait-Ui 100; $w.AssignKey("$mb\Reise", 1); $w.AssignKey("$mb\Andere", 2); $w.AssignKey("$rs\Tag1", 1); $w.AssignKey("$rs\Tag2", 2)
    Assert-That 'Unmarked: keys of the open folder' ((Get-Node 'Reise').Key -and -not (Get-Node 'Tag1').Key -and -not (Get-Node 'Reise').IsBase)
    $w.MarkBase($rs); Wait-For { (Get-Node 'Tag1').Key -eq '1' }
    Assert-That 'Marked: its subfolders have the keys' ((Get-Node 'Tag1').Key -eq '1' -and (Get-Node 'Tag2').Key -eq '2' -and -not (Get-Node 'Andere').Key -and (Get-Node 'Reise').IsBase)
    Assert-That 'Folders above and beside are grey, the marked one and its content are not' ((Get-Node 'base').IsOutside -and (Get-Node 'Andere').IsOutside -and -not (Get-Node 'Reise').IsOutside -and -not (Get-Node 'Tag1').IsOutside)
    Assert-That 'Folders beside are closed, the way to the marked one is open' (-not (Get-Node 'Andere').IsExpanded -and (Get-Node 'base').IsExpanded -and (Get-Node 'Reise').IsExpanded)
    (Get-Node 'Tag1').IsSelected = $true; Wait-For { $grid.Items.Count -eq 4 }; Save-Shot $w '29-base.png'
    (Get-Node 'Andere').IsExpanded = $true; [void]$w.HandleKey('F5', $none); Wait-Ui 300; Assert-That 'A grey folder opened by the user stays open' ((Get-Node 'Andere').IsExpanded -and (Get-Node 'innen').IsOutside)
    [void]$w.HandleKey('Delete', $none); Wait-For { Test-Path (Join-Path $rs '__ToDelete\1.jpg') }
    [void]$w.HandleKey('B', $none); Wait-For { Test-Path (Join-Path $rs '_BestOf\2.jpg') }; Wait-Ui 200; Assert-That 'B is shown at _BestOf' ((Get-Node '_BestOf').Key -eq 'B')
    $w.FindName('TidyVideos').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-For { Test-Path (Join-Path $rs '_Videos\v.mp4') }
    Assert-That 'Delete, star and videos go into the marked folder' ((Test-Path (Join-Path $rs '__ToDelete\1.jpg')) -and (Test-Path (Join-Path $rs '_BestOf\2.jpg')) -and (Test-Path (Join-Path $rs '_Videos\v.mp4')) -and $grid.Items[0].IsFavorite -and @(Get-ChildItem $mb -Directory).Count -eq 2 -and @(Get-ChildItem (Join-Path $rs 'Tag1') -Directory).Count -eq 0)
    (Get-Node 'Andere').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }; [void]$w.HandleKey('D2', $none); Wait-For { Test-Path (Join-Path $rs 'Tag2\o.jpg') }
    Assert-That 'Keys work from a folder outside' (Test-Path (Join-Path $rs 'Tag2\o.jpg'))
    Use-FavoriteQuestion 'Yes' { $w.DeleteFolder($rs) }; Wait-For { Test-Path (Join-Path $mb '__ToDelete\Reise\Tag2\o.jpg') }; Wait-Ui 200
    Assert-That 'Deleting the marked folder uses the top' ((Test-Path (Join-Path $mb '__ToDelete\Reise\Tag2\o.jpg')) -and -not (Test-Path $rs))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path $rs }; Wait-Ui 300; (Get-Node 'Reise').IsExpanded = $true; Wait-Ui 200
    Assert-That 'Undo brings mark and keys back' ((Get-Node 'Reise').IsBase -and (Get-Node 'Tag1').Key -eq '1' -and (Get-Node 'Tag2').Key -eq '2')
    $w.OpenRoot($photos); Wait-Ui 300; $w.OpenRoot($mb); Wait-Ui 300; Assert-That 'Mark is remembered' ((Get-Node 'Reise').IsBase -and -not (Get-Node 'Andere').IsExpanded -and (Get-Node 'Andere').IsOutside)
    $w.MarkBase($null); Wait-Ui 300; Assert-That 'Mark removed: nothing is grey' (-not (Get-Node 'Reise').IsBase -and (Get-Node 'Andere').Key -and -not (Get-Node 'Andere').IsOutside)

    # H marks the open folder, Shift+H opens the marked one
    [void]$w.HandleKey('H', $shift); Wait-Ui 100; Assert-That 'Shift+H without a mark explains itself' ($w.FindName('ToastText').Text -like 'Kein Hauptordner*')
    (Get-Node 'Reise').IsSelected = $true; Wait-Ui 200; [void]$w.HandleKey('H', $none); Wait-For { (Get-Node 'Reise').IsBase }; Assert-That 'H marks the open folder' ((Get-Node 'Reise').IsBase -and (Get-Node 'Reise').Key -eq 'H')
    (Get-Node 'Andere').IsSelected = $true; Wait-Ui 200; [void]$w.HandleKey('H', $shift); Wait-Ui 300; Assert-That 'Shift+H opens the marked folder' (Get-Node 'Reise').IsSelected
    (Get-Node 'Andere').IsSelected = $true; Wait-Ui 200; [void]$w.HandleKey('H', $none); Wait-Ui 300; Assert-That 'H moves the mark to another folder' ((Get-Node 'Andere').IsBase -and -not (Get-Node 'Reise').IsBase)
    [void]$w.HandleKey('H', $none); Wait-Ui 300; Assert-That 'H on the marked folder removes the mark' (-not (Get-Node 'Andere').IsBase)
    (Get-Node 'Reise').IsSelected = $true; Wait-Ui 200

    # search: the grid shows the open folder, the tree counts the hits in all folders
    $se = Join-Path $root 'search'; New-Item -ItemType Directory "$se\Nord\tief", "$se\Sued" -Force | Out-Null
    'Hund1.jpg', 'Katze1.jpg', 'Nord\Hund2.jpg', 'Nord\tief\hund3.jpg', 'Nord\tief\hund4.mp4', 'Sued\Katze2.jpg' | ForEach-Object { [IO.File]::WriteAllText("$se\$_", 'x') }
    $w.OpenRoot($se); Wait-For { Get-Node 'tief' }; (Get-Node 'Nord').IsExpanded = $false; Wait-For { $grid.Items.Count -eq 2 -and (Get-Node 'Nord').CountText -eq ' (1)' }; $box2 = $w.FindName('Search')
    $box2.Text = 'hund'; Wait-For { (Get-Node 'Nord').CountText -like '*darunter*' }
    Assert-That 'Search counts hits per folder' ($grid.Items.Count -eq 1 -and (Get-Node 'search').CountText -eq ' (1)' -and (Get-Node 'Nord').CountText -eq ' (1, darunter 2)' -and (Get-Node 'Sued').CountText -eq ' (0)' -and (Get-Node 'Nord').HasHits -and -not (Get-Node 'Sued').HasHits); Save-Shot $w '32-search.png'
    (Get-Node 'Nord').IsExpanded = $true; Wait-For { (Get-Node 'tief').CountText -eq ' (2)' -and (Get-Node 'Nord').CountText -eq ' (1)' }
    Assert-That 'Opened folder: hits stand at the subfolder' ((Get-Node 'tief').CountText -eq ' (2)' -and (Get-Node 'Nord').CountText -eq ' (1)')
    $w.FindName('FilterVideos').IsChecked = $true; Wait-For { (Get-Node 'tief').CountText -eq ' (1)' }; Assert-That 'Search respects the type filter' ((Get-Node 'tief').CountText -eq ' (1)' -and (Get-Node 'search').CountText -eq ' (0)'); $w.FindName('FilterAll').IsChecked = $true
    (Get-Node 'tief').IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 }; Assert-That 'Search stays when changing the folder' ($grid.Items.Count -eq 2 -and $box2.Text -eq 'hund')
    # clearing the search: X in the field or Esc
    (Get-Node 'search').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }; $clear = $w.FindName('ClearSearchButton'); $seen = $clear.Visibility; Save-Shot $w '74-search-x.png'; Invoke-Button 'ClearSearchButton'; Wait-For { (Get-Node 'Sued').CountText -eq ' (1)' }
    Assert-That 'X clears the search and disappears' ($seen -eq 'Visible' -and $box2.Text -eq '' -and $clear.Visibility -eq 'Collapsed' -and $grid.Items.Count -eq 2 -and -not (Get-Node 'search').HasHits)
    function Send-SearchKey($Key) { $box2.Text = 'hund'; Wait-Ui 100; [void][Windows.Input.Keyboard]::Focus($box2); $had = [object]::ReferenceEquals([Windows.Input.Keyboard]::FocusedElement, $box2); $ke = New-Object Windows.Input.KeyEventArgs ([Windows.Input.Keyboard]::PrimaryDevice), ([Windows.PresentationSource]::FromVisual($w)), 0, ([Windows.Input.Key]$Key); $ke.RoutedEvent = [Windows.Input.Keyboard]::PreviewKeyDownEvent; Invoke-Handler 'OnKey' $w $ke; "$had/$($box2.Text)" }
    $enter = Send-SearchKey 'Enter'; $esc = Send-SearchKey 'Escape'; Assert-That "Enter keeps the search, Esc clears it: $enter $esc" ($enter -eq 'True/hund' -and $esc -eq 'True/')
    $box2.Text = 'hund'; (Get-Node 'tief').IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 }
    $box2.Text = ''; Wait-For { (Get-Node 'search').CountText -eq ' (2)' }; Assert-That 'Without search all files count again' ((Get-Node 'search').CountText -eq ' (2)' -and (Get-Node 'Sued').CountText -eq ' (1)' -and -not (Get-Node 'Nord').HasHits)

    # settings: every key can be changed, only changes are written
    $prefs = Join-Path $root 'data\preferences.json'; $shiftKey = [Windows.Input.ModifierKeys]::Shift; $dlgKeys = @{}
    function Use-Settings([scriptblock]$Do, $Button = 'Ok') { $dlgKeys.Error = 'not opened'; $kt = New-Object Windows.Threading.DispatcherTimer; $kt.Interval = [TimeSpan]::FromMilliseconds(30)
        $kt.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.SettingsDialog] -and $_.IsLoaded } | Select-Object -First 1; if ($d) { $kt.Stop(); $dlgKeys.Error = ''; try { & $Do $d } catch { $dlgKeys.Error = "$_" }; if ($Button) { $d.FindName($Button).RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) } else { $d.Close() } } })
        $kt.Start(); $w.FindName('SettingsButton').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui 200; $kt.Stop() }
    function Set-Key($D, $Id, $Slot, $Key, $Mod = $none) { $D.Wait($Id, $Slot); $D.Press($Key, $Mod); $D.FindName('Message').Text }
    $map = { [PhotoSorter.Core.KeyMap]::Current }
    Use-Settings { param($d) $dlgKeys.Rows = $d.FindName('Rows').Children.Count; $dlgKeys.Reset = $d.FindName('ResetButton').IsEnabled }
    Assert-That "Settings list all keys, without a change there is no file $($dlgKeys.Error)" ($dlgKeys.Rows -eq [PhotoSorter.Core.KeyMap]::Commands.Count + 6 -and -not $dlgKeys.Reset -and -not (Test-Path $prefs))
    Use-Settings { param($d) [void](Set-Key $d 'Rename' 0 'Q') } $null; Assert-That 'Settings: cancel changes nothing' ((& $map).Label('Rename') -eq 'F2' -and -not (Test-Path $prefs))
    Use-Settings { param($d)
        $dlgKeys.Alt = Set-Key $d 'Rename' 1 'Q' 'Alt'; $dlgKeys.Fixed = Set-Key $d 'Rename' 1 'Up' 'Shift'; $d.Press('Escape', $none); $dlgKeys.Esc = $d.Map.KeyAt('Rename', 1).IsEmpty
        $dlgKeys.Loser = Set-Key $d 'Search' 1 'F2'; [void](Set-Key $d 'MarkBase' 0 'Q'); [void](Set-Key $d 'Right' 0 'D' 'Control'); [void](Set-Key $d 'Digit3' 1 'OemComma'); $d.Remove('Favorite', 0); $d.UpdateLayout(); Save-Shot $d '70-settings.png' }
    Assert-That "Keys that are not possible are refused: $($dlgKeys.Alt) $($dlgKeys.Fixed) $($dlgKeys.Error)" ($dlgKeys.Alt -like '*Alt*' -and $dlgKeys.Fixed -like '*Zeile hoch*' -and $dlgKeys.Esc)
    Assert-That "A key in use moves to its new command: $($dlgKeys.Loser)" ($dlgKeys.Loser -like '*Umbenennen*entfernt*' -and (& $map).Label('Rename') -eq '' -and (& $map).KeyAt('Search', 1).Label -eq 'F2')
    $json = Get-Content $prefs -Raw | ConvertFrom-Json; Assert-That "Only changed keys are in the file: $(($json.Keys.PSObject.Properties.Name) -join ',')" ((($json.Keys.PSObject.Properties.Name | Sort-Object) -join ',') -eq 'Digit3,Favorite,MarkBase,Rename,Right,Search' -and ($json.Keys.MarkBase -join ',') -eq 'Q' -and @($json.Keys.Rename).Count -eq 0 -and ($json.Keys.Favorite -join ',') -eq 'Insert')
    (Get-Node 'Nord').IsSelected = $true; Wait-Ui 300; [void]$w.HandleKey('H', $none); Wait-Ui 100; $old = (Get-Node 'Nord').IsBase; [void]$w.HandleKey('Q', $none); Wait-For { (Get-Node 'Nord').IsBase }
    Assert-That 'The new key works, the old one does not, the tree shows the new one' (-not $old -and (Get-Node 'Nord').IsBase -and (Get-Node 'Nord').Key -eq 'Q'); [void]$w.HandleKey('H', $shiftKey); Wait-Ui 100; [void]$w.HandleKey('Q', $none); Wait-For { -not (Get-Node 'Nord').IsBase }
    (Get-Node 'tief').IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 }; $w.SelectIndex(0); $dead = $w.HandleKey('Right', $none); $still = $grid.SelectedIndex; [void]$w.HandleKey('D', $ctrl); Assert-That 'A key with Ctrl moves on, the arrow does nothing any more' ($dead -and $still -eq 0 -and $grid.SelectedIndex -eq 1)
    Assert-That "Hints name the new keys: $($w.FindName('BaseHint').Text) $($w.FindName('RenameButton').ToolTip)" ($w.FindName('BaseHint').Text -like '*anklicken und Q dr*' -and $w.FindName('RenameButton').ToolTip -eq 'Umbenennen (nicht belegt)' -and $w.Resources['StarTip'] -like '*(Einfg)' -and $w.FindName('NextButton').ToolTip -like '*Strg+D*')
    $loaded = New-Object PhotoSorter.Core.KeyMap (, [PhotoSorter.Core.Preferences]::Load().Keys); Assert-That 'Changed keys are loaded again' (($loaded.Changes().Keys -join ',') -eq ((& $map).Changes().Keys -join ',') -and $loaded.Label('Right') -eq 'Strg+D')
    Use-Settings { param($d) $dlgKeys.Can = $d.FindName('ResetButton').IsEnabled; $d.FindName('ResetButton').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
    Assert-That 'Reset to default: all keys are back, the file is gone' ($dlgKeys.Can -and -not (& $map).HasChanges -and -not (Test-Path $prefs) -and $w.FindName('RenameButton').ToolTip -eq 'Umbenennen (F2)' -and $w.FindName('BaseHint').Text -like '*und H dr*')
    [IO.File]::WriteAllText($prefs, '{"Keys":{"Rename":["Quatsch","F7"],"Neues":["K"],"Done":["B"]}}'); $odd = New-Object PhotoSorter.Core.KeyMap (, [PhotoSorter.Core.Preferences]::Load().Keys); Remove-Item $prefs
    Assert-That 'File edited by hand: nonsense is skipped, unknown entries stay, no key is there twice' ($odd.Label('Rename') -eq 'F7' -and $odd.Changes()['Neues'][0] -eq 'K' -and $odd.Label('Done') -eq 'B' -and $odd.Label('Favorite') -eq 'Einfg')
    $w.FindName('Tree').Items[0].IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 -and (Get-Node 'search').IsSelected }

    # folders changed outside the program
    New-Item -ItemType Directory "$se\Neu\Innen" -Force | Out-Null; [IO.File]::WriteAllText("$se\Neu\a.jpg", 'x'); Wait-For { Get-Node 'Neu' }; Open-All; Wait-For { (Get-Node 'Innen') -and (Get-Node 'Neu').CountText -eq ' (1)' }
    Assert-That 'A folder made outside appears with its subfolder and count' ((Get-Node 'Innen') -and (Get-Node 'Neu').CountText -eq ' (1)')
    (Get-Node 'Innen').IsSelected = $true; Wait-Ui 300; Remove-Item "$se\Neu" -Recurse; Wait-For { -not (Get-Node 'Neu') -and (Get-Node 'search').IsSelected -and $grid.Items.Count -eq 2 }
    Assert-That 'An open folder deleted outside vanishes, the next one above opens' (-not (Get-Node 'Neu') -and (Get-Node 'search').IsSelected -and $grid.Items.Count -eq 2)
    Rename-Item "$se\Sued" 'West'; Wait-For { Get-Node 'West' }; Assert-That 'A folder renamed outside has its new name' ((Get-Node 'West') -and -not (Get-Node 'Sued'))

    }

    if (Test-Section 'Similar') {
    # similar pictures: 6 of A and 5 of B (other size, brightness and a small change), 4 of C are too few, 3 single ones
    $sim = Join-Path $root 'sim'; New-Item -ItemType Directory $sim | Out-Null
    1..6 | ForEach-Object { New-Blocks "$sim\a$_.jpg" 1 $_ }; 1..5 | ForEach-Object { New-Blocks "$sim\b$_.jpg" 2 $_ }; 1..4 | ForEach-Object { New-Blocks "$sim\c$_.jpg" 3 $_ }; 4..6 | ForEach-Object { New-Blocks "$sim\single$_.jpg" $_ 1 }
    [IO.File]::WriteAllText("$sim\broken.jpg", 'x'); $group = $w.FindName('GroupSimilar'); $w.OpenRoot($sim); Wait-For { $grid.Items.Count -eq 19 }; Wait-Ui 200
    $onAll = -not ('Initializer', 'Finalizer', 'GroupSimilar', 'FindDuplicates', 'FixVideos', 'CleanRaw', 'FlattenAll', 'GroupDate', 'GroupCamera', 'ShiftTime', 'SplitForeign' | Where-Object { -not $w.FindName($_).IsEnabled }); $offAll = -not ('FindInReference', 'SortUnedited', 'TidyVideos', 'TidyRaw', 'TidyOther' | Where-Object { $w.FindName($_).IsEnabled }); Save-Shot $w '39-nobase.png'
    Assert-That 'Without a main folder functions with something to do are on, with a hint' ($onAll -and $offAll -and $w.FindName('BaseHint').Visibility -eq 'Visible')
    # a function without a main folder asks for one. $Button: Top, Open or empty to cancel. The dialog of the function itself is closed.
    $bq = @{}
    function Use-BaseQuestion($Button, [scriptblock]$Do) { $bq.Clear(); $bq.Next = ''; $bt = New-Object Windows.Threading.DispatcherTimer; $bt.Interval = [TimeSpan]::FromMilliseconds(30)
        $bt.add_Tick({ $d = $app.Windows | Where-Object { $_.IsLoaded -and $_.GetType().Namespace -eq 'PhotoSorter.Dialogs' } | Select-Object -First 1; if (-not $d) { return }
            if ($d -isnot [PhotoSorter.Dialogs.BaseDialog]) { $bq.Next = $d.GetType().Name; if ($d -is [PhotoSorter.Dialogs.SimilarDialog]) { $bq.Start = $grid.SelectedItem.Name }; $d.Close(); return }
            $bq.Text = $d.FindName('Explanation').Text; $bq.Top = "$($d.FindName('Top').Visibility)"; $bq.Open = "$($d.FindName('Open').Visibility)"; $bq.Keep = "$($d.FindName('Keep').Visibility)"; $bq.Above = $d.FindName('AbovePath').Text; $bq.Default = [Windows.Input.FocusManager]::GetFocusedElement($d).Name
            $d.UpdateLayout(); Save-Shot $d $(if ($bq.Keep -eq 'Visible') { "87-change-base-$([bool]$bq.Above).png" } else { "72-base-$($bq.Open).png" })
            if ($Button) { $d.FindName($Button).RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) } else { $d.Close() } })
        $bt.Start(); & $Do; Wait-Ui 700; $bt.Stop() }
    function Get-Base { $w.GetType().GetProperty('BaseFolder', $flags).GetValue($w, $null) }
    $w.SelectIndex(3); $third = $grid.SelectedItem.Name; Use-BaseQuestion '' { [void]$w.HandleKey('S', $none) }
    Assert-That 'Cancelling the question for the main folder changes nothing' ($bq.Text -like '*Ähnliche Bilder gruppieren*' -and $bq.Top -eq 'Visible' -and $bq.Open -eq 'Collapsed' -and $bq.Default -eq 'Top' -and $bq.Next -eq '' -and -not (Get-Base))
    Use-BaseQuestion 'Top' { [void]$w.HandleKey('S', $none) }; Assert-That 'The function goes on with the same picture' ((Get-Base) -eq $sim -and $bq.Next -eq 'SimilarDialog' -and $bq.Start -eq $third)
    $w.MarkBase($null); Wait-Ui 300; Use-BaseQuestion 'Top' { [void]$w.HandleKey('F', $none) }
    Assert-That 'Nothing to do in the new main folder: a message says so' ((Get-Base) -eq $sim -and $bq.Next -eq '' -and $w.FindName('ToastText').Text -like '*nichts zu tun*'); $w.MarkBase($null); Wait-Ui 300
    $bs = Join-Path $root 'frage'; New-Item -ItemType Directory "$bs\Innen\Tief", "$bs\_RAW" | Out-Null; [IO.File]::WriteAllText("$bs\Innen\n.txt", 'n'); $w.OpenRoot($bs); Wait-For { Get-Node 'Innen' }; (Get-Node 'Innen').IsSelected = $true; Wait-For { $w.FindName('TidyOther').IsEnabled }
    Use-BaseQuestion 'Open' { Invoke-Button 'TidyOther' }; Wait-For { Test-Path "$bs\Innen\__ToDelete\Sonstiges\n.txt" }
    Assert-That 'The open folder can be chosen as main folder' ($bq.Top -eq 'Visible' -and $bq.Open -eq 'Visible' -and (Get-Base) -eq "$bs\Innen" -and (Test-Path "$bs\Innen\__ToDelete\Sonstiges\n.txt"))
    $w.MarkBase($null); (Get-Node '_RAW').IsSelected = $true; Wait-Ui 300; Use-BaseQuestion '' { [void]$w.HandleKey('I', $none) }; Assert-That 'A folder with a function is not offered' ($bq.Top -eq 'Visible' -and $bq.Open -eq 'Collapsed')
    # the open folder is outside the main folder: a warning offers to change it
    $wb = Join-Path $root 'wechsel'; New-Item -ItemType Directory "$wb\Alt\Tief\Tiefer", "$wb\Neu\Tag" | Out-Null; [IO.File]::WriteAllText("$wb\Neu\Tag\y.txt", 'y'); [IO.File]::WriteAllText("$wb\Alt\Tief\Tiefer\a.txt", 'a')
    $w.OpenRoot($wb); Wait-For { Get-Node 'Alt' }; $w.MarkBase("$wb\Alt"); Wait-Ui 300; (Get-Node 'Neu').IsExpanded = $true; Wait-For { Get-Node 'Tag' }; (Get-Node 'Tag').IsSelected = $true; Wait-For { $w.FindName('TidyOther').IsEnabled }
    Use-BaseQuestion '' { Invoke-Button 'TidyOther' }
    Assert-That 'Outside the main folder: a warning names both folders, cancelling changes nothing' ($bq.Text -like '*„Tag“*nicht im Hauptordner „Alt“*' -and $bq.Keep -eq 'Visible' -and $bq.Top -eq 'Visible' -and $bq.Open -eq 'Visible' -and $bq.Above -eq "$wb\Neu" -and $bq.Default -eq 'Open' -and (Get-Base) -eq "$wb\Alt" -and (Test-Path "$wb\Neu\Tag\y.txt"))
    Use-BaseQuestion 'Keep' { Invoke-Button 'TidyOther' }; Wait-For { Test-Path "$wb\Alt\__ToDelete\Sonstiges\y.txt" }
    Assert-That 'Outside the main folder: it can stay, the function goes on' ((Get-Base) -eq "$wb\Alt" -and (Test-Path "$wb\Alt\__ToDelete\Sonstiges\y.txt"))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Test-Path "$wb\Neu\Tag\y.txt") -and $w.FindName('TidyOther').IsEnabled }; Use-BaseQuestion 'Above' { Invoke-Button 'TidyOther' }; Wait-For { Test-Path "$wb\Neu\__ToDelete\Sonstiges\y.txt" }
    Assert-That 'Outside the main folder: change to the folder above, the function goes on there' ((Get-Base) -eq "$wb\Neu" -and (Test-Path "$wb\Neu\__ToDelete\Sonstiges\y.txt"))
    (Get-Node 'wechsel').IsSelected = $true; Wait-Ui 400; Use-BaseQuestion 'Top' { [void]$w.HandleKey('I', $none) }; Assert-That 'The folder around the main folder counts as outside' ($bq.Keep -eq 'Visible' -and $bq.Open -eq 'Collapsed' -and -not $bq.Above -and $bq.Default -eq 'Top' -and (Get-Base) -eq $wb -and $bq.Next -eq 'InitializeDialog')
    $w.MarkBase("$wb\Alt"); Wait-Ui 300; (Get-Node 'Tief').IsExpanded = $true; Wait-For { Get-Node 'Tiefer' }; (Get-Node 'Tiefer').IsSelected = $true; Wait-For { $w.FindName('TidyOther').IsEnabled }; Use-BaseQuestion '' { Invoke-Button 'TidyOther' }
    Assert-That 'No question anywhere inside the main folder' (-not $bq.Text -and (Test-Path "$wb\Alt\__ToDelete\Sonstiges\a.txt"))
    # folders inside a folder with a function have its colour
    $col = Join-Path $root 'farben'; New-Item -ItemType Directory "$col\_Videos\Alt", "$col\__ToDelete", "$col\Normal\Unter" | Out-Null; $w.OpenRoot($col); Wait-For { Get-Node 'Alt' }
    [void]$w.AddTarget("$col\_Videos", 'Neu'); [void]$w.AddTarget("$col\_Videos\Neu", 'Tiefer'); [void]$w.AddTarget("$col\__ToDelete", 'Weg2'); (Get-Node 'Neu').IsExpanded = $true; (Get-Node '__ToDelete').IsExpanded = $true; Wait-Ui 300; Save-Shot $w '44-colours.png'
    Assert-That 'New folders inside function folders are blue or grey like these' (-not ('Alt', 'Neu', 'Tiefer' | Where-Object { -not (Get-Node $_).IsSystem -or (Get-Node $_).IsSortedOut }) -and (Get-Node 'Weg2').IsSortedOut -and -not (Get-Node 'Unter').IsSystem)
    $w.OpenRoot($sim); Wait-For { $grid.Items.Count -eq 19 }; Wait-Ui 200

    # tile size with Ctrl and wheel
    $sl = $w.FindName('SizeSlider'); $s0 = $sl.Value; $c0 = $w.CellWidth; $w.ZoomGrid(2); Wait-Ui 100; $bigger = $w.CellWidth -gt $c0; $w.ZoomGrid(-50); $min = $sl.Value -eq $sl.Minimum; $sl.Value = $s0; Wait-Ui 100
    Assert-That 'Grid zoom changes the tiles and stops at the limit' ($bigger -and $min -and $w.CellWidth -eq $c0)

    # sections of functions can be closed
    $heads = 'MainHead', 'ReferenceHead' | ForEach-Object { $w.FindName($_) }; $fh = $w.FindName('FolderHead'); $treeBefore = $tree.ActualHeight; $openAll = $w.FindName('Initializer').IsVisible -and $w.FindName('TidyVideos').IsVisible -and $w.FindName('FindInReference').IsVisible
    function Switch-Head($H, $Wait = 450) { $H.IsChecked = -not $H.IsChecked; $H.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui $Wait }
    Assert-That 'The tree keeps its space with all sections open' ($tree.ActualHeight -ge 79)
    Assert-That 'Headings use the whole width of the side' ([Math]::Abs($heads[0].ActualWidth - $w.FindName('LeftPanel').ActualWidth) -lt 1)
    # Closes and opens again during the animation. Counts the heights in between instead of looking at a fixed time, which fails on a busy computer.
    $between = New-Object Collections.ArrayList
    function Watch-Fold($Head, $What) { $between.Clear(); $full = $What.ActualHeight
        $note = [EventHandler]{ if ($What.ActualHeight -gt 0 -and $What.ActualHeight -lt $full - 1) { [void]$between.Add($What.ActualHeight) } }.GetNewClosure()
        $w.add_LayoutUpdated($note); Switch-Head $Head 1; for ($k = 0; $k -lt 40 -and $between.Count -lt 2; $k++) { Wait-Ui 15 }; Save-Shot $w '51-folding.png'; Switch-Head $Head; $w.remove_LayoutUpdated($note)
        [Math]::Abs($What.ActualHeight - $full) -lt 1 }
    Assert-That 'Sections open and close with an animation, a second click turns it around' ((Watch-Fold $heads[0] $w.FindName('MainSection')) -and $between.Count -gt 0)
    Assert-That 'The folder section folds the same way' ((Watch-Fold $fh $w.FindName('FolderRow')) -and $between.Count -gt 0)
    Switch-Head $heads[0]; Save-Shot $w '41-sections.png'
    Assert-That 'A section closes alone, the tree gets the space, it is remembered' ($openAll -and -not $w.FindName('TidyVideos').IsVisible -and -not $w.FindName('Initializer').IsVisible -and $w.FindName('FindInReference').IsVisible -and $tree.ActualHeight -gt $treeBefore + 100 -and ([PhotoSorter.Core.Settings]::Load().ClosedSections -join ',') -eq 'MainHead')
    Switch-Head $heads[1]; $none3 = -not ($w.FindName('Initializer').IsVisible -or $w.FindName('FindInReference').IsVisible); $heads | ForEach-Object { Switch-Head $_ }
    Assert-That 'All sections close and open again' ($none3 -and $w.FindName('Initializer').IsVisible -and $w.FindName('TidyVideos').IsVisible -and [PhotoSorter.Core.Settings]::Load().ClosedSections.Count -eq 0)

    # sections are as high as their content, only the lists below the headings scroll
    $ms2 = $w.FindName('MainScroll'); $side = $w.FindName('LeftPanel'); $part = $w.FindName('MainSection').ActualHeight + $heads[0].ActualHeight; $headAt = { $heads[0].TranslatePoint((New-Object Windows.Point 0, 0), $side).Y }; $h1 = & $headAt
    $ms2.ScrollToEnd(); Wait-Ui 150; $h2 = & $headAt; $lastY = $w.FindName('FlattenAll').TranslatePoint((New-Object Windows.Point 0, $w.FindName('FlattenAll').ActualHeight), $ms2).Y; Save-Shot $w '77-functions-end.png'
    Assert-That "Main functions: more than half beside a short tree, scrolled below the heading: $part of $($side.ActualHeight), tree $($tree.ActualHeight)" ($part -gt $side.ActualHeight / 2 + 50 -and [Math]::Abs($tree.ActualHeight - 80) -le 2 -and $ms2.ComputedVerticalScrollBarVisibility -eq 'Visible' -and $ms2.VerticalOffset -gt 0 -and $h1 -eq $h2 -and $lastY -le $ms2.ActualHeight -and $heads[0].ActualWidth -gt $ms2.ViewportWidth)
    $ms2.ScrollToHome(); $many2 = @($ms2.Content.Children | Select-Object -Skip 6 | Where-Object Visibility -eq 'Visible'); $many2 | ForEach-Object { $_.Visibility = 'Collapsed' }; Wait-Ui 150; $few = $ms2.ComputedVerticalScrollBarVisibility; $fewH = $w.FindName('MainSection').ActualHeight; $many2 | ForEach-Object { $_.Visibility = 'Visible' }; Wait-Ui 150
    Assert-That "Without need there is no scroll bar and no empty space: $fewH" ($few -ne 'Visible' -and $fewH -lt 300 -and $ms2.ComputedVerticalScrollBarVisibility -eq 'Visible')
    Assert-That 'The functions as a whole have no scroll bar' ($w.FindName('Functions').ComputedVerticalScrollBarVisibility -ne 'Visible')
    Assert-That 'Folder heading is above the scrolled tree' ($tree.TranslatePoint((New-Object Windows.Point 0, 0), $w.FindName('LeftPanel')).Y -ge $fh.ActualHeight)
    # many folders: both share the space and scroll
    $lots = Join-Path $root 'viele'; 1..40 | ForEach-Object { New-Item -ItemType Directory ("$lots\Ordner {0:00}" -f $_) | Out-Null }; $w.OpenRoot($lots); Wait-For { Get-Node 'Ordner 40' }; Wait-Ui 400; $mainH = $ms2.ActualHeight; $treeH = $tree.ActualHeight; Save-Shot $w '80-many-folders.png'
    $rh = $heads[1].TranslatePoint((New-Object Windows.Point 0, $heads[1].ActualHeight), $side).Y; Assert-That "Many folders: tree and functions share the space: $treeH, $mainH" ([Math]::Abs($mainH - $treeH) -le 3 -and $ms2.ComputedVerticalScrollBarVisibility -eq 'Visible' -and $rh -lt $side.ActualHeight)
    Switch-Head $heads[0]; $treeAlone = $tree.ActualHeight; Switch-Head $heads[0]; Switch-Head $fh; $mainAlone = $ms2.ActualHeight; Switch-Head $fh; Assert-That "One section alone gets the space of the other: $treeAlone, $mainAlone" ($treeAlone -gt $treeH + $mainH - 5 -and $mainAlone -gt [Math]::Min($ms2.ExtentHeight, $treeH + $mainH) - 5 -and [Math]::Abs($ms2.ActualHeight - $mainH) -le 2)
    $w.OpenRoot($sim); Wait-For { $grid.Items.Count -eq 19 }; Wait-Ui 300
    $sel = $w.FindName('Functions').ActualHeight; Switch-Head $fh; Save-Shot $w '43-folders-closed.png'
    Switch-Head $heads[0]; $y = $fh, $heads[0], $heads[1] | ForEach-Object { $_.TranslatePoint((New-Object Windows.Point 0, 0), $w.FindName('LeftPanel')).Y }; Save-Shot $w '45-all-closed.png'; Switch-Head $heads[0]
    Assert-That 'Closed headings have the same distance' ([Math]::Abs(($y[1] - $y[0]) - ($y[2] - $y[1])) -lt 0.01)
    Assert-That 'Folders close, the functions move up' ($w.FindName('FolderRow').ActualHeight -le 1 -and $heads[0].TranslatePoint((New-Object Windows.Point 0, 0), $side).Y -le $fh.ActualHeight + 1 -and [PhotoSorter.Core.Settings]::Load().ClosedSections -contains 'FolderHead')
    Switch-Head $fh; Assert-That 'Folders open again' ($tree.ActualHeight -ge 79)
    $rows = @($w.FindName('MainScroll').Content.Children | ForEach-Object { if ($_.Name) { $_.Name } else { $_.Text } }); $at = [Array]::IndexOf($rows, 'Funktionsgruppen')
    Assert-That 'Group by date is the first of the function groups' (($rows[$at..($at + 3)] -join ',') -eq 'Funktionsgruppen,GroupDate,Initializer,Finalizer' -and @($rows -eq 'GroupDate').Count -eq 1)
    $tips = 'FolderHead', 'MainHead', 'ReferenceHead', 'Initializer', 'Finalizer', 'TidyVideos', 'TidyRaw', 'TidyOther', 'FixVideos', 'CleanRaw', 'FindDuplicates', 'SortUnedited', 'GroupSimilar', 'GroupDate', 'GroupCamera', 'ShiftTime', 'FlattenAll', 'FindInReference' | Where-Object { $t = $w.FindName($_).ToolTip; -not ($t -is [PhotoSorter.Controls.Tip] -and $t.MaxWidth -eq 320 -and $t.Title -and $t.Children.Count -ge 2) }
    Assert-That 'All functions have the same kind of tooltip' (-not $tips)

    # rectangle that selects files: cell size and columns from the panel, tiles are 3 smaller on each side
    $find1 = $w.GetType().GetMethod('FindChild', [Reflection.BindingFlags]'Static,NonPublic').MakeGenericMethod([PhotoSorter.Controls.VirtualizingWrapPanel]); $pan = $find1.Invoke($null, [object[]]@($grid.PSObject.BaseObject))
    $cols = $pan.Columns; $cw = $pan.ViewportWidth / $cols; $ch = $pan.ItemHeight; function At($X, $Y) { New-Object Windows.Point ($X * $cw), ($Y * $ch) }
    function Get-Picked { (0..($grid.Items.Count - 1) | Where-Object { $grid.SelectedItems.Contains($grid.Items[$_]) }) -join ',' }
    $hit = $pan.TranslatePoint((New-Object Windows.Point 1, ($pan.ViewportHeight - 1)), $grid); Assert-That 'Space between the tiles reacts to the mouse' ($null -ne $grid.InputHitTest($hit))
    $starts = $w.GetType().GetMethod('StartsBand', $flags); $one = $grid.Items[1].PSObject.BaseObject
    Assert-That 'Rectangle starts beside the picture, not on it, not on the scroll bar' ($starts.Invoke($w, [object[]]@((New-Object Windows.Controls.Border).PSObject.BaseObject, $one)) -and $starts.Invoke($w, [object[]]@($null, $null)) -and -not $starts.Invoke($w, [object[]]@((New-Object Windows.Controls.Image).PSObject.BaseObject, $one)) -and -not $starts.Invoke($w, [object[]]@((New-Object Windows.Controls.Primitives.ScrollBar).PSObject.BaseObject, $null)))
    $w.StartBand((At 0.5 0.5), $false); $w.MoveBand((At 1.5 1.5)); Wait-Ui 100; Save-Shot $w '40-band.png'; $p1 = Get-Picked; $w.MoveBand((At 0.6 1.2)); $p2 = Get-Picked; $w.EndBand($true); Wait-Ui 100
    Assert-That 'Rectangle selects what it touches and gives free what it leaves' ($p1 -eq "0,1,$cols,$($cols + 1)" -and $p2 -eq "0,$cols" -and (Get-Picked) -eq $p2 -and $w.FindName('Band').Visibility -eq 'Collapsed')
    $w.GetType().GetField('bandBefore', $flags).SetValue($w, $w.GetType().GetMethod('Selected', $flags).Invoke($w, $null))
    $w.StartBand((At 2.5 0.9), $true); $w.MoveBand((At 2.2 0.1)); $p1 = Get-Picked; [void]$w.HandleKey('Delete', $none); [void]$w.HandleKey('Escape', $none); Wait-Ui 200
    Assert-That 'Rectangle with Ctrl adds, Esc restores, other keys wait' ($p1 -eq "0,2,$cols" -and (Get-Picked) -eq "0,$cols" -and $grid.Items.Count -eq 19)
    $w.StartBand((At 0.5 0.5), $false); $w.MoveBand((At ($cols - 0.5) 40)); $p1 = $grid.SelectedItems.Count; $w.EndBand($true); Assert-That 'Rectangle also reaches tiles that are scrolled away' ($p1 -eq 19)
    $w.SelectIndex(0); $w.MarkBase($sim); Wait-Ui 300; Assert-That 'With a main folder they are on' ($w.FindName('Initializer').IsEnabled -and $w.FindName('FindDuplicates').IsEnabled -and $w.FindName('BaseHint').Visibility -eq 'Collapsed'); Wait-For { $grid.Items.Count -eq 19 }
    Assert-That 'Similar: button is on for a picture' $group.IsEnabled
    function Use-Similar([scriptblock]$Act) {
        $script:simError = $null; $script:simStep = 0
        $st = New-Object Windows.Threading.DispatcherTimer; $st.Interval = [TimeSpan]::FromMilliseconds(100)
        $st.add_Tick({
            $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.SimilarDialog] -and $_.IsLoaded } | Select-Object -First 1
            if (-not $d -or $d.FindName('Bar').Visibility -eq 'Visible') { return }
            $st.Stop(); try { & $Act $d } catch { $script:simError = $_ } finally { if ($d.IsVisible) { $d.Close() } }
        }.GetNewClosure())
        $st.Start(); [void]$w.HandleKey('S', $none); Wait-Ui 300; if ($script:simError) { Write-Output "      $($script:simError)" }
    }
    $got = @{}; $click = New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent)
    $w.SelectIndex(0); Use-Similar {
        param($d) $list = $d.FindName('Found'); $level = $d.FindName('Level'); $names = { ($list.Items | ForEach-Object Name | Sort-Object) -join ',' }
        $got.Usual = & $names; $got.First = $list.Items[0].Name; $got.All = $list.SelectedItems.Count; $got.State = $d.FindName('State').Text
        $got.Start = $level.Value; $level.Value = 100; $got.Wide = $list.Items.Count; $mv = $d.GetType().GetMethod('MoveLevel', $flags); $got.Drag = @(0, ($level.ActualWidth / 2), $level.ActualWidth | ForEach-Object { [void]$mv.Invoke($d, [object[]]@([double]$_)); $level.Value }) -join ','; $got.High = $level.ActualHeight; $level.Value = 0; $got.Narrow = $list.Items.Count; $level.Value = 50; $got.Again = & $names
        $got.Name = $d.FindName('Input').Text; $got.Marked = $d.FindName('Input').SelectedText; $got.Ready = $d.FindName('Ok').IsEnabled; $d.FindName('Input').Text = ''; $got.NoName = $d.FindName('Ok').IsEnabled; $d.FindName('Input').Text = 'Serie'; $list.SelectedItems.Remove(($list.Items | Where-Object { $_.Name -eq 'a3.jpg' })); $level.Value = 100; $level.Value = 50
        $got.Text = $d.FindName('Ok').Content; $got.Ok = $d.FindName('Ok').IsEnabled; $d.UpdateLayout(); Save-Shot $d '30-similar.png'; $d.FindName('Ok').RaiseEvent($click)
    }
    Assert-That 'Similar pictures are found, the start picture first' ($got.Usual -eq 'a1.jpg,a2.jpg,a3.jpg,a4.jpg,a5.jpg,a6.jpg' -and $got.First -eq 'a1.jpg' -and $got.All -eq 6 -and $got.State -like '5 ähnliche Bilder*1 ohne Vorschau*')
    Assert-That 'Slider changes the pictures at once' ($got.Wide -gt 6 -and $got.Narrow -lt 6 -and $got.Again -eq $got.Usual)
    Assert-That 'A name is suggested and selected' ($got.Name -eq 'Gruppe-01' -and $got.Marked -eq 'Gruppe-01' -and $got.Ready)
    Assert-That 'Slider follows the mouse over the whole bar' ($got.Drag -eq '0,50,100' -and $got.High -ge 40)
    Assert-That 'Name is needed, excluded picture stays excluded' (-not $got.NoName -and $got.Ok -and $got.Text -eq 'Erstellen und 5 Dateien verschieben')
    Wait-For { $grid.Items.Count -eq 14 }; Assert-That 'Similar pictures are moved into the new folder' (((Get-ChildItem "$sim\Serie" | ForEach-Object Name) -join ',') -eq 'a1.jpg,a2.jpg,a4.jpg,a5.jpg,a6.jpg' -and (Test-Path "$sim\a3.jpg"))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 19 }; Assert-That 'Undo similar' (@(Get-ChildItem $sim -File).Count -eq 19)
    Use-Similar { param($d) $got.Start2 = $d.FindName('Level').Value; $d.FindName('Level').Value = 90; $d.FindName('Input').Text = 'Leer'; $d.FindName('CreateOnly').RaiseEvent($click) }; Assert-That 'Only create moves nothing' ((Test-Path "$sim\Leer") -and @(Get-ChildItem $sim -File).Count -eq 19)
    New-Item -ItemType Directory "$sim\Gruppe-01", "$sim\gruppe-07", "$sim\Gruppe-alt" | Out-Null; Use-Similar { param($d) $got.Next = $d.FindName('Input').Text; $got.Start3 = $d.FindName('Level').Value }; Assert-That 'Slider always starts at 50 %' ($got.Start -eq 50 -and $got.Start2 -eq 50 -and $got.Start3 -eq 50); Assert-That 'Suggestion takes the next number' ($got.Next -eq 'Gruppe-08')
    Use-Similar { param($d) $d.FindName('Input').Text = 'leer'; $got.Taken = $d.FindName('Ok').IsEnabled }; Assert-That 'Similar: name in use is refused, closing changes nothing' (-not $got.Taken -and @(Get-ChildItem $sim -File).Count -eq 19)

    }

    if (Test-Section 'Dissolve') {
    # RAW: the picture inside is shown. Folder 1: small preview, folder 2: raw data as lossless JPEG, larger preview in between
    $rawDir = Join-Path $root 'raw'; New-Item -ItemType Directory $rawDir | Out-Null; New-Picture "$rawDir\in.jpg" 640 400 3; $inside = [IO.File]::ReadAllBytes("$rawDir\in.jpg"); Remove-Item "$rawDir\in.jpg"
    $ms = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $ms; $bw.Write([byte[]](0x49, 0x49, 42, 0)); $bw.Write([int]8)
    $bw.Write([int16]3); foreach ($t2 in @(0x112, 3, 1, 6), @(0x201, 4, 1, 200), @(0x202, 4, 1, $inside.Length)) { $bw.Write([int16]$t2[0]); $bw.Write([int16]$t2[1]); $bw.Write([int]$t2[2]); $bw.Write([int]$t2[3]) }; $bw.Write([int]60)
    $ms.Position = 60; $bw.Write([int16]4); foreach ($t2 in @(0x100, 4, 1, 6000), @(0x101, 4, 1, 4000), @(0x111, 4, 1, (200 + $inside.Length)), @(0x117, 4, 1, 400)) { $bw.Write([int16]$t2[0]); $bw.Write([int16]$t2[1]); $bw.Write([int]$t2[2]); $bw.Write([int]$t2[3]) }; $bw.Write([int]0)
    $ms.Position = 200; $bw.Write($inside); $bw.Write([byte[]](0xFF, 0xD8, 0xFF, 0xC3, 0, 11, 8, 15, 160, 23, 112, 1, 0x11, 0)); $bw.Write((New-Object byte[] 400)); [IO.File]::WriteAllBytes("$rawDir\DSC1.ARW", $ms.ToArray()); [IO.File]::WriteAllText("$rawDir\kaputt.ARW", 'nichts')
    $w.OpenRoot($rawDir); Wait-For { $grid.Items.Count -eq 2 -and $grid.Items[0].Thumb }; $rd = $tools::ReadDetails("$rawDir\DSC1.ARW")
    Assert-That 'RAW shows the picture inside, upright' ($grid.Items[0].Thumb.PixelHeight -eq 300 -and (Get-RedCorner "$rawDir\DSC1.ARW") -eq 'TR' -and $rd.Width -eq 4000 -and $rd.Height -eq 6000); Save-Shot $w '31-raw.png'
    Assert-That 'Damaged RAW does not disturb' (-not $grid.Items[1].Thumb)

    # a finished folder that gets new files is not finished any more
    $fin = Join-Path $root 'fertig'; New-Item -ItemType Directory "$fin\Ziel", "$fin\Quelle" | Out-Null; 'Ziel\a.txt', 'Quelle\b.txt', 'Quelle\c.txt' | ForEach-Object { [IO.File]::WriteAllText("$fin\$_", $_) }
    $w.OpenRoot($fin); Wait-For { Get-Node 'Ziel' }; $w.ToggleDone("$fin\Ziel"); $w.ToggleDone("$fin\Quelle"); $w.AssignKey("$fin\Ziel", 1); (Get-Node 'Quelle').IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 }; $w.SelectIndex(0)
    $key = "D$((Get-Node 'Ziel').Key)"; [void]$w.HandleKey($key, $none); Wait-For { Test-Path "$fin\Ziel\b.txt" }; Wait-Ui 300
    Assert-That 'New file: folder is not finished any more, the one it came from still is' (-not (Get-Node 'Ziel').IsDone -and (Get-Node 'Quelle').IsDone -and [PhotoSorter.Core.Settings]::Load().DoneFolders -notcontains "$fin\Ziel")
    [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path "$fin\Quelle\b.txt" }; Wait-Ui 300; Assert-That 'Undo: both folders are finished again' ((Get-Node 'Ziel').IsDone -and (Get-Node 'Quelle').IsDone)

    # redo: every kind of change gives the same result again and can be undone again
    $rd = Join-Path $root 'nochmal'; New-Item -ItemType Directory "$rd\A\Tief", "$rd\B", "$rd\Leer\Innen" | Out-Null; 'A\1.txt', 'A\2.txt', 'A\Tief\1.txt', 'B\3.txt' | ForEach-Object { [IO.File]::WriteAllText("$rd\$_", $_) }
    function Get-Rd { (Get-ChildItem $rd -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName + '|' + $(if (-not $_.PSIsContainer) { [IO.File]::ReadAllText($_.FullName) }) }) -join "`n" }
    $fo = [PhotoSorter.Core.FileOps]; $wrong = @(); $rd0 = Get-Rd
    $kinds = [ordered]@{ Move = { $fo::MoveTo([string[]]@("$rd\A\1.txt", "$rd\A\2.txt"), "$rd\Neu\Ziel", 'x') }; Copy = { $fo::CopyTo([string[]]@("$rd\A\1.txt"), "$rd\_BestOf", 'x') }
        Swap = { $fo::Rename([string[]]@("$rd\A\1.txt", "$rd\A\2.txt"), [string[]]@('2.txt', '1.txt')) }; Case = { $fo::RenameFolder("$rd\A", 'a') }; Folder = { $fo::MoveFolder("$rd\A", "$rd\B") }
        Dissolve = { $fo::DissolveFolder("$rd\A") }; Flatten = { $fo::Flatten($rd) }; Empty = { $fo::DeleteFolder("$rd\Leer", "$rd\__ToDelete") }; Delete = { $fo::DeleteFolder("$rd\A", "$rd\__ToDelete") } }
    foreach ($k in $kinds.Keys) { $o = & $kinds[$k]; $rd1 = Get-Rd; [void]$fo::Undo($o); $u1 = Get-Rd; $o2 = $fo::Redo($o); $rd2 = Get-Rd; [void]$fo::Undo($o2); $u2 = Get-Rd
        if ($rd1 -ceq $rd0 -or $u1 -cne $rd0 -or $rd2 -cne $rd1 -or $u2 -cne $rd0 -or $o2.Errors.Count) { $wrong += $k } }
    Assert-That "Redo repeats every kind of change: $wrong" ($wrong.Count -eq 0)
    $o = $fo::MoveTo([string[]]@("$rd\A\1.txt"), "$rd\B", 'x'); [void]$fo::Undo($o); [IO.File]::WriteAllText("$rd\B\1.txt", 'fremd'); $o2 = $fo::Redo($o)
    Assert-That 'Redo overwrites nothing' ([IO.File]::ReadAllText("$rd\B\1.txt") -eq 'fremd' -and [IO.File]::ReadAllText("$rd\B\1_2.txt") -eq 'A\1.txt'); [void]$fo::Undo($o2); Remove-Item "$rd\B\1.txt"
    # with the keys, two steps back and forth without a pause
    $w.OpenRoot($rd); Wait-For { Get-Node 'B' }; $w.AssignKey("$rd\B", 1); (Get-Node 'A').IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 }; $w.SelectIndex(0); [void]$w.HandleKey('D1', $none); [void]$w.HandleKey('D1', $none); Wait-For { Test-Path "$rd\B\2.txt" }; Wait-Ui 300
    'Z', 'Z', 'Y', 'Y' | ForEach-Object { [void]$w.HandleKey($_, $ctrl) }; Wait-Ui 800; $both = (Test-Path "$rd\B\1.txt") -and (Test-Path "$rd\B\2.txt") -and $grid.Items.Count -eq 0
    'Z', 'Z', 'Y' | ForEach-Object { [void]$w.HandleKey($_, $ctrl) }; Wait-Ui 800; Assert-That 'Ctrl+Y repeats what Ctrl+Z took back, step by step' ($both -and (Test-Path "$rd\B\1.txt") -and (Test-Path "$rd\A\2.txt") -and $grid.Items.Count -eq 1 -and $w.FindName('ToastText').Text -like 'Wiederholt:*')
    $w.SelectIndex(0); [void]$w.HandleKey('Delete', $none); Wait-For { Test-Path "$rd\__ToDelete\2.txt" }; Wait-Ui 300; [void]$w.HandleKey('Y', $ctrl); Wait-Ui 300
    Assert-That 'After a new change there is nothing to repeat' ((Test-Path "$rd\__ToDelete\2.txt") -and $w.FindName('ToastText').Text -like 'Nichts zu wiederholen*')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 1 }; $w.DissolveFolder("$rd\A"); Wait-For { -not (Test-Path "$rd\A") }; Wait-Ui 300; [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path "$rd\A\2.txt" }; Wait-Ui 300; (Get-Node 'A').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    [void]$w.HandleKey('Y', $ctrl); Wait-For { -not (Test-Path "$rd\A") }; Wait-Ui 400; Assert-That 'Redo with the open folder gone shows the one above' ($grid.Items.Count -eq 1 -and (Get-Node 'nochmal').IsSelected -and (Test-Path "$rd\Tief\1.txt"))

    # several folders at once
    $pk = Join-Path $root 'mehrere'; 'A', 'A\Tief', 'B', 'C', 'D', 'Ziel' | ForEach-Object { New-Item -ItemType Directory "$pk\$_" -Force | Out-Null; [IO.File]::WriteAllText("$pk\$_\$($_.Replace('\', '-')).txt", $_) }
    function Get-Pk { try { (Get-ChildItem $pk -Recurse | ForEach-Object { $_.FullName.Substring($pk.Length + 1) } | Sort-Object) -join ',' } catch { 'moving' } }
    function Get-Picks { (@($w.FindName('Tree').Items[0].Loaded() | Where-Object IsPicked | ForEach-Object Name) | Sort-Object) -join ',' }
    $pkAll = Get-Pk; $w.OpenRoot($pk); Wait-For { (Get-Node 'Tief') -and (Get-Node 'Ziel') }; $w.AssignKey("$pk\Ziel", 4); (Get-Node 'A').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    $w.PickFolder("$pk\B"); $p1 = Get-Picks; $w.PickFolder("$pk\C"); $w.PickFolder("$pk\B"); $p2 = Get-Picks; $w.PickFolder($pk); $p3 = Get-Picks; $w.PickFolder("$pk\B"); Wait-Ui 100; Save-Shot $w '70-folders.png'
    Assert-That "Ctrl adds and removes folders: $p1 | $p2" ($p1 -eq 'A,B' -and $p2 -eq 'A,C' -and $p3 -eq $p2)
    [void]$w.HandleKey('X', $none); Wait-For { -not (Test-Path "$pk\A") -and -not (Test-Path "$pk\B") -and -not (Test-Path "$pk\C") }; Wait-For { (Get-Pk) -ne 'moving' -and $grid.Items.Count -eq 3 }
    Assert-That "X dissolves all of them: $(Get-Pk)" ((Get-Pk) -eq ((('A.txt', 'B.txt', 'C.txt', 'D', 'D\D.txt', 'Tief', 'Tief\A-Tief.txt', 'Ziel', 'Ziel\Ziel.txt') | Sort-Object) -join ',') -and (Get-Picks) -eq '' -and $w.FindName('ToastText').Text -eq '3 Ordner aufgelöst')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Pk) -eq $pkAll }; Wait-Ui 300; Assert-That 'One undo restores all dissolved folders' ((Get-Pk) -eq $pkAll)
    $w.OpenRoot($pk); Wait-For { Get-Node 'Tief' }; $w.PickFolder("$pk\A"); $w.PickFolder("$pk\A\Tief"); [void]$w.HandleKey('X', $none); Wait-For { -not (Test-Path "$pk\A") }; Wait-Ui 300
    Assert-That "A folder and one inside it are dissolved: $(Get-Pk)" ((Test-Path "$pk\A-Tief.txt") -and (Test-Path "$pk\A.txt") -and -not (Test-Path "$pk\Tief")); [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Pk) -eq $pkAll }; Wait-Ui 300
    $w.OpenRoot($pk); Wait-For { Get-Node 'Tief' }; (Get-Node 'B').IsSelected = $true; Wait-Ui 200; $w.PickRange("$pk\D"); $r1 = Get-Picks; $w.PickRange("$pk\A"); $r2 = Get-Picks
    Assert-That "Shift takes all between: $r1 | $r2" ($r1 -eq 'B,C,D' -and $r2 -eq 'A,B,Tief')
    $w.PickRange("$pk\C"); [void]$w.HandleKey('Down', [Windows.Input.ModifierKeys]::Shift); Assert-That 'Shift and down adds the next one' ((Get-Picks) -eq 'B,C,D')
    [void]$w.HandleKey('D4', $none); Wait-For { (Test-Path "$pk\Ziel\D\D.txt") -and (Get-Picks) -eq '' }; Wait-Ui 300
    Assert-That 'A digit moves the folders, the open one is followed' ((Test-Path "$pk\Ziel\B\B.txt") -and (Test-Path "$pk\Ziel\C\C.txt") -and -not (Test-Path "$pk\B") -and $w.FindName('Tree').SelectedItem.FullPath -eq "$pk\Ziel\B")
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Pk) -eq $pkAll }; Wait-Ui 300; Assert-That 'One undo moves them back, the key stays' ((Get-Pk) -eq $pkAll -and (Get-Node 'Ziel').Key -eq '4')
    $w.OpenRoot($pk); Wait-For { Get-Node 'Tief' }; $w.PickFolder("$pk\C"); $w.PickFolder("$pk\D"); [void]$w.HandleKey('E', $none); $e1 = (Get-Node 'C').IsDone -and (Get-Node 'D').IsDone; [void]$w.HandleKey('E', $none)
    Assert-That 'E marks all and takes it back' ($e1 -and -not (Get-Node 'C').IsDone -and -not (Get-Node 'D').IsDone -and (Get-Picks) -eq 'C,D')
    [void]$w.HandleKey('F2', $none); Assert-That 'F2 needs a single folder' ($w.FindName('ToastText').Text -like '*einzelnen Ordner*')
    [void]$w.HandleKey('Delete', $none); Wait-For { (Test-Path "$pk\__ToDelete\C\C.txt") -and (Test-Path "$pk\__ToDelete\D\D.txt") }; Wait-Ui 300; Assert-That 'Delete takes all of them' (-not (Test-Path "$pk\C") -and -not (Test-Path "$pk\D") -and (Test-Path "$pk\B"))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Pk) -eq $pkAll }; Wait-Ui 300; $w.OpenRoot($pk); Wait-For { Get-Node 'Tief' }
    $w.PickFolder("$pk\C"); $w.PickFolder("$pk\D"); [void]$w.HandleKey('Space', $none); Wait-For { Test-Path "$pk\Gruppe-01\D\D.txt" }; Assert-That 'Space puts the folders into a new one at once' ((Test-Path "$pk\Gruppe-01\C\C.txt") -and (Test-Path "$pk\Gruppe-01\D\D.txt")); [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path "$pk\D\D.txt" }; Wait-Ui 300
    $w.PickFolder("$pk\C"); $w.PickFolder("$pk\D"); Use-Dialog 'Beide' { [void]$w.HandleKey('N', $none) }; Wait-For { Test-Path "$pk\Beide\D\D.txt" }; Assert-That 'N puts the folders into a new one' ((Test-Path "$pk\Beide\C\C.txt") -and (Test-Path "$pk\Beide\D\D.txt"))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Pk) -eq $pkAll }; Wait-Ui 300; Assert-That "Undo removes the new folder: $(Get-Pk)" ((Get-Pk) -eq $pkAll)
    Invoke-Handler 'OnTreeDrop' $tree (New-Drop 'PhotoSorterFolder' "$pk\C|$pk\D" (Get-Visual (Get-Node 'B'))); Wait-For { Test-Path "$pk\B\D\D.txt" }; Wait-Ui 300; Assert-That 'Dragging takes all of them' ((Test-Path "$pk\B\C\C.txt") -and (Test-Path "$pk\B\D\D.txt")); [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Pk) -eq $pkAll }; Wait-Ui 300
    $w.PickFolder("$pk\C"); $w.PickFolder("$pk\D"); [void]$w.HandleKey('Escape', $none); Assert-That 'Esc ends the choice' ((Get-Picks) -eq '' -and (Get-Pk) -eq $pkAll)

    # X: content goes one level up, the folder is removed, nothing is overwritten
    $dis = Join-Path $root 'aufloesen'; New-Item -ItemType Directory "$dis\Weg\Sub\Tief", "$dis\Sub", "$dis\_BestOf" | Out-Null; 'a.txt', 'Weg\a.txt', 'Weg\b.txt', 'Weg\Sub\c.txt', 'Weg\Sub\Tief\d.txt', '_BestOf\f.txt' | ForEach-Object { [IO.File]::WriteAllText("$dis\$_", "inhalt $_") }
    function Get-Dis { try { (Get-ChildItem $dis -Recurse | ForEach-Object { $_.FullName.Substring($dis.Length) + $(if (-not $_.PSIsContainer) { '=' + (Read-Shared $_.FullName) }) } | Sort-Object) -join '|' } catch { 'moving' } }
    $disBefore = Get-Dis; $w.OpenRoot($dis); Wait-For { (Get-Node 'Weg') -and $grid.Items.Count -eq 1 }; $w.AssignKey("$dis\Weg", 3)
    [void]$w.HandleKey('X', $none); Wait-Ui 200; Assert-That 'X on the top folder does nothing' ((Get-Dis) -eq $disBefore)
    (Get-Node '_BestOf').IsSelected = $true; Wait-Ui 200; [void]$w.HandleKey('X', $none); Wait-Ui 200; Assert-That 'X refuses function folders' ((Get-Dis) -eq $disBefore -and $w.FindName('ToastText').Text -like '*Funktion*')
    (Get-Node 'Weg').IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 }; [void]$w.HandleKey('H', $none); Wait-Ui 100; [void]$w.HandleKey('X', $none); Wait-Ui 200; Assert-That 'X refuses the main folder' ((Get-Dis) -eq $disBefore); [void]$w.HandleKey('H', $none); Wait-Ui 200
    [void]$w.HandleKey('Enter', $none); Wait-Ui 200; $wasSingle = $w.FindName('ViewSingle').IsChecked
    [void]$w.HandleKey('X', $none); Wait-For { -not (Test-Path "$dis\Weg") }; Wait-For { $grid.Items.Count -eq 3 }; Save-Shot $w '42-dissolve.png'
    Assert-That 'X in the single view leads to the grid of the folder above' ($wasSingle -and $w.FindName('ViewGrid').IsChecked -and $grid.IsVisible)
    Assert-That 'After X the keys are about folders' ($w.GetType().GetField('clickedFolder', $flags).GetValue($w) -eq $dis)
    Assert-That 'X moves everything up and removes the folder' (-not (Test-Path "$dis\Weg") -and [IO.File]::ReadAllText("$dis\a.txt") -eq 'inhalt a.txt' -and [IO.File]::ReadAllText("$dis\a_2.txt") -eq 'inhalt Weg\a.txt' -and (Test-Path "$dis\b.txt") -and (Test-Path "$dis\Sub_2\c.txt") -and (Test-Path "$dis\Sub_2\Tief\d.txt") -and $grid.Items.Count -eq 3 -and (Get-Node 'aufloesen').IsSelected)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Dis) -eq $disBefore }; Wait-Ui 300; Assert-That 'Undo restores the folder, its content and key' ((Get-Dis) -eq $disBefore -and (Get-Node 'Weg').Key -eq '3')

    # finished marks: the folder above stays finished only if both were
    foreach ($case in @($true, $true), @($true, $false), @($false, $true), @($false, $false)) {
        foreach ($fill in 'voll', 'leer') {
            $dn = Join-Path $root "done$fill$($case -join '')"; New-Item -ItemType Directory "$dn\Oben\Unten" | Out-Null; if ($fill -eq 'voll') { [IO.File]::WriteAllText("$dn\Oben\Unten\a.txt", 'a') }
            $w.OpenRoot($dn); Wait-For { Get-Node 'Oben' }; (Get-Node 'Oben').IsExpanded = $true; Wait-For { Get-Node 'Unten' }
            if ($case[0]) { $w.ToggleDone("$dn\Oben") }; if ($case[1]) { $w.ToggleDone("$dn\Oben\Unten") }
            $w.DissolveFolder("$dn\Oben\Unten"); Wait-For { -not (Test-Path "$dn\Oben\Unten") }; Wait-Ui 300
            Assert-That "Dissolve ($fill), above/below finished: $($case -join '/')" ([bool](Get-Node 'Oben').IsDone -eq ($case[0] -and $case[1]))
            [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path "$dn\Oben\Unten" }; Wait-Ui 300; (Get-Node 'Oben').IsExpanded = $true; Wait-For { Get-Node 'Unten' }
            Assert-That 'Undo gives both marks back' ([bool](Get-Node 'Oben').IsDone -eq $case[0] -and [bool](Get-Node 'Unten').IsDone -eq $case[1])
        }
    }

    # group by date: only EXIF counts, files without it stay
    $gd = Join-Path $root 'datum'; New-Item -ItemType Directory "$gd\2023-07-08" | Out-Null; New-Picture "$root\gd.jpg" 60 40 1; 'eins', 'zwei', 'drei' | ForEach-Object { Save-Oriented "$root\gd.jpg" "$gd\$_.jpg" 1 }
    Save-Oriented "$root\gd.jpg" "$gd\2023-07-08\eins.jpg" 1; New-Picture "$gd\ohne.jpg" 60 40 2; [IO.File]::WriteAllText("$gd\text.txt", 't')
    # another date, put directly into the bytes of the file
    $by = [IO.File]::ReadAllBytes("$gd\drei.jpg"); $tx = [Text.Encoding]::GetEncoding(28591).GetString($by); [IO.File]::WriteAllBytes("$gd\drei.jpg", [Text.Encoding]::GetEncoding(28591).GetBytes($tx.Replace('2023:07:08', '2022:12:31')))
    # HEIC: only the frame of the format around the EXIF block of a JPEG
    $ex = $tx.IndexOf("Exif`0`0"); [IO.File]::WriteAllBytes("$gd\iphone.heic", [Text.Encoding]::GetEncoding(28591).GetBytes("`0`0`0" + [char]24 + 'ftypheic' + ("`0" * 12) + 'infeExif' + ("`0" * 9) + $tx.Substring($ex)))
    function Get-Gd { (Get-ChildItem $gd -Recurse -File | ForEach-Object { $_.FullName.Substring($gd.Length + 1) } | Sort-Object) -join ',' }
    $gdBefore = Get-Gd; $w.OpenRoot($gd); Wait-For { $grid.Items.Count -eq 6 }; $w.MarkBase($gd); Wait-For { $w.FindName('GroupDate').IsEnabled }
    $gdSeen = @{}
    function Use-GroupDate([scriptblock]$Act) {
        $gt = New-Object Windows.Threading.DispatcherTimer; $gt.Interval = [TimeSpan]::FromMilliseconds(50)
        $gt.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.GroupDateDialog] -and $_.IsLoaded } | Select-Object -First 1; if (-not $d) { return }; $gt.Stop(); try { $gdSeen.Init = $d.FindName('Init').IsChecked; if (-not $gdSeen.With) { $d.FindName('Init').IsChecked = $false }; & $Act $d } catch { Write-Host $_ } finally { if ($d.IsVisible) { $d.Close() } } }.GetNewClosure())
        $gt.Start(); $w.FindName('GroupDate').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui 600
    }
    Use-GroupDate { param($d) $gdSeen.Day = ($d.Groups | ForEach-Object { "$($_.Key)=$($_.Value.Count)" }) -join ','; $gdSeen.Note = $d.FindName('Note').Text; $d.UpdateLayout(); Save-Shot $d '44-date.png'; $d.FindName('Month').IsChecked = $true; $gdSeen.Month = ($d.Groups | ForEach-Object Key) -join ','; $d.FindName('Year').IsChecked = $true; $gdSeen.Year = ($d.Groups | ForEach-Object Key) -join ',' }
    Assert-That 'Dates: day, month and year, HEIC as well' ($gdSeen.Day -eq '2022-12-31=1,2023-07-08=3' -and $gdSeen.Month -eq '2022-12,2023-07' -and $gdSeen.Year -eq '2022,2023' -and $gdSeen.Note -like '2 Dateien ohne*')
    Assert-That 'Closing the date dialog changes nothing' ((Get-Gd) -eq $gdBefore)
    function Get-Main { $m = $w.GetType().GetProperty('BaseFolder', [Reflection.BindingFlags]'NonPublic,Instance').GetValue($w); if ($m) { Split-Path $m -Leaf } }
    function Get-Open { Split-Path $w.GetType().GetField('folder', [Reflection.BindingFlags]'NonPublic,Instance').GetValue($w) -Leaf }
    Use-GroupDate { param($d) $d.FindName('Ok').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }; Wait-For { $grid.Items.Count -eq 1 }; Save-Shot $w '94-first-day.png'
    Assert-That "Then the first date folder is open and the main folder: $(Get-Main), $($w.FindName('ToastText').Text)" ((Get-Main) -eq '2022-12-31' -and (Get-Open) -eq '2022-12-31' -and (Get-Node '2022-12-31').IsBase -and (Get-Node '2022-12-31').IsSelected -and $w.FindName('ToastText').Text -like '*Hauptordner: 2022-12-31*')
    Assert-That 'Pictures are in the folder of their day, others stay, nothing is overwritten' ((Get-Gd) -eq ((('2022-12-31\drei.jpg', '2023-07-08\eins.jpg', '2023-07-08\eins_2.jpg', '2023-07-08\iphone.heic', '2023-07-08\zwei.jpg', 'ohne.jpg', 'text.txt') | Sort-Object) -join ',') -and (Get-Node '2022-12-31') -and -not (Get-Node '2023-07-08').Key)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Gd) -eq $gdBefore -and $grid.Items.Count -eq 6 }; Wait-Ui 200; Assert-That "Undo marks and opens the folder from before: $(Get-Main)" ((Get-Main) -eq (Split-Path $gd -Leaf) -and (Get-Open) -eq (Split-Path $gd -Leaf) -and $grid.Items.Count -eq 6)
    [void]$w.HandleKey('Y', $ctrl); Wait-For { (Get-Main) -eq '2022-12-31' -and $grid.Items.Count -eq 1 }; $again = (Get-Main) + (Get-Open); [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Gd) -eq $gdBefore -and $grid.Items.Count -eq 6 }; Wait-Ui 200; Assert-That "Redo marks it again, undo back once more: $again" ($again -eq '2022-12-312022-12-31' -and (Get-Main) -eq (Split-Path $gd -Leaf))
    Assert-That 'One undo brings all back and removes the new folder' ((Get-Gd) -eq $gdBefore -and -not (Test-Path "$gd\2022-12-31") -and (Test-Path "$gd\2023-07-08"))

    # sort again: existing folders, files in the wrong one, videos
    $ga = Join-Path $root 'nach'; New-Item -ItemType Directory "$ga\2023-07-08 Fest", "$ga\2022-12-31", "$ga\2021-05-05 Mein", "$ga\2020" | Out-Null; $eins = "$gd\eins.jpg"
    Copy-Item $eins "$ga\neu.jpg"; Copy-Item $eins "$ga\2022-12-31\falsch.jpg"; Copy-Item "$gd\drei.jpg" "$ga\2022-12-31\richtig.jpg"; Copy-Item $eins "$ga\2021-05-05 Mein\bleibt.jpg"; Copy-Item $eins "$ga\2020\jahr.jpg"
    function New-Mp4($Path, [DateTime]$Utc) { $s = [uint32]($Utc - [DateTime]'1904-01-01').TotalSeconds; $sb = [BitConverter]::GetBytes($s); [Array]::Reverse($sb); $mv = [byte[]]((0, 0, 0, 0) + $sb + (New-Object byte[] 92)); $all1 = [byte[]]((0, 0, 0, 16) + [Text.Encoding]::ASCII.GetBytes('ftypisom') + (0, 0, 0, 0) + (0, 0, 0, 116) + [Text.Encoding]::ASCII.GetBytes('moov') + (0, 0, 0, 108) + [Text.Encoding]::ASCII.GetBytes('mvhd') + $mv); [IO.File]::WriteAllBytes($Path, $all1) }
    New-Mp4 "$ga\film.mp4" ([DateTime]'2022-12-31 12:00'); New-Mp4 "$ga\VID_20230708_235900.mp4" ([DateTime]'2023-07-09 12:00'); [IO.File]::WriteAllText("$ga\alt.avi", 'x'); New-Mp4 "$ga\null.mp4" ([DateTime]'1904-01-01')
    $rec = [PhotoSorter.Core.VideoFile]::Recorded("$ga\film.mp4"); Assert-That "Video: time of the header in local time: $rec" ($rec -eq ([DateTime]::SpecifyKind([DateTime]'2022-12-31 12:00', 'Utc')).ToLocalTime())
    function Get-Ga { try { (Get-ChildItem $ga -Recurse -File | ForEach-Object { $_.FullName.Substring($ga.Length + 1) } | Sort-Object) -join ',' } catch { 'moving' } }
    $okClick = { param($d) $d.FindName('Ok').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
    $ga0 = Get-Ga; $w.OpenRoot($ga); Wait-For { $grid.Items.Count -eq 5 }; $w.MarkBase($ga); Wait-For { $w.FindName('GroupDate').IsEnabled }
    Use-GroupDate { param($d) $gdSeen.Again = ($d.Groups | ForEach-Object { "$($_.Key)=$($_.Value.Count)" }) -join ','; $d.UpdateLayout(); Save-Shot $d '79-again.png'; $d.FindName('Again').IsChecked = $false; $gdSeen.Only = ($d.Groups | ForEach-Object { "$($_.Key)=$($_.Value.Count)" }) -join ','; $d.FindName('Year').IsChecked = $true; $d.FindName('Again').IsChecked = $true; $gdSeen.AgainYear = ($d.Groups | ForEach-Object { "$($_.Key)=$($_.Value.Count)" }) -join ',' }
    Assert-That "Sort again: $($gdSeen.Again) / $($gdSeen.Only) / $($gdSeen.AgainYear)" ($gdSeen.Again -eq '2022-12-31=1,2023-07-08 Fest=3' -and $gdSeen.Only -eq '2022-12-31=1,2023-07-08 Fest=2' -and $gdSeen.AgainYear -eq '2022=1,2023=3')
    Use-GroupDate { param($d) & $okClick $d }; Wait-For { (Get-Main) -eq '2022-12-31' -and $grid.Items.Count -eq 2 }; Wait-Ui 300; $ga1 = Get-Ga; Assert-That "Sort again: the first folder that got files is the main folder: $(Get-Main)" ((Get-Main) -eq '2022-12-31')
    Assert-That "Existing folders are used, wrong files move, folders of the user stay: $ga1" ($ga1 -eq ((('2020\jahr.jpg', '2021-05-05 Mein\bleibt.jpg', '2022-12-31\film.mp4', '2022-12-31\richtig.jpg', '2023-07-08 Fest\falsch.jpg', '2023-07-08 Fest\neu.jpg', '2023-07-08 Fest\VID_20230708_235900.mp4', 'alt.avi', 'null.mp4') | Sort-Object) -join ','))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Ga) -eq $ga0 }; Wait-Ui 300; Assert-That 'Undo of sorting again' ((Get-Ga) -eq $ga0)
    (Get-Node '2022-12-31').IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 }; Use-GroupDate { param($d) $gdSeen.One = $d.FindName('Units').Visibility; & $okClick $d }; Wait-For { $grid.Items.Count -eq 1 }; Wait-Ui 300
    Assert-That 'From an open day folder files go to the folder beside it' ((Test-Path "$ga\2023-07-08 Fest\falsch.jpg") -and (Test-Path "$ga\2022-12-31\richtig.jpg") -and "$($gdSeen.One)" -eq 'Collapsed' -and $grid.Items.Count -eq 1 -and (Get-Main) -eq 'nach' -and (Get-Open) -eq '2022-12-31')
    Invoke-Button 'GroupDate'; Wait-Ui 400; Assert-That 'Nothing to correct: a message instead of the dialog' ($w.FindName('ToastText').Text -like 'Alle Dateien mit*')

    # every date folder is initialized
    $gi = Join-Path $root 'init'; New-Item -ItemType Directory "$gi\2022-12-31\_Videos", "$gi\2023-07-08\Eigene" | Out-Null; Copy-Item $eins "$gi\a.jpg"; Copy-Item $eins "$gi\b.jpg"; Copy-Item "$gd\drei.jpg" "$gi\c.jpg"; Copy-Item "$gd\drei.jpg" "$gi\d.jpg"; Copy-Item "$gd\drei.jpg" "$gi\2023-07-08\Eigene\x.jpg"
    [IO.File]::WriteAllBytes("$gi\roh.ARW", $(($jbb = [IO.File]::ReadAllBytes($eins)); $jbb + [byte[]](1, 2))); New-Mp4 "$gi\film.mp4" ([DateTime]'2022-12-31 12:00'); New-Mp4 "$gi\2022-12-31\_Videos\VID_20230708_100000.mp4" ([DateTime]'2023-07-08 12:00'); [IO.File]::WriteAllText("$gi\2023-07-08\notiz.txt", 'n')
    function Get-Gi { try { (Get-ChildItem $gi -Recurse -File | ForEach-Object { $_.FullName.Substring($gi.Length + 1) } | Sort-Object) -join ',' } catch { 'moving' } }
    $gi0 = Get-Gi; $w.OpenRoot($gi); Wait-For { $grid.Items.Count -eq 6 }; $w.MarkBase($gi); Wait-For { $w.FindName('GroupDate').IsEnabled }; $gdSeen.With = $true
    Use-GroupDate { param($d) $d.UpdateLayout(); Save-Shot $d '81-date-init.png'; & $okClick $d }; Wait-For { $w.FindName('ToastText').Text -like '*initialisiert*' }; Wait-Ui 400; $gdSeen.With = $false; $gi1 = Get-Gi
    # one search for all folders: each has its own doublet, x.jpg has the same content as c.jpg but is in another date folder
    $want = ((('2022-12-31\__ToDelete\Doublets\d.jpg', '2022-12-31\_Videos\film.mp4', '2022-12-31\c.jpg', '2023-07-08\__ToDelete\Doublets\b.jpg', '2023-07-08\__ToDelete\Sonstiges\notiz.txt', '2023-07-08\_RAW\roh.ARW', '2023-07-08\_Videos\VID_20230708_100000.mp4', '2023-07-08\a.jpg', '2023-07-08\Eigene\x.jpg') | Sort-Object) -join ',')
    Assert-That "Date folders are initialized, on by default, own subfolders stay: $gi1" ($gdSeen.Init -and $gi1 -eq $want -and (Get-Main) -eq '2022-12-31' -and (Get-Open) -eq '2022-12-31')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Gi) -eq $gi0 }; Wait-Ui 300; Assert-That 'One undo for grouping and initializing' ((Get-Gi) -eq $gi0 -and $grid.Items.Count -eq 6 -and -not (Test-Path "$gi\2023-07-08\_RAW"))

    # group by camera: one folder for each model, files without one stay
    $gc = Join-Path $root 'geraete'; New-Item -ItemType Directory $gc | Out-Null; 'a', 'b', 'c' | ForEach-Object { Save-Oriented "$root\gd.jpg" "$gc\$_.jpg" 1 }; New-Picture "$gc\ohne.jpg" 60 40 2; [IO.File]::WriteAllText("$gc\film.mp4", 'x')
    $l1 = [Text.Encoding]::GetEncoding(28591); [IO.File]::WriteAllBytes("$gc\c.jpg", $l1.GetBytes($l1.GetString([IO.File]::ReadAllBytes("$gc\c.jpg")).Replace('TestCam', 'X/Y:Cam')))
    function Get-Gc { (Get-ChildItem $gc -Recurse -File | ForEach-Object { $_.FullName.Substring($gc.Length + 1) } | Sort-Object) -join ',' }
    $gcAll = Get-Gc; $w.OpenRoot($gc); Wait-For { $grid.Items.Count -eq 5 }; $w.MarkBase($gc); Wait-For { $w.FindName('GroupCamera').IsEnabled }; $gcSeen = @{}
    function Use-GroupCamera([bool]$Go, [string[]]$Tick) {
        $ht = New-Object Windows.Threading.DispatcherTimer; $ht.Interval = [TimeSpan]::FromMilliseconds(50)
        $ht.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.GroupDateDialog] -and $_.IsLoaded } | Select-Object -First 1; if (-not $d) { return }; $ht.Stop()
            $gcSeen.List = ($d.Groups | ForEach-Object { "$($_.Key)=$($_.Value.Count)" }) -join ','; $gcSeen.Note = $d.FindName('Note').Text; $gcSeen.Title = $d.Title; $gcSeen.All = ($d.Choices | ForEach-Object { "$($_.Name)=$($_.Chosen)" }) -join ','; $d.UpdateLayout(); Save-Shot $d '75-camera.png'
            # clicks the boxes like the user: all off, then the wanted ones on
            if ($Tick) { $boxes = @(Get-Boxes $d.FindName('Devices')); $flip = { param($b) $b.IsChecked = -not $b.IsChecked; $b.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
                $boxes | Where-Object IsChecked | ForEach-Object { & $flip $_ }; $gcSeen.None = "$($d.FindName('Ok').IsEnabled) $($d.FindName('Ok').Content)"
                $boxes | Where-Object { $Tick -contains $_.Content.Text } | ForEach-Object { & $flip $_ }; $gcSeen.Ok = $d.FindName('Ok').Content; $gcSeen.Note2 = $d.FindName('Note').Text }
            if ($Go) { $d.FindName('Ok').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) } else { $d.Close() } }.GetNewClosure())
        $ht.Start(); Invoke-Button 'GroupCamera'; Wait-Ui 600 }
    function Get-Boxes($v) { for ($q = 0; $q -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($v); $q++) { $c = [Windows.Media.VisualTreeHelper]::GetChild($v, $q); if ($c -is [Windows.Controls.CheckBox]) { $c } else { Get-Boxes $c } } }
    Use-GroupCamera $false; Assert-That "Cameras are listed, cancel changes nothing: $($gcSeen.List)" ($gcSeen.List -eq 'TestCam=2,X-Y-Cam=1' -and $gcSeen.Note -eq '2 Dateien bleiben im Ordner.' -and $gcSeen.All -eq 'TestCam=True,X-Y-Cam=True,Ohne Gerät=False' -and $gcSeen.Title -like 'Nach Aufnahmeger*' -and (Get-Gc) -eq $gcAll)
    Use-GroupCamera $true; Wait-For { $grid.Items.Count -eq 2 }; Assert-That "Pictures are in the folder of their camera: $(Get-Gc)" ((Get-Gc) -eq 'film.mp4,ohne.jpg,TestCam\a.jpg,TestCam\b.jpg,X-Y-Cam\c.jpg'); Save-Shot $w '76-cameras.png'
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Gc) -eq $gcAll }; Wait-Ui 200; Assert-That 'One undo brings them back and removes the folders' ((Get-Gc) -eq $gcAll -and -not (Test-Path "$gc\TestCam"))
    Use-GroupCamera $true 'X-Y-Cam', 'Ohne Gerät'; Wait-For { $grid.Items.Count -eq 3 }; Assert-That "Devices can be chosen, also pictures without one: $(Get-Gc) / $($gcSeen.None) / $($gcSeen.Ok) / $($gcSeen.Note2)" ((Get-Gc) -eq 'a.jpg,b.jpg,film.mp4,Ohne Gerät\ohne.jpg,X-Y-Cam\c.jpg' -and $gcSeen.None -eq 'False Nichts ausgewählt' -and $gcSeen.Ok -eq '2 Dateien in 2 Ordner verschieben' -and $gcSeen.Note2 -eq '3 Dateien bleiben im Ordner.')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Gc) -eq $gcAll }; Wait-Ui 200
    $cf = [PhotoSorter.Dialogs.GroupDateDialog].GetMethod('CameraFolder', [Reflection.BindingFlags]'Static,NonPublic'); $cn = (@('CON', ' Cam. ', '...', '_RAW') | ForEach-Object { [string]$cf.Invoke($null, [object[]]@([string]$_)) }) -join '|'
    Assert-That "Camera names become valid folder names: $cn" ($cn -eq 'Kamera CON|Cam||Kamera _RAW')

    # shift the capture time: 09:10:11 on 2023-07-08 for all but one camera
    $st = Join-Path $root 'zeit'; New-Item -ItemType Directory "$st\_BestOf" | Out-Null; 'a', 'b', 'c' | ForEach-Object { Save-Oriented "$root\gd.jpg" "$st\$_.jpg" 1 }; Copy-Item "$gd\iphone.heic" "$st\d.heic"; New-Picture "$st\ohne.jpg" 60 40 2
    [IO.File]::WriteAllBytes("$st\c.jpg", $l1.GetBytes($l1.GetString([IO.File]::ReadAllBytes("$st\c.jpg")).Replace('TestCam', 'OtherCm'))); (Get-Item "$st\a.jpg").LastWriteTime = [DateTime]'2020-01-02'; Copy-Item "$st\a.jpg" "$st\_BestOf\a.jpg"; (Get-Item "$st\b.jpg").IsReadOnly = $true
    function Get-St { try { (Get-ChildItem $st -Recurse -File | Sort-Object FullName | ForEach-Object { $_.FullName + '|' + $_.LastWriteTimeUtc.Ticks + '|' + $_.IsReadOnly + '|' + (Get-FileHash $_.FullName).Hash }) -join "`n" } catch { 'busy' } }
    function Get-Time($File) { $o = 0; $t = $null; [PhotoSorter.Core.ExifTools]::Read("$st\$File", [ref]$o, [ref]$t); "{0:yyyy-MM-dd HH:mm:ss}" -f $t }
    # RAW files made of the EXIF block of the JPEG: plain, Olympus, Fujifilm, Canon CR3
    $jb = [IO.File]::ReadAllBytes("$st\a.jpg"); $at = $l1.GetString($jb).IndexOf("Exif`0`0") + 6; $tb = [byte[]]$jb[$at..($at + ($jb[$at - 8] * 256 + $jb[$at - 7]) - 9)]
    New-Item -ItemType Directory "$st\_RAW\Tief" | Out-Null; [IO.File]::WriteAllBytes("$st\_RAW\a.ARW", $tb); [IO.File]::WriteAllBytes("$st\_RAW\b.ARW", $l1.GetBytes($l1.GetString($tb).Replace('2023:07:08', '2022:07:08')))
    $rw = Join-Path $root 'zeitraw'; New-Item -ItemType Directory "$rw\Haupt\_RAW\Tief", "$rw\Haupt\__ToDelete" | Out-Null; 'o', 'f', 'k', 'Strand' | ForEach-Object { Copy-Item "$st\a.jpg" "$rw\Haupt\$_.jpg" }
    $ob = [byte[]]$tb.Clone(); if ($ob[0] -eq 0x49) { $ob[2] = 0x52; $ob[3] = 0x4F } else { $ob[2] = 0x4F; $ob[3] = 0x52 }; [IO.File]::WriteAllBytes("$rw\Haupt\o.ORF", $ob); [IO.File]::WriteAllBytes("$rw\Haupt\__ToDelete\o.ORF", $ob)
    $fh = New-Object byte[] 100; $l1.GetBytes('FUJIFILMCCD-RAW ').CopyTo($fh, 0); $fh[87] = 100; [IO.File]::WriteAllBytes("$rw\Haupt\_RAW\f.RAF", [byte[]]($fh + $jb))
    $little = $tb[0] -eq 0x49; $pat = if ($little) { "i$([char]0x87)`4`0`1`0`0`0" } else { "$([char]0x87)i`0`4`0`0`0`1" }; $pat = $pat -replace '4', [string][char]4 -replace '1', [string][char]1; $pe = $l1.GetString($tb).IndexOf($pat, [StringComparison]::Ordinal); $c2 = [byte[]]$tb.Clone(); [Array]::Copy($tb, $pe + 8, $c2, 4, 4)
    [IO.File]::WriteAllBytes("$rw\Haupt\_RAW\Tief\k.CR3", [byte[]]([byte[]](0, 0, 0, 24) + $l1.GetBytes('ftypcrx ') + (New-Object byte[] 20) + $l1.GetBytes('CMT1') + $tb + $l1.GetBytes('CMT2') + $c2 + (New-Object byte[] 40)))
    [IO.File]::WriteAllBytes("$rw\Haupt\_RAW\DSC9.ARW", $tb); [IO.File]::WriteAllText("$rw\Haupt\_RAW\f.NEF", 'nichts')
    function Get-Rw { (Get-ChildItem $rw -Recurse -File | Sort-Object FullName | ForEach-Object { (Get-FileHash $_.FullName).Hash }) -join ',' }
    function Get-RwTimes { ('o.jpg', 'o.ORF', '_RAW\f.RAF', '_RAW\Tief\k.CR3', '_RAW\DSC9.ARW', '__ToDelete\o.ORF' | ForEach-Object { $o = 0; $t = $null; [PhotoSorter.Core.ExifTools]::Read("$rw\Haupt\$_", [ref]$o, [ref]$t); "{0:dd HH}" -f $t }) -join ',' }
    $rw0 = Get-Rw; $rwt = Get-RwTimes; $rop = $ops::ShiftTime([string[]]('o', 'f', 'k' | ForEach-Object { "$rw\Haupt\$_.jpg" }), -600, "$rw\Haupt"); $rw1 = Get-RwTimes
    Assert-That "RAW files change with their picture (ORF, RAF, CR3): $rwt -> $rw1, $($rop.Label)" ($rwt -eq '08 09,08 09,08 09,08 09,08 09,08 09' -and $rw1 -eq '07 23,07 23,07 23,07 23,08 09,08 09' -and $rop.Label -like '*3 Bildern und 3 RAW-Dateien*' -and $rop.Errors.Count -eq 1)
    [void]$ops::Undo($rop); $rback = (Get-Rw) -eq $rw0; [void]$ops::ShiftTime([string[]]@("$rw\Haupt\Strand.jpg"), -600, "$rw\Haupt"); $rw2 = Get-RwTimes
    Assert-That "Undo also for RAW files, a renamed picture finds its RAW file: $rw2" ($rback -and $rw2 -eq '08 09,08 09,08 09,08 09,07 23,08 09')

    $st0 = Get-St; $w.OpenRoot($st); Wait-For { $grid.Items.Count -eq 5 }; $w.MarkBase($st); Wait-For { $w.FindName('ShiftTime').IsEnabled }; $stSeen = @{}
    function Use-Shift([scriptblock]$Act) {
        $zt = New-Object Windows.Threading.DispatcherTimer; $zt.Interval = [TimeSpan]::FromMilliseconds(50)
        $zt.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.ShiftTimeDialog] -and $_.IsLoaded } | Select-Object -First 1; if (-not $d) { return }; $zt.Stop(); try { & $Act $d } catch { Write-Host "FAIL $_" } finally { if ($d.IsVisible) { $d.Close() } } }.GetNewClosure())
        $zt.Start(); Invoke-Button 'ShiftTime'; Wait-Ui 600 }
    Use-Shift { param($d) $stSeen.Scopes = ($d.FindName('Scope').Items | ForEach-Object Content) -join ','; $stSeen.At = $d.FindName('Scope').SelectedIndex; $stSeen.Shift = $d.Shift; $stSeen.Note = $d.FindName('Note').Text; $d.FindName('Hours').Text = 'x'; $stSeen.Bad = $d.FindName('Ok').IsEnabled; $d.FindName('Hours').Text = '99999999'; $d.FindName('Hours').Text = '900000'; $d.FindName('Back').IsChecked = $true; $d.FindName('Hours').Text = '999999'; $stSeen.Far = $d.Shift
        $click = { param($n) $d.FindName($n).RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); $d.FindName('Hours').Text }; $d.FindName('Hours').Text = '1'; $stSeen.Spin = (& $click 'Less') + (& $click 'More') + (& $click 'More') + (& $click 'Less')
        $d.FindName('Hours').Text = '9'; [void](& $click 'More'); $stSeen.Back = $d.Shift; $d.UpdateLayout(); Save-Shot $d '78-shift.png' }
    Assert-That "Shift dialog: $($stSeen.Scopes) $($stSeen.Shift) $($stSeen.Back)" ($stSeen.Scopes -like '*(1),Alle Bilder im Ordner (5),*OtherCm (1)*TestCam (*' -and $stSeen.At -eq 1 -and $stSeen.Shift -eq 60 -and $stSeen.Back -eq -600 -and $stSeen.Spin -eq '1232' -and -not $stSeen.Bad -and $stSeen.Note -like '1 Bild ohne*' -and (Get-St) -eq $st0)
    Use-Shift { param($d) $d.FindName('Hours').Text = '10'; $d.FindName('Back').IsChecked = $true; $d.FindName('Ok').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }; Wait-For { $w.FindName('ToastText').Text -like 'Aufnahmezeit*' }; Wait-Ui 300
    $st1 = Get-St; $times = 'a.jpg', 'b.jpg', 'c.jpg', 'd.heic', '_BestOf\a.jpg', '_RAW\a.ARW' | ForEach-Object { Get-Time $_ } | Select-Object -Unique; $other = $tools::ReadDetails("$st\a.jpg"); $dec = [Windows.Media.Imaging.BitmapFrame]::Create([Uri]"$st\a.jpg", 'None', 'OnLoad').Metadata.DateTaken
    Assert-That "Capture time is shifted in all files, also the favourite, Windows reads it: $times, $dec" (@($times).Count -eq 1 -and $times -eq '2023-07-07 23:10:11' -and ([DateTime]$dec).Day -eq 7 -and $other.Taken.Day -eq 7)
    $keep = (Get-Item "$st\a.jpg").LastWriteTime -eq [DateTime]'2020-01-02' -and (Get-Item "$st\b.jpg").IsReadOnly -and ($grid.Items | Where-Object Name -eq 'a.jpg').IsFavorite; Assert-That "Date of the file, write protection and star stay, a RAW file of another picture too" ($keep -and (Get-Time '_RAW\b.ARW') -eq '2022-07-08 09:10:11')
    Use-GroupDate { param($d) $gdSeen.Shifted = ($d.Groups | ForEach-Object { "$($_.Key)=$($_.Value.Count)" }) -join ',' }; Assert-That "Group by date uses the new time: $($gdSeen.Shifted)" ($gdSeen.Shifted -eq '2023-07-07=4')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-St) -eq $st0 }; Wait-Ui 300; $back = (Get-St) -eq $st0; $mem = ($grid.Items | Where-Object Name -eq 'a.jpg').Taken.Day; [void]$w.HandleKey('Y', $ctrl); Wait-For { (Get-St) -eq $st1 }; Wait-Ui 300; $redo = (Get-St) -eq $st1; [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-St) -eq $st0 }; Wait-Ui 300
    Assert-That 'Undo gives back every byte, redo shifts again' ($back -and $mem -eq 8 -and $redo -and (Get-St) -eq $st0)
    Use-Shift { param($d) $sc = $d.FindName('Scope'); $sc.SelectedIndex = (0..($sc.Items.Count - 1) | Where-Object { $sc.Items[$_].Content -like '*OtherCm*' }); $stSeen.Again = $d.Shift; $d.FindName('Forward').IsChecked = $true; $d.FindName('Hours').Text = '24'; $d.FindName('Ok').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }; Wait-For { (Get-Time 'c.jpg') -like '2023-07-09*' }; Wait-Ui 300
    Use-Shift { param($d) $stSeen.Third = $d.Shift; $d.FindName('Hours').Text = '7' }; Use-Shift { param($d) $stSeen.Fourth = $d.Shift }
    Assert-That "Shift: hours and direction are suggested again, not those of a cancelled dialog: $($stSeen.Again), $($stSeen.Third), $($stSeen.Fourth)" ($stSeen.Again -eq -600 -and $stSeen.Third -eq 1440 -and $stSeen.Fourth -eq 1440 -and [PhotoSorter.Core.Settings]::Load().ShiftHours -eq 24)
    Assert-That 'Only one camera is shifted' ((Get-Time 'c.jpg') -eq '2023-07-09 09:10:11' -and (Get-Time 'a.jpg') -eq '2023-07-08 09:10:11'); $bad = $ops::ShiftTime([string[]]@("$st\ohne.jpg"), 60); Assert-That 'A file without capture time is refused' ($bad.Errors.Count -eq 1 -and $bad.Steps.Count -eq 0)
    (Get-Item "$st\b.jpg").IsReadOnly = $false

    # own photos and pictures from the internet
    $net = Join-Path $root 'netz'; New-Item -ItemType Directory $net | Out-Null; New-Picture "$net\web.jpg" 300 200 4; New-Picture "$net\p.jpg" 300 200 5; Save-Oriented "$net\p.jpg" "$net\eigen.jpg" 1; Remove-Item "$net\p.jpg"; [IO.File]::WriteAllText("$net\film.mp4", 'x')
    $lt = [Text.Encoding]::GetEncoding(28591); [IO.File]::WriteAllBytes("$net\fremd.jpg", $lt.GetBytes($lt.GetString([IO.File]::ReadAllBytes("$net\eigen.jpg")).Replace('TestCam', 'OtherCm')))
    [IO.File]::WriteAllBytes("$net\datum.jpg", $lt.GetBytes($lt.GetString([IO.File]::ReadAllBytes("$net\eigen.jpg")).Replace('TestCam', "`0`0`0`0`0`0`0")))
    function Get-Net { (Get-ChildItem $net -Recurse -File | ForEach-Object { $_.FullName.Substring($net.Length + 1) } | Sort-Object) -join ',' }
    $dlgSeen = @{}
    function Use-Own([scriptblock]$Act) {
        $ot = New-Object Windows.Threading.DispatcherTimer; $ot.Interval = [TimeSpan]::FromMilliseconds(50)
        $ot.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.OwnPhotosDialog] -and $_.IsLoaded } | Select-Object -First 1; if (-not $d) { return }; $ot.Stop(); try { & $Act $d } catch { Write-Host "FAIL $_" } finally { if ($d.IsVisible) { $d.Close() } } }.GetNewClosure())
        $ot.Start(); Invoke-Button 'SplitForeign'; Wait-Ui 500
    }
    $click = [Windows.Controls.Primitives.ButtonBase]::ClickEvent; $netAll = Get-Net
    $w.OpenRoot($net); Wait-For { $grid.Items.Count -eq 5 }; $w.MarkBase($net); Wait-For { $w.FindName('SplitForeign').IsEnabled }
    Use-Own { param($d) $dlgSeen.First = ($d.Choices | ForEach-Object { "$($_.Key)=$($_.Own)" }) -join ','; Save-Shot $d '64-own.png' }
    Assert-That "Devices are listed, only pictures without any are taken for foreign: $($dlgSeen.First)" ($dlgSeen.First -like '*?date=True,?=False' -and $dlgSeen.First -like '*TestCam=True*' -and $dlgSeen.First -like '*OtherCm=True*' -and (Get-Net) -eq $netAll)
    Use-Own { param($d) ($d.Choices | Where-Object Key -eq 'OtherCm').Own = $false; $d.FindName('Ok').RaiseEvent((New-Object Windows.RoutedEventArgs $click)) }; Wait-For { $grid.Items.Count -eq 3 }
    Assert-That "Foreign pictures are in _Internet: $(Get-Net)" ((Get-Net) -eq '_Internet\fremd.jpg,_Internet\web.jpg,datum.jpg,eigen.jpg,film.mp4' -and (Get-Node '_Internet').IsSystem)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Net) -eq $netAll }; Wait-For { $grid.Items.Count -eq 5 }
    Use-Own { param($d) $dlgSeen.Again = ($d.Choices | ForEach-Object { "$($_.Key)=$($_.Own)/$($_.Note)" }) -join ',' }
    Assert-That "Devices are remembered: $($dlgSeen.Again)" ((Get-Net) -eq $netAll -and $dlgSeen.Again -like '*OtherCm=False/,*' -and $dlgSeen.Again -like '*TestCam=True/,*' -and (Get-Content (Join-Path $root 'data\settings.json') -Raw) -match 'OtherCm')

    }

    if (Test-Section 'Cleanup') {
    # RAW cleanup: only RAW files whose picture is gone are moved. The pictures may be anywhere in the main folder, but not beside it or in __ToDelete.
    $rc = Join-Path $root 'rawclean'; New-Item -ItemType Directory "$rc\Haupt\_RAW\Tief", "$rc\Haupt\Urlaub", "$rc\Haupt\_BestOf", "$rc\Haupt\__ToDelete", "$rc\Daneben" | Out-Null
    'da.ARW', 'weg.ARW', 'nie.CR2', 'fav.NEF', 'neben.DNG', 'IMG_0005.DNG', 'DSC_0001.NEF', 'zwei_2.ARW', 'notiz.txt', 'Tief\tief.ARW', 'film.ARW' | ForEach-Object { [IO.File]::WriteAllText("$rc\Haupt\_RAW\$_", "raw $_") }
    'Urlaub\DA.jpg', '__ToDelete\weg.jpg', '_BestOf\fav.jpg', '..\Daneben\neben.heic', 'IMG_E0005.jpg', '__ToDelete\IMG_0005.heic', 'DSC_0002.jpg', 'zwei.jpg', 'film.mp4', 'weg.ARW' | ForEach-Object { [IO.File]::WriteAllText("$rc\Haupt\$_", "bild $_") }
    # renamed pictures are recognized by their capture time (a JPEG inside a RAW name is enough to have one)
    New-Picture "$root\t.jpg" 60 40 1; Save-Oriented "$root\t.jpg" "$rc\Haupt\_RAW\DSC7.ARW" 1; Save-Oriented "$root\t.jpg" "$rc\Haupt\Urlaub\Strand 01.jpg" 1
    $hasTime = $tools::ReadDetails("$rc\Haupt\_RAW\DSC7.ARW").Taken
    $w.OpenRoot($rc); Wait-For { Get-Node 'Haupt' }; $w.MarkBase("$rc\Haupt"); (Get-Node 'Urlaub').IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 }
    function Get-Tree { try { (Get-ChildItem $rc -Recurse -File | Sort-Object FullName | ForEach-Object { $_.FullName + '|' + $_.Length }) -join "`n" } catch { "moving" } }
    function Invoke-Clean { $script:task = $w.CleanUpRaw(); Wait-For { $script:task.IsCompleted }; Wait-Ui 300 }
    $before = Get-Tree; Assert-That 'RAW cleanup: button is on' ($w.FindName('CleanRaw').IsEnabled -and $w.FindName('Finalizer').IsEnabled)
    # both function groups open their dialog, the finalization runs the RAW cleanup
    function Use-GroupDialog($Type, $Shot, [bool]$Ok, $Start) { $script:seen = $false; $dt = New-Object Windows.Threading.DispatcherTimer; $dt.Interval = [TimeSpan]::FromMilliseconds(30)
        $dt.add_Tick({ $d = $app.Windows | Where-Object { $_.GetType().Name -eq $Type -and $_.IsLoaded } | Select-Object -First 1; if ($d) { $dt.Stop(); $script:seen = $true; Save-Shot $d $Shot; if ($Ok) { if ($Type -eq 'FinalizeDialog') { $d.FindName('Delete').IsChecked = $false }; $d.FindName('Ok').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) } else { $d.Close() } } })
        $dt.Start(); & $Start; Wait-Ui 300; $dt.Stop() }
    Use-GroupDialog 'InitializeDialog' '48-init.png' $false { [void]$w.HandleKey('I', $none) }; Assert-That 'I opens the initialization, cancel changes nothing' ($seen -and (Get-Tree) -eq $before)
    $pressCheck = { $w.FindName('Finalizer').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
    Use-GroupDialog 'FinalizeDialog' '49-final.png' $false $pressCheck; Assert-That 'Finalize: cancel changes nothing' ($seen -and (Get-Tree) -eq $before)
    Use-GroupDialog 'FinalizeDialog' '49-final.png' $true { [void]$w.HandleKey('F', $none) }; Wait-For { Test-Path "$rc\Haupt\__ToDelete\RAW" }; Wait-For { $w.FindName('Finalizer').IsEnabled }; Wait-Ui 300
    Assert-That 'Finalize with F runs the RAW cleanup' ((Get-Tree) -ne $before -and (Test-Path "$rc\Haupt\__ToDelete\RAW")); [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Tree) -eq $before }; Wait-Ui 300
    # both ticked: cleans up and deletes __ToDelete without another question. The files are put back from a copy.
    $rcSaved = "$root\rcSaved"; Copy-Item $rc $rcSaved -Recurse; $rawBefore = @(Get-ChildItem "$rc\Haupt\_RAW" -Recurse -File).Count
    $script:asked = 0; $ft = New-Object Windows.Threading.DispatcherTimer; $ft.Interval = [TimeSpan]::FromMilliseconds(30)
    $ft.add_Tick({ foreach ($d in @($app.Windows | Where-Object { $_.IsLoaded })) {
        if ($d.GetType().Name -eq 'ConfirmDialog') { $script:asked++; $d.Close() }
        elseif ($d.GetType().Name -eq 'FinalizeDialog') { $d.FindName('Ok').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) } } })
    $ft.Start(); & $pressCheck; Wait-For { -not (Test-Path "$rc\Haupt\__ToDelete") }; Wait-Ui 300; $ft.Stop()
    Assert-That 'Finalize: cleans up and deletes __ToDelete without another question' ($asked -eq 0 -and -not (Test-Path "$rc\Haupt\__ToDelete") -and @(Get-ChildItem "$rc\Haupt\_RAW" -Recurse -File).Count -lt $rawBefore -and (Test-Path "$rc\Haupt\Urlaub") -and (Test-Path "$rc\Daneben") -and $w.FindName('ToastText').Text -like '*endg*')
    Get-ChildItem $rc | Remove-Item -Recurse -Force; Get-ChildItem $rcSaved | Copy-Item -Destination $rc -Recurse; $w.OpenRoot($rc); $w.MarkBase("$rc\Haupt"); Wait-Ui 500
    Invoke-Clean; Save-Shot $w '38-rawclean.png'
    Assert-That 'RAW cleanup: only RAW files without a picture are moved' (((Get-ChildItem "$rc\Haupt\__ToDelete\RAW" | Sort-Object Name | ForEach-Object Name) -join ',') -eq 'DSC_0001.NEF,film.ARW,neben.DNG,nie.CR2,tief.ARW,weg.ARW')
    Assert-That 'RAW cleanup: a renamed picture keeps its RAW file' ($hasTime -and (Test-Path "$rc\Haupt\_RAW\DSC7.ARW"))
    Assert-That 'RAW cleanup: files outside _RAW and other files stay' ((Test-Path "$rc\Haupt\weg.ARW") -and (Test-Path "$rc\Haupt\_RAW\notiz.txt"))
    Invoke-Clean; Assert-That 'RAW cleanup: nothing left to do' ($w.FindName('ToastText').Text -like 'Zu jeder RAW-Datei*')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Tree) -eq $before }; Assert-That 'RAW cleanup: undo' ((Get-Tree) -eq $before)
    $script:task = $w.CleanUpRaw(); $w.GetType().GetMethod('CancelSearch', $flags).Invoke($w, $null); Wait-For { $script:task.IsCompleted }; Wait-Ui 200
    $acl = Get-Acl "$rc\Haupt\Urlaub"; $deny = Get-Acl "$rc\Haupt\Urlaub"; $deny.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule ([Security.Principal.WindowsIdentity]::GetCurrent().User), 'ListDirectory', 'Deny'))
    if (Test-Path "$rc\Haupt\__ToDelete\RAW") { [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Tree) -eq $before } }
    Set-Acl "$rc\Haupt\Urlaub" $deny; Invoke-Clean; $msg = $w.FindName('ToastText').Text; Set-Acl "$rc\Haupt\Urlaub" $acl
    Assert-That 'RAW cleanup: an unreadable folder stops it' ($msg -like '*Urlaub*nicht gelesen*' -and (Get-Tree) -eq $before)
    $w.OpenRoot("$rc\Haupt\_RAW"); $w.MarkBase("$rc\Haupt\_RAW"); Wait-Ui 300; Assert-That 'RAW cleanup: off if only _RAW is open' (-not $w.FindName('CleanRaw').IsEnabled)

    # duplicates: only exactly the same content counts, the oldest creation date stays
    $dup = Join-Path $root 'dup'; New-Item -ItemType Directory "$dup\Unter" -Force | Out-Null
    New-Blocks "$dup\neu.jpg" 1 1; Copy-Item "$dup\neu.jpg" "$dup\alt.jpg"; Copy-Item "$dup\neu.jpg" "$dup\a.jpg"; Copy-Item "$dup\neu.jpg" "$dup\Unter\gleich.jpg"; New-Blocks "$dup\aehnlich.jpg" 1 2
    $same = [IO.File]::ReadAllBytes("$dup\neu.jpg"); $same[$same.Length - 3] = $same[$same.Length - 3] -bxor 1; [IO.File]::WriteAllBytes("$dup\einbyte.jpg", $same)
    'v1.mp4', 'v2.mp4' | ForEach-Object { [IO.File]::WriteAllText("$dup\$_", 'film') }; 'leer1.txt', 'leer2.txt' | ForEach-Object { [IO.File]::WriteAllText("$dup\$_", '') }
    @{ 'neu.jpg' = '2022-01-01'; 'alt.jpg' = '2019-01-01'; 'a.jpg' = '2021-01-01'; 'v1.mp4' = '2020-05-05'; 'v2.mp4' = '2020-05-04' }.GetEnumerator() | ForEach-Object { (Get-Item "$dup\$($_.Key)").CreationTime = $_.Value }
    (Get-Item "$dup\alt.jpg").LastWriteTime = '2024-01-01'
    # subfolders: t1 and t2 are the same, t2 is older; favourites and sorted out files are even older but do not count
    New-Item -ItemType Directory "$dup\Unter\Tief", "$dup\_BestOf", "$dup\Unter\__ToDelete" -Force | Out-Null; (Get-Item "$dup\Unter\gleich.jpg").CreationTime = '2023-01-01'
    'Unter\t1.txt', 'Unter\Tief\t2.txt', '_BestOf\t3.txt', 'Unter\__ToDelete\t4.txt' | ForEach-Object { [IO.File]::WriteAllText("$dup\$_", 'text in Unterordnern') }
    @{ 'Unter\t1.txt' = '2022-01-01'; 'Unter\Tief\t2.txt' = '2021-01-01'; '_BestOf\t3.txt' = '2018-01-01'; 'Unter\__ToDelete\t4.txt' = '2018-01-01' }.GetEnumerator() | ForEach-Object { (Get-Item "$dup\$($_.Key)").CreationTime = $_.Value }
    New-Item -ItemType Directory "$dup\Unter\_ToDelete" | Out-Null; [IO.File]::WriteAllText("$dup\Unter\_ToDelete\t5.txt", 'text in Unterordnern'); (Get-Item "$dup\Unter\_ToDelete\t5.txt").CreationTime = '2017-01-01'
    cmd /c mklink /J "$dup\Unter\Link" "$dup\Unter\Tief" | Out-Null
    # a copy number loses against an older date, the number of a camera does not count
    $num = Join-Path $root 'num'; New-Item -ItemType Directory $num | Out-Null
    @(@('Strand_2.jpg', 'a', '2010-01-01'), @('Strand.jpg', 'a', '2020-01-01'), @('Strand_2_3.jpg', 'a', '2009-01-01'), @('IMG_1234.jpg', 'bb', '2010-01-01'), @('Neu.jpg', 'bb', '2020-01-01'), @('x_2.jpg', 'ccc', '2020-01-01'), @('x_3.jpg', 'ccc', '2010-01-01'), @('y_12.jpg', 'dddd', '2010-01-01'), @('y.jpg', 'dddd', '2020-01-01')) | ForEach-Object { [IO.File]::WriteAllText("$num\$($_[0])", $_[1]); (Get-Item "$num\$($_[0])").CreationTime = $_[2] }
    # a script block cannot run on the threads of the search: this getter is always false
    $never = [Delegate]::CreateDelegate([Func[bool]], [Threading.Thread]::CurrentThread, [Threading.Thread].GetProperty('IsThreadPoolThread').GetGetMethod())
    $s = New-Object PhotoSorter.Core.DuplicateSearch ([string[]](Get-ChildItem $num).FullName), $never
    $s.Run(); Assert-That 'Duplicates: files with a copy number go first' ((($s.Superfluous().Keys | Split-Path -Leaf | Sort-Object) -join ',') -eq 'Neu.jpg,Strand_2.jpg,Strand_2_3.jpg,x_2.jpg,y.jpg')
    $w.OpenRoot($dup); $w.MarkBase($dup); Wait-For { $grid.Items.Count -eq 9 }; $find = $w.FindName('FindDuplicates'); $dq = @{ Button = 'Yes'; Count = 0 }
    # the button asks first: $dq.Button is the answer
    $pressFind = { $script:qf = New-Object Windows.Threading.DispatcherTimer; $qf.Interval = [TimeSpan]::FromMilliseconds(30)
        $qf.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.ConfirmDialog] -and $_.IsLoaded } | Select-Object -First 1; if ($d) { $qf.Stop(); $dq.Count++; $dq.Text = "$($d.FindName('Heading').Text) $($d.FindName('Yes').Content)/$($d.FindName('No').Content)/$($d.FindName('Yes').IsDefault)"; Save-Shot $d '50-ask-duplicates.png'
            if ($dq.Button -eq 'No') { $d.Close() } else { $d.FindName('Yes').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) } } })
        $qf.Start(); $find.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); $qf.Stop() }
    $dq.Button = 'No'; & $pressFind; Wait-Ui 500; Assert-That "Duplicates: asks first, no changes nothing: $($dq.Text)" ($dq.Count -eq 1 -and $dq.Text -eq 'Doubletten-Cleanup starten? Ja/Nein/True' -and $find.IsEnabled -and $w.FindName('WorkPanel').Visibility -ne 'Visible' -and $grid.Items.Count -eq 9 -and -not (Test-Path "$dup\__ToDelete")); $dq.Button = 'Yes'
    Assert-That 'Duplicate button is on' $find.IsEnabled; & $pressFind
    Assert-That 'Duplicates: progress is shown' ($w.FindName('WorkPanel').Visibility -eq 'Visible' -and -not $find.IsEnabled)
    Wait-For { $grid.Items.Count -eq 6 }; Wait-Ui 200; Save-Shot $w '33-duplicates.png'
    Assert-That 'Duplicates go to __Doublets, the oldest stays' (((Get-ChildItem "$dup\__ToDelete\Doublets" | Sort-Object Name | ForEach-Object Name) -join ',') -eq 'a.jpg,gleich.jpg,neu.jpg,t1.txt,v1.mp4' -and (Test-Path "$dup\alt.jpg") -and (Test-Path "$dup\v2.mp4"))
    Assert-That 'Similar, one byte different and empty files stay, also the oldest in a subfolder, favourites and sorted out files' (@('aehnlich.jpg', 'einbyte.jpg', 'leer1.txt', 'leer2.txt', 'Unter\Tief\t2.txt', '_BestOf\t3.txt', 'Unter\__ToDelete\t4.txt' | Where-Object { Test-Path "$dup\$_" }).Count -eq 7)
    Open-All
    Assert-That 'Sorted out folders are grey, also with the old name' ((Get-Node 'Doublets').IsSortedOut -and [PhotoSorter.Core.FolderNode]::IsSortedOutName('_ToDelete') -and -not [PhotoSorter.Core.FolderNode]::IsSortedOutName('_BestOf'))
    Assert-That 'System folders are marked, others not' ((Get-Node '_BestOf').IsSystem -and -not (Get-Node 'Unter').IsSystem -and -not (Get-Node 'Doublets').Key)
    $link = $w.FindName('OriginalLink'); $pressLink = { $link.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
    Assert-That 'No link outside Doublets' ($w.FindName('OriginalPanel').Visibility -eq 'Collapsed')
    (Get-Node 'Doublets').IsSelected = $true; Wait-For { $grid.Items.Count -eq 5 -and $link.Content -eq "$dup\alt.jpg" }; Assert-That 'Link to the original' ($link.Content -eq "$dup\alt.jpg" -and $link.IsVisible -and -not $find.IsEnabled); Save-Shot $w '34-original.png'
    & $pressLink; Wait-For { $grid.Items.Count -eq 6 -and $grid.SelectedItem.Name -eq 'alt.jpg' }; Assert-That 'Click shows and selects the original' ($grid.SelectedItem.FilePath -eq "$dup\alt.jpg" -and (Get-Node 'dup').IsSelected)
    Move-Item "$dup\alt.jpg" "$dup\Unter\woanders.jpg"; (Get-Node 'Doublets').IsSelected = $true; Wait-For { $link.Content -eq "$dup\Unter\woanders.jpg" }
    Assert-That 'A moved original is found by its content' ($link.Content -eq "$dup\Unter\woanders.jpg"); Move-Item "$dup\Unter\woanders.jpg" "$dup\alt.jpg"; (Get-Node 'dup').IsSelected = $true; Wait-For { $grid.Items.Count -eq 6 }
    & $pressFind; Wait-For { $w.FindName('ToastText').Text -like 'Keine Doubletten*' }; Assert-That 'No more duplicates' ($w.FindName('ToastText').Text -like 'Keine Doubletten*')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 9 }; Assert-That 'Undo duplicates, also into subfolders, both new folders are gone' (-not (Test-Path "$dup\__ToDelete") -and @(Get-ChildItem $dup -File).Count -eq 9 -and $grid.Items.Count -eq 9 -and (Test-Path "$dup\Unter\gleich.jpg") -and (Test-Path "$dup\Unter\t1.txt"))
    & $pressFind; $w.GetType().GetMethod('CancelSearch', $flags).Invoke($w, $null); Wait-Ui 500; Assert-That 'Cancelled duplicate search moves nothing' (@(Get-ChildItem $dup -File).Count -eq 9 -and $find.IsEnabled)

    # restore from __ToDelete: the log tells where a file was, also after renaming, a moved folder and a restart
    $rf = Join-Path $root 'restore'; New-Item -ItemType Directory "$rf\A", "$rf\B\Tief", "$rf\Weg" | Out-Null; 'A\1.txt', 'A\2.txt', 'B\Tief\3.txt', 'Weg\4.txt', 'fremd.txt' | ForEach-Object { [IO.File]::WriteAllText("$rf\$_", $_) }
    function Get-Rf { (Get-ChildItem $rf -Recurse -File | ForEach-Object { $_.FullName.Substring($rf.Length + 1) } | Sort-Object) -join ',' }
    $ops = [PhotoSorter.Core.FileOps]; $trash = "$rf\__ToDelete"; [void]$ops::MoveTo([string[]]@("$rf\A\1.txt"), $trash, 'x'); [void]$ops::MoveTo([string[]]@("$rf\A\2.txt"), $trash, 'x'); [void]$ops::Rename([string[]]@("$trash\2.txt"), [string[]]@('zwei.txt'))
    [void]$ops::MoveTo([string[]]@("$rf\B\Tief\3.txt"), $trash, 'x'); [void]$ops::MoveFolder("$rf\B\Tief", "$rf\A"); [void]$ops::MoveFolder("$rf\Weg", $trash); Move-Item "$rf\fremd.txt" "$trash\fremd.txt"
    [void]$ops::MoveTo([string[]]@("$trash\1.txt"), "$rf\A", 'x'); [void]$ops::MoveTo([string[]]@("$rf\A\1.txt"), $trash, 'x'); [IO.File]::WriteAllText("$rf\A\1.txt", 'neu')
    $rfAll = Get-Rf; $w.OpenRoot($rf); Wait-For { Get-Node '__ToDelete' }; (Get-Node '__ToDelete').IsSelected = $true; Wait-For { $grid.Items.Count -eq 4 }; $grid.SelectAll()
    $me = [Windows.Controls.ContextMenuEventArgs].GetConstructors($flags) | Sort-Object { $_.GetParameters().Count } | Select-Object -First 1; $me = $me.Invoke([object[]]@($grid.PSObject.BaseObject, $true)); $gridMenu = $w.GetType().GetMethod('OnGridMenu', $flags)
    $gridMenu.Invoke($w, [object[]]@($grid.PSObject.BaseObject, $me.PSObject.BaseObject)); $ri = $grid.ContextMenu.Items[0]; Assert-That 'Menu in __ToDelete offers to restore' ($ri.Header.Text -eq 'Wiederherstellen')
    $ri.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.MenuItem]::ClickEvent))); Wait-For { $grid.Items.Count -eq 1 -and $grid.Items[0].Name -eq 'fremd.txt' }; Wait-Ui 200
    Assert-That "Restored to the old folders, an unknown file stays: $(Get-Rf)" ((Get-Rf) -eq '__ToDelete\fremd.txt,__ToDelete\Weg\4.txt,A\1.txt,A\1_2.txt,A\2.txt,A\Tief\3.txt' -and (Get-Content "$rf\A\1.txt") -eq 'neu' -and $w.FindName('ToastText').Text -like '3 Dateien wiederhergestellt in 2 Ordnern*fremd.txt*')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Rf) -eq $rfAll }; Assert-That 'Undo of restoring' ((Get-Rf) -eq $rfAll)
    $back = $ops::Restore([string[]]@("$trash\Weg\4.txt")); Assert-That "A file in a deleted folder comes back, its folder is made again: $($back.Errors)" ((Test-Path "$rf\Weg\4.txt") -and -not (Test-Path "$trash\Weg\4.txt"))
    (Get-Node 'A').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }; $gridMenu.Invoke($w, [object[]]@($grid.PSObject.BaseObject, $me.PSObject.BaseObject)); Assert-That 'Elsewhere the menu does not offer it' ($grid.ContextMenu.Items[0].Header.Text -eq 'Einzelbildanzeige')

    # deleting __ToDelete for good: files behind a link stay, undo forgets only what is gone
    $fe = Join-Path $root 'forever'; New-Item -ItemType Directory "$fe\Ziel", "$root\hinterLink" | Out-Null; 'a.txt', 'b.txt', 'c.txt' | ForEach-Object { [IO.File]::WriteAllText("$fe\$_", $_) }; [IO.File]::WriteAllText("$root\hinterLink\bleibt.txt", 'x')
    $w.OpenRoot($fe); $w.MarkBase($fe); Wait-For { $grid.Items.Count -eq 3 }
    $w.SelectIndex(0); [void]$w.HandleKey('Delete', $none); Wait-For { Test-Path "$fe\__ToDelete\a.txt" }; Wait-Ui 200
    cmd /c mklink /J "$fe\__ToDelete\Link" "$root\hinterLink" | Out-Null; (Get-Item "$fe\__ToDelete\a.txt").IsReadOnly = $true
    $w.DeleteFolder("$fe\Ziel"); Wait-For { -not (Test-Path "$fe\Ziel") }; Wait-Ui 200
    Confirm-Delete "$fe\__ToDelete" 'Yes'; Wait-For { -not (Test-Path "$fe\__ToDelete") }; Wait-Ui 300
    Assert-That '__ToDelete: "Ja" deletes it, not the files behind a link' (-not (Test-Path "$fe\__ToDelete") -and (Test-Path "$root\hinterLink\bleibt.txt") -and @(Get-ChildItem $fe -File).Count -eq 2 -and $w.FindName('ToastText').Text -like '*gelöscht*')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path "$fe\Ziel" }; Wait-Ui 200; Assert-That '__ToDelete: other steps can still be undone, the deleted file is forgotten' ((Test-Path "$fe\Ziel") -and -not (($w.GetType().GetField("history", $flags).GetValue($w) | ForEach-Object { $_.Steps } | Where-Object { $_.To -like "$fe\__ToDelete*" })))

    # videos named like pictures get their real extension, everything else keeps its name
    $jv = Join-Path $root 'jpgvideo'; New-Item -ItemType Directory $jv | Out-Null; $l1 = [Text.Encoding]::GetEncoding(28591)
    @{ 'a.jpg' = "`0`0`0$([char]0x18)ftypisom"; 'b.JPG' = "`0`0`0$([char]0x14)ftypqt  "; 'c.heic' = "`0`0`0$([char]0x18)ftypmif2"; 'd.jpg' = "`0`0`0$([char]0x18)ftypheic"; 'e.mov' = "`0`0`0$([char]0x18)ftypisom"; 'a.mp4' = 'schon da' }.GetEnumerator() | ForEach-Object { [IO.File]::WriteAllBytes("$jv\$($_.Key)", $l1.GetBytes($_.Value.PadRight(1200, '.'))) }
    New-Blocks "$jv\echt.jpg" 1 1; function Get-Jv { (Get-ChildItem $jv -Recurse -File | Sort-Object Name | ForEach-Object Name) -join ',' }; $jvBefore = Get-Jv
    $w.OpenRoot($jv); $w.MarkBase($jv); Wait-For { $grid.Items.Count -eq 7 }; $w.FindName('FixVideos').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-For { Test-Path "$jv\b.mov" }; Wait-Ui 300
    Assert-That 'JPG videos: only videos named like pictures change, nothing is overwritten' ((Get-Jv) -eq 'a.mp4,a_2.mp4,b.mov,c.heic,d.jpg,e.mov,echt.jpg' -and $grid.Items.Count -eq 7 -and $w.FindName('ToastText').Text -like '2 Videos*'); Save-Shot $w '46-jpgvideos.png'
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Jv) -eq $jvBefore }; Assert-That 'JPG videos: undo' ((Get-Jv) -eq $jvBefore)
    $script:task = $w.Initialize([PhotoSorter.Dialogs.InitSteps]'JpgVideos, Videos'); Wait-For { $script:task.IsCompleted }; Wait-Ui 300
    Assert-That 'JPG videos: initialize collects them with the other videos' (((Get-ChildItem "$jv\_Videos" | Sort-Object Name).Name -join ',') -eq 'a.mp4,a_2.mp4,b.mov,e.mov')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Jv) -eq $jvBefore }

    }

    if (Test-Section 'Reference') {
    # duplicates in a reference folder, outside and inside the open tree. Nothing in the reference changes, not even if it is newer.
    $refMain = Join-Path $root 'refMain'; $refOut = Join-Path $root 'refOut'; New-Item -ItemType Directory "$refMain\Sub", "$refMain\Archiv\Alt", "$refMain\_BestOf", "$refOut\Tief", "$refOut\__ToDelete" | Out-Null
    @{ "$refMain\x.txt" = 'eins'; "$refMain\Sub\y.txt" = 'eins'; "$refMain\Sub\z.txt" = 'zwei'; "$refMain\p1.txt" = 'paar'; "$refMain\p2.txt" = 'paar'; "$refMain\neu.txt" = 'neu!'; "$refMain\weg.txt" = 'aussortiert'; "$refMain\_BestOf\x.txt" = 'eins'; "$refMain\leer.txt" = ''
       "$refMain\Archiv\Alt\p.txt" = 'paar'; "$refMain\Archiv\p.txt" = 'paar'; "$refOut\a.txt" = 'eins'; "$refOut\b.txt" = 'eins'; "$refOut\Tief\c.txt" = 'zwei'; "$refOut\__ToDelete\d.txt" = 'aussortiert'; "$refOut\leer.txt" = '' }.GetEnumerator() | ForEach-Object { [IO.File]::WriteAllText($_.Key, $_.Value) }
    Get-ChildItem $refMain -Recurse -File | ForEach-Object { $_.CreationTime = '2015-01-01' }
    function Get-State($Dir) { try { (Get-ChildItem $Dir -Recurse -File | Sort-Object FullName | ForEach-Object { $_.FullName + '|' + $_.Length + '|' + $_.LastWriteTimeUtc.Ticks }) -join "`n" } catch { "moving" } }
    function Invoke-Reference($Dir) { $script:task = $w.SearchReference($Dir); Wait-For { $script:task.IsCompleted }; Wait-Ui 300 }
    function Get-Moved { (Get-ChildItem "$refMain\__ToDelete\Doublets" -ErrorAction SilentlyContinue | Sort-Object Name | ForEach-Object Name) -join ',' }
    $w.OpenRoot($refMain); $w.MarkBase($refMain); Wait-For { $grid.Items.Count -eq 6 }; $outBefore = Get-State $refOut; $mainBefore = Get-State $refMain
    $script:task = $w.SearchReference($refOut); (Get-Node 'Sub').IsSelected = $true; Wait-For { $script:task.IsCompleted }; Wait-Ui 300
    Assert-That 'Reference outside: only what is there too is moved, also after opening another folder' ((Get-Moved) -eq 'x.txt,y.txt,z.txt' -and (Test-Path "$refMain\p1.txt") -and (Test-Path "$refMain\p2.txt") -and (Test-Path "$refMain\weg.txt") -and (Test-Path "$refMain\leer.txt") -and (Test-Path "$refMain\_BestOf\x.txt"))
    Assert-That 'Reference outside: untouched' ((Get-State $refOut) -eq $outBefore)
    Open-All; (Get-Node 'Doublets').IsSelected = $true; Wait-For { $link.Content -like "$refOut\*" }; Assert-That 'Reference: link to the file outside' ($link.Content -like "$refOut\?.txt" -and $link.ToolTip -like '*Explorer*')
    Invoke-Reference $refOut; Assert-That 'Reference: nothing left to find' ($w.FindName('ToastText').Text -like 'Keine Datei im Hauptordner*')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-State $refMain) -eq $mainBefore }; Assert-That 'Reference: undo' ((Get-State $refMain) -eq $mainBefore)
    Invoke-Reference "$refMain\Archiv"; Assert-That 'Reference inside: its own files stay, also doublets there' ((Get-Moved) -eq 'p1.txt,p2.txt' -and (Test-Path "$refMain\Archiv\p.txt") -and (Test-Path "$refMain\Archiv\Alt\p.txt"))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-State $refMain) -eq $mainBefore }
    cmd /c mklink /J "$root\refLink" "$refMain\Sub" | Out-Null
    Invoke-Reference "$root\refLink"; Assert-That 'Reference: a link into the main folder never moves its own files' ((Get-Moved) -eq 'x.txt' -and (Test-Path "$refMain\Sub\y.txt") -and (Test-Path "$refMain\Sub\z.txt"))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-State $refMain) -eq $mainBefore }; cmd /c rmdir "$root\refLink"
    foreach ($bad in $refMain, $root, "$refOut\__ToDelete", "$refOut\fehlt") { Invoke-Reference $bad }; Assert-That 'Reference: main folder, folder around it, sorted out and missing folders are refused' ((Get-State $refMain) -eq $mainBefore)
    # marking the reference folder, in the tree and outside
    $fr = $w.FindName('FindInReference');
    Assert-That 'Reference functions are off without a reference folder' (-not $fr.IsEnabled -and $fr.ToolTip.Text -like '*noch keiner*')
    (Get-Node 'Archiv').IsSelected = $true; Wait-Ui 300; [void]$w.HandleKey('R', $none); Wait-Ui 200; Save-Shot $w '35-reference.png'
    Assert-That 'R marks the open folder as reference' ((Get-Node 'Archiv').IsReference -and -not (Get-Node 'Sub').IsReference -and $fr.IsEnabled -and $fr.ToolTip.Text -like '*\refMain\Archiv' -and [PhotoSorter.Core.Settings]::Load().ReferenceFolder -eq "$refMain\Archiv")
    Use-Dialog 'Archiv2' { [void]$renameFolder.Invoke($w, [object[]]@("$refMain\Archiv".PSObject.BaseObject)) }; Wait-For { Test-Path "$refMain\Archiv2" }; Wait-Ui 300
    Assert-That 'Reference mark follows a new name' (Get-Node 'Archiv2').IsReference; [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path "$refMain\Archiv" }; Wait-Ui 300
    $w.MarkReference($refOut); Assert-That 'Reference outside the tree: only one is marked' (-not (Get-Node 'Archiv').IsReference -and $fr.ToolTip.Text -like '*\refOut' -and $fr.IsEnabled)
    $w.MarkReference($refMain); Assert-That 'The main folder cannot be the reference' ($fr.ToolTip.Text -like '*\refOut' -and $w.FindName('ToastText').Text -like 'Der Referenzordner darf nicht*')
    $w.MarkBase($null); Wait-Ui 300; Assert-That 'Reference function asks for a main folder' $fr.IsEnabled
    $w.MarkReference("$refMain\Sub"); $w.MarkBase("$refMain\Sub"); Wait-Ui 300; Assert-That 'The new main folder is no longer the reference' ((Get-Node 'Sub').IsBase -and -not (Get-Node 'Sub').IsReference -and -not $fr.IsEnabled)
    $w.MarkBase($refMain); $w.MarkReference($refOut); Wait-Ui 300; $fr.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-For { (Get-Moved) -eq 'x.txt,y.txt,z.txt' }; Wait-Ui 300
    Assert-That 'Button compares with the marked folder' ((Get-Moved) -eq 'x.txt,y.txt,z.txt' -and (Get-State $refOut) -eq $outBefore)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-State $refMain) -eq $mainBefore }
    $w.MarkReference([NullString]::Value); Assert-That 'Reference mark is removed' (-not $fr.IsEnabled)

    }

    if (Test-Section 'View') {
    # paste into the open folder, with data of its own: the clipboard of the user stays untouched
    $pf = Join-Path $root 'paste'; $pq = Join-Path $root 'pasteFrom'; New-Item -ItemType Directory "$pf\Unter", "$pq\Ordner" | Out-Null; New-Picture "$pf\a.jpg" 300 200 1; New-Picture "$pq\a.jpg" 300 200 2; New-Picture "$pq\b.jpg" 300 200 3; [IO.File]::WriteAllText("$pq\c.txt", 'c')
    New-Item -ItemType Directory "$pq\Ordner\Tief", "$pq\Ordner\Leer" | Out-Null; 'x.txt', 'Tief\y.txt' | ForEach-Object { [IO.File]::WriteAllText("$pq\Ordner\$_", $_) }
    function Get-All($Dir) { try { (Get-ChildItem $Dir -Recurse | ForEach-Object { $_.FullName.Substring($Dir.Length + 1) } | Sort-Object) -join ',' } catch { 'moving' } }
    function Get-Pf { (Get-ChildItem $pf -File | Sort-Object Name | ForEach-Object Name) -join ',' }
    function New-Clip2([string[]]$Files, [int]$Effect) { $o = New-Object Windows.DataObject; $o.SetData([Windows.DataFormats]::FileDrop, $Files); $o.SetData('Preferred DropEffect', (New-Object IO.MemoryStream (, [BitConverter]::GetBytes($Effect)))); $o }
    function Invoke-Paste($Data) { $script:task = $w.Paste($Data); Wait-For { $script:task.IsCompleted }; if ($script:task.IsFaulted) { Write-Host $script:task.Exception } }
    $w.OpenRoot($pf); Wait-For { $grid.Items.Count -eq 1 }; $pa = Get-Bytes "$pf\a.jpg"; $w.FindName('Search').Text = 'nichts'; Wait-Ui 100
    Invoke-Paste (New-Clip2 @("$pq\a.jpg", "$pq\b.jpg") 5)
    Assert-That "Paste: copies, overwrites nothing: $(Get-Pf)" ((Get-Pf) -eq 'a.jpg,a_2.jpg,b.jpg' -and (Get-Bytes "$pf\a.jpg") -eq $pa -and (Get-Bytes "$pf\a_2.jpg") -eq (Get-Bytes "$pq\a.jpg") -and (Test-Path "$pq\b.jpg"))
    Assert-That 'Paste: the new files are chosen, a search does not hide them' ($grid.Items.Count -eq 3 -and (($grid.SelectedItems | ForEach-Object Name | Sort-Object) -join ',') -eq 'a_2.jpg,b.jpg' -and $w.FindName('Search').Text -eq '')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Pf) -eq 'a.jpg' -and $grid.Items.Count -eq 1 }; Assert-That 'Paste: undo' ((Get-Pf) -eq 'a.jpg' -and $grid.Items.Count -eq 1 -and @(Get-ChildItem $pq -File).Count -eq 3)
    Invoke-Paste (New-Clip2 @("$pq\b.jpg", "$pq\c.txt") 2); Assert-That 'Paste: cut files are moved' ((Get-Pf) -eq 'a.jpg,b.jpg,c.txt' -and -not (Test-Path "$pq\b.jpg") -and $grid.Items.Count -eq 3)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Test-Path "$pq\c.txt") -and $grid.Items.Count -eq 1 }; Assert-That 'Paste: undo brings cut files back' ((Get-Pf) -eq 'a.jpg' -and (Test-Path "$pq\b.jpg") -and (Test-Path "$pq\c.txt"))
    # a picture without a file, with an empty fourth byte as screenshots have it
    $px = New-Object byte[] (40 * 30 * 4); for ($i = 2; $i -lt $px.Length; $i += 4) { $px[$i] = 255 }
    $shot = New-Object Windows.DataObject; $shot.SetImage([Windows.Media.Imaging.BitmapSource]::Create(40, 30, 96, 96, [Windows.Media.PixelFormats]::Bgra32, $null, $px, 160)); Invoke-Paste $shot
    $made = @(Get-ChildItem $pf -Filter 'Eingef*.png'); Assert-That "Paste: a picture becomes a visible PNG: $($made.Name)" ($made.Count -eq 1 -and $grid.SelectedItem.FilePath -eq $made[0].FullName -and (Get-RedCorner $made[0].FullName) -eq 'TL')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Pf) -eq 'a.jpg' }; Wait-Ui 200; $pz = Get-Pf; [void]$w.HandleKey('Y', $ctrl); Wait-For { $grid.Items.Count -eq 2 }; Assert-That 'Paste: undo and redo of a picture' ($pz -eq 'a.jpg' -and (Test-Path $made[0].FullName))
    Invoke-Paste (New-Object Windows.DataObject 'nur Text'); Assert-That 'Paste: a message for text' ($w.FindName('ToastText').Text -like 'In der Zwischenablage*')
    # whole folders
    $pAll = Get-All $pf; $qAll = Get-All $pq; $inside = 'Leer,Tief,Tief\y.txt,x.txt'
    Invoke-Paste (New-Clip2 @("$pq\Ordner", "$pq\c.txt") 5); Invoke-Paste (New-Clip2 @("$pq\Ordner") 5)
    Assert-That "Paste: folders are copied with everything, a second one is not mixed in: $(Get-All $pf)" ((Get-All "$pf\Ordner") -eq $inside -and (Get-All "$pf\Ordner_2") -eq $inside -and (Test-Path "$pf\c.txt") -and (Get-All $pq) -eq $qAll -and (Get-Node 'Ordner_2') -and $grid.Items.Count -eq 3)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { -not (Test-Path "$pf\Ordner_2") }; [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-All $pf) -eq $pAll }; Wait-Ui 200; Assert-That 'Paste: undo of folders' ((Get-All $pf) -eq $pAll -and (Get-All $pq) -eq $qAll -and -not (Get-Node 'Ordner'))
    $used = @{ N = 0 }; $script:task = $w.Paste((New-Clip2 @("$pq\Ordner") 2), [Action]{ $used.N++ }); Wait-For { $script:task.IsCompleted }
    Assert-That 'Paste: a cut folder is moved' ((Get-All "$pf\Ordner") -eq $inside -and -not (Test-Path "$pq\Ordner") -and $used.N -eq 1); [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-All $pq) -eq $qAll }; Wait-Ui 200; Assert-That 'Paste: undo brings the cut folder back' ((Get-All $pq) -eq $qAll -and (Get-All $pf) -eq $pAll)
    Invoke-Paste (New-Clip2 @($pf) 5); Assert-That "Paste: never into itself: $($w.FindName('ToastText').Text)" ((Get-All $pf) -eq $pAll -and $w.FindName('ToastText').Text -like '*in sich selbst*')
    # between two drives folders are moved file by file. The getter is always false, see the duplicate search
    $no = [Delegate]::CreateDelegate([Func[bool]], [Threading.Thread]::CurrentThread, [Threading.Thread].GetProperty('IsThreadPoolThread').GetGetMethod())
    $po = $ops::Paste((List "$pq\Ordner"), $pf, $true, '', $no, [Action[int]]{ param($n) }, $true); $moved = (Get-All "$pf\Ordner") -eq $inside -and -not (Test-Path "$pq\Ordner"); [void]$ops::Undo($po)
    Assert-That "Paste: a cut folder from another drive, and undo $($po.Errors)" ($moved -and (Get-All $pq) -eq $qAll -and (Get-All $pf) -eq $pAll)
    # cut and copy inside the program, packed without the clipboard
    # What is drawn half transparent in the grid and the tree
    function Get-Faded {
        $names = New-Object Collections.Generic.List[string]; $todo = New-Object Collections.Queue; $todo.Enqueue($grid); $todo.Enqueue($w.FindName('Tree'))
        while ($todo.Count) {
            $v = $todo.Dequeue()
            if ($v -is [Windows.Controls.DockPanel] -and $v.Opacity -eq 0.5 -and $v.DataContext.Name) { $names.Add($v.DataContext.Name) }
            for ($i = 0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($v); $i++) { $todo.Enqueue([Windows.Media.VisualTreeHelper]::GetChild($v, $i)) }
        }
        $names -join ','
    }
    $w.SelectIndex(0); Wait-Ui 100; $one = $grid.SelectedItem.Name; $cutData = $w.PackSelection($true); Wait-Ui 100; $note = $w.FindName('ToastText').Text; $seeCut = Get-Faded; $cutName = $one; $seeBig = $w.FindName('Big').Opacity; Save-Shot $w '92-cut.png'; $still = (Get-All $pf) -eq $pAll
    (Get-Node 'Unter').IsSelected = $true; Wait-For { $grid.Items.Count -eq 0 }; Invoke-Paste $cutData
    Assert-That "Cut: the file moves to the other folder when it is pasted: $note" ($still -and $note -like '1 Datei ausgeschnitten*Strg+V*' -and (Test-Path "$pf\Unter\$one") -and -not (Test-Path "$pf\$one") -and $grid.Items.Count -eq 1)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-All $pf) -eq $pAll }; Wait-Ui 200; Assert-That 'Cut: undo' ((Get-All $pf) -eq $pAll -and $grid.Items.Count -eq 0)
    (Get-Node 'paste').IsSelected = $true; Wait-For { $grid.Items.Count -gt 0 }; $w.SelectIndex(0); Wait-Ui 100; $one = $grid.SelectedItem.Name; $copyData = $w.PackSelection($false); (Get-Node 'Unter').IsSelected = $true; Wait-For { $grid.Items.Count -eq 0 }; Invoke-Paste $copyData
    Assert-That 'Copy: the original stays' ((Test-Path "$pf\Unter\$one") -and (Test-Path "$pf\$one")); [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-All $pf) -eq $pAll }; Wait-Ui 200
    New-Item -ItemType Directory "$pf\Zug" | Out-Null; [IO.File]::WriteAllText("$pf\Zug\z.txt", 'z'); [void]$w.HandleKey('F5', $none); Wait-For { Get-Node 'Zug' }
    Assert-That "Cut files are half transparent, also as a single picture: $seeCut" ($seeCut -eq $cutName -and $seeBig -eq 0.5)
    Assert-That 'Cut files look normal after they were pasted' ((Get-Faded) -eq '' -and $w.FindName('Big').Opacity -eq 1)
    Push-Folder 'Zug'; Wait-Ui 300; $dirData = $w.PackSelection($true); Wait-Ui 100; $seeDir = Get-Faded; Save-Shot $w '93-cut-folder.png'; [void]$w.PackSelection($false); Wait-Ui 100; $seeCopy = Get-Faded
    # Windows reports a change of the clipboard: sent by hand, the clipboard itself stays untouched
    [void]$w.PackSelection($true); $number = $w.GetType().GetField('cutNumber', [Reflection.BindingFlags]'NonPublic,Instance')
    $user32 = Add-Type -PassThru -Namespace CutTest -Name User32 -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l); [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();'
    $handle = (New-Object Windows.Interop.WindowInteropHelper $w).Handle; $now = $user32::GetClipboardSequenceNumber()
    $number.SetValue($w, [uint32]$now); [void]$user32::SendMessage($handle, 0x031D, [IntPtr]::Zero, [IntPtr]::Zero); Wait-Ui 100; $own = Get-Faded
    $number.SetValue($w, [uint32]($now + 1)); [void]$user32::SendMessage($handle, 0x031D, [IntPtr]::Zero, [IntPtr]::Zero); Wait-Ui 100
    Assert-That "Cut: ends when another program changes the clipboard, not by cutting itself: $own" ($own -eq 'Zug' -and (Get-Faded) -eq ''); $dirData = $w.PackSelection($true)
    Assert-That "A cut folder is half transparent, copying something ends it: $seeDir" ($seeDir -eq 'Zug' -and $seeCopy -eq ''); $note = $w.FindName('ToastText').Text; Push-Folder 'Unter'; Wait-For { $grid.Items.Count -eq 0 }; Invoke-Paste $dirData
    Assert-That "Cut: after a click on a folder it is about the folder: $note" ($note -like 'Ordner*Zug*' -and (Test-Path "$pf\Unter\Zug\z.txt") -and -not (Test-Path "$pf\Zug") -and (Get-Node 'Zug'))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path "$pf\Zug\z.txt" }; Wait-Ui 300; Push-Folder 'paste'; Wait-Ui 300; Assert-That 'Cut: not the topmost folder' ($null -eq $w.PackSelection($true) -and $w.FindName('ToastText').Text -like 'Der oberste*')
    $pm = $ctrl; $px1 = [PhotoSorter.Core.KeyMap]::Current.Find('X', [ref]$pm).Id; $px2 = [PhotoSorter.Core.KeyMap]::Current.Find('C', [ref]$pm).Id; Assert-That 'Cut and copy: Ctrl+X, Ctrl+C' ($px1 -eq 'Cut' -and $px2 -eq 'Copy')
    $pm = $ctrl; Assert-That 'Paste: Ctrl+V' ([PhotoSorter.Core.KeyMap]::Current.Find('V', [ref]$pm).Id -eq 'Paste')

    # text and PDF: a PDF with a red and a blue page, texts in three encodings
    $dc = Join-Path $root 'docs'; New-Item -ItemType Directory $dc | Out-Null; $l1 = [Text.Encoding]::GetEncoding(28591)
    $parts2 = @('<< /Type /Catalog /Pages 2 0 R >>', '<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>', '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Contents 5 0 R >>', '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Contents 6 0 R >>')
    foreach ($s in '1 0 0 rg 0 0 200 300 re f', '0 0 1 rg 0 0 200 300 re f') { $parts2 += "<< /Length $($s.Length) >>`nstream`n$s`nendstream" }
    $pdf = "%PDF-1.4`n"; $at2 = @(); for ($i = 0; $i -lt 6; $i++) { $at2 += $pdf.Length; $pdf += "$($i + 1) 0 obj`n$($parts2[$i])`nendobj`n" }
    $xr = $pdf.Length; $pdf += "xref`n0 7`n0000000000 65535 f `n" + (($at2 | ForEach-Object { '{0:0000000000} 00000 n ' -f $_ }) -join "`n") + "`ntrailer << /Size 7 /Root 1 0 R >>`nstartxref`n$xr`n%%EOF"; [IO.File]::WriteAllBytes("$dc\a.pdf", $l1.GetBytes($pdf))
    [IO.File]::WriteAllText("$dc\b.txt", "Packliste für Neuseeland`r`n`r`n- Kamera`r`n- Stativ`t2 Stück`r`n- " + ('ein langer Satz, der umbrochen wird ' * 5) + "`r`n" + ((1..150 | ForEach-Object { "Zeile $_" }) -join "`r`n")); [IO.File]::WriteAllText("$dc\c.txt", ''); [IO.File]::WriteAllText("$dc\d.pdf", 'kein PDF')
    function Get-Dot($Image, $X = 0.5, $Y = 0.5) { $f = New-Object Windows.Media.Imaging.FormatConvertedBitmap $Image, ([Windows.Media.PixelFormats]::Bgr24), $null, 0; $q3 = New-Object byte[] 3; $f.CopyPixels((New-Object Windows.Int32Rect ([int]($f.PixelWidth * $X)), ([int]($f.PixelHeight * $Y)), 1, 1), $q3, 3, 0); "$($q3[2]),$($q3[1]),$($q3[0])" }
    $docs = [PhotoSorter.Core.Documents]; $n0 = 0; $p1 = $docs::Page("$dc\a.pdf", 0, 600, [ref]$n0); $p2 = $docs::Page("$dc\a.pdf", 9, 600, [ref]$n0)
    Assert-That "PDF: both pages, a page behind the end is the last: $n0" ($n0 -eq 2 -and $p1.PixelHeight -eq 600 -and $p1.PixelWidth -eq 400 -and (Get-Dot $p1) -eq '255,0,0' -and (Get-Dot $p2) -eq '0,0,255')
    $rd = $docs.GetNestedType('TextPages', 'NonPublic').GetMethod('Decode', [Reflection.BindingFlags]'Static,NonPublic'); $uml = 'Grüße'
    Assert-That 'Text: UTF-8, UTF-16 and the old Windows encoding' (-not (@([Text.Encoding]::UTF8.GetBytes($uml)), @([Text.Encoding]::Unicode.GetPreamble() + [Text.Encoding]::Unicode.GetBytes($uml)), @([Text.Encoding]::GetEncoding(1252).GetBytes($uml)) | Where-Object { $rd.Invoke($null, [object[]]@([byte[]]$_, $false)) -ne $uml }))
    $w.OpenRoot($dc); $docAt = { param($Name) for ($i = 0; $i -lt $grid.Items.Count; $i++) { if ($grid.Items[$i].Name -eq $Name) { return $i } } }; Wait-For { $grid.Items.Count -eq 4 -and -not ($grid.Items | Where-Object { -not $_.Thumb }) }
    $w.SelectIndex((& $docAt 'b.txt')); $pv = $w.FindName('Preview'); Wait-For { $pv.Source -and $pv.Source.PixelWidth -gt 1000 }; Save-Shot $w '83-documents.png'
    Assert-That 'Documents: tiles show the content, a damaged PDF its icon' ((Get-Dot $grid.Items[(& $docAt 'a.pdf')].Thumb) -eq '255,0,0' -and (Get-Dot $grid.Items[(& $docAt 'c.txt')].Thumb 0.9 0.9) -eq '255,255,255' -and $grid.Items[(& $docAt 'd.pdf')].Thumb)
    $bar = $w.FindName('PageBar'); $ptx = $w.FindName('PageText'); $bigp = $w.FindName('Big'); $w.SelectIndex((& $docAt 'a.pdf')); $w.FindName('ViewSingle').IsChecked = $true; Wait-For { $bar.IsVisible }; $pg1 = $ptx.Text
    [void]$w.HandleKey('PageDown', $none); Wait-For { (Get-Dot $bigp.Source) -eq '0,0,255' }; $pg2 = $ptx.Text; [void]$w.HandleKey('PageDown', $none); Wait-Ui 200
    Assert-That "Documents: page keys turn the pages and stay in the file: $pg1, $pg2" ($pg1 -eq 'Seite 1 von 2' -and $pg2 -eq 'Seite 2 von 2' -and (Get-Dot $bigp.Source) -eq '0,0,255' -and $grid.SelectedItem.Name -eq 'a.pdf' -and -not $w.FindName('PageNext').IsEnabled)
    $w.SelectIndex((& $docAt 'b.txt')); Wait-For { $ptx.Text -like 'Seite 1 von 4' }; Wait-Ui 200; Save-Shot $w '84-text.png'; Assert-That "Documents: a long text has pages and starts at the first: $($ptx.Text)" ($ptx.Text -eq 'Seite 1 von 4' -and $bar.IsVisible -and $bigp.TranslatePoint((New-Object Windows.Point 0, $bigp.ActualHeight), $w).Y -le $bar.TranslatePoint((New-Object Windows.Point 0, 0), $w).Y)
    $w.SelectIndex((& $docAt 'c.txt')); Wait-Ui 400; Assert-That 'Documents: no page bar for one page' (-not $bar.IsVisible); $w.FindName('ViewGrid').IsChecked = $true; Wait-Ui 200
    $docMoved = $true; try { 'a.pdf', 'b.txt' | ForEach-Object { Move-Item "$dc\$_" "$dc\x$_" -ErrorAction Stop } } catch { $docMoved = $false }; Assert-That 'Documents: the files are not locked' $docMoved

    # default order: z.jpg has a date taken (2023) and a newer file date, the others count by file date
    $od = Join-Path $root 'order'; New-Item -ItemType Directory $od | Out-Null; 'a', 'm', 'z' | ForEach-Object { New-Picture (Join-Path $od "$_.jpg") 300 200 5 }
    Save-Oriented "$od\z.jpg" "$od\z.tmp" 0; Move-Item "$od\z.tmp" "$od\z.jpg" -Force
    (Get-Item "$od\a.jpg").LastWriteTime = [DateTime]'2024-01-01'; (Get-Item "$od\m.jpg").LastWriteTime = [DateTime]'2020-01-01'; (Get-Item "$od\z.jpg").LastWriteTime = [DateTime]'2025-01-01'
    $sortBox.SelectedIndex = $sortAtStart; $w.OpenRoot($od); Wait-For { $grid.Items.Count -eq 3 }; $order = ($grid.Items | ForEach-Object Name) -join ','
    Assert-That "Sorted by date taken, oldest first: $order" ($order -eq 'm.jpg,z.jpg,a.jpg' -and $sortAtStart -eq 1); $sortBox.SelectedIndex = 0; Wait-Ui 100

    # 6.jpg says "turn right", 7.jpg needs nothing, v.mp4 cannot be turned
    $up = Join-Path $root 'up'; New-Item -ItemType Directory $up | Out-Null; 6, 7 | ForEach-Object { New-Picture (Join-Path $up "$_.jpg") 600 400 $_ }
    $six = Join-Path $up '6.jpg'; Save-Oriented $six "$six.tmp" 6; Move-Item "$six.tmp" $six -Force; [IO.File]::WriteAllText((Join-Path $up 'v.mp4'), 'x'); $before = Get-Bytes $six
    $w.OpenRoot($up); Wait-For { $grid.Items.Count -eq 3 -and $grid.Items[0].Thumb -and $grid.Items[1].Thumb }
    Assert-That 'Shown upright by itself' ($grid.Items[0].Thumb.PixelHeight -gt $grid.Items[0].Thumb.PixelWidth -and $grid.Items[1].Thumb.PixelWidth -gt $grid.Items[1].Thumb.PixelHeight -and (Get-Bytes $six) -eq $before)
    $left = $w.FindName('RotateLeft'); $right = $w.FindName('RotateRight'); $w.SelectIndex(0); Wait-Ui 300; Assert-That 'Turn buttons are on for pictures' ($left.IsEnabled -and $right.IsEnabled); Save-Shot $w '28-upright.png'
    $w.SelectIndex(2); Wait-Ui 300; Assert-That 'Turn buttons are off for videos' (-not $left.IsEnabled -and -not $right.IsEnabled); Save-Shot $w '29-video-buttons.png'
    [void]$w.HandleKey('R', $ctrl); Wait-Ui 300; Assert-That 'Ctrl+R leaves a video alone' ($w.FindName('ToastText').Text -eq 'Videos lassen sich nicht drehen.' -and [IO.File]::ReadAllText((Join-Path $up 'v.mp4')) -eq 'x')
    $grid.SelectAll(); [void]$w.HandleKey('R', $ctrl); Wait-For { $grid.Items[0].Thumb.PixelWidth -gt $grid.Items[0].Thumb.PixelHeight }
    Assert-That 'Mixed selection turns only the pictures, files untouched' ($grid.Items[0].Thumb.PixelWidth -gt $grid.Items[0].Thumb.PixelHeight -and $w.FindName('ToastText').Text -like '2 Bilder*' -and (Get-Bytes $six) -eq $before)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items[0].Thumb.PixelHeight -gt $grid.Items[0].Thumb.PixelWidth }; Assert-That 'Undo turning by key' ($grid.Items[0].Thumb.PixelHeight -gt $grid.Items[0].Thumb.PixelWidth)
    $w.OpenRoot($photos); Wait-For { $grid.Items.Count -eq 40 -and $w.FindName('CameraBox').Items.Count -gt 1 }

    # iPhone: the original goes if the edited version is there
    $ip = Join-Path $root 'iphone'; New-Item -ItemType Directory "$ip\Unter" -Force | Out-Null; New-Picture "$ip\t.jpg" 300 200 5
    'IMG_1001.JPG', 'IMG_E1001.JPG', 'IMG_1002.JPG', 'IMG_1003.JPG', 'IMG_E1004.JPG', 'IMG_1005.JPG', 'IMG_E1005.JPG', 'IMG_1006.PNG', 'IMG_E1006.JPG', 'Unter\IMG_E1003.JPG' | ForEach-Object { Copy-Item "$ip\t.jpg" "$ip\$_" }
    Save-Oriented "$ip\t.jpg" "$ip\IMG_1005.JPG" 1; $b5 = [IO.File]::ReadAllBytes("$ip\IMG_1005.JPG"); $txt = [Text.Encoding]::GetEncoding(28591).GetString($b5).Replace('2023:07:08', '2021:07:08'); [IO.File]::WriteAllBytes("$ip\IMG_E1005.JPG", [Text.Encoding]::GetEncoding(28591).GetBytes($txt))
    'IMG_1001.MOV', 'IMG_E1006.MOV', 'IMG_1007.MOV', 'IMG_E1008.MOV' | ForEach-Object { [IO.File]::WriteAllText("$ip\$_", $_) }; New-Picture "$ip\IMG_E1001.JPG" 300 200 6; Remove-Item "$ip\t.jpg"
    $w.OpenRoot($ip); $w.MarkBase($ip); $sortE = $w.FindName('SortUnedited'); Wait-For { $grid.Items.Count -eq 13 -and $sortE.IsEnabled }; Assert-That 'Button for iPhone originals is on' $sortE.IsEnabled
    $sortE.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-For { $grid.Items.Count -eq 11 }; $un = "$ip\__ToDelete\iPhone-Originale"
    Assert-That 'Only originals with a fitting edited picture move' (((Get-ChildItem $un | Sort-Object Name | ForEach-Object Name) -join ',') -eq 'IMG_1001.JPG,IMG_1006.PNG' -and @(Get-ChildItem $ip -File).Count -eq 11)
    Assert-That 'Different capture time is explained' ($w.FindName('ToastText').Text -like '2 Originale*1 Original bleibt*')
    Wait-For { Get-Node "__ToDelete" }; Open-All; (Get-Node 'iPhone-Originale').IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 -and $link.Content -eq "$ip\IMG_E1001.JPG" }
    Assert-That 'Link to the edited version' ($link.Content -eq "$ip\IMG_E1001.JPG" -and $link.IsVisible -and $w.FindName('OriginalLabel').Text -eq 'Bearbeitet' -and -not $sortE.IsEnabled); Save-Shot $w '35-edited.png'
    Move-Item "$ip\IMG_E1001.JPG" "$ip\Unter\"; $w.SelectIndex(1); Wait-For { $link.Content -like '*E1006.JPG' }; $w.SelectIndex(0); Wait-For { $link.Content -eq "$ip\Unter\IMG_E1001.JPG" }; Assert-That 'A moved edited version is found by its name' ($link.Content -eq "$ip\Unter\IMG_E1001.JPG")
    & $pressLink; Wait-For { $grid.SelectedItem.Name -eq 'IMG_E1001.JPG' }; Assert-That 'Click shows the edited version' ($grid.SelectedItem.FilePath -eq "$ip\Unter\IMG_E1001.JPG")
    [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path "$ip\IMG_1001.JPG" }; Wait-Ui 200; Assert-That 'Undo brings the originals back' ((Test-Path "$ip\IMG_1001.JPG") -and (Test-Path "$ip\IMG_1006.PNG") -and -not (Test-Path "$ip\__ToDelete"))
    # videos, one of them still named like a picture
    $iv = Join-Path $root 'iphonevideo'; New-Item -ItemType Directory $iv | Out-Null; 'IMG_2001.MOV', 'IMG_E2001.MOV', 'IMG_E2002.MOV' | ForEach-Object { [IO.File]::WriteAllText("$iv\$_", $_) }
    [IO.File]::WriteAllBytes("$iv\IMG_2002.JPG", [Text.Encoding]::ASCII.GetBytes("`0`0`0" + [char]20 + 'ftypqt  ' + ("`0" * 40)))
    $w.OpenRoot($iv); $w.MarkBase($iv); Wait-For { $grid.Items.Count -eq 4 }; $script:task = $w.Initialize([PhotoSorter.Dialogs.InitSteps]'JpgVideos,Unedited'); Wait-For { $script:task.IsCompleted }; Wait-Ui 300
    Assert-That 'Original videos move too, also those that had a picture extension' (((Get-ChildItem "$iv\__ToDelete\iPhone-Originale" -EA SilentlyContinue | Sort-Object Name | ForEach-Object Name) -join ',') -eq 'IMG_2001.MOV,IMG_2002.mov' -and @(Get-ChildItem $iv -File).Count -eq 2)
    $w.OpenRoot($photos); Wait-For { $grid.Items.Count -eq 40 }

    # straightening by button, and the help
    $sd = Join-Path $root 'schief'; New-Item -ItemType Directory $sd | Out-Null; New-Tilted "$sd\1.jpg" 4; New-Tilted "$sd\2.jpg" -3; [IO.File]::WriteAllText("$sd\v.mp4", 'x'); $sb = Get-Bytes "$sd\1.jpg"
    $w.OpenRoot($sd); Wait-For { $grid.Items.Count -eq 3 -and $w.FindName('Preview').Source }; $level = $w.FindName('StraightenButton'); $w.SelectIndex(2); Wait-Ui 200; $offVideo = -not $level.IsEnabled
    $r1 = "$sd\1 (rotated).jpg"; $r2 = "$sd\2 (rotated).jpg"
    $w.SelectIndex(0); Wait-For { $level.IsEnabled }; Wait-Ui 300; Save-Shot $w '60-tilted.png'; Invoke-Button 'StraightenButton'; Wait-For { $grid.Items.Count -eq 4 -and $grid.SelectedItem.FilePath -eq $r1 }; Wait-Ui 600; Save-Shot $w '61-level.png'
    Assert-That 'Button makes a straight copy and selects it, the file stays' ($offVideo -and (Test-Path $r1) -and $grid.SelectedItem.FilePath -eq $r1 -and $grid.SelectedItems.Count -eq 1 -and (Get-Bytes "$sd\1.jpg") -eq $sb -and $w.FindName('ToastText').Text -like 'Kopie*(rotated)*')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 3 -and $grid.SelectedItem.Name -eq '1.jpg' }; Assert-That 'Undo removes the copy and goes back to the original' (-not (Test-Path $r1) -and $grid.SelectedItem.Name -eq '1.jpg')
    [void]$w.HandleKey('Y', $ctrl); Wait-For { $grid.Items.Count -eq 4 -and $grid.SelectedItem.FilePath -eq $r1 }; Wait-Ui 200; $made = (Test-Path $r1) -and $grid.SelectedItem.FilePath -eq $r1; [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 3 }; Assert-That 'Redo makes the straight copy again, undo removes it' ($made -and -not (Test-Path $r1))
    $vt = [PhotoSorter.Core.ImageTools]; $w.SelectIndex(0); $t0 = $vt::ShownTurns("$sd\1.jpg"); [void]$w.HandleKey('R', $ctrl); Wait-Ui 300; $t1 = $vt::ShownTurns("$sd\1.jpg"); [void]$w.HandleKey('Z', $ctrl); Wait-Ui 300; $t2 = $vt::ShownTurns("$sd\1.jpg"); [void]$w.HandleKey('Y', $ctrl); Wait-Ui 300; $t3 = $vt::ShownTurns("$sd\1.jpg"); [void]$w.HandleKey('Z', $ctrl); Wait-Ui 300
    Assert-That 'Redo turns a picture again' ($t0 -ne $t1 -and $t2 -eq $t0 -and $t3 -eq $t1); $w.SelectIndex(0)
    [void]$w.HandleKey('Enter', $none); Wait-Ui 300; [void]$w.HandleKey('G', $ctrl); Wait-For { $grid.SelectedItem.FilePath -eq $r1 }; Wait-Ui 300; Assert-That 'Single view shows the copy' ($w.FindName('ViewSingle').IsChecked -and $grid.SelectedItem.FilePath -eq $r1); Save-Shot $w '61-single.png'
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 3 }; [void]$w.HandleKey('Escape', $none); Wait-Ui 200
    $grid.SelectAll(); [void]$w.HandleKey('G', $ctrl); Wait-For { $grid.Items.Count -eq 5 -and $grid.SelectedItems.Count -eq 2 }; $both = (Test-Path $r1) -and (Test-Path $r2) -and $grid.SelectedItems.Count -eq 2
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 3 }; Assert-That 'Several at once, one undo' ($both -and -not (Test-Path $r1) -and -not (Test-Path $r2))

    $w.ShowHelp(); Wait-Ui 400; $hd = $w.OwnedWindows | Where-Object { $_ -is [PhotoSorter.Dialogs.HelpDialog] }; $w.ShowHelp()
    Assert-That 'Help opens once' ($hd -and @($w.OwnedWindows).Count -eq 1); $hd.UpdateLayout(); Save-Shot $hd '62-help.png'
    $ms = $hd.FindName('Map').Parent; Assert-That 'All chapters are visible without scrolling' ($hd.ActualHeight -lt 880 -or $ms.ScrollableHeight -eq 0)
    $page = $hd.FindName('Page'); $text = $hd.FindName('Text'); $items = @($hd.FindName('Map').Children | Where-Object { $_ -is [Windows.Controls.RadioButton] }); $heads = @($text.Children | Where-Object { $_ -is [Windows.Controls.TextBlock] -and $_.FontSize -eq 17 }); $wrong = @(); $k = 0
    foreach ($it in $items) {
        $it.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui 40; $y = $heads[$k].TranslatePoint([Windows.Point]::new(0, 0), $page).Y
        if ($heads[$k].Text -ne $it.Content -or $y -lt -2 -or $y -gt 45 -or -not $it.IsChecked) { $wrong += "$($it.Content) $y" }; $k++
        if ($it.Content -in 'Gerade ausrichten', 'Finalisierung') { Save-Shot $hd "63-help-$k.png" }
    }
    Assert-That "Each of $($items.Count) entries leads to its chapter: $wrong" ($items.Count -gt 20 -and $items.Count -eq $heads.Count -and -not $wrong)
    $page.ScrollToTop(); Wait-Ui 100; Assert-That 'Reading marks the chapter' $items[0].IsChecked
    $raw = @($text.Children | ForEach-Object { if ($_ -is [Windows.Controls.TextBlock]) { ($_.Inlines | Where-Object { $_ -is [Windows.Documents.Run] } | ForEach-Object Text) -join '' } }) -join "`n"; Assert-That 'No markup is left in the help' ($raw -notmatch '\*\*|`|\|')
    $hd.Close(); Wait-Ui 100; Assert-That 'Help is closed' (@($w.OwnedWindows).Count -eq 0)
    $w.OpenRoot($photos); Wait-For { $grid.Items.Count -eq 40 }

    # camera filter
    $cams = Join-Path $root 'cams'; New-Item -ItemType Directory $cams | Out-Null; $n = 0
    foreach ($model in 'ILCE-7M3', 'ILCE-7M3', 'iPhone 12', '') {
        $n++; $f = Join-Path $cams "$n.jpg"; New-Picture "$f.tmp.jpg" 300 200 $n
        $src = [Windows.Media.Imaging.BitmapFrame]::Create([Uri]"$f.tmp.jpg", 'None', 'OnLoad'); $m = New-Object Windows.Media.Imaging.BitmapMetadata 'jpg'; if ($model) { $m.CameraModel = $model }
        $enc = New-Object Windows.Media.Imaging.JpegBitmapEncoder; $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($src, $null, $m, $null)); $fs = [IO.File]::Create($f); $enc.Save($fs); $fs.Close(); Remove-Item "$f.tmp.jpg"
    }
    $box = $w.FindName('CameraBox'); function Get-Cams { ($box.Items | ForEach-Object { $_.Content }) -join ';' }
    $w.OpenRoot($cams); Wait-For { $box.Items.Count -eq 4 }
    Assert-That 'Cameras with counts' ((Get-Cams) -eq 'Alle Kameras;ILCE-7M3 (2);iPhone 12 (1);Ohne Kameraangabe (1)')
    $box.SelectedIndex = 1; Wait-Ui 200; Assert-That 'Camera filter' ($grid.Items.Count -eq 2); Save-Shot $w '20-camera.png'
    [void]$w.HandleKey('F5', $none); Wait-Ui 500; Assert-That 'Camera filter survives F5' ($grid.Items.Count -eq 2 -and $box.SelectedIndex -eq 1)
    [void]$w.HandleKey('Delete', $none); Wait-Ui 400; Assert-That 'Counts follow a move' ($grid.Items.Count -eq 1 -and (Get-Cams) -like '*ILCE-7M3 (1)*')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 2 }; Assert-That 'Undo with camera filter' ($grid.Items.Count -eq 2)
    # another folder keeps the filter, also one without this camera
    New-Item -ItemType Directory "$cams\Zwei", "$cams\Ohne" | Out-Null; Copy-Item "$cams\1.jpg", "$cams\3.jpg" "$cams\Zwei"; Copy-Item "$cams\4.jpg" "$cams\Ohne"; [void]$w.HandleKey('F5', $none); Wait-For { Get-Node 'Ohne' }
    (Get-Node 'Zwei').IsSelected = $true; Wait-For { (Get-Cams) -eq 'Alle Kameras;ILCE-7M3 (1);iPhone 12 (1)' -and $grid.Items.Count -eq 1 }
    Assert-That "Camera filter stays in another folder: $(Get-Cams)" ($grid.Items.Count -eq 1 -and $grid.Items[0].Name -eq '1.jpg' -and $box.SelectedIndex -eq 1)
    (Get-Node 'Ohne').IsSelected = $true; Wait-For { $w.FindName('EmptyText').Text -like '*ILCE-7M3*' }; Assert-That 'Camera filter: a folder without this camera says so, the list stays usable' ($grid.Items.Count -eq 0 -and $box.IsEnabled -and $w.FindName('EmptyText').Text -like '*ILCE-7M3*' -and $w.FindName('Empty').IsVisible); Save-Shot $w '82-camera-empty.png'
    (Get-Node 'cams').IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 }; Assert-That 'Camera filter is still on when coming back' ($grid.Items.Count -eq 2 -and $box.SelectedIndex -eq 1)
    $box.SelectedIndex = 3; Wait-Ui 200; Assert-That 'Without camera' ($grid.Items.Count -eq 1 -and $grid.Items[0].Name -eq '4.jpg')

    # files appear at once, capture times follow: 1 to 8 by name and file date, 8 to 1 by capture time
    $known = [PhotoSorter.Core.KnownDates]; $late = "$cams\Spaet"; New-Item -ItemType Directory $late | Out-Null
    foreach ($i in 1..8) {
        $src = [Windows.Media.Imaging.BitmapFrame]::Create([Uri]"$cams\1.jpg", 'None', 'OnLoad'); $m = New-Object Windows.Media.Imaging.BitmapMetadata 'jpg'; $m.CameraModel = $(if ($i -eq 5) { 'iPhone 12' } else { 'ILCE-7M3' }); $m.DateTaken = ([DateTime]'2023-05-20').AddDays(-$i).ToString([Globalization.CultureInfo]::InvariantCulture)
        $enc = New-Object Windows.Media.Imaging.JpegBitmapEncoder; $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($src, $null, $m, $null)); $fs = [IO.File]::Create("$late\$i.jpg"); $enc.Save($fs); $fs.Close(); [IO.File]::SetLastWriteTime("$late\$i.jpg", ([DateTime]'2024-01-01').AddDays($i))
    }
    function Get-Names { ($grid.Items | ForEach-Object { $_.Name[0] }) -join '' }
    function Open-Late([switch]$Again) { if (-not $Again) { $known::Forget() }; (Get-Node 'Ohne').IsSelected = $true; Wait-For { $grid.Items.Count -le 1 }; (Get-Node 'Spaet').IsSelected = $true }
    $box.SelectedIndex = 0; $sortWas = $sortBox.SelectedIndex; $sortBox.SelectedIndex = 1; [void]$w.HandleKey('F5', $none); Wait-For { Get-Node 'Spaet' }
    $known::Delay = 700; Open-Late; $clock = [Diagnostics.Stopwatch]::StartNew(); while ($grid.Items.Count -ne 8 -and $clock.ElapsedMilliseconds -lt 6000) { Wait-Ui 10 }; $took = $clock.ElapsedMilliseconds; $order = Get-Names
    Assert-That "Files appear before their capture times are read: $order after $took ms" ($order -eq '12345678' -and $took -lt 650)
    Wait-For { (Get-Names) -eq '87654321' }; Assert-That 'Then they are sorted by capture time, the first one is selected' ((Get-Names) -eq '87654321' -and $grid.SelectedIndex -eq 0 -and $grid.SelectedItems.Count -eq 1)
    Open-Late -Again; Wait-For { $grid.Items.Count -eq 8 }; Assert-That 'Opened again: right order at once, nothing is read twice' ((Get-Names) -eq '87654321' -and @($grid.Items | Where-Object { -not $_.TakenRead }).Count -eq 0)
    Open-Late; while ($grid.Items.Count -ne 8) { Wait-Ui 10 }; $w.SelectIndex(2); Wait-For { (Get-Names) -eq '87654321' }; Assert-That 'A file the user selected stays selected' ($grid.SelectedItem.Name -eq '3.jpg' -and $grid.SelectedItems.Count -eq 1 -and $grid.SelectedIndex -eq 5)
    Open-Late; while ($grid.Items.Count -ne 8) { Wait-Ui 10 }; (Get-Node 'Ohne').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }; Wait-Ui 1700; Assert-That 'Another folder meanwhile: its files stay' ((Get-Names) -eq '4')
    (Get-Node 'Zwei').IsSelected = $true; Wait-For { $box.Items.Count -eq 3 }; $box.SelectedItem = $box.Items | Where-Object { $_.Tag -eq 'iPhone 12' }; Wait-Ui 100; $known::Forget(); (Get-Node 'Spaet').IsSelected = $true
    Wait-For { $w.FindName('EmptyTitle').Text -like 'Kamera wird gesucht*' }; $hint = $w.FindName('EmptyTitle').Text; Wait-For { (Get-Names) -eq '5' }; Assert-That "Camera filter: its pictures appear as they are found: $hint" ($hint -like 'Kamera wird gesucht*' -and (Get-Names) -eq '5' -and -not $w.FindName('Empty').IsVisible)
    Wait-For { @($grid.Items | Where-Object { -not $_.TakenRead }).Count -eq 0 }; Wait-Ui 1500; $known::Delay = 0; $sortBox.SelectedIndex = $sortWas; (Get-Node 'cams').IsSelected = $true; Wait-For { $box.Items.Count -eq 4 }; $box.SelectedIndex = 3; Wait-Ui 200

    # single picture as large as possible, strip toggle, full screen
    [void]$w.HandleKey('Enter', $none); Wait-Ui 500; $big = $w.FindName('Big'); $img = $big.Child; $bar = $w.FindName('StripToggle')
    if (-not $bar.IsChecked) { $bar.IsChecked = $true; $bar.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui 300 }
    function Test-Fill { [Math]::Abs($img.ActualWidth - $big.ActualWidth) -lt 2 -or [Math]::Abs($img.ActualHeight - $big.ActualHeight) -lt 2 }
    Assert-That 'Small picture fills the area' ($img.ActualWidth -gt 400 -and (Test-Fill)); Save-Shot $w '21-single.png'
    $before = $big.ActualHeight; $bar.IsChecked = $false; $bar.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui 200
    Assert-That 'Strip hidden, picture area grows' ($strip.Visibility -eq 'Collapsed' -and $big.ActualHeight -gt $before + 90)
    $bar.IsChecked = $true; $bar.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui 200; Assert-That 'Strip shown again' ($strip.Visibility -eq 'Visible')
    # details on the right can be hidden
    $det = $w.FindName('DetailsToggle'); $rp = $w.FindName('RightPanel'); $cp = $w.FindName('CentrePanel'); $press = { param($on) $det.IsChecked = $on; $det.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui 400 }
    $kept = { $w.GetType().GetField("settings", [Reflection.BindingFlags]"NonPublic,Instance").GetValue($w).HideDetails }
    $spot = { [Math]::Round($det.TranslatePoint((New-Object Windows.Point 0, 0), $w).X) }; $edge = { [Math]::Round($cp.TranslatePoint((New-Object Windows.Point $cp.ActualWidth, 0), $w.Content).X) }
    $w.FindName('RightColumn').Width = New-Object Windows.GridLength 400; Wait-Ui 200; $wide = $cp.ActualWidth; $x = & $spot; & $press $false
    Assert-That "Details hidden: the picture area reaches the right edge, $wide -> $($cp.ActualWidth)" (-not $rp.IsVisible -and $cp.ActualWidth -ge $wide + 400 -and (& $edge) -eq [Math]::Round($w.Content.ActualWidth) -and (Test-Fill)); Save-Shot $w '85-no-details.png'
    Assert-That 'Details hidden: the buttons above stay where they are, the choice is kept' ((& $spot) -eq $x -and $w.FindName('SettingsButton').IsVisible -and (& $kept))
    [void]$w.HandleKey('Escape', $none); Wait-Ui 300; Assert-That 'Details hidden: in the grid as well' ($grid.IsVisible -and -not $rp.IsVisible -and (& $edge) -eq [Math]::Round($w.Content.ActualWidth)); Save-Shot $w '86-no-details-grid.png'
    & $press $true; Assert-That 'Details shown again with the width the user gave them' ($rp.IsVisible -and [Math]::Abs($rp.ActualWidth - 400) -lt 1 -and [Math]::Abs($cp.ActualWidth - $wide) -lt 1 -and $w.FindName('Preview').Source -and -not (& $kept))
    $w.FindName('RightColumn').Width = New-Object Windows.GridLength 340; [void]$w.HandleKey("Enter", $none); Wait-Ui 300
    $box.SelectedIndex = 0; [void]$w.HandleKey('Escape', $none); Wait-Ui 200; $size = $w.ActualWidth; $state = $w.WindowState
    [void]$w.HandleKey('Enter', $none); Wait-Ui 200; $w.SetFullscreen($true); Wait-Ui 400
    $bars = 'LeftBar', 'CentreBar', 'RightBar' | ForEach-Object { $w.FindName($_) }; $toast = $w.FindName('Toast'); $toast.Visibility = 'Collapsed'; $w.GetType().GetMethod('ShowStatusBar', $flags).Invoke($w, $null); Wait-Ui 100
    function Test-Bars($On) { -not ($bars | Where-Object { $_.Opacity -ne [int]$On -or $_.IsHitTestVisible -ne $On }) }
    $topOf = { param($n) [Math]::Round($w.FindName($n).TranslatePoint((New-Object Windows.Point 0, 0), $w.Content).Y) }
    Assert-That 'Full screen: frame, title bar, toolbar, status bar and details are gone, the content starts at the top' ($w.WindowStyle -eq 'None' -and $w.WindowState -eq 'Maximized' -and (Test-Bars $false) -and -not $w.FindName('RightPanel').IsVisible -and -not $w.FindName('StatusBar').IsVisible -and $w.FindName('LeftPanel').IsVisible -and $strip.IsVisible -and (& $topOf 'CentrePanel') -eq 0 -and (& $topOf 'LeftPanel') -eq 0 -and $w.ActualHeight -ge [Windows.SystemParameters]::PrimaryScreenHeight); Save-Shot $w '22-full.png'
    $s1 = "$($big.ActualWidth) x $($big.ActualHeight)"; $w.MouseAt(50, $false); Wait-Ui 300; $far = Test-Bars $false; $w.MouseAt(0, $true); Wait-Ui 300; $drag = Test-Bars $false
    $slide = New-Object Collections.ArrayList; $w.MouseAt(0, $false); for ($k = 0; $k -lt 40 -and -not (Test-Bars $true); $k++) { [void]$slide.Add($bars[1].RenderTransform.Y); Wait-Ui 15 }; Wait-Ui 100
    Assert-That "Full screen: the toolbar slides in from above at the top edge only, over the picture: $s1" ($far -and $drag -and (Test-Bars $true) -and $slide[0] -lt -20 -and (& $topOf 'CentreBar') -eq 0 -and $s1 -eq "$($big.ActualWidth) x $($big.ActualHeight)"); Save-Shot $w '88-full-bar.png'
    $w.MouseAt(30, $false); Wait-Ui 300; $stays = Test-Bars $true; $w.MouseAt(400, $false); Wait-Ui 400; Assert-That 'Full screen: the toolbar stays below the mouse and goes when the mouse leaves' ($stays -and (Test-Bars $false) -and $s1 -eq "$($big.ActualWidth) x $($big.ActualHeight)")
    $w.GetType().GetMethod('ShowToast', $flags).Invoke($w, @('Testmeldung', $true)); Wait-Ui 100; Save-Shot $w '89-full-message.png'; Assert-That 'Full screen: a message appears over the picture' ($w.FindName('ToastText').IsVisible -and $w.FindName('StatusBar').ActualWidth -lt 500 -and $s1 -eq "$($big.ActualWidth) x $($big.ActualHeight)")
    & $press $true; $in = $w.FindName('RightPanel').IsVisible; $w.SetFullscreen($false); Wait-Ui 300; $w.SetFullscreen($true); Wait-Ui 400; Assert-That 'Full screen: details can be shown, the next time they are off again' ($in -and -not $w.FindName('RightPanel').IsVisible -and -not (& $kept))
    $at = $grid.SelectedIndex; [void]$w.HandleKey('Home', $none); [void]$w.HandleKey('Right', $none); Assert-That 'Arrows work in full screen' ($grid.SelectedIndex -eq 1)
    [void]$w.HandleKey('Escape', $none); Wait-Ui 200; Assert-That 'First Esc: grid, still full screen' ($grid.Visibility -eq 'Visible' -and $w.WindowStyle -eq 'None')
    [void]$w.HandleKey('Escape', $none); Wait-Ui 300
    Assert-That 'Esc restores window and grid' ($w.WindowStyle -eq 'SingleBorderWindow' -and $w.WindowState -eq $state -and $w.ActualWidth -eq $size -and $grid.Visibility -eq 'Visible' -and $w.FindName('LeftPanel').ActualWidth -gt 200 -and $w.FindName('RightPanel').ActualWidth -gt 250 -and (Test-Bars $true) -and $w.FindName('StatusBar').ActualWidth -gt 500 -and $w.FindName('SizePanel').IsVisible -and (& $topOf 'CentrePanel') -gt 40)
    $w.SelectIndex(0); [void]$w.HandleKey('Enter', $none); Wait-Ui 500; $shown = $big.Source; [void]$w.HandleKey('Escape', $none); Wait-Ui 100; $w.SelectIndex(1); $w.FindName('ViewSingle').IsChecked = $true
    Assert-That 'Single view starts with the thumbnail of the chosen picture, not with the last one' ($shown -and [object]::ReferenceEquals($big.Source, $grid.Items[1].Thumb) -and -not [object]::ReferenceEquals($big.Source, $shown)); Wait-Ui 400
    Assert-That 'Single view: the sharp picture follows' ($big.Source -and -not [object]::ReferenceEquals($big.Source, $grid.Items[1].Thumb)); [void]$w.HandleKey('Escape', $none); Wait-Ui 200

    # the wheel zooms the single picture
    $turn = New-Object Windows.Input.MouseWheelEventArgs ([Windows.Input.InputManager]::Current.PrimaryMouseDevice), 0, 120; $turn.RoutedEvent = [Windows.UIElement]::MouseWheelEvent; $big.RaiseEvent($turn); Assert-That 'Wheel zooms the single picture' $big.IsZoomed; $big.Reset()

    # arrows in the single view are off at both ends
    $prev = $w.FindName('PreviousButton'); $next = $w.FindName('NextButton'); $w.SelectIndex(0); [void]$w.HandleKey('Enter', $none); Wait-Ui 300; $first = -not $prev.IsEnabled -and $next.IsEnabled
    [void]$w.HandleKey('Right', $none); $mid = $prev.IsEnabled -and $next.IsEnabled; [void]$w.HandleKey('End', $none); Wait-Ui 300; Save-Shot $w '43-last.png'
    Assert-That 'Arrow buttons are off at the first and last picture' ($first -and $mid -and $prev.IsEnabled -and -not $next.IsEnabled); [void]$w.HandleKey('Escape', $none); Wait-Ui 200

    # real videos: -VideoFolder with h264.mov (playable) and hevc.mov (needs an extension)
    if ($VideoFolder) {
        $vd = Join-Path $root 'vid'; Copy-Item $VideoFolder $vd -Recurse; $w.OpenRoot($vd); Wait-For { $grid.Items.Count -ge 2 }
        $pl = $w.FindName('Player'); $pl.IsMuted = $true; $idx = 0..($grid.Items.Count - 1)
        $w.SelectIndex(($idx | Where-Object { $grid.Items[$_].Name -eq 'h264.mov' })); $pp = $w.FindName('PreviewPlayer'); Wait-For { $pp.Position.TotalSeconds -gt 0.3 }; Save-Shot $w '23-video-grid.png'
        & $press $false; $quiet = $null -eq $pp.Source; $w.SelectIndex(0); $w.SelectIndex(($idx | Where-Object { $grid.Items[$_].Name -eq 'h264.mov' })); Wait-Ui 800; Assert-That 'Details hidden: no video runs unseen' ($quiet -and $null -eq $pp.Source)
        & $press $true; Wait-For { $pp.Position.TotalSeconds -gt 0.3 }; Assert-That 'Details shown again: the video preview starts' ($pp.Position.TotalSeconds -gt 0.3)
        Assert-That 'A selected video plays in the preview by itself, without sound' ($pp.HasVideo -and $pp.Position.TotalSeconds -gt 0.3 -and $pp.IsMuted -and $pp.Opacity -eq 1 -and $w.FindName('PreviewPlay').Visibility -eq 'Collapsed')
        Wait-For { -not $pp.Source }; Assert-That 'At its end the picture and the play button are back' (-not $pp.Source -and $w.FindName('PreviewPlay').Visibility -eq 'Visible' -and $w.FindName('Preview').Source)
        $w.SelectIndex(0); Wait-Ui 100; $w.SelectIndex(($idx | Where-Object { $grid.Items[$_].Name -eq 'h264.mov' })); Wait-For { $pp.Position.TotalSeconds -gt 0.1 }
        [void]$w.HandleKey('Delete', $none); Wait-For { Test-Path (Join-Path $vd '__ToDelete\h264.mov') }; Assert-That 'A playing preview does not keep the file from being moved' (Test-Path (Join-Path $vd '__ToDelete\h264.mov'))
        [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path (Join-Path $vd 'h264.mov') }; Wait-For { $grid.Items.Name -contains 'h264.mov' }; $w.SelectIndex(($idx | Where-Object { $grid.Items[$_].Name -eq 'h264.mov' })); Wait-Ui 400
        $w.FindName("PreviewPlay").RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-For { $pl.Position.TotalSeconds -gt 0.5 }
        Assert-That 'Only one player runs in the single view' (-not $pp.Source)
        Assert-That 'Video plays' ($pl.HasVideo -and $pl.Position.TotalSeconds -gt 0.5); Save-Shot $w '24-video.png'
        Assert-That 'No turning while a video plays' (-not $w.FindName('RotateRight').IsEnabled)
        # speed: real progress of the video per second
        function Get-Pace { $a = $pl.Position.TotalSeconds; $c = [Diagnostics.Stopwatch]::StartNew(); Wait-Ui 900; ($pl.Position.TotalSeconds - $a) / $c.Elapsed.TotalSeconds }
        $sb = $w.FindName('SpeedButton'); $w.FindName('Seek').Value = 0; [void]$w.HandleKey('OemPlus', $none); [void]$w.HandleKey('Add', $none); Wait-Ui 200; $fast = Get-Pace; $t2 = $sb.Content; Save-Shot $w '73-speed.png'
        1..9 | ForEach-Object { [void]$w.HandleKey('OemPlus', $none) }; $top = $pl.Speed; 1..9 | ForEach-Object { [void]$w.HandleKey('Subtract', $none) }; $low = $pl.Speed; [void]$w.HandleKey('OemPlus', $none); $w.FindName('Seek').Value = 0; Wait-Ui 300; $slow = Get-Pace
        Assert-That "Plus and minus change the speed: $([Math]::Round($fast, 2)), $([Math]::Round($slow, 2))" ($t2 -eq "2$([char]0xD7)" -and $fast -gt 1.6 -and $fast -lt 2.4 -and $slow -gt 0.3 -and $slow -lt 0.7 -and $top -eq 4 -and $low -eq 0.25)
        $sb.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); Wait-Ui 200; [void]$w.HandleKey('OemPlus', $none); Assert-That 'Back to normal speed' ($pl.Speed -eq 1 -and $sb.Content -eq "1$([char]0xD7)")
        [void]$w.HandleKey('Escape', $none); Wait-Ui 200; [void]$w.HandleKey('OemPlus', $none); Assert-That 'In the grid the keys do nothing' ($pl.Speed -eq 1)
        [void]$w.HandleKey('Enter', $none); Wait-For { $pl.Position.TotalSeconds -gt 0.3 }
        [void]$w.HandleKey('Space', $none); Wait-Ui 100; $p1 = $pl.Position; Wait-Ui 400; Assert-That 'Space pauses' ($pl.Position -eq $p1 -and $grid.Visibility -ne 'Visible')
        function Push-Mouse($El) { $m = New-Object Windows.Input.MouseButtonEventArgs ([Windows.Input.Mouse]::PrimaryDevice), 0, ([Windows.Input.MouseButton]::Left); $m.RoutedEvent = [Windows.UIElement]::PreviewMouseLeftButtonDownEvent; $El.RaiseEvent($m) }
        Push-Mouse $pl; Wait-For { $pl.Position -gt $p1 }; $runs = $pl.Position -gt $p1; Push-Mouse $w.FindName("Big"); Wait-Ui 100; $p1 = $pl.Position; Wait-Ui 400; Assert-That "A click on the video plays and pauses" ($runs -and $pl.Position -eq $p1)
        $w.SelectIndex(($idx | Where-Object { $grid.Items[$_].Name -eq 'hevc.mov' })); Wait-For { $w.FindName('VideoFailed').Visibility -eq 'Visible' -or $pl.Source -like '*hevc.mov' -and $pl.Position.TotalSeconds -gt 0.3 }
        Assert-That 'Unknown format offers the default program' ($w.FindName('VideoFailed').Visibility -eq 'Visible' -or $pl.HasVideo); Save-Shot $w '25-video-failed.png'
        if (-not $pl.HasVideo) { Assert-That 'HEVC is named as the reason' ($w.FindName('VideoFailedText').Text -like '*HEVC*' -and $w.FindName('StoreButton').IsVisible) }
        else {
            # Windows has no decoder for it, VLC is installed
            Assert-That 'HEVC plays with VLC' ($pl.UsesVlc -and $pl.Position.TotalSeconds -gt 0.3 -and [Math]::Abs($pl.Length.TotalSeconds - 6) -lt 0.2)
            [void]$w.HandleKey('Space', $none); Wait-Ui 400; $p1 = $pl.Position; Wait-Ui 500; $still = $pl.Position -eq $p1; $w.FindName('Seek').Value = 4; Wait-Ui 500; $seek = $pl.Position.TotalSeconds
            [void]$w.HandleKey('Space', $none); Wait-For { $pl.Position.TotalSeconds -gt 4.3 }; Assert-That 'VLC: pause, seek and go on' ($still -and [Math]::Abs($seek - 4) -lt 0.5 -and $pl.Position.TotalSeconds -gt 4.3)
            Wait-For { $pl.Position -eq [TimeSpan]::Zero }; [void]$w.HandleKey('OemPlus', $none); [void]$w.HandleKey('OemPlus', $none); [void]$w.HandleKey('Space', $none); Wait-For { $pl.Position.TotalSeconds -gt 0.3 }; $fast = Get-Pace
            Assert-That "VLC: speed is kept after a new start: $([Math]::Round($fast, 2))" ($fast -gt 1.5 -and $fast -lt 2.5); [void]$w.HandleKey('OemMinus', $none); [void]$w.HandleKey('OemMinus', $none)
            Wait-For { $pl.Position -eq [TimeSpan]::Zero }; [void]$w.HandleKey('Space', $none); Wait-For { $pl.Position.TotalSeconds -gt 0.3 }; Assert-That 'VLC: starts again after the end' ($pl.Position.TotalSeconds -gt 0.3 -and $pl.Position.TotalSeconds -lt 3)
            $tn = $grid.Items | Where-Object { $_.Name -eq 'hevc-turned.mov' }; Wait-For { $tn.Thumb }; $w.SelectIndex($grid.Items.IndexOf($tn)); Wait-For { $pl.Source -like '*turned*' -and $pl.HasVideo }; Wait-Ui 300; Save-Shot $w '53-vlc-turned.png'
            $im = $pl.Children | Where-Object { $_ -is [Windows.Controls.Image] }; Assert-That 'VLC: upright in the player and as thumbnail' ($im.Source.PixelHeight -gt $im.Source.PixelWidth -and $tn.Thumb.PixelHeight -gt $tn.Thumb.PixelWidth)
            $w.SelectIndex((0..($grid.Items.Count - 1) | Where-Object { $grid.Items[$_].Name -eq 'hevc.mov' })); Wait-For { $pl.Source -like '*hevc.mov' -and $pl.HasVideo }
        }
        [void]$w.HandleKey('Delete', $none); Wait-For { Test-Path (Join-Path $vd '__ToDelete\hevc.mov') }; Assert-That 'Video can be moved after playing' (Test-Path (Join-Path $vd '__ToDelete\hevc.mov'))
        [void]$w.HandleKey('Escape', $none)
    }
    }

    if (Test-Section 'Tidy') {
    $w.OpenRoot($photos); $w.MarkBase($photos); Wait-For { $grid.Items.Count -eq 40 }

    # percentage while something runs
    $cp = New-Object CodeDom.Compiler.CompilerParameters; $cp.GenerateInMemory = $true; [void]$cp.ReferencedAssemblies.Add($asm.Location); [void]$cp.ReferencedAssemblies.Add('System.Core.dll')
    Add-Type -CompilerParameters $cp -TypeDefinition @'
using System; using System.Collections.Generic; using System.Threading; using PhotoSorter.Core;
public static class SlowWork {
    public static Func<Operation> Work = delegate { foreach (int i in WorkProgress.Each(new int[10])) Thread.Sleep(120); return new Operation { Label = "x" }; };
    public static string Parts() {
        WorkProgress p = new WorkProgress(); List<string> seen = new List<string>(); Action note = () => seen.Add(p.Percent.ToString());
        p.Run(delegate {
            WorkProgress.Part(0, 0.5, delegate { foreach (int a in WorkProgress.Each(new int[2])) foreach (int b in WorkProgress.Each(new int[5])) note(); return 0; }); note();
            WorkProgress.Part(0.5, 0.8, delegate { WorkProgress.Files(3); for (int i = 0; i < 4; i++) { WorkProgress.FileDone(); note(); } return 0; });
            WorkProgress.Part(0.8, 1, delegate { WorkProgress.Follow(() => 0.5, note); return 0; }); note(); WorkProgress.At(1, 10); note(); return 0; });
        return string.Join(" ", seen); }
    public static int After(Func<Operation> work) { WorkProgress p = new WorkProgress(); p.Run(work); return p.Percent; }
    public static int Flatten(string root) { return After(() => FileOps.Flatten(root)); }
    public static int Forever(string path) { return After(() => FileOps.DeleteForever(path)); }
    public static int Paste(string path, string into) { return After(() => FileOps.Paste(new[] { path }, into, false, "", () => false, n => { })); }
}
'@
    $parts = [SlowWork]::Parts(); Assert-That "Progress: loops, parts and trees add up and never go back: $parts" ($parts -eq '0 5 10 15 20 25 30 35 40 45 50 60 70 80 80 90 99 99')
    $pr = Join-Path $root 'fortschritt'; New-Item -ItemType Directory "$pr\a\b", "$pr\ziel" | Out-Null; 1..3 | ForEach-Object { [IO.File]::WriteAllText("$pr\a\$_.txt", 'x'); [IO.File]::WriteAllText("$pr\a\b\b$_.txt", 'x') }
    $pa = [SlowWork]::Paste("$pr\a", "$pr\ziel"), [SlowWork]::Flatten("$pr\ziel"), [SlowWork]::Forever("$pr\a"); Assert-That "Progress: folder trees reach the end: $pa" (($pa -join ',') -eq '99,99,99' -and @(Get-ChildItem "$pr\ziel" -File).Count -eq 6 -and -not (Test-Path "$pr\a"))
    $texts = New-Object Collections.ArrayList; $w.ChangeFolder([SlowWork]::Work)
    for ($k = 0; $k -lt 200; $k++) { $x = $w.FindName('Status').Text; if ($x -notlike '*Wird ausgef*') { break }; if (-not $texts.Contains($x)) { [void]$texts.Add($x) }; if ($texts.Count -eq 4) { Save-Shot $w '90-percent.png' }; Wait-Ui 20 }
    $nums = @($texts | ForEach-Object { if ($_ -match '^Wird ausgeführt … \((\d+) %\)  ·  40 Dateien') { [int]$Matches[1] } })
    Assert-That "Status bar shows the percentage while something runs: $($nums -join ' ')" ($nums.Count -ge 4 -and $nums.Count -eq $texts.Count -and $nums[0] -eq 0 -and $nums[-1] -ge 70 -and ($nums -join ',') -eq (($nums | Sort-Object) -join ',')); Wait-For { $grid.Items.Count -eq 40 }

    # every spot of a folder row (icon, name, count, key, gap) belongs to the folder and opens its menu
    function Get-Item($Node, $Parent = $tree) {
        foreach ($i in $Parent.Items) {
            $c = $Parent.ItemContainerGenerator.ContainerFromItem($i); if (-not $c) { continue }
            if ([object]::ReferenceEquals($i, $Node)) { return $c }
            $hit = Get-Item $Node $c; if ($hit) { return $hit }
        }
    }
    $nodeAt = $w.GetType().GetMethod('NodeAt', [Reflection.BindingFlags]'Static,NonPublic'); $menuCtor = [Windows.Controls.ContextMenuEventArgs].GetConstructors($flags) | Sort-Object { $_.GetParameters().Count } | Select-Object -First 1
    function Test-Row($Name) {
        $node = Get-Node $Name; $item = Get-Item $node; $miss = @(); $texts = @{}
        for ($x = 24; $x -lt $item.ActualWidth - 4; $x += 3) {
            $hit = $item.InputHitTest([Windows.Point]::new($x, 15)); if (-not $hit) { $miss += "$x-none"; continue }
            $texts[$hit.GetType().Name] = 1
            if (-not [object]::ReferenceEquals($nodeAt.Invoke($null, [object[]]@($hit.PSObject.BaseObject)), $node)) { $miss += "$x-$($hit.GetType().Name)"; continue }
            $tree.ContextMenu.Items.Clear()
            $e = $menuCtor.Invoke([object[]]@($hit.PSObject.BaseObject, $true)); $e.RoutedEvent = [Windows.FrameworkElement]::ContextMenuOpeningEvent
            $hit.RaiseEvent($e); if ($tree.ContextMenu.Items.Count -lt 5) { $miss += "$x-menu$($tree.ContextMenu.Items.Count)" }
        }
        if ($miss) { Write-Host "      $Name misses: $($miss -join ' ')" }
        $miss.Count -eq 0
    }
    Wait-For { (Get-Node 'Urlaub').CountText -and (Get-Node 'Handy').CountText }
    Assert-That 'Context menu on an own folder, whole row' (Test-Row 'Urlaub')
    Assert-That 'Context menu on an existing folder, whole row' (Test-Row 'Handy')

    # groups in the menu, and the key N only for the open folder
    function Get-Menu($Name) { [void](Test-Row $Name); ($tree.ContextMenu.Items | ForEach-Object { if ($_ -is [Windows.Controls.Separator]) { '-' } else { $_.Header.Text + '|' + $_.InputGestureText } }) -join "`n" }
    (Get-Node 'Handy').IsSelected = $true; Wait-Ui 300; $m1 = Get-Menu 'Urlaub'; $m2 = Get-Menu 'Handy'
    Assert-That 'Context menu: lines after the marks and before the Explorer, N at the open folder' ($m1 -match 'erledigt markieren\|\nZifferntaste\|\d?\n-\nNeuer Unterordner …\|\n' -and $m2 -match 'erledigt markieren\|E\nZifferntaste\|\d?\n-\nNeuer Unterordner …\|N\n' -and $m1 -match 'Ordner löschen\|\n' -and $m2 -match 'Ordner löschen\|Entf\n' -and (Test-FolderKeys) -and $m2 -match '\n-\nIm Windows-Explorer öffnen\|$')

    # opens and closes all folders below one
    $zw = Join-Path $root 'zweige'; 'P\Q\R\S', 'P\T\U', 'Blatt' | ForEach-Object { New-Item -ItemType Directory (Join-Path $zw $_) -Force | Out-Null }
    function Use-Menu($Name, $Text) { [void](Get-Menu $Name); $i = $tree.ContextMenu.Items | Where-Object { $_ -is [Windows.Controls.MenuItem] -and $_.Header.Text -eq $Text }; if ($i) { $script:menuOn = $i.IsEnabled; $i.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.MenuItem]::ClickEvent))); Wait-Ui 300 } else { $script:menuOn = $null } }
    function Get-Opened { @('P', 'Q', 'R', 'T' | Where-Object { $x = Get-Node $_; $x -and $x.IsExpanded }) -join '' }
    $w.OpenRoot($zw); Wait-For { Get-Node 'S' }; Push-Folder 'Blatt'; $order = Get-Menu 'P'; $leaf = Get-Menu 'Blatt'
    Assert-That 'Menu: open and close below stand after the finished mark, not for folders without subfolders' ($order -match 'erledigt markieren\|\nAlle untergeordneten Ordner öffnen\|\nAlle untergeordneten Ordner schließen\|\n(Zifferntaste\|\d?\n)?-\n' -and $leaf -notmatch 'untergeordneten')
    Use-Menu 'P' 'Alle untergeordneten Ordner schließen'; $z1 = Get-Opened; [void](Get-Menu 'P'); $off = -not ($tree.ContextMenu.Items | Where-Object { $_ -is [Windows.Controls.MenuItem] -and $_.Header.Text -like '*schließen' }).IsEnabled
    (Get-Node 'P').IsExpanded = $false; Use-Menu 'P' 'Alle untergeordneten Ordner öffnen'; $z2 = Get-Opened
    Assert-That "Menu: all folders below close and open, the shown folder stays: $z1, $z2" ($z1 -eq 'P' -and $off -and $z2 -eq 'PQRT' -and (Get-Node 'Blatt').IsSelected)
    Push-Folder 'S'; Use-Menu 'P' 'Alle untergeordneten Ordner schließen'; Wait-Ui 300; Assert-That 'Menu: a shown folder inside goes to the closed one around it' ((Get-Node 'Q').IsSelected -and (Get-Opened) -eq 'P')
    $w.OpenRoot($photos); Wait-For { $grid.Items.Count -eq 40 }; (Get-Node 'Handy').IsSelected = $true; Wait-Ui 300
    $cm = $tree.ContextMenu; $cm.IsOpen = $true; Wait-Ui 300; Save-Shot ([pscustomobject]@{ Content = [Windows.Media.VisualTreeHelper]::GetChild($cm, 0); Background = $w.Background }) '47-menu.png'; $cm.IsOpen = $false
    (Get-Node 'Fotos').IsSelected = $true; Wait-Ui 300
    # menu on a picture
    $w.SelectIndex(0); $e = $menuCtor.Invoke([object[]]@($grid.PSObject.BaseObject, $true)); $w.GetType().GetMethod('OnGridMenu', $flags).Invoke($w, [object[]]@($grid.PSObject.BaseObject, $e.PSObject.BaseObject))
    $gm = $grid.ContextMenu; $gt = ($gm.Items | ForEach-Object { if ($_ -is [Windows.Controls.Separator]) { '-' } else { $_.Header.Text + '|' + $_.InputGestureText } }) -join ';'
    Assert-That "Menu on a picture: $gt" ($gt -eq 'Einzelbildanzeige|Enter;Favorit|B / Einfg;-;Umbenennen|F2;Ähnliche Bilder|S;Löschen|Entf;-;Nach links drehen|Strg+L;Nach rechts drehen|Strg+R;Gerade ausrichten|Strg+G;-;Mit Standardprogramm öffnen|;Im Windows-Explorer öffnen|')
    $gm.IsOpen = $true; Wait-Ui 300; Save-Shot ([pscustomobject]@{ Content = [Windows.Media.VisualTreeHelper]::GetChild($gm, 0); Background = $w.Background }) '71-picture-menu.png'; $gm.IsOpen = $false

    # --- tidy up buttons
    $handy = Join-Path $photos 'Handy'
    foreach ($f in 'clip.mp4', 'film.MOV', 'a.CR2', 'b.nef', 'liste.pdf', 'notiz.txt') { [IO.File]::WriteAllText((Join-Path $photos $f), $f) }
    [IO.File]::WriteAllText((Join-Path $handy 'clip.mp4'), 'handy')
    function Get-Tidy($Name) { [regex]::Match($w.FindName($Name).ToolTip.Text, 'Zurzeit: (\d+)').Groups[1].Value }
    [void]$w.HandleKey('F5', $none); Wait-For { $grid.Items.Count -eq 46 }; Wait-For { $grid.Items | Where-Object { $_.Name -eq 'liste.pdf' -and $_.Thumb } }
    Assert-That 'Tidy counts' ((Get-Tidy 'TidyVideos') -eq '2' -and (Get-Tidy 'TidyRaw') -eq '2' -and (Get-Tidy 'TidyOther') -eq '2')
    Save-Shot $w '7-tidy.png'
    'V', 'R' | ForEach-Object { [void]$w.HandleKey($_, $none) }; Wait-Ui 200; Assert-That 'V and R are no shortcuts' ($grid.Items.Count -eq 46)
    foreach ($x in @(@('FilterOther', 2), @('FilterVideos', 2), @('FilterPhotos', 42), @('FilterAll', 46))) {
        $w.FindName($x[0]).IsChecked = $true; Wait-Ui 100; if ($x[0] -eq 'FilterOther') { Wait-Ui 500; Save-Shot $w '11-other.png' }
        Assert-That "$($x[0]) shows $($x[1])" ($grid.Items.Count -eq $x[1])
    }
    Invoke-Button 'TidyVideos'; Wait-For { $grid.Items.Count -eq 44 }
    Assert-That 'New Videos folder is listed without a number' ((Get-Keys) -eq ($names -join ',') -and (Get-Node '_Videos').Key -eq $null)
    Assert-That 'Videos moved, subfolder untouched' ((Get-Count (Join-Path $photos '_Videos')) -eq 2 -and (Test-Path (Join-Path $handy 'clip.mp4')) -and -not $w.FindName('TidyVideos').IsEnabled)
    Invoke-Button 'TidyRaw'; Wait-For { $grid.Items.Count -eq 42 }
    Assert-That 'RAW moved' ((Get-Count (Join-Path $photos '_RAW')) -eq 2)
    Invoke-Button 'TidyOther'; Wait-For { (Get-Tidy 'TidyOther') -eq '0' }
    Open-All
    Assert-That 'Others moved, pictures stay' ((Get-Count (Join-Path $photos '__ToDelete\Sonstiges')) -eq 2 -and (Get-Node 'Sonstiges').IsSortedOut -and -not (Get-Node 'Sonstiges').Key -and $grid.Items.Count -eq 40)
    [void]$w.HandleKey('Z', [Windows.Input.ModifierKeys]::Control); Wait-For { (Get-Tidy 'TidyOther') -eq '2' }
    Assert-That 'Undone Sonstiges folder leaves the list' ((Get-Keys) -eq ($names -join ',') -and (Get-Node '_RAW').Key -eq $null -and -not (Get-Node 'Sonstiges'))
    Assert-That 'Undo others' ((Test-Path (Join-Path $photos 'liste.pdf')) -and (Test-Path (Join-Path $photos 'notiz.txt')) -and (Get-Tidy 'TidyOther') -eq '2')
    [IO.File]::WriteAllText((Join-Path $photos 'clip.mp4'), 'handy'); [void]$w.HandleKey('F5', $none); Wait-For { (Get-Tidy 'TidyVideos') -eq '1' }
    Invoke-Button 'TidyVideos'; Wait-For { (Get-Tidy 'TidyVideos') -eq '0' }
    Assert-That 'Same name becomes _2' ([IO.File]::ReadAllText((Join-Path $photos '_Videos\clip_2.mp4')) -eq 'handy' -and [IO.File]::ReadAllText((Join-Path $photos '_Videos\clip.mp4')) -eq 'clip.mp4')

    # --- everything back into the main folder, while a subfolder is open
    [IO.File]::WriteAllText((Join-Path $photos 'Familie\tief.txt'), 'tief'); (Get-Node 'Familie').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    $total = Get-Count $photos; $keys = Get-Keys; $dirs = @(Get-ChildItem $photos -Recurse -Directory).Count
    Assert-That 'Flatten is offered' $w.FindName('FlattenAll').IsEnabled
    $ask = @{}; function Use-Confirm($Button) { $ask.Asked = $false; $ct = New-Object Windows.Threading.DispatcherTimer; $ct.Interval = [TimeSpan]::FromMilliseconds(30)
        $ct.add_Tick({ $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.ConfirmDialog] -and $_.IsLoaded } | Select-Object -First 1; if ($d) { $ct.Stop(); $ask.Asked = $d.FindName('No').IsDefault; Save-Shot $d '42-confirm.png'; $d.FindName($Button).RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); if ($Button -eq 'No') { $d.Close() } } })
        $ct.Start(); Invoke-Button 'FlattenAll'; Wait-Ui 300; $ct.Stop() }
    $dirsNow = @(Get-ChildItem $photos -Recurse -Directory).Count; Use-Confirm 'No'; Assert-That 'Flatten asks first, cancel changes nothing' ($ask.Asked -and @(Get-ChildItem $photos -Recurse -Directory).Count -eq $dirsNow)
    Use-Confirm 'Yes'; Wait-For { $grid.Items.Count -eq $total }
    Assert-That 'Flatten shows all files in the main folder' ($grid.Items.Count -eq $total -and @(Get-ChildItem $photos -File).Count -eq $total -and @(Get-ChildItem $photos -Directory).Count -eq 0 -and -not $w.FindName('FlattenAll').IsEnabled)
    Save-Shot $w '12-flatten.png'
    [void]$w.HandleKey('Z', [Windows.Input.ModifierKeys]::Control); Wait-For { (Get-Keys) -eq $keys -and $grid.Items.Count -eq 42 }
    Assert-That 'Undo flatten brings back folders and keys' ((Get-Keys) -eq $keys -and @(Get-ChildItem $photos -Recurse -Directory).Count -eq $dirs -and (Get-Count $photos) -eq $total -and (Test-Path (Join-Path $photos 'Familie\tief.txt')))

    # --- several functions in one go
    'IMG_7777.jpg', 'IMG_E7777.jpg' | ForEach-Object { [IO.File]::WriteAllText((Join-Path $photos "Familie\$_"), $_) }
    New-Item -ItemType Directory (Join-Path $photos '_RAW\Leer') | Out-Null
    function Get-Files { try { (Get-ChildItem $photos -Recurse -Force | Sort-Object FullName | ForEach-Object { $_.FullName + '|' + $(if (-not $_.PSIsContainer) { Read-Shared $_.FullName }) }) -join "`n" } catch { "moving" } }
    $q = New-Object PhotoSorter.Dialogs.InitializeDialog; Show-Hidden $q; Wait-Ui 200; Save-Shot $q '17-initialize.png'
    Assert-That 'Initialize: everything is ticked at first' ("$($q.Chosen)" -eq 'All' -and $q.FindName('Ok').IsEnabled)
    $boxes = 'Flatten', 'Videos', 'Raw', 'Other', 'JpgVideos', 'Duplicates', 'Unedited'
    foreach ($b in $boxes) { $q.FindName($b).IsChecked = $false; $q.FindName($b).RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
    Assert-That 'Initialize: nothing ticked, nothing to run' ("$($q.Chosen)" -eq 'None' -and -not $q.FindName('Ok').IsEnabled); $q.Close()
    $before = Get-Files; $total = Get-Count $photos; $handyNode = Get-Node 'Handy'; $handyNode.IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    function Invoke-Init($Steps) { $script:task = $w.Initialize([PhotoSorter.Dialogs.InitSteps]$Steps); Wait-For { $script:task.IsCompleted }; Wait-Ui 300 }
    Invoke-Init 'Other'
    Assert-That 'Initialize: only the ticked function runs, in the main folder' ((Get-Count (Join-Path $photos '__ToDelete\Sonstiges')) -eq 2 -and (Test-Path (Join-Path $photos 'Familie\tief.txt')) -and (Test-Path (Join-Path $handy 'clip.mp4')))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Files) -eq $before }; Assert-That 'Initialize: undo of one function' ((Get-Files) -eq $before)
    Invoke-Init 'All'; Save-Shot $w '18-initialized.png'
    $left = @(Get-ChildItem $photos -File)
    Assert-That 'Initialize: only the function folders are left' (((Get-ChildItem $photos -Directory | Sort-Object Name).Name -join ',') -eq '__ToDelete,_RAW,_Videos' -and (Get-Count $photos) -eq $total)
    Assert-That 'Initialize: videos, RAW and others are sorted' (@($left | Where-Object { $_.Extension -ne '.jpg' }).Count -eq 0 -and (Get-Count (Join-Path $photos '_RAW')) -eq 2 -and (Get-Count (Join-Path $photos '__ToDelete\Sonstiges')) -eq 3)
    Assert-That 'Initialize: doublets are gone' (@(Get-ChildItem $photos -Recurse -File | Where-Object { $_.FullName -notlike "*\__ToDelete\*" } | Get-FileHash | Group-Object Hash | Where-Object { $_.Count -gt 1 }).Count -eq 0 -and (Get-Count (Join-Path $photos '_Videos')) -eq 3 -and (Get-Count (Join-Path $photos '__ToDelete\Doublets')) -gt 0)
    Assert-That 'Initialize: iPhone original is sorted out' ((Test-Path (Join-Path $photos '__ToDelete\iPhone-Originale\IMG_7777.jpg')) -and (Test-Path (Join-Path $photos 'IMG_E7777.jpg')))
    Assert-That 'Initialize: main folder is shown' ($grid.Items.Count -eq $left.Count -and $w.FindName('Initializer').IsEnabled -and $w.FindName('WorkPanel').Visibility -eq 'Collapsed')
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Files) -eq $before }; Wait-For { (Get-Keys) -eq $keys }
    Assert-That 'Initialize: one undo restores everything' ((Get-Files) -eq $before -and (Get-Keys) -eq $keys)

    $items = New-Object 'Collections.Generic.List[PhotoSorter.Core.PhotoItem]'; $grid.Items | Select-Object -First 5 | ForEach-Object { $items.Add($_) }
    $r = New-Object PhotoSorter.Dialogs.RenameDialog (,$items); Show-Hidden $r; Wait-Ui 200; Save-Shot $r '5-rename.png'; $r.Close()
    # names ending with dots, on a real file
    $dn = Join-Path $root 'punkte'; New-Item -ItemType Directory $dn | Out-Null; New-Picture "$dn\a.jpg" 300 200 1; [IO.File]::WriteAllText("$dn\ohne", 'x')
    function Try-Name($File, $Name) { $one = New-Object 'Collections.Generic.List[PhotoSorter.Core.PhotoItem]'; $one.Add((New-Object PhotoSorter.Core.PhotoItem ([IO.FileInfo]"$dn\$File"))); $q = New-Object PhotoSorter.Dialogs.RenameDialog (,$one); $q.FindName('Input').Text = $Name; if ($q.FindName('Ok').IsEnabled) { $q.NewNames[0] } else { 'nein' }; $q.Close() }
    $tried = (Try-Name 'a.jpg' 'Und dann...'), (Try-Name 'a.jpg' 'Name.  '), (Try-Name 'a.jpg' 'Name  '), (Try-Name 'a.jpg' '  '), (Try-Name 'ohne' 'Name.'), (Try-Name 'ohne' 'Neu')
    Assert-That "File names may end with dots, spaces at the end are dropped: $($tried -join '|')" (($tried -join '|') -eq 'Und dann....jpg|Name..jpg|Name.jpg|nein|nein|Neu')
    $dr = $ops::Rename([string[]]@("$dn\a.jpg"), [string[]]@($tried[0])); $there = [IO.File]::Exists("$dn\Und dann....jpg"); [void]$ops::Undo($dr); Assert-That 'Renaming to such a name and undo' ($there -and (Test-Path "$dn\a.jpg") -and $ops::CheckName('Ordner.'))
    $z = New-Object PhotoSorter.Dialogs.NewFolderDialog ([string[]]@('Familie')), 3; Show-Hidden $z; $z.FindName('Input').Text = 'familie'
    Assert-That 'New folder: duplicate rejected' (-not $z.FindName('Ok').IsEnabled); $z.FindName('Input').Text = 'Wandern'
    Assert-That 'New folder: valid name accepted' ($z.FindName('Ok').IsEnabled); Wait-Ui 200; Save-Shot $z '6-newfolder.png'; $z.Close()
    $mh = $w.FindName('MainHead'); $mh.IsChecked = $false; $mh.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent)))
    $w.Close()
    $again = [PhotoSorter.Core.Settings]::Load()
    Assert-That 'Folders are remembered per picture folder' (@($again.TargetsOf($photos) | Where-Object { $_.Number -gt 0 }).Count -eq 6 -and $again.TargetsOf($handy).Count -eq 0)
    $w = New-Object PhotoSorter.MainWindow; Show-Hidden $w; Wait-Ui 500
    Assert-That 'A closed section stays closed after a restart' (-not $w.FindName('MainHead').IsChecked -and $w.FindName('ReferenceHead').IsChecked -and -not $w.FindName('TidyVideos').IsVisible)
    Assert-That 'Keys are shown after a restart' ((Get-Keys) -eq ($names -join ','))
    Assert-That 'Details are visible by default' ($w.FindName('RightPanel').IsVisible -and $w.FindName('DetailsToggle').IsChecked)
    $w.FindName('DetailsToggle').IsChecked = $false; $w.FindName('DetailsToggle').RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))); $w.Close()
    $w = New-Object PhotoSorter.MainWindow; Show-Hidden $w; Wait-Ui 500; Assert-That 'Hidden details stay hidden after a restart' (-not $w.FindName('RightPanel').IsVisible -and -not $w.FindName('DetailsToggle').IsChecked); $w.Close()
    Assert-That 'Settings saved' (Test-Path (Join-Path $root 'data\settings.json'))
    Assert-That 'Log written' (@(Get-ChildItem (Join-Path $root 'data\Logs')).Count -eq 1)
    }
    }
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }
Write-Output ''
if ($script:failed) { Write-Output "$($script:failed) FAILED"; exit 1 } else { Write-Output 'ALL PASSED'; exit 0 }
