#requires -Version 5.1
# Offline WPF checks using synthetic icons, independent of installed applications.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$asm=[Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $PSScriptRoot) 'dist\IslandDock.exe'))
$frame=$asm.GetType('AppIcons',$true).GetMethod('Frame',[Reflection.BindingFlags]'Static,NonPublic')
function New-IconSample([int]$width,[int]$height,[byte]$tone){
    $pixels=[byte[]]::new(64*64*4)
    for($y=0;$y -lt $height;$y++){
        for($x=0;$x -lt $width;$x++){
            $i=4*($y*64+$x)
            $pixels[$i]=$pixels[$i+1]=$pixels[$i+2]=$tone
            $pixels[$i+3]=255
        }
    }
    $bitmap=[Windows.Media.Imaging.BitmapSource]::Create(64,64,96,96,[Windows.Media.PixelFormats]::Bgra32,$null,$pixels,256)
    $frame.Invoke($null,@($bitmap))
}
function Read-IconPixels($image){
    if($image.Width -ne 64 -or $image.Height -ne 64 -or !$image.Drawing.IsFrozen){throw 'Unexpected frame'}
    $visual=[Windows.Media.DrawingVisual]::new()
    $dc=$visual.RenderOpen()
    $dc.DrawImage($image,[Windows.Rect]::new(0,0,64,64))
    $dc.Close()
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new(64,64,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $output=[byte[]]::new(64*64*4)
    $bitmap.CopyPixels($output,256,0)
    if($output[3] -ne 0 -or $output[255] -ne 0 -or $output[4*(32*64+32)+3] -ne 255){throw 'Corner or center alpha'}
    return ,$output
}
if($null -ne (New-IconSample 0 0 0)){throw 'Transparent icon should fall back'}
$dark=Read-IconPixels (New-IconSample 30 15 0)
$white=Read-IconPixels (New-IconSample 30 15 255)
$tile=Read-IconPixels (New-IconSample 64 64 110)
$center=4*(32*64+32)
$outside=4*(10*64+32)
if($dark[$center] -gt 10 -or $dark[$outside] -lt 210 -or $dark[4*(32*64+8)] -gt 10){throw 'Padding or aspect ratio'}
if($white[$center] -lt 240 -or $white[$outside] -gt 100){throw 'Light logo contrast'}
if([Math]::Abs([int]$tile[4*(32*64+3)]-110) -gt 3){throw 'Unexpected double frame'}
'PASS icon bounds, rounded corners, contrast, aspect ratio and full-bleed backgrounds'
