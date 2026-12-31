$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$obj=Join-Path $PSScriptRoot 'obj'
$trial=Join-Path $obj ('package-check-'+[Guid]::NewGuid().ToString('N'))
$dist='src\build\dist\windows'
$gui=Join-Path $trial 'GUI'
$source=Join-Path $trial $dist
$null=New-Item -ItemType Directory -Path $gui,$source -Force
Push-Location $gui
try{
    Get-ChildItem -LiteralPath $PSScriptRoot -File | Copy-Item -Destination $gui
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'mikohime') -Destination $gui -Recurse
    Get-ChildItem -LiteralPath (Join-Path (Split-Path $PSScriptRoot) $dist) | Copy-Item -Destination $source -Recurse
    . "$gui\Compose-Windows.ps1"
    $fixture=Join-Path $trial 'template.cmd'
    function Test-Expansion([string[]]$Lines, [string]$ExpectedError){
        [IO.File]::WriteAllLines($fixture, $Lines)
        try{
            $null=Expand-GuiSource $fixture @{Insert='echo example'}
        }catch{
            if($_.Exception.Message.Contains($ExpectedError)){ return }
            throw
        }
        throw "Accepted malformed input, expected $ExpectedError"
    }
    Test-Expansion @('rem @gui Insert','rem @gui Insert') 'duplicate'
    Test-Expansion @('# @gui Unknown') 'unknown'
    Test-Expansion @('# @endgui') 'Unmatched'
    Test-Expansion @('# @gui-replace Insert','original') 'Missing @endgui'
    Test-Expansion @('# @gui-replace Insert','# @gui Insert') 'Nested'
    [IO.File]::WriteAllLines($fixture,[string[]]@('first','rem @gui-replace Insert','standalone','rem @endgui','last'))
    $blocks=@{Insert='gui'}
    if((Expand-GuiSource $fixture $blocks).Trim() -cne (@('first','gui','last') -join [Environment]::NewLine) -or $blocks.Count){
        throw 'Expected just the GUI section between the original lines'
    }
    'PASS named GUI blocks reject malformed input and preserve unrelated lines'
    $originalArt=Get-ChildItem -LiteralPath $gui -File -Filter '*.png' | Get-FileHash
    $marker=Join-Path $source 'mikohime\retired.txt'
    Set-Content -LiteralPath $marker -Value 'Test file removed between builds'
    foreach($first in $true,$false){
        if(!$first){Remove-Item -LiteralPath $marker}
        & "$gui\Build.ps1" -TestBuild -Distribution $source | Out-Null
        $zip=[IO.Compression.ZipFile]::OpenRead("$gui\obj\payload.zip")
        try{
            if([bool]$zip.GetEntry('mikohime/retired.txt') -ne $first){throw 'Package did not match the distribution'}
            if(!$zip.GetEntry('mikohime/configurator/windows/Proof.ps1')){throw 'Missing GUI verification script'}
            foreach($image in Get-ChildItem -LiteralPath "$gui\mikohime\bg" -File -Filter '*.jpg'){
                $entry=$zip.GetEntry("mikohime/bg/$($image.Name)")
                if(!$entry -or $entry.Length -ne $image.Length){throw "Missing or incomplete background $($image.Name)"}
            }
        }finally{$zip.Dispose()}
    }
    'PASS removing a distribution file removes it from the next package'

    # Building a preview after a regular compile must leave the previous outputs intact.
    $outputs=@("$gui\obj\payload.zip","$gui\obj\MikoProbes.jar","$gui\bin\GuiTests.exe")
    $outputs+=Get-ChildItem -LiteralPath "$gui\obj\banners" -File | Select-Object -ExpandProperty FullName
    $original=Get-FileHash -LiteralPath $outputs
    $preview='1.2.3-test.4'
    & "$gui\Build.ps1" -PreviewVersion $preview -Distribution $source | Out-Null
    $image=[Diagnostics.FileVersionInfo]::GetVersionInfo("$gui\bin\$preview\Mikohime.exe")
    if($image.ProductVersion -cne $preview -or (Test-Path -LiteralPath "$gui\bin\Mikohime.exe")){
        throw 'Preview must be clearly identified and outside the release path.'
    }
    foreach($file in $original){
        if($file.Hash -ne (Get-FileHash -LiteralPath $file.Path).Hash){throw "Preview replaced $($file.Path)"}
    }
    'PASS preview version and output isolation'

    foreach($file in $originalArt){
        if($file.Hash -ne (Get-FileHash -LiteralPath $file.Path).Hash){throw "Build modified $($file.Path)"}
    }

    # Check the bytes loaded by WPF, including the PNG exception for pixel art.
    . "$gui\ThemeBanners.ps1"
    $app=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$gui\bin\$preview\Mikohime.exe"))
    foreach($entry in $themeBanners.GetEnumerator()){
        $stream=$app.GetManifestResourceStream($entry.Key)
        if(!$stream){throw "Missing banner $($entry.Key)"}
        try{
            $decoder=[Windows.Media.Imaging.BitmapDecoder]::Create($stream,
                [Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,
                [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
            if($entry.Key -eq 'Pond'){
                $valid=$decoder -is [Windows.Media.Imaging.PngBitmapDecoder] -and $decoder.Frames[0].PixelHeight -eq 474
            }else{
                $valid=$decoder -is [Windows.Media.Imaging.JpegBitmapDecoder] -and $decoder.Frames[0].PixelHeight -eq 564
            }
            if(!$valid){throw "Unexpected format or resolution for $($entry.Key)"}
        }finally{$stream.Dispose()}
    }
    'PASS embedded theme formats, 3x resolution and unchanged PNG sources'
}finally{
    Pop-Location
    if((Resolve-Path -LiteralPath $trial).Path -cne $trial -or [IO.Path]::GetDirectoryName($trial) -cne $obj -or
        (Get-Item -LiteralPath $trial).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected package test directory'}
    Remove-Item -LiteralPath $trial -Recurse -Force
}
