# Regenerate the multi-resolution .ico with Windows PowerShell after changing Notebook.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$assets = Join-Path $PSScriptRoot '..\src\Taskly\Assets'
[xml]$icons = Get-Content -Raw (Join-Path $assets 'Icons.xaml')
$shape = [Windows.Media.Geometry]::Parse($icons.ResourceDictionary.Geometry[0].InnerText)
$green = [Windows.Media.BrushConverter]::new().ConvertFromString('#00B75A')
$sizes = 16,20,24,32,40,48,64,128,256
$images = foreach ($size in $sizes) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $context = $visual.RenderOpen()
    $context.PushTransform([Windows.Media.ScaleTransform]::new($size / 48, $size / 48))
    $pen = [Windows.Media.Pen]::new($green, [Math]::Max(3.5, 64.0 / $size))
    $pen.StartLineCap = $pen.EndLineCap = 'Round'
    $context.DrawGeometry($null, $pen, $shape)
    $context.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $buffer = [IO.MemoryStream]::new()
    $png.Save($buffer)
    [pscustomobject]@{ Size = $size % 256; Data = $buffer.ToArray() }
    $buffer.Dispose()
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $assets 'Taskly.ico')))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($image in $images) {
        $writer.Write([byte]$image.Size)
        $writer.Write([byte]$image.Size)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$image.Data.Length)
        $writer.Write([int]$offset)
        $offset += $image.Data.Length
    }
    foreach ($image in $images) { $writer.Write([byte[]]$image.Data) }
} finally { $writer.Dispose() }
