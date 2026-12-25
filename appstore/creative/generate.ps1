param(
  [Parameter(Mandatory=$true)][string]$Icon,
  [Parameter(Mandatory=$true)][string]$FamilyScreen,
  [string]$OutputRoot = (Join-Path $PSScriptRoot '..\assets')
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
function C([string]$hex){ [Drawing.ColorTranslator]::FromHtml($hex) }
function Rect([float]$x,[float]$y,[float]$w,[float]$h){ [Drawing.RectangleF]::new($x,$y,$w,$h) }
function RR([float]$x,[float]$y,[float]$w,[float]$h,[float]$r){
  $p=[Drawing.Drawing2D.GraphicsPath]::new();$d=2*$r
  $p.AddArc($x,$y,$d,$d,180,90);$p.AddArc($x+$w-$d,$y,$d,$d,270,90)
  $p.AddArc($x+$w-$d,$y+$h-$d,$d,$d,0,90);$p.AddArc($x,$y+$h-$d,$d,$d,90,90);$p.CloseFigure();$p
}
function Solid($g,$shape,[Drawing.Color]$color){
  $b=[Drawing.SolidBrush]::new($color);$g.FillPath($b,$shape);$b.Dispose()
}
function Glow($g,[float]$x,[float]$y,[float]$w,[float]$h,[Drawing.Color]$color){
 $p=[Drawing.Drawing2D.GraphicsPath]::new();$p.AddEllipse((Rect $x $y $w $h))
 $b=[Drawing.Drawing2D.PathGradientBrush]::new($p);$b.CenterColor=$color
 $b.SurroundColors=@([Drawing.Color]::FromArgb(0,$color.R,$color.G,$color.B))
 $g.FillPath($b,$p);$b.Dispose();$p.Dispose()
}
function Canvas([int]$w,[int]$h) {
  $bmp=[Drawing.Bitmap]::new($w,$h,[Drawing.Imaging.PixelFormat]::Format24bppRgb)
  $g=[Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $g.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $g.TextRenderingHint=[Drawing.Text.TextRenderingHint]::AntiAliasGridFit
  $base=[Drawing.Drawing2D.LinearGradientBrush]::new((Rect 0 0 $w $h),(C '#0A1740'),(C '#25104C'),28.0)
  $g.FillRectangle($base,0,0,$w,$h);$base.Dispose()
  Glow $g (-$w*.36) (-$h*.7) ($w*1.12) ($h*1.85) ([Drawing.Color]::FromArgb(180,16,108,178))
  Glow $g ($w*.40) ($h*.12) ($w*.94) ($h*1.55) ([Drawing.Color]::FromArgb(210,113,29,190))
  Glow $g ($w*.22) (-$h*.32) ($w*.68) ($h*1.40) ([Drawing.Color]::FromArgb(120,13,9,64))
  return @($bmp,$g)
}
function Label($g,[string]$s,[float]$x,[float]$y,[float]$size,[string]$hex,[bool]$bold=$false,[bool]$center=$false){
  $style=if($bold){[Drawing.FontStyle]::Bold}else{[Drawing.FontStyle]::Regular}
  $f=[Drawing.Font]::new('Segoe UI',$size,$style,[Drawing.GraphicsUnit]::Pixel)
  $b=[Drawing.SolidBrush]::new((C $hex))
  $m=$g.MeasureString($s,$f,10000,[Drawing.StringFormat]::GenericTypographic)
  if($center){$x-=$m.Width/2}
  $g.DrawString($s,$f,$b,[Drawing.PointF]::new($x,$y),[Drawing.StringFormat]::GenericTypographic)
  $f.Dispose();$b.Dispose()
}
function RoundedImage($g,$src,[float]$x,[float]$y,[float]$width,[float]$height,[float]$radius,[int]$sourceHeight){
  $p=RR $x $y $width $height $radius
  $save=$g.Save();$g.SetClip($p);$g.DrawImage($src,[Drawing.Rectangle]::new([int]$x,[int]$y,[int]$width,[int]$height),0,0,$src.Width,$sourceHeight,[Drawing.GraphicsUnit]::Pixel);$g.Restore($save)
  $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(100,255,255,255),2);$g.DrawPath($pen,$p);$pen.Dispose();$p.Dispose()
}
function SavePNG($bmp,$g,$path){
 $g.Dispose();$bmp.Save($path,[Drawing.Imaging.ImageFormat]::Png);$bmp.Dispose()
}
$iconImg=[Drawing.Image]::FromFile((Resolve-Path $Icon))
$homeImage=[Drawing.Image]::FromFile((Resolve-Path $FamilyScreen))
try{
  New-Item -ItemType Directory -Force -Path (Join-Path $OutputRoot 'promo'),(Join-Path $OutputRoot 'search') | Out-Null
  # Universal header: 5244 x 2950; Apple's essential safe area x=1921..3323, y=660..1622.
  $bmp,$g=Canvas 5244 2950
  # Large quiet, crop-tolerant contour lines, far from the essential content.
  $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(28,143,208,255),5)
  $g.DrawEllipse($pen,-1220,-1420,3100,3100)
  $g.DrawEllipse($pen,-960,-1160,2580,2580);$pen.Dispose()
  $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(30,230,151,255),5)
  $g.DrawEllipse($pen,3500,1130,2800,2800);$g.DrawEllipse($pen,3690,1320,2420,2420);$pen.Dispose()
  RoundedImage $g $iconImg 2392 715 460 460 108 $iconImg.Height
  Label $g 'Good Family' 2622 1235 144 '#FFFFFF' $true $true
  Label $g 'Family gaming, made simple.' 2622 1432 75 '#DDE5FF' $false $true
  SavePNG $bmp $g (Join-Path $OutputRoot 'promo\GoodFamily-Universal-5244x2950.png')
  # Dedicated search art: 1920 x 1280. Essential safe area x=418..1502, y=383..898.
  $bmp,$g=Canvas 1920 1280
  $p=RR 1000 389 464 508 36
  $shadow=RR 1008 402 464 508 36; Solid $g $shadow ([Drawing.Color]::FromArgb(80,1,3,18));$shadow.Dispose()
  # Real screenshot cropped to its profile list; no recreated UI.
  $crop=[int][Math]::Round($homeImage.Width*508/464)
  RoundedImage $g $homeImage 1000 389 464 508 36 $crop
  $p.Dispose()
  RoundedImage $g $iconImg 433 405 96 96 23 $iconImg.Height
  Label $g 'Good Family' 548 426 55 '#E2E9FF' $true
  Label $g 'Family profiles.' 430 549 67 '#FFFFFF' $true
  Label $g 'Playtime limits.' 430 632 67 '#FFFFFF' $true
  Label $g 'One place to manage both.' 432 746 40 '#DDE5FF'
  SavePNG $bmp $g (Join-Path $OutputRoot 'search\GoodFamily-Search-Family-1920x1280.png')
}finally{$iconImg.Dispose();$homeImage.Dispose()}
