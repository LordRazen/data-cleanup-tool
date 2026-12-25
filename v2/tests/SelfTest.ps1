# Self test. Works only with generated pictures in a new temp folder and never shows a window on screen.
# powershell -NoProfile -ExecutionPolicy Bypass -STA -File tests\SelfTest.ps1 [-Part Core|Ui] [-ShotFolder <folder for screenshots>]
# The parts are independent (own temp folder each) and can run at the same time.
param([string]$ShotFolder, [ValidateSet('All', 'Core', 'Ui')][string]$Part = 'All', [string]$Exe = (Join-Path $PSScriptRoot '..\bin\PhotoSorter.exe'))
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
$script:failed = 0
function Assert-That($Name, $Condition) {
    if ($Condition) { Write-Output "PASS  $Name" } else { $script:failed++; Write-Output "FAIL  $Name" }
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
function Get-ScanHash($Path) { # hash of the compressed picture data after the start-of-scan marker
    $d = [IO.File]::ReadAllBytes($Path)
    $p = 2
    while ($d[$p + 1] -ne 0xDA) { $p += 2 + $d[$p + 2] * 256 + $d[$p + 3] }
    [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($d, $p, $d.Length - $p))
}
function List([string[]]$Items) { , [string[]]$Items }

$tools = [PhotoSorter.Core.ImageTools]; $ops = [PhotoSorter.Core.FileOps]
try {
    if ($Part -ne 'Ui') {
    # --- rotation
    $a = Join-Path $root 'a.jpg'; New-Picture $a 600 400 1
    $old = [DateTime]'2020-05-06 07:08:09'
    (Get-Item $a).LastWriteTime = $old; (Get-Item $a).CreationTime = $old
    $h = Get-ScanHash $a
    Assert-That 'JPEG start: marker top left' ((Get-RedCorner $a) -eq 'TL')
    $want = 'TR', 'BR', 'BL', 'TL'
    foreach ($w in $want) { $tools::Rotate($a, 1); Assert-That "JPEG clockwise -> $w" ((Get-RedCorner $a) -eq $w) }
    $tools::Rotate($a, 3); Assert-That 'JPEG counterclockwise -> BL' ((Get-RedCorner $a) -eq 'BL')
    Assert-That 'JPEG picture data unchanged' ((Get-ScanHash $a) -eq $h)
    Assert-That 'File dates kept' ((Get-Item $a).LastWriteTime -eq $old -and (Get-Item $a).CreationTime -eq $old)
    $sd = [Drawing.Image]::FromFile($a); Assert-That 'Other readers see orientation 8' ($sd.GetPropertyItem(274).Value[0] -eq 8); $sd.Dispose()

    # EXIF block without orientation tag: date must survive
    $e = Join-Path $root 'e.jpg'
    $src = [Windows.Media.Imaging.BitmapFrame]::Create([Uri]$a, 'None', 'OnLoad')
    foreach ($be in @($false)) {
        $m = New-Object Windows.Media.Imaging.BitmapMetadata 'jpg'
        $m.DateTaken = '2023-07-08 09:10:11'; $m.CameraModel = 'TestCam'
        $enc = New-Object Windows.Media.Imaging.JpegBitmapEncoder
        $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($src, $null, $m, $null))
        $fs = [IO.File]::Create($e); $enc.Save($fs); $fs.Close()
    }
    $tools::Rotate($e, 1)
    $d = $tools::ReadDetails($e)
    Assert-That 'EXIF without tag: turned' ((Get-RedCorner $e) -eq 'TR')
    Assert-That 'EXIF without tag: date and camera kept' ($d.Taken -eq [DateTime]'2023-07-08 09:10:11' -and $d.Camera -eq 'TestCam')
    Assert-That 'Displayed size swapped' ($d.Width -eq 400 -and $d.Height -eq 600)
    $all8 = $true
    foreach ($o in 1..8) { if ([PhotoSorter.Core.ExifTools]::Turn($o, 4) -ne $o) { $all8 = $false } }
    Assert-That 'Four turns are neutral for all orientations' $all8

    $p = Join-Path $root 'p.png'; New-Picture $p 300 200 2
    $tools::Rotate($p, 1); Assert-That 'PNG turned' ((Get-RedCorner $p) -eq 'TR')
    $t = Join-Path $root 't.tif'; $img = [Drawing.Image]::FromFile($p); $img.Save($t, [Drawing.Imaging.ImageFormat]::Tiff); $img.Dispose()
    $before = Get-RedCorner $t; $tools::Rotate($t, 1); Assert-That 'TIFF turned' ($before -eq 'TR' -and (Get-RedCorner $t) -eq 'BR')
    $bad = Join-Path $root 'bad.jpg'; [IO.File]::WriteAllText($bad, 'this is not a picture')
    $op = $ops::Rotate((List $bad), 1)
    Assert-That 'Damaged file: error, content untouched' ($op.Errors.Count -eq 1 -and [IO.File]::ReadAllText($bad) -eq 'this is not a picture')
    Assert-That 'No temporary files left' (-not (Get-ChildItem $root -File | Where-Object { $_.Name -match '\.(new|bak|tmp)$' }))

    # --- move, conflict, undo
    $dst = Join-Path $root 'Ziel'; New-Item -ItemType Directory $dst | Out-Null
    [IO.File]::WriteAllText((Join-Path $dst 'x.jpg'), 'old'); $x = Join-Path $root 'x.jpg'; [IO.File]::WriteAllText($x, 'new')
    $op = $ops::MoveTo((List $x), $dst, 'test')
    Assert-That 'Conflict becomes _2, nothing overwritten' ([IO.File]::ReadAllText((Join-Path $dst 'x.jpg')) -eq 'old' -and [IO.File]::ReadAllText((Join-Path $dst 'x_2.jpg')) -eq 'new')
    [void]$ops::Undo($op); Assert-That 'Undo move' ([IO.File]::ReadAllText($x) -eq 'new' -and -not (Test-Path (Join-Path $dst 'x_2.jpg')))

    # --- rename: swap two names, then undo
    $n1 = Join-Path $dst '1.jpg'; $n2 = Join-Path $dst '2.jpg'; [IO.File]::WriteAllText($n1, 'one'); [IO.File]::WriteAllText($n2, 'two')
    $op = $ops::Rename((List $n1, $n2), (List '2.jpg', '1.jpg'))
    Assert-That 'Batch rename swaps names' ([IO.File]::ReadAllText($n1) -eq 'two' -and [IO.File]::ReadAllText($n2) -eq 'one')
    [void]$ops::Undo($op); Assert-That 'Undo batch rename' ([IO.File]::ReadAllText($n1) -eq 'one' -and [IO.File]::ReadAllText($n2) -eq 'two')
    $op = $ops::Rename((List $n1), (List '1.JPG')); Assert-That 'Rename case only' ((Get-ChildItem $dst).Name -ccontains '1.JPG')
    Assert-That 'Invalid names rejected' ($ops::CheckName('a:b') -and $ops::CheckName('CON') -and $ops::CheckName('') -and -not $ops::CheckName('Oma am See'))

    }
    if ($Part -ne 'Core') {
    # --- user interface, rendered without a visible window
    1..40 | ForEach-Object { $s = @(@(900, 600), @(600, 900), @(1000, 560))[$_ % 3]; New-Picture (Join-Path $photos ('IMG_{0:0000}.jpg' -f $_)) $s[0] $s[1] $_ }
    $app = New-Object PhotoSorter.App; $app.ShutdownMode = 'OnExplicitShutdown'; $app.InitializeComponent()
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

    $w = New-Object PhotoSorter.MainWindow; Show-Hidden $w; Wait-Ui 300; Save-Shot $w '1-start.png'
    $w.OpenRoot($photos); 
    $grid = $w.FindName('PhotoGrid')
    Wait-For { $grid.Items.Count -eq 40 }; Wait-For { $grid.Items[11].Thumb -and $w.FindName('Preview').Source }
    Assert-That 'Grid lists 40 pictures' ($grid.Items.Count -eq 40)
    Save-Shot $w '2-grid.png'
    $none = [Windows.Input.ModifierKeys]::None
    function Get-Keys { ($w.FindName('Tree').Items[0].Children | Where-Object { $_.Key -match '^\d' } | Sort-Object { [int]$_.Key } | ForEach-Object { $_.Name }) -join ',' }
    Assert-That 'No targets and no new folders at first' (-not (Get-Keys) -and @(Get-ChildItem $photos -Directory).Count -eq 2)
    [void]$w.HandleKey('D1', $none); Wait-Ui 200; Assert-That 'Key 1 without target does nothing' ($grid.Items.Count -eq 40)
    $names = 'Familie', 'Freunde', 'Memes', 'Natur', 'Rezepte', 'Urlaub'
    $names[5..0] | ForEach-Object { [void]$w.AddTarget($photos, $_) }
    Assert-That 'Created folders are direct subfolders' ((Get-Keys) -eq ($names -join ',') -and (Test-Path (Join-Path $photos 'Urlaub')))
    function Get-Sorted { $n = 0; foreach ($f in $names + '_ToDelete') { $n += Get-Count (Join-Path $photos $f) }; $n }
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
    [void]$w.HandleKey('Home', $none); [void]$w.HandleKey('Space', $none); Wait-Ui 500
    [void]$w.HandleKey('R', [Windows.Input.ModifierKeys]::Control); [void]$w.HandleKey('R', [Windows.Input.ModifierKeys]::Control); [void]$w.HandleKey('R', [Windows.Input.ModifierKeys]::Control); Wait-For { (Get-RedCorner (Join-Path $photos 'IMG_0001.jpg')) -eq 'BL' }; Wait-Ui 400
    Assert-That 'Three quick turns add up' ((Get-RedCorner (Join-Path $photos 'IMG_0001.jpg')) -eq 'BL')
    Save-Shot $w '4-single.png'
    # fast sorting: many keys without waiting, then undo everything
    1..6 | ForEach-Object { [void]$w.HandleKey("D$_", $none) }; [void]$w.HandleKey('Delete', $none); Wait-For { (Get-Sorted) -eq 7 }
    Assert-That 'Seven quick moves' ($grid.Items.Count -eq 33 -and (Get-Sorted) -eq 7)
    1..7 | ForEach-Object { [void]$w.HandleKey('Z', [Windows.Input.ModifierKeys]::Control) }; Wait-For { $grid.Items.Count -eq 40 }
    Assert-That 'Seven quick undos' ($grid.Items.Count -eq 40)
    Assert-That 'Undo removes the automatically created folder only' (-not (Test-Path (Join-Path $photos '_ToDelete')) -and (Test-Path (Join-Path $photos 'Familie')))
    [void]$w.HandleKey('Escape', $none); $w.FindName('Search').Text = '0017'; Wait-Ui 300
    Assert-That 'Search filters' ($grid.Items.Count -eq 1); $w.FindName('Search').Text = ''; Wait-Ui 200

    # --- favourites
    function Find-Star($Node) {
        for ($i = 0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($Node); $i++) {
            $c = [Windows.Media.VisualTreeHelper]::GetChild($Node, $i)
            if ($c -is [Windows.Controls.Button]) { return $c }
            $hit = Find-Star $c; if ($hit) { return $hit }
        }
    }
    function Push-Star($Button) { $Button.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
    $best = Join-Path $photos '_BestOf'; $ctrl = [Windows.Input.ModifierKeys]::Control
    $del = Join-Path $photos '_ToDelete'
    Assert-That '_BestOf does not exist before the first star' (-not (Test-Path $best))
    [void]$w.HandleKey('Home', $none); Wait-Ui 100
    $six = Join-Path $photos 'IMG_0006.jpg'; $sixHash = (Get-FileHash $six).Hash
    Push-Star (Find-Star ($grid.ItemContainerGenerator.ContainerFromIndex(5))); Wait-For { $grid.Items[5].IsFavorite }
    Assert-That 'Star copies exactly this picture, original stays' ((Get-FileHash (Join-Path $best 'IMG_0006.jpg')).Hash -eq $sixHash -and (Test-Path $six) -and (Get-Count $best) -eq 1 -and $grid.Items.Count -eq 40)
    Assert-That 'Only the original of the copy has a filled star' (@($grid.Items | Where-Object { $_.IsFavorite }).Count -eq 1 -and $grid.SelectedItem.Name -eq 'IMG_0001.jpg')
    Save-Shot $w '8-star.png'
    $w.FindName('ViewSingle').IsChecked = $true; Wait-Ui 300
    1..2 | ForEach-Object { [void]$w.HandleKey('OemPlus', $none) }; Wait-For { $grid.SelectedItem.IsFavorite }
    Assert-That 'Pressing F twice quickly makes one copy' ((Get-Count $best) -eq 2 -and $grid.SelectedItem.Name -eq 'IMG_0001.jpg')
    Save-Shot $w '9-star-single.png'
    [void]$w.HandleKey('R', [Windows.Input.ModifierKeys]::Control); Wait-For { (Get-RedCorner (Join-Path $photos 'IMG_0001.jpg')) -eq 'TL' }; Wait-Ui 200
    Assert-That 'Star stays filled after turning the original' $grid.SelectedItem.IsFavorite
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-RedCorner (Join-Path $photos 'IMG_0001.jpg')) -eq 'BL' }
    Push-Star $w.FindName('BigStar'); Wait-For { (Get-Count $best) -eq 1 }; Wait-Ui 100
    Assert-That 'Second click: copy to _ToDelete, original stays' ((Test-Path (Join-Path $del 'IMG_0001.jpg')) -and (Test-Path (Join-Path $photos 'IMG_0001.jpg')) -and -not $grid.SelectedItem.IsFavorite)
    $w.FindName('ViewGrid').IsChecked = $true
    # from a subfolder: _BestOf is still on the main level; same name as another favourite
    New-Picture (Join-Path $photos 'Handy\IMG_0006.jpg') 300 200 99
    $top = $w.FindName('Tree').Items[0]
    ($top.Children | Where-Object { $_.Name -eq 'Handy' }).IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    Assert-That 'Same name but other picture is no favourite' (-not $grid.Items[0].IsFavorite)
    [void]$w.HandleKey('OemPlus', $none); Wait-For { (Get-Count $best) -eq 2 }; Wait-Ui 100
    Assert-That 'From a subfolder into _BestOf of the main folder' ((Test-Path (Join-Path $best 'IMG_0006_2.jpg')) -and $grid.Items[0].IsFavorite -and -not (Test-Path (Join-Path $photos 'Handy\_BestOf')))
    ($top.Children | Where-Object { $_.Name -eq '_BestOf' }).IsSelected = $true; Wait-For { $grid.Items.Count -eq 2 }
    Assert-That 'Pictures in _BestOf have a filled star' (@($grid.Items | Where-Object { $_.IsFavorite }).Count -eq 2)
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 1 }
    Assert-That 'Undo a copy while _BestOf is open' ($grid.Items.Count -eq 1 -and (Test-Path (Join-Path $photos 'Handy\IMG_0006.jpg')))
    $top.IsSelected = $true; Wait-For { $grid.Items.Count -eq 40 }
    1..3 | ForEach-Object { [void]$w.HandleKey('Z', $ctrl) }; Wait-For { -not (Test-Path $best) -and -not (Test-Path $del) }; Wait-Ui 200
    Assert-That 'Undo all stars, empty folders removed' (-not (Test-Path $best) -and -not (Test-Path $del) -and (Get-FileHash $six).Hash -eq $sixHash -and @($grid.Items | Where-Object { $_.IsFavorite }).Count -eq 0)
    $c = $ops::CopyTo((List $six), $best, 'x'); [IO.File]::AppendAllText((Join-Path $best 'IMG_0006.jpg'), 'changed')
    $u = $ops::Undo($c); Assert-That 'Undo keeps a changed copy' ($u.Errors.Count -eq 1 -and (Test-Path (Join-Path $best 'IMG_0006.jpg')))
    Remove-Item $best -Recurse; Remove-Item (Join-Path $photos 'Handy\IMG_0006.jpg')

    # --- several files in single view, dragged onto a folder
    $flags = [Reflection.BindingFlags]'Instance,NonPublic'
    function Invoke-Handler($Name, $Source, $Arg) { [void]$w.GetType().GetMethod($Name, $flags).Invoke($w, [object[]]@($Source.PSObject.BaseObject, $Arg.PSObject.BaseObject)) }
    function New-Drop($Format, $Data, $Source) {
        $ctor = [Windows.DragEventArgs].GetConstructors($flags)[0]
        $e = $ctor.Invoke([object[]]@([Windows.DataObject]::new($Format, [object]$Data), [Windows.DragDropKeyStates]::None, [Windows.DragDropEffects]::Move, $Source.PSObject.BaseObject, [Windows.Point]::new(1, 1)))
        $e.RoutedEvent = [Windows.DragDrop]::DropEvent; $e.Source = $Source; $e
    }
    function Get-Node($Name) { $w.FindName('Tree').Items[0].Loaded() | Where-Object { $_.Name -eq $Name } | Select-Object -First 1 }
    function Get-Visual($Node) { $v = New-Object Windows.Controls.TextBlock; $v.DataContext = $Node; $v }
    $tree = $w.FindName('Tree'); $strip = $w.FindName('Strip'); $shift = [Windows.Input.ModifierKeys]::Shift
    [void]$w.HandleKey('Home', $none); $w.FindName('ViewSingle').IsChecked = $true; Wait-Ui 300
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
    Save-Shot $w '13-folder.png'
    Invoke-Handler 'OnTreeDrop' $tree (New-Drop 'PhotoSorterFolder' (Join-Path $photos 'Familie') (Get-Visual (Get-Node 'Handy'))); Wait-For { Test-Path (Join-Path $photos 'Handy\Familie\IMG_0001.jpg') }; Wait-Ui 300
    Assert-That 'Folder dragged into another folder, view follows' ((Test-Path (Join-Path $photos 'Handy\Familie\IMG_0001.jpg')) -and -not (Test-Path (Join-Path $photos 'Familie')) -and $grid.Items.Count -eq 1)
    Invoke-Handler 'OnTreeDrop' $tree (New-Drop 'PhotoSorterFolder' (Join-Path $photos 'Handy') (Get-Visual (Get-Node 'Familie'))); Wait-Ui 300
    Assert-That 'Folder cannot go into itself' (Test-Path (Join-Path $photos 'Handy\Familie'))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path (Join-Path $photos 'Familie\IMG_0001.jpg') }; Wait-Ui 300
    Assert-That 'Undo folder move' (Test-Path (Join-Path $photos 'Familie\IMG_0001.jpg'))
    $op = $ops::RenameFolder((Join-Path $photos 'Natur'), 'NATUR'); Assert-That 'Rename folder, case only' ((Get-ChildItem $photos).Name -ccontains 'NATUR')
    [void]$ops::Undo($op); Assert-That 'Undo folder rename' ((Get-ChildItem $photos).Name -ccontains 'Natur')
    Assert-That 'Keys are unchanged after moving a folder and undo' ((Get-Keys) -eq ($names -join ','))
    $w.FindName('Tree').Items[0].IsSelected = $true; Wait-For { $grid.Items.Count -eq 39 }; [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 40 }
    $del = Join-Path $photos '_ToDelete'
    [void]$w.AddTarget($photos, 'Weg'); [IO.File]::WriteAllText((Join-Path $photos 'Weg\x.txt'), 'x')
    (Get-Node 'Weg').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    $w.DeleteFolder((Join-Path $photos 'Weg')); Wait-For { Test-Path (Join-Path $del 'Weg\x.txt') }; Wait-For { $grid.Items.Count -eq 40 }
    Assert-That 'Deleted folder goes to _ToDelete, view to the parent' ((Test-Path (Join-Path $del 'Weg\x.txt')) -and -not (Test-Path (Join-Path $photos 'Weg')) -and $grid.Items.Count -eq 40)
    $w.DeleteFolder($del); Wait-Ui 200; Assert-That '_ToDelete itself cannot be deleted' (Test-Path (Join-Path $del 'Weg\x.txt'))
    [void]$w.HandleKey('Home', $none); [void]$w.HandleKey('Delete', $none); Wait-For { (Get-Count $del) -eq 2 }
    Assert-That 'Deleted file goes to _ToDelete' (Test-Path (Join-Path $del 'IMG_0001.jpg')); Save-Shot $w '14-delete.png'
    1..2 | ForEach-Object { [void]$w.HandleKey('Z', $ctrl) }; Wait-For { (Test-Path (Join-Path $photos 'Weg\x.txt')) -and $grid.Items.Count -eq 40 }; Wait-Ui 300
    Assert-That 'Undo brings file and folder back' ((Test-Path (Join-Path $photos 'Weg\x.txt')) -and (Test-Path (Join-Path $photos 'IMG_0001.jpg')) -and -not (Test-Path $del))
    [void]$ops::MoveFolder((Join-Path $photos 'Weg'), (Join-Path $root 'Ziel')); [void]$w.HandleKey('F5', $none); Wait-Ui 300
    $photosTargets = $w.GetType().GetField('settings', $flags).GetValue($w).TargetsOf($photos); [void]$photosTargets.Remove(($photosTargets | Where-Object { $_.Name -eq 'Weg' }))
    # the real dialogs: a timer types the name and presses the button
    $state = @{ Ok = $null }
    function Use-Dialog([string]$Text, [scriptblock]$Open) {
        $state.Ok = $null
        $timer = New-Object Windows.Threading.DispatcherTimer; $timer.Interval = [TimeSpan]::FromMilliseconds(30)
        $timer.add_Tick({
            $d = $app.Windows | Where-Object { $_ -is [PhotoSorter.Dialogs.NewFolderDialog] -and $_.IsLoaded } | Select-Object -First 1
            if (-not $d) { return }
            $timer.Stop(); $d.FindName('Input').Text = $Text; $ok = $d.FindName('Ok'); $state.Ok = $ok.IsEnabled
            if ($state.Ok) { $ok.RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) } else { $d.Close() }
        })
        $timer.Start(); & $Open; Wait-Ui 300
    }
    $renameFolder = $w.GetType().GetMethod('RenameFolder', $flags); $newFolder = $w.GetType().GetMethod('NewFolderIn', $flags)
    $dlgDir = Join-Path $root 'dlg'; New-Item -ItemType Directory $dlgDir | Out-Null; New-Picture (Join-Path $dlgDir 'p.jpg') 300 200 6
    $w.OpenRoot($dlgDir); Wait-For { $grid.Items.Count -eq 1 }
    Use-Dialog 'Eins' { [void]$newFolder.Invoke($w, [object[]]@("$dlgDir".PSObject.BaseObject, $true)) }
    Assert-That 'Dialog creates a folder' (Test-Path (Join-Path $dlgDir 'Eins'))
    Use-Dialog 'Zwei' { [void]$renameFolder.Invoke($w, [object[]]@("$dlgDir\Eins".PSObject.BaseObject)) }; Wait-For { Test-Path (Join-Path $dlgDir 'Zwei') }
    Assert-That 'Dialog renames a folder' ((Test-Path (Join-Path $dlgDir 'Zwei')) -and -not (Test-Path (Join-Path $dlgDir 'Eins')) -and (Get-Node 'Zwei').Key -eq '1')
    Use-Dialog 'zwei' { [void]$newFolder.Invoke($w, [object[]]@("$dlgDir".PSObject.BaseObject, $true)) }; Assert-That 'Existing name is refused' (-not $state.Ok)
    Remove-Item (Join-Path $dlgDir 'Zwei')
    Use-Dialog 'Zwei' { [void]$newFolder.Invoke($w, [object[]]@("$dlgDir".PSObject.BaseObject, $true)) }
    Assert-That 'Name of a folder deleted elsewhere is free again' ($state.Ok -and (Test-Path (Join-Path $dlgDir 'Zwei')))

    # deleting folders: empty ones vanish, others go to _ToDelete
    $w.OpenRoot($dlgDir); Wait-For { $grid.Items.Count -eq 1 }
    New-Item -ItemType Directory (Join-Path $dlgDir 'Zwei\leer\tief') -Force | Out-Null
    [void]$w.AddTarget($dlgDir, 'Voll'); New-Item -ItemType Directory (Join-Path $dlgDir 'Voll\sub') | Out-Null; [IO.File]::WriteAllText((Join-Path $dlgDir 'Voll\sub\x.txt'), 'x')
    Wait-For { (Get-Node 'dlg').CountText -eq ' (1)' -and (Get-Node 'Zwei').CountText -eq ' (0)' }
    Assert-That 'File counts in the tree' ((Get-Node 'dlg').CountText -eq ' (1)' -and (Get-Node 'Zwei').CountText -eq ' (0)')
    [void]$w.HandleKey('Delete', $none); Wait-For { (Get-Node '_ToDelete').CountText -eq ' (1)' }
    Assert-That 'Count follows a move' ((Get-Node 'dlg').CountText -eq ' (0)' -and (Get-Node '_ToDelete').CountText -eq ' (1)')
    [void]$w.HandleKey('Delete', $none); Wait-Ui 200
    Assert-That 'Nothing selected: honest message, main folder stays' ($w.FindName('ToastText').Text -eq 'Keine Datei ausgewählt.' -and (Test-Path $dlgDir))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { $grid.Items.Count -eq 1 }
    (Get-Node 'Zwei').IsSelected = $true; Wait-For { $grid.Items.Count -eq 0 -and $w.FindName('RejectText').Text -eq 'Ordner löschen' }; Save-Shot $w '15-empty.png'
    [void]$w.HandleKey('Delete', $none); Wait-For { $grid.Items.Count -eq 1 }
    Assert-That 'Delete key removes an open empty folder with empty subfolders' (-not (Test-Path (Join-Path $dlgDir 'Zwei')) -and -not (Test-Path (Join-Path $dlgDir '_ToDelete')))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { (Get-Node 'Zwei').Key -eq '2' }
    Assert-That 'Undo restores empty folders and number' ((Test-Path (Join-Path $dlgDir 'Zwei\leer\tief')) -and (Get-Node 'Zwei').Key -eq '2')
    $w.DeleteFolder("$dlgDir\Voll"); Wait-For { Test-Path (Join-Path $dlgDir '_ToDelete\Voll\sub\x.txt') }; Wait-Ui 200
    Assert-That 'Folder with a file only in a subfolder goes to _ToDelete' ((Test-Path (Join-Path $dlgDir '_ToDelete\Voll\sub\x.txt')) -and -not (Test-Path (Join-Path $dlgDir 'Voll')))
    [void]$w.HandleKey('Z', $ctrl); Wait-For { Test-Path (Join-Path $dlgDir 'Voll\sub\x.txt') }; Wait-Ui 200
    # the last picture was deleted by key: the next press must not take the folder
    [void]$w.HandleKey('D1', $none); Wait-For { Test-Path (Join-Path $dlgDir 'Voll\p.jpg') }
    (Get-Node 'Voll').IsSelected = $true; Wait-For { $grid.Items.Count -eq 1 }
    1..3 | ForEach-Object { [void]$w.HandleKey('Delete', $none); Wait-Ui 150 }
    Assert-That 'Pressing Delete too often keeps the folder' ((Test-Path (Join-Path $dlgDir 'Voll')) -and (Test-Path (Join-Path $dlgDir '_ToDelete\p.jpg')))

    # numbers stay alphabetical when a folder is added in between
    $abc = Join-Path $root 'abc'; New-Item -ItemType Directory $abc | Out-Null; New-Picture (Join-Path $abc 'p.jpg') 300 200 5
    $w.OpenRoot($abc); Wait-For { $grid.Items.Count -eq 1 }
    'c', 'a' | ForEach-Object { [void]$w.AddTarget($abc, $_) }; Assert-That 'a=1, c=2' ((Get-Node 'a').Key -eq '1' -and (Get-Node 'c').Key -eq '2')
    [void]$w.AddTarget($abc, 'b'); Assert-That 'b added: a=1, b=2, c=3' ((Get-Node 'a').Key -eq '1' -and (Get-Node 'b').Key -eq '2' -and (Get-Node 'c').Key -eq '3')
    [void]$w.HandleKey('D2', $none); Wait-For { Test-Path (Join-Path $abc 'b\p.jpg') }; Assert-That 'Key 2 now moves to b' (Test-Path (Join-Path $abc 'b\p.jpg'))
    $w.OpenRoot($photos); Wait-For { $grid.Items.Count -eq 40 }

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

    # --- tidy up buttons
    $handy = Join-Path $photos 'Handy'
    foreach ($f in 'clip.mp4', 'film.MOV', 'a.CR2', 'b.nef', 'liste.pdf', 'notiz.txt') { [IO.File]::WriteAllText((Join-Path $photos $f), $f) }
    [IO.File]::WriteAllText((Join-Path $handy 'clip.mp4'), 'handy')
    function Get-Tidy($Name) { ($w.FindName($Name).ToolTip -split ' ')[0] }
    function Invoke-Button($Name) { $w.FindName($Name).RaiseEvent((New-Object Windows.RoutedEventArgs ([Windows.Controls.Primitives.ButtonBase]::ClickEvent))) }
    [void]$w.HandleKey('F5', $none); Wait-For { $grid.Items.Count -eq 46 }; Wait-For { $grid.Items | Where-Object { $_.Name -eq 'liste.pdf' -and $_.Thumb } }
    Assert-That 'Tidy counts' ((Get-Tidy 'TidyVideos') -eq '2' -and (Get-Tidy 'TidyRaw') -eq '2' -and (Get-Tidy 'TidyOther') -eq '2')
    Save-Shot $w '7-tidy.png'
    'V', 'R', 'S' | ForEach-Object { [void]$w.HandleKey($_, $none) }; Wait-Ui 200; Assert-That 'V, R and S are no shortcuts' ($grid.Items.Count -eq 46)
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
    Assert-That 'Others moved, pictures stay' ((Get-Count (Join-Path $photos '_Sonstiges')) -eq 2 -and $grid.Items.Count -eq 40)
    [void]$w.HandleKey('Z', [Windows.Input.ModifierKeys]::Control); Wait-For { (Get-Tidy 'TidyOther') -eq '2' }
    Assert-That 'Undone Sonstiges folder leaves the list' ((Get-Keys) -eq ($names -join ',') -and (Get-Node '_RAW').Key -eq $null -and -not (Get-Node '_Sonstiges'))
    Assert-That 'Undo others' ((Test-Path (Join-Path $photos 'liste.pdf')) -and (Test-Path (Join-Path $photos 'notiz.txt')) -and (Get-Tidy 'TidyOther') -eq '2')
    [IO.File]::WriteAllText((Join-Path $photos 'clip.mp4'), 'handy'); [void]$w.HandleKey('F5', $none); Wait-For { (Get-Tidy 'TidyVideos') -eq '1' }
    Invoke-Button 'TidyVideos'; Wait-For { (Get-Tidy 'TidyVideos') -eq '0' }
    Assert-That 'Same name becomes _2' ([IO.File]::ReadAllText((Join-Path $photos '_Videos\clip_2.mp4')) -eq 'handy' -and [IO.File]::ReadAllText((Join-Path $photos '_Videos\clip.mp4')) -eq 'clip.mp4')

    $items = New-Object 'Collections.Generic.List[PhotoSorter.Core.PhotoItem]'; $grid.Items | Select-Object -First 5 | ForEach-Object { $items.Add($_) }
    $r = New-Object PhotoSorter.Dialogs.RenameDialog (,$items); Show-Hidden $r; Wait-Ui 200; Save-Shot $r '5-rename.png'; $r.Close()
    $z = New-Object PhotoSorter.Dialogs.NewFolderDialog $photos, ([string[]]@('Familie')), 3; Show-Hidden $z; $z.FindName('Input').Text = 'familie'
    Assert-That 'New folder: duplicate rejected' (-not $z.FindName('Ok').IsEnabled); $z.FindName('Input').Text = 'Wandern'
    Assert-That 'New folder: valid name accepted' ($z.FindName('Ok').IsEnabled); Wait-Ui 200; Save-Shot $z '6-newfolder.png'; $z.Close()
    $w.Close()
    $again = [PhotoSorter.Core.Settings]::Load()
    Assert-That 'Folders are remembered per picture folder' ($again.TargetsOf($photos).Count -eq 6 -and $again.TargetsOf($handy).Count -eq 0)
    Assert-That 'Settings saved' (Test-Path (Join-Path $root 'data\settings.json'))
    Assert-That 'Log written' (@(Get-ChildItem (Join-Path $root 'data\Logs')).Count -eq 1)
    }
}
finally { Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue }
Write-Output ''
if ($script:failed) { Write-Output "$($script:failed) FAILED"; exit 1 } else { Write-Output 'ALL PASSED'; exit 0 }
