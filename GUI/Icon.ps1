# Give the Windows shortcut and the sidebar the same pixel-art crest.
param([string]$Destination="$PSScriptRoot\obj\Mikohime.ico")
Add-Type -AssemblyName System.Drawing
$fox=[Drawing.Bitmap]::new("$PSScriptRoot\Fox.png")
$canvas=[Drawing.Bitmap]::new(256,256)
$graphics=[Drawing.Graphics]::FromImage($canvas)
$writer=[IO.BinaryWriter]::new([IO.File]::Create($Destination))
$stream=[IO.MemoryStream]::new()
try{
    $graphics.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $graphics.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::Half
    $graphics.DrawImage($fox,0,0,256,256)
    $canvas.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    $writer.Write([byte[]](0,0,1,0,1,0,0,0,0,0,1,0,32,0))
    $writer.Write([int]$stream.Length)
    $writer.Write([int]22)
    $writer.Write($stream.ToArray())
}finally{
    foreach($o in @($writer,$stream,$graphics,$fox,$canvas)){$o.Dispose()}
}
