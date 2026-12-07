# Compila o Doka.exe (C#, .NET Framework 4.8 que ja vem no Windows) e gera o Doka.zip para enviar.
# Rode depois de editar o codigo:  powershell -ExecutionPolicy Bypass -File codigo\build.ps1
$src = $PSScriptRoot                                 # pasta codigo
$out = Split-Path $src                               # raiz: onde ficam o Doka.exe e o Doka.zip
$obj = Join-Path $env:TEMP 'doka-otimizador-build'   # arquivos temporarios da compilacao (apagados no fim; nome proprio para nao apagar o build do Doka Links)
$fw  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc = "$fw\csc.exe"
New-Item -ItemType Directory -Force -Path $obj | Out-Null
# Icone: quadrado preto de cantos arredondados, borda cinza fina (para nao sumir na barra de tarefas escura) e D branco.
Add-Type -AssemblyName System.Drawing
function New-IconImage([int]$size) {
    $bmp = New-Object Drawing.Bitmap($size, $size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $pw = [single][math]::Max(1, $size / 24); $h = $pw / 2
    $d = [single]($size * 0.44); $far = [single]($size - $d - $h)
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $path.AddArc($h, $h, $d, $d, 180, 90); $path.AddArc($far, $h, $d, $d, 270, 90); $path.AddArc($far, $far, $d, $d, 0, 90); $path.AddArc($h, $far, $d, $d, 90, 90)
    $path.CloseFigure()
    $g.FillPath([Drawing.Brushes]::Black, $path)
    $pen = New-Object Drawing.Pen([Drawing.Color]::FromArgb(78, 78, 78), $pw)
    $g.DrawPath($pen, $path)
    $font = New-Object Drawing.Font('Bahnschrift', [single]($size * 0.62), [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object Drawing.StringFormat; $fmt.Alignment = 'Center'; $fmt.LineAlignment = 'Center'
    $tinta = New-Object Drawing.SolidBrush([Drawing.Color]::White)      # mesmo destaque da janela (branco)
    $g.DrawString('D', $font, $tinta,(New-Object Drawing.RectangleF(0, [single]($size * 0.05), $size, $size)), $fmt)
    $g.Dispose()

    # imagem no formato que o .ico espera: cabecalho DIB, pixels de baixo para cima e mascara vazia
    $data = $bmp.LockBits((New-Object Drawing.Rectangle(0, 0, $size, $size)), 'ReadOnly', 'Format32bppArgb')
    $px = New-Object byte[] ($size * $size * 4)
    [Runtime.InteropServices.Marshal]::Copy($data.Scan0, $px, 0, $px.Length)
    $bmp.UnlockBits($data); $bmp.Dispose()
    $ms = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $ms
    $bw.Write([int]40); $bw.Write([int]$size); $bw.Write([int]($size * 2)); $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([int]0); $bw.Write([int]$px.Length); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
    for ($y = $size - 1; $y -ge 0; $y--) { $bw.Write($px, $y * $size * 4, $size * 4) }
    $bw.Write((New-Object byte[] ([int][math]::Floor(($size + 31) / 32) * 4 * $size)))
    $bw.Flush()
    , $ms.ToArray()
}
$sizes = 16, 24, 32, 48, 64
$images = @(foreach ($s in $sizes) { , (New-IconImage $s) })
$ms = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $ms
$bw.Write([int16]0); $bw.Write([int16]1); $bw.Write([int16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $bw.Write([byte]$sizes[$i]); $bw.Write([byte]$sizes[$i]); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([int16]1); $bw.Write([int16]32); $bw.Write([int]$images[$i].Length); $bw.Write([int]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $bw.Write([byte[]]$img) }
$bw.Flush()
[IO.File]::WriteAllBytes("$obj\Doka.ico", $ms.ToArray())

# Se o Doka.exe estiver aberto, o arquivo fica travado: renomeia o antigo e apaga depois.
$exe = Join-Path $out 'Doka.exe'
if (Test-Path -LiteralPath $exe) { Move-Item -LiteralPath $exe "$obj\Doka-antigo-$(Get-Random).exe" -Force }

$refs = 'System.dll', 'System.Core.dll', 'System.Xaml.dll', 'System.Xml.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Management.dll',
        'System.ServiceProcess.dll', 'System.Web.Extensions.dll', 'WPF\PresentationFramework.dll', 'WPF\PresentationCore.dll', 'WPF\WindowsBase.dll' | ForEach-Object { "/reference:$fw\$_" }
$res = @(Get-ChildItem "$src\ui\*.xaml" | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }) + "/resource:$src\lang\en.txt,en.txt"
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /nowarn:1591 "/out:$exe" "/win32manifest:$src\app.manifest" "/win32icon:$obj\Doka.ico" @refs @res "$src\src\*.cs"
if ($LASTEXITCODE -ne 0) { 'Falha na compilacao'; return }

Compress-Archive -LiteralPath $exe -DestinationPath (Join-Path $out 'Doka.zip') -Force
Remove-Item -LiteralPath $obj -Recurse -Force -ErrorAction SilentlyContinue      # um exe antigo ainda aberto fica e sai na proxima vez
"OK: $exe e Doka.zip"