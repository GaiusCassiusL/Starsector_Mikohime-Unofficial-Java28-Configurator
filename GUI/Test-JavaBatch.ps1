param([Parameter(Mandatory=$true)][string]$Jre17,[switch]$UseBuiltTests)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression.FileSystem
if(!(Test-Path -LiteralPath "$Jre17\bin\java.exe")){throw 'Supply the bundled Java 17 jre directory.'}
$jdk=& "$PSScriptRoot\Test-Jdk.ps1"
if(!$UseBuiltTests){./Build.ps1 -TestBuild}
$area=(New-Item -ItemType Directory -Path ('obj\Java batch '+[guid]::NewGuid().ToString('N'))).FullName
$game=(New-Item -ItemType Directory -Path "$area\Game").FullName
$null=New-Item -ItemType Directory -Path "$game\starsector-core","$game\mods"
$null=New-Item -ItemType File -Path "$game\starsector.exe"
Copy-Item -LiteralPath $Jre17 -Destination "$game\jre" -Recurse
[IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path 'obj\payload.zip').Path,$game)

# Substitute only the archive source and the corresponding checksum in this
# disposable game. Use the normal bridge, verifier, installer and rescan.
& "$jdk\bin\jlink.exe" --add-modules java.base,java.management,jdk.management --output "$area\image\jdk-28+29"
if($LASTEXITCODE){throw 'Could not create Java 28 test runtime.'}
$zip="$area\local.zip"
[IO.Compression.ZipFile]::CreateFromDirectory("$area\image",$zip,[IO.Compression.CompressionLevel]::Fastest,$false)
$cfg="$game\mikohime\configurator"
$settings="$cfg\shared\java-versions.properties"
$hash=(Get-FileHash -LiteralPath $zip).Hash
$properties=[IO.File]::ReadAllText($settings) -replace '(?m)^Jdk28WindowsSha256=[A-Fa-f0-9]{64}',"Jdk28WindowsSha256=$hash"
[IO.File]::WriteAllText($settings,$properties)
$helper="$cfg\windows\Configurator.Helpers.ps1"
$source=[IO.File]::ReadAllText($helper)
$transfer='Receive-MikoArchive -Uri $url -OutFile $archivePath -TimeoutSec 300'
if(!$source.Contains($transfer)){throw 'JDK transfer implementation changed. Test stopped before attempting a download.'}
$source=$source.Replace($transfer,'Assert-MikoInternet; Copy-Item -LiteralPath "..\local.zip" -Destination $archivePath')
[IO.File]::WriteAllText($helper,$source)
& .\bin\GuiTests.exe --java-batch $game |Out-Null
Get-Content obj\test.log
if((Get-Content obj\test.log -Tail 1) -ne 'DONE'){throw 'Java batch tests failed.'}
