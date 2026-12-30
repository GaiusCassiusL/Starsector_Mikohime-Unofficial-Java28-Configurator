# Exercise the built Windows PowerShell scripts in a disposable game tree.
param([string]$Payload="$PSScriptRoot\obj\payload.zip")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$shell=Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$fixture=New-Item -ItemType Directory -Path "$PSScriptRoot\obj\transactions-$([guid]::NewGuid().ToString('N'))"
$zip=[IO.Compression.ZipFile]::OpenRead($Payload)
try{
    foreach($name in 'Proof.ps1','Configurator.Helpers.ps1','BackupPath.ps1','InternetChoice.ps1'){
        $entry=$zip.GetEntry("mikohime/configurator/windows/$name")
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,"$fixture\$name")
    }
}finally{$zip.Dispose()}
function Assert-State($ok,$message){
    if(!$ok){throw "FAIL $message"}
    Write-Output "PASS $message"
}
# Exercise the packaged scripts in the Windows PowerShell host used by the launcher.
function Invoke-Fixture([string]$Script,[string]$Action='',[int]$Expected=0){
    $flags=@('-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File',"$fixture\$Script")
    if($Action){$flags+=@('-Action',$Action)}
    $output=& $shell @flags 2>&1
    if($LASTEXITCODE -ne $Expected){throw "$Script returned $LASTEXITCODE. $output"}
    return $output
}
function Stage-Files {
    foreach($name in $staged){[IO.File]::WriteAllText("$fixture\$name","next $name")}
}
function Review-Files {
    Stage-Files
    $env:GUI_ACTION='review'
    $result=Invoke-Fixture 'Proof.ps1'
    if($result -notmatch '^@PROOF\|'){throw 'No review proof'}
    $env:GUI_PROOF=$result.Substring(7)
    Stage-Files
    $env:GUI_ACTION='apply'
    $env:GUI_BACKUP_NAME='20260405-121314-000-'+[guid]::NewGuid().ToString('N').Substring(0,8)+'.pending'
    $null=Invoke-Fixture 'Proof.ps1'
}
function Check-Conflict([string]$Helper,[string]$Name){
    $result=Invoke-Fixture $Helper 'InstallConfiguration' 1
    Assert-State ($result -contains "@CONFLICT|$Name" -and !(Test-Path -LiteralPath '.miko-recovery')) "commit detects conflict on $Name and releases journal"
}
$variables=@('GUI_ACTION','GUI_PROOF','GUI_BACKUP_NAME','GUI_ORIGINAL','GUI_JVM_FLAGS','MIKO_KEEP_CUSTOM_FLAGS','JavaProfile',
    'SimpleOutputFile','LauncherOutputFile','LoggingOutputFile','InfoOutputFile','SilentLauncherOutputFile','BackgroundOutputFile','BackgroundSource')
