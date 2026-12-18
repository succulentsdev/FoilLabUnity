$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$menu = Join-Path $PSScriptRoot '../../Assets/StreamingAssets/menu'

foreach ($chart in Get-ChildItem -LiteralPath $menu -Filter 'chart-v-*.png' -File) {
    $target = Join-Path $menu ('thumb-' + $chart.Name)
    $source = [System.Drawing.Image]::FromFile($chart.FullName)
    try {
        $scale = [Math]::Min(1.0, 512.0 / [Math]::Max($source.Width, $source.Height))
        $width = [Math]::Max(1, [int][Math]::Round($source.Width * $scale))
        $height = [Math]::Max(1, [int][Math]::Round($source.Height * $scale))
        $thumbnail = [System.Drawing.Bitmap]::new($width, $height)
        try {
            $graphics = [System.Drawing.Graphics]::FromImage($thumbnail)
            try {
                $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
                $graphics.DrawImage($source, 0, 0, $width, $height)
            } finally {
                $graphics.Dispose()
            }
            $thumbnail.Save($target, [System.Drawing.Imaging.ImageFormat]::Png)
        } finally {
            $thumbnail.Dispose()
        }
    } finally {
        $source.Dispose()
    }

    $meta = $target + '.meta'
    if (-not (Test-Path -LiteralPath $meta)) {
        $guid = [Guid]::NewGuid().ToString('N')
        @"
fileFormatVersion: 2
guid: $guid
DefaultImporter:
  externalObjects: {}
  userData:
  assetBundleName:
  assetBundleVariant:
"@ | Set-Content -LiteralPath $meta -Encoding Ascii
    }
}
