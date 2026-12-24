# Draws assets\icon.ico: a TV with the Windows cast arcs.
Add-Type -AssemblyName System.Drawing
$images = foreach ($n in 16, 24, 32, 48, 64, 256) {
    $b = New-Object Drawing.Bitmap $n, $n; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.ScaleTransform($n / 64, $n / 64)
    $p = New-Object Drawing.Drawing2D.GraphicsPath; $x, $y, $w, $h, $d = 3, 8, 58, 41, 12
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90); $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90); $p.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(29, 95, 209))), $p)
    $pen = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(29, 95, 209)), 5; $pen.StartCap = $pen.EndCap = 'Round'
    $g.DrawLine($pen, 20, 57, 44, 57)
    $white = New-Object Drawing.Pen ([Drawing.Color]::White), 4.5; $white.StartCap = $white.EndCap = 'Round'
    foreach ($r in 11, 21) { $g.DrawArc($white, 15 - $r, 41 - $r, 2 * $r, 2 * $r, 270, 90) }
    $g.FillEllipse([Drawing.Brushes]::White, 12, 36, 7, 7)
    $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); [pscustomobject]@{ Size = $n; Data = $m.ToArray() }
}
$o = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\icon.ico"))
$o.Write([uint16]0); $o.Write([uint16]1); $o.Write([uint16]$images.Count); $at = 6 + 16 * $images.Count
foreach ($i in $images) { $o.Write([byte]($i.Size % 256)); $o.Write([byte]($i.Size % 256)); $o.Write([uint16]0); $o.Write([uint16]1); $o.Write([uint16]32); $o.Write([uint32]$i.Data.Length); $o.Write([uint32]$at); $at += $i.Data.Length }
foreach ($i in $images) { $o.Write($i.Data) }
$o.Close()
