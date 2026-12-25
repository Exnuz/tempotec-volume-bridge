param([Parameter(Mandatory=$true)][string]$Path)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$sizes=16,20,24,32,48,64,128,256
$parts=@()
foreach ($size in $sizes) {
    $bmp=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform(($size/64.0),($size/64.0))
    $brush=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,0),[Drawing.Point]::new(60,64),[Drawing.Color]::FromArgb(18,179,161),[Drawing.Color]::FromArgb(0,78,100))
    $pathShape=[Drawing.Drawing2D.GraphicsPath]::new()
    $pathShape.AddArc(1,1,29,29,180,90)
    $pathShape.AddArc(34,1,29,29,270,90)
    $pathShape.AddArc(34,34,29,29,0,90)
    $pathShape.AddArc(1,34,29,29,90,90)
    $pathShape.CloseFigure()
    $g.FillPath($brush,$pathShape)
    $pen=[Drawing.Pen]::new([Drawing.Color]::White,6)
    $pen.StartCap='Round'
    $pen.EndCap='Round'
    $heights=5,12,20,10,5
    for ($i=0;$i -lt 5;$i++) {
        $x=12+10*$i
        $g.DrawLine($pen,$x,(32-$heights[$i]),$x,(32+$heights[$i]))
    }
    $ms=[IO.MemoryStream]::new()
    $bmp.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
    $parts+=,($ms.ToArray())
    foreach ($obj in $pen,$pathShape,$brush,$g,$bmp,$ms) { $obj.Dispose() }
}
$writer=[IO.BinaryWriter]::new([IO.File]::Create($Path))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$parts.Count)
    $offset=6+16*$parts.Count
    for ($i=0;$i -lt $parts.Count;$i++) {
        $writer.Write([byte]($sizes[$i]%256))
        $writer.Write([byte]($sizes[$i]%256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$parts[$i].Length)
        $writer.Write([int]$offset)
        $offset+=$parts[$i].Length
    }
    foreach ($part in $parts) { $writer.Write([byte[]]$part) }
} finally { $writer.Dispose() }
