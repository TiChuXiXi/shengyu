$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$icons = foreach ($s in 16,20,24,32,40,48,64,128,256) {
    $bitmap = [Drawing.Bitmap]::new(256,256)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $p = [Drawing.Drawing2D.GraphicsPath]::new()
    $p.AddArc(4,4,122,122,180,90)
    $p.AddArc(130,4,122,122,270,90)
    $p.AddArc(130,130,122,122,0,90)
    $p.AddArc(4,130,122,122,90,90)
    $p.CloseFigure()
    $brush = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(54,0),[Drawing.Point]::new(170,256),[Drawing.ColorTranslator]::FromHtml('#14667F'),[Drawing.ColorTranslator]::FromHtml('#08243C'))
    $g.FillPath($brush,$p)
    $mint=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#78F6D6'))
    $g.FillEllipse($mint,157,44,41,41)
    $heights = 38,86,138,72,38
    for($i=0;$i -lt 5;$i++){
        $pen=[Drawing.Pen]::new([Drawing.Color]::White,23)
        if($i -gt 2){$pen.Color=$mint.Color}
        $pen.StartCap='Round'
        $pen.EndCap='Round'
        $x = 52 + 38*$i
        $g.DrawLine($pen,$x,(139-$heights[$i]/2),( $x ),(139+$heights[$i]/2))
        $pen.Dispose()
    }
    $g.Dispose()
    $mini = [Drawing.Bitmap]::new($s,$s)
    $g = [Drawing.Graphics]::FromImage($mini)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.DrawImage($bitmap,0,0,$s,$s)
    $stream = [IO.MemoryStream]::new()
    $mini.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    [pscustomobject]@{Size=$s; Data=$stream.ToArray()}
    $g.Dispose(); $bitmap.Dispose(); $mini.Dispose(); $stream.Dispose(); $brush.Dispose(); $mint.Dispose(); $p.Dispose()
}
$writer=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'src\Shengyu.ico')))
$writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$icons.Count)
$offset=6+16*$icons.Count
foreach ($item in $icons) {
    $writer.Write([byte]($item.Size % 256)); $writer.Write([byte]($item.Size % 256))
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$item.Data.Length); $writer.Write([uint32]$offset)
    $offset += $item.Data.Length
}
foreach ($item in $icons) {$writer.Write([byte[]]$item.Data)}
$writer.Dispose()
