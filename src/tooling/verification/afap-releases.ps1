param([string]$manager,[string]$archive)
$ErrorActionPreference='Stop'
$tmp=New-Item -ItemType Directory (Join-Path $env:TEMP ('MikoVerify-'+[guid]::NewGuid()))
Set-Location $tmp
$tmp.FullName
$env:MIKO_AFAP='auto'
$env:MIKO_AFAP_FOLDER=''
$env:JavaVersion='28'
$env:FastRenderingStatus='Enabled'
$env:FastRenderingAgent='-javaagent:fr.jar'
# Treat the real 0.4.2 release as unknown, in an isolated test copy.
$src=(Get-Content $manager -Raw) -replace "(?m)^    '0\.4\.2'='[A-F0-9]+'\r?\n",'' -replace '(?m)^\$trusted=@.*','$trusted=@()'
$src=$src -replace '(?m)^\$releaseCache=.*', '$releaseCache=Join-Path $PWD "test-cache"'
if($src.Contains('C1812562126F3A9B') -or $src.Contains('E75EA5F755DF9BF4')){throw 'Expected unknown version'}
function Check-Mode($expected) {
 $result=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File test.ps1 -Action Resolve
 if($LASTEXITCODE -or $result -notlike "$expected|*"){throw "Got $result expected $expected"}
 "PASS $result"
}
$src|Set-Content test.ps1
[IO.Compression.ZipFile]::ExtractToDirectory($archive,"$tmp/mods")
Check-Mode On
if(!(Test-Path test-cache/0.4.2.json)){throw 'Verification not cached'}
$src.Replace('function Get-OfficialRelease([string]$version){','function Get-OfficialRelease([string]$version){throw "offline";')|Set-Content test.ps1
Check-Mode On
$env:MIKO_AFAP='0'
Check-Mode Off
$env:MIKO_AFAP='auto'
Add-Content mods/AFAP/afap.properties "`nenabled=false"
Check-Mode Off
Add-Content mods/AFAP/afap.properties "`nenabled=true"
Move-Item mods/AFAP mods/AFAP-0.4.2
Check-Mode On
Add-Content mods/AFAP-0.4.2/agent/AFAPAgent.jar 'invalid'
Check-Mode Error
Move-Item mods/AFAP-0.4.2 broken
Move-Item test-cache previous
$src|Set-Content test.ps1
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File test.ps1 -Action Import -Archive $archive
if($LASTEXITCODE){throw 'Import failed'}
Check-Mode On
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $manager -Action Download
if($LASTEXITCODE){throw 'Download failed'}
Check-Mode On
'PASS release checks'
