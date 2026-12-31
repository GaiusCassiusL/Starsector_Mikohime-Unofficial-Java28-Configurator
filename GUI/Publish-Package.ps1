# Called after the Windows checks. Only verified archives go into build/release.
param(
    [Parameter(Mandatory)][string]$Work,
    [Parameter(Mandatory)][string]$Distribution,
    [Parameter(Mandatory)][string]$Destination
)
$ErrorActionPreference='Stop'
function Get-StreamDigest([IO.Stream]$Stream){
    try{[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Stream))}
    finally{$Stream.Dispose()}
}
function Get-ZipContents([IO.Stream]$Stream){
    $zip=[IO.Compression.ZipArchive]::new($Stream,[IO.Compression.ZipArchiveMode]::Read)
    try{
        $contents=@{}
        foreach($entry in $zip.Entries){
            $path=$entry.FullName.Replace('\','/')
            if($contents.ContainsKey($path)){throw "Duplicate archive entry $path"}
            $contents[$path]=Get-StreamDigest $entry.Open()
        }
        $contents
    }finally{$zip.Dispose()}
}
function Assert-Contents($Actual,$Expected){
    foreach($path in $Expected.Keys){
        if($Actual[$path] -ne $Expected[$path]){throw "Missing or mismatched archive entry $path"}
    }
    if($Actual.Count -ne $Expected.Count){throw 'Unexpected archive entries.'}
}
function Write-Checksum([IO.FileInfo]$File){
    $hash=(Get-FileHash -LiteralPath $File.FullName).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$($File.FullName).sha256" -Value "$hash  $($File.Name)" -Encoding ascii
}
$exe="$PSScriptRoot\bin\Mikohime.exe"
$app=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$version=$app.GetName().Version.ToString(3)
$label="GUI v$version - Gaius Cassius"
$guide="$PSScriptRoot\Start here.txt"
$metadata=[Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
$header=Get-Content -LiteralPath $guide -TotalCount 4
if($metadata.IsPreRelease -or $metadata.IsDebug -or $metadata.ProductVersion -cne $version){
    throw 'Expected a final executable with matching product and assembly versions.'
}
# The guide also discusses release candidates of third-party agents.
if($app.GetName().Name -ne 'Mikohime' -or $header[1] -cne $label -or
   ($header -match 'ISOLATED PREVIEW|TEST BUILD|RELEASE CANDIDATE') -or
   (Select-String -LiteralPath $guide -Pattern 'Mikohime-.*-Test\\' -Quiet)){
    throw 'The player guide and release executable must identify the same GUI build.'
}
# Verify the release image against its own build outputs. The isolated harness
# has a separate copy of the Java tools and can produce different ZIP timestamps.
. "$PSScriptRoot\ThemeBanners.ps1"
$resources=@{Shell='Shell.xaml';Classic='Classic.xaml';Orbital='Orbital.xaml';Orbit='Orbit.png';Fox='Fox.png'
    Femboysector='Femboysector.xaml';Toadsector='Toadsector.xaml';Latinasector='Latinasector.xaml'
    LatinasectorMiami='LatinasectorMiami.xaml';Italiasector='Italiasector.xaml';'e-girlfeetsector'='Egfsector.xaml'
    MikoProbes='obj\MikoProbes.jar';PrepatcherHelp='PrepatcherHelp.txt';JvmFlags='JvmFlags.psv'}
foreach($ship in $shipThemes){
    $resources[$ship]="$ship.xaml"
}
foreach($banner in $themeBanners.GetEnumerator()){
    $resources[$banner.Key]="obj\banners\$($banner.Value)"
}
foreach($key in $resources.Keys){
    $hash=Get-StreamDigest $app.GetManifestResourceStream($key)
    if($hash -ne (Get-FileHash -LiteralPath "$PSScriptRoot\$($resources[$key])").Hash){throw "Incorrect resource $key"}
}

# ZIP entry timestamps differ between compilations. Compare actual decompressed bytes.
$payload=Get-ZipContents $app.GetManifestResourceStream('Payload')
$tested=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$Work\GUI\bin\GuiTests.exe"))
Assert-Contents $payload (Get-ZipContents $tested.GetManifestResourceStream('Payload'))
foreach($key in 'Configure_Me.cmd','mikohime/DefaultPath','mikohime/RougePath','mikohime/configurator/windows/Proof.ps1',
    'mikohime/configurator/windows/BackupPath.ps1','mikohime/configurator/windows/CustomFlags.ps1',
    'mikohime/configurator/shared/jvm/java-compat.args','mikohime/configurator/shared/java28/logging.jar',
    'mikohime/configurator/shared/java28/diagnostics.jar','mikohime/configurator/shared/java28/heap.jar'){
    if(!$payload.ContainsKey($key)){throw "Missing embedded file $key"}
}
foreach($key in 'mikohime/.rouge_owo','mikohime/configurator/shared/java28/combat.json'){
    if($payload.ContainsKey($key)){throw "Obsolete compiler directives in the GUI package: $key"}
}
foreach($root in $Distribution,$PSScriptRoot){
    foreach($file in Get-ChildItem -LiteralPath "$root\mikohime" -File -Recurse -Include '*.jar','*.dll','*.jpg'){
        $path=[IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')
        if($payload[$path] -ne (Get-FileHash -LiteralPath $file.FullName).Hash){throw "Incorrect embedded file $path"}
    }
}
Write-Host "PASS embedded resources and $($payload.Count) payload entries"

$stage=(New-Item -ItemType Directory -Path "$Work\package").FullName
$files=@{}
foreach($path in $exe,$guide,"$Distribution\LICENSE","$Distribution\THIRD_PARTY_NOTICES.md"){
    $name=Split-Path $path -Leaf
    $files[$name]=(Get-FileHash -LiteralPath $path).Hash
    Copy-Item -LiteralPath $path -Destination $stage
}
$files.Keys | Sort-Object | ForEach-Object {"$($files[$_].ToLowerInvariant())  $_"} |
    Set-Content -LiteralPath "$stage\SHA256SUMS.txt" -Encoding ascii
$files['SHA256SUMS.txt']=(Get-FileHash -LiteralPath "$stage\SHA256SUMS.txt").Hash
$archive="$Work\Mikohime-windows-gui-x64-v$version.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$archive)
Assert-Contents (Get-ZipContents ([IO.File]::OpenRead($archive))) $files
Write-Checksum (Get-Item -LiteralPath $archive)
$cli=@(Get-ChildItem -LiteralPath "$Distribution\..\..\packages" -Filter 'Mikohime-windows-x64-v*.zip' -File)
if($cli.Count -ne 1){throw 'Expected exactly one Windows command-line ZIP from the clean build.'}
Write-Checksum $cli[0]
$null=New-Item -ItemType Directory -Path $Destination -Force
Copy-Item -LiteralPath $archive,"$archive.sha256" -Destination $Destination -Force
Write-Host "PASS verified Windows GUI $version package in $Destination"
