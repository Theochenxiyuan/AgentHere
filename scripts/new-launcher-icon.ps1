[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Path,
    [int]$Size = 32,
    [ValidateSet('Ico', 'Png')]
    [string]$Format = 'Ico'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not ('AgentHereIconNativeMethods' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class AgentHereIconNativeMethods
{
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(IntPtr handle);
}
'@
}

$fullPath = [IO.Path]::GetFullPath($Path)
$directory = Split-Path -Parent $fullPath
if (![string]::IsNullOrWhiteSpace($directory)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}

$bitmap = [Drawing.Bitmap]::new(
    $Size,
    $Size,
    [Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [Drawing.Graphics]::FromImage($bitmap)
try {
    $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.Clear([Drawing.Color]::Transparent)

    $inset = [Math]::Max(1.0, $Size * 0.04)
    $rect = [Drawing.RectangleF]::new($inset, $inset, $Size - ($inset * 2), $Size - ($inset * 2))
    $radius = $Size * 0.24

    $bgPath = [Drawing.Drawing2D.GraphicsPath]::new()
    try {
        $diameter = $radius * 2
        $bgPath.AddArc($rect.X, $rect.Y, $diameter, $diameter, 180, 90)
        $bgPath.AddArc($rect.Right - $diameter, $rect.Y, $diameter, $diameter, 270, 90)
        $bgPath.AddArc($rect.Right - $diameter, $rect.Bottom - $diameter, $diameter, $diameter, 0, 90)
        $bgPath.AddArc($rect.X, $rect.Bottom - $diameter, $diameter, $diameter, 90, 90)
        $bgPath.CloseFigure()

        $bgBrush = [Drawing.Drawing2D.LinearGradientBrush]::new(
            $rect,
            [Drawing.Color]::FromArgb(255, 36, 34, 33),
            [Drawing.Color]::FromArgb(255, 19, 18, 18),
            [Drawing.Drawing2D.LinearGradientMode]::ForwardDiagonal)
        $borderPen = [Drawing.Pen]::new([Drawing.Color]::FromArgb(200, 92, 87, 84), [Math]::Max(1.0, $Size * 0.045))
        try {
            $graphics.FillPath($bgBrush, $bgPath)
            $graphics.DrawPath($borderPen, $bgPath)
        }
        finally {
            $borderPen.Dispose()
            $bgBrush.Dispose()
        }
    }
    finally {
        $bgPath.Dispose()
    }

    # Draw a crisp 4-point AI spark at center
    $cx = $Size * 0.5
    $cy = $Size * 0.5
    $outer = $Size * 0.30
    $inner = $Size * 0.085
    $sparkPoints = [Drawing.PointF[]]@(
        [Drawing.PointF]::new($cx, $cy - $outer),
        [Drawing.PointF]::new($cx + $inner, $cy - $inner),
        [Drawing.PointF]::new($cx + $outer, $cy),
        [Drawing.PointF]::new($cx + $inner, $cy + $inner),
        [Drawing.PointF]::new($cx, $cy + $outer),
        [Drawing.PointF]::new($cx - $inner, $cy + $inner),
        [Drawing.PointF]::new($cx - $outer, $cy),
        [Drawing.PointF]::new($cx - $inner, $cy - $inner)
    )

    $sparkBrush = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255, 243, 241, 240))
    try {
        $graphics.FillPolygon($sparkBrush, $sparkPoints)
    }
    finally {
        $sparkBrush.Dispose()
    }

    if ($Format -eq 'Png') {
        $bitmap.Save($fullPath, [Drawing.Imaging.ImageFormat]::Png)
    }
    else {
        $handle = $bitmap.GetHicon()
        try {
            $sourceIcon = [Drawing.Icon]::FromHandle($handle)
            $icon = [Drawing.Icon]$sourceIcon.Clone()
            $fileStream = [IO.File]::Create($fullPath)
            try {
                $icon.Save($fileStream)
            }
            finally {
                $fileStream.Dispose()
                $icon.Dispose()
                $sourceIcon.Dispose()
            }
        }
        finally {
            [AgentHereIconNativeMethods]::DestroyIcon($handle) | Out-Null
        }
    }
}
finally {
    $graphics.Dispose()
    $bitmap.Dispose()
}