$saved=@{}
Push-Location $fixture
try{
    foreach($key in $variables){
        $saved[$key]=[Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key,$null)
    }
    $null=New-Item -ItemType Directory -Path 'mikohime','Mikohime-1.1.0-Test\Mikohime'
    # Redirect just the profile root in this fixture. No real preferences are read or changed.
    $consent=[IO.File]::ReadAllText("$fixture\InternetChoice.ps1").Replace("[Environment]::GetFolderPath('LocalApplicationData','DoNotVerify')",'$PSScriptRoot')
    if(!$consent.Contains('$profileDir=$PSScriptRoot')){throw 'Cannot isolate console preferences'}
    [IO.File]::WriteAllText("$fixture\InternetChoice.ps1",$consent)
    [IO.File]::WriteAllText("$fixture\mikohime\internet-access.txt",'No')
    [IO.File]::WriteAllText("$fixture\Mikohime-1.1.0-Test\Mikohime\internet-access.txt",'Yes')
    $null=Invoke-Fixture 'InternetChoice.ps1'
    [IO.File]::WriteAllText("$fixture\mikohime\internet-access.txt",'Yes')
    [IO.File]::WriteAllText("$fixture\Mikohime-1.1.0-Test\Mikohime\internet-access.txt",'No')
    $null=Invoke-Fixture 'InternetChoice.ps1' '' 10
    Assert-State $true 'console honors the release preference independently of preview consent'
    # Run the same helpers under Windows PowerShell with CIM unavailable.
    # A local fixture starts after the download step. No network is needed.
    $null=New-Item -ItemType Directory -Path '.configure_me.lock','starsector-core'
    Copy-Item -LiteralPath "$PSScriptRoot\CacheCommit.ps1" -Destination $fixture.FullName
    $guardTest=@'
$ErrorActionPreference='Stop'
function Get-CimInstance {throw 'CIM unavailable'}
. "$PSScriptRoot\Configurator.Helpers.ps1" -Action RegisterOwner
$destination="$PSScriptRoot\starsector-core\fr-resource-cache-agent.jar"
$stagedJar="$PSScriptRoot\staged.jar"
$release=@{draft=$false;prerelease=$false;tag_name='v0.6.1'}
$env:GUI_ACTION='cache'
$env:GUI_UPDATE_FROM=$env:GUI_MISSING_ONLY=$null
$env:GUI_BACKUP_NAME='ResourceCache-20260405-121314-000-12345678.pending'
$env:GUI_WRITE_GATE='MikoWrite-'+[guid]::NewGuid().ToString('N')
$allow=[Threading.EventWaitHandle]::new($false,'AutoReset',"$env:GUI_WRITE_GATE-allow")
$deny=[Threading.EventWaitHandle]::new($false,'AutoReset',"$env:GUI_WRITE_GATE-deny")
try{
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip=[IO.Compression.ZipFile]::Open($stagedJar,'Create')
    try{
        $writer=[IO.StreamWriter]::new($zip.CreateEntry('META-INF/MANIFEST.MF').Open())
        $writer.WriteLine("Manifest-Version: 1.0\nImplementation-Version: 0.6.1\nPremain-Class: dev.frresourcecache.FrResourceCacheAgent".Replace('\n',[Environment]::NewLine))
        $writer.Dispose()
        $stream=$zip.CreateEntry('dev/frresourcecache/FrResourceCacheAgent.class').Open()
        $stream.Write([byte[]](202,254,186,190,0,0,0,61,0,1),0,10)
        $stream.Dispose()
    }finally{$zip.Dispose()}
    [IO.File]::WriteAllText($destination,'incomplete')
    $env:GUI_CACHE_REPAIR=Get-ContentDigest $destination
    [IO.File]::WriteAllText($destination,'changed')
    try{& "$PSScriptRoot\CacheCommit.ps1";throw 'Replaced changed agent'}
    catch{if($_.Exception.Message -notlike '*changed. Rescan*'){throw}}
    if([IO.File]::ReadAllText($destination) -ne 'changed'){throw 'External edit lost'}
    $env:GUI_CACHE_REPAIR=Get-ContentDigest $destination
    $null=$deny.Set()
    try{& "$PSScriptRoot\CacheCommit.ps1";throw 'Replaced while running'}
    catch{if($_.Exception.Message -notlike '*Close Starsector*'){throw}}
    if([IO.File]::ReadAllText($destination) -ne 'changed'){throw 'Agent changed while running'}
    $null=$allow.Set()
    & "$PSScriptRoot\CacheCommit.ps1"
    if(!(Test-MikoCacheAgent $destination)){throw 'Repair failed'}
}finally{$allow.Dispose();$deny.Dispose()}
'@
    [IO.File]::WriteAllText("$fixture\guard.ps1",$guardTest)
    $null=Invoke-Fixture 'guard.ps1'
    Assert-State ([IO.File]::ReadAllText("$fixture\.configure_me.lock\owner.pid") -eq "$PID") 'writer PID recorded without CIM'
    $prior=Get-ChildItem -LiteralPath "$fixture\mikohime\backups\Components" -Filter '*-damaged.jar' -Recurse
    Assert-State ([IO.File]::ReadAllText($prior.FullName) -ceq 'changed') 'cache repair rejects changed files and active games before backing up the damaged agent'
    $staged='simple.tmp','rouge.tmp','log.tmp','info.tmp','silent.tmp','bg.tmp'
    $env:SimpleOutputFile,$env:LauncherOutputFile,$env:LoggingOutputFile,$env:InfoOutputFile,$env:SilentLauncherOutputFile,$env:BackgroundOutputFile=$staged
    $dest='Miko_Simple.txt','Miko_Rouge.bat','mikohime\mikohime.properties','Miko_Info.txt','Miko_Silent.bat','mikohime\launcher_bg.jpg'
    $helper='Configurator.Helpers.ps1'
    [IO.File]::WriteAllText("$fixture\Miko_Silent.bat",'existing partial launcher')
    # The launcher may run Windows PowerShell without the normal module path.
    $originalModules=$env:PSModulePath
    $env:PSModulePath="$fixture\empty"
    Review-Files
    Assert-State ([IO.File]::ReadAllText("$fixture\mikohime\backups\Settings\$env:GUI_BACKUP_NAME\Miko_Silent.bat") -ceq 'existing partial launcher') 'partial launcher saved without Miko_Simple'
    [IO.File]::WriteAllText("$fixture\Miko_Silent.bat",'external edit')
    Check-Conflict $helper 'Miko_Silent.bat'
    Assert-State ([IO.File]::ReadAllText("$fixture\Miko_Silent.bat") -ceq 'external edit') 'edit between proof and journal survived'
    Review-Files
    [IO.File]::WriteAllText("$fixture\simple.tmp",'changed staged file')
    Check-Conflict $helper 'Miko_Simple.txt'
    Review-Files
    $null=Invoke-Fixture $helper 'InstallConfiguration'
    Assert-State ((Test-Path 'Miko_Simple.txt') -and !(Test-Path 'mikohime\launcher_bg.jpg')) 'five-file commit leaves current artwork alone'
    $env:BackgroundSource='chosen'
    foreach($name in $dest){[IO.File]::WriteAllText("$fixture\$name","prior $name")}
    Review-Files
    # A deterministic competing writer between the last hash check and Replace.
    $hook='[IO.File]::Replace($src,$dest,$displaced)'
    $helperText=[IO.File]::ReadAllText("$fixture\$helper")
    if(!$helperText.Contains($hook)){throw 'Missing commit injection point'}
    [IO.File]::WriteAllText("$fixture\late.ps1",$helperText.Replace($hook,'if($i -eq 3){[IO.File]::WriteAllText($dest,"late edit")};'+$hook))
    Check-Conflict 'late.ps1' 'Miko_Info.txt'
    for($i=0;$i -lt 6;$i++){
        $expected=if($i -eq 3){'late edit'}else{"prior $($dest[$i])"}
        if([IO.File]::ReadAllText("$fixture\$($dest[$i])") -cne $expected){throw "Rollback mismatch at $i"}
    }
    Assert-State $true 'late edit preserved, earlier writes rolled back and later files untouched'
    Review-Files
    $null=Invoke-Fixture $helper 'InstallConfiguration'
    Assert-State ([IO.File]::ReadAllText("$fixture\mikohime\launcher_bg.jpg") -ceq 'next bg.tmp') 'six-file commit also verifies artwork'
}finally{
    if($originalModules){$env:PSModulePath=$originalModules}
    Pop-Location
    foreach($key in $saved.Keys){[Environment]::SetEnvironmentVariable($key,$saved[$key])}
}
