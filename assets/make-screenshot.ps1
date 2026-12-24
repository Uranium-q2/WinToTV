# Renders assets\screenshot.png from the real window layout with a sample picture, so no private screen content is published.
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$w = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText("$PSScriptRoot\..\app\MainWindow.xaml"))
$v = New-Object Windows.Media.DrawingVisual; $d = $v.RenderOpen()
$sky = New-Object Windows.Media.LinearGradientBrush ([Windows.Media.Color]::FromRgb(24, 52, 96)), ([Windows.Media.Color]::FromRgb(240, 158, 108)), 90
$d.DrawRectangle($sky, $null, (New-Object Windows.Rect 0, 0, 960, 540))
$d.DrawEllipse((New-Object Windows.Media.SolidColorBrush ([Windows.Media.Color]::FromRgb(255, 224, 170))), $null, (New-Object Windows.Point 640, 330), 52, 52)
foreach ($h in @('M0,400 L170,270 L330,390 L520,250 L720,400 L860,320 L960,380 L960,540 L0,540 Z', 53, 66, 104), @('M0,470 L220,380 L430,470 L650,390 L960,480 L960,540 L0,540 Z', 27, 37, 64)) {
    $d.DrawGeometry((New-Object Windows.Media.SolidColorBrush ([Windows.Media.Color]::FromRgb($h[1], $h[2], $h[3]))), $null, [Windows.Media.Geometry]::Parse($h[0])) }
$d.Close(); $p = New-Object Windows.Media.Imaging.RenderTargetBitmap 960, 540, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32); $p.Render($v)
$w.FindName('Preview').Source = $p; $w.FindName('Live').Visibility = 'Visible'; $w.FindName('LiveText').Text = 'On TV  12:48'
$w.FindName('Heading').Text = "You're on the big screen"
$w.FindName('Status').Text = 'The picture runs a few seconds behind your PC, so this suits films, photos and slides better than games.'
foreach ($c in @('Tvs', 'Living room TV'), @('Screens', "Screen 1 (main), 1920 $([char]0xD7) 1080"), @('Quality', 'Full HD, sharp')) { $x = $w.FindName($c[0]); [void]$x.Items.Add($c[1]); $x.SelectedIndex = 0; $x.IsEnabled = $false }
$g = $w.FindName('Go'); $g.IsEnabled = $true; $g.Content = 'Stop showing'; $g.Background = [Windows.Media.Brushes]::Black
$w.ShowInTaskbar = $false; $w.WindowStartupLocation = 'Manual'; $w.Left = -4000; $w.Show(); $w.UpdateLayout()
$w.Dispatcher.Invoke([Action] {}, 'ApplicationIdle')
$c = $w.Content; $r = New-Object Windows.Media.Imaging.RenderTargetBitmap ([int]($c.ActualWidth * 2)), ([int]($c.ActualHeight * 2)), 192, 192, ([Windows.Media.PixelFormats]::Pbgra32)
$brush = New-Object Windows.Media.VisualBrush $c; $brush.ViewboxUnits = "Absolute"; $brush.Viewbox = New-Object Windows.Rect 0, 0, $c.ActualWidth, $c.ActualHeight
$bg = New-Object Windows.Media.DrawingVisual; $d = $bg.RenderOpen(); $area = New-Object Windows.Rect 0, 0, $c.ActualWidth, $c.ActualHeight
$d.DrawRectangle($w.Background, $null, $area); $d.DrawRectangle($brush, $null, $area); $d.Close(); $r.Render($bg)
$e = New-Object Windows.Media.Imaging.PngBitmapEncoder; $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($r)); $s = [IO.File]::Create("$PSScriptRoot\screenshot.png"); $e.Save($s); $s.Close(); $w.Close()
