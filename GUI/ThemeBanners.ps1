# Keep the manifest names used by Theme.cs stable. Only the copies in obj are encoded.
$themeBanners=[ordered]@{
    Crew='Femboysector.jpg'
    Pond='Toadsector.png'
    Festival='Latinasector.jpg'
    Miami='LatinasectorMiami.jpg'
    Florence='Italiasector.jpg'
    Nebula='Egfsector.jpg'
}
# Ship palettes and portraits share a base filename in both the preview and release.
$shipThemes=@('Paragon','Apogee','Onslaught','Conquest','Radiant','Legion','Kite')
foreach($ship in $shipThemes){
    $themeBanners["$($ship)Girl"]="$ship.jpg"
}

function Write-ThemeBanners([string]$Directory){
    Add-Type -AssemblyName PresentationCore
    $null=[IO.Directory]::CreateDirectory($Directory)
    foreach($file in $themeBanners.Values){
        $source=Join-Path $PSScriptRoot ([IO.Path]::ChangeExtension($file,'.png'))
        $png=$file.EndsWith('.png')
        # Match the maximum heights in Theme.cs at 300% Windows scaling.
        $maxHeight=if($png){158}else{188}
        $stream=[IO.File]::OpenRead($source)
        try{
            $image=[Windows.Media.Imaging.BitmapImage]::new()
            $image.BeginInit()
            $image.CacheOption=[Windows.Media.Imaging.BitmapCacheOption]::OnLoad
            $image.DecodePixelHeight=3*$maxHeight
            $image.StreamSource=$stream
            $image.EndInit()
        }finally{$stream.Dispose()}

        if($png){
            # Preserve the sharp color boundaries in the Toadsector pixel art.
            $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
        }else{
            $encoder=[Windows.Media.Imaging.JpegBitmapEncoder]::new()
            $encoder.QualityLevel=92
        }
        $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
        $output=[IO.File]::Create((Join-Path $Directory $file))
        try{$encoder.Save($output)}finally{$output.Dispose()}
    }
}
