param([switch]$UseBuiltTests)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$jdk=& "$PSScriptRoot\Test-Jdk.ps1"
$fixture=Join-Path $PSScriptRoot 'obj\Game Test'
$null=New-Item -ItemType Directory -Force -Path "$fixture\starsector-core","$fixture\mods"
$marker=Join-Path $fixture 'starsector.exe'
# The empty executable distinguishes a disposable game tree from an actual installation.
if(!(Test-Path -LiteralPath $marker)){$null=New-Item -ItemType File -Path $marker}
if((Get-Item -LiteralPath $marker).Length -ne 0){throw 'Expected an isolated fixture with an empty starsector.exe.'}
if(!(Test-Path -LiteralPath "$fixture\jdk-28+29")){Copy-Item -LiteralPath $jdk -Destination "$fixture\jdk-28+29" -Recurse}
& "$jdk\bin\javac.exe" -d obj ModBuild.java
if($LASTEXITCODE){throw 'Mod build fixture compilation failed.'}
if(!$UseBuiltTests){& .\Build.ps1 -TestBuild}
& .\bin\GuiTests.exe | Out-Null
Get-Content obj\test.log
if((Get-Content obj\test.log -Tail 1) -ne 'DONE'){throw 'GUI test run failed.'}
