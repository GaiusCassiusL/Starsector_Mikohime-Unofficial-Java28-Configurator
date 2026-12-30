# Only the release coordinator and isolated package tests supply a staged distribution.
param([switch]$TestBuild,[string]$Javac,[string]$Distribution,[switch]$Offline)
$ErrorActionPreference='Stop'
if(!$Distribution){
    Push-Location -LiteralPath "$PSScriptRoot\..\src"
    try{
        $options=@('assembleWindowsDistribution','--no-daemon','--console=plain')
        if($Offline){$options+='--offline'}
        & .\gradlew.bat @options
        if($LASTEXITCODE){throw 'Windows distribution build failed.'}
        $Distribution=Join-Path $PWD 'build\dist\windows'
    }finally{Pop-Location}
}
$root=(Resolve-Path -LiteralPath $Distribution).Path
if(!(Test-Path -LiteralPath "$root\Configure_Me.cmd" -PathType Leaf)){throw "Missing Windows distribution under $root"}
Set-Location $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression.FileSystem
$obj=Join-Path $PSScriptRoot 'obj'
$stage=Join-Path $obj ('payload-'+[Guid]::NewGuid().ToString('N'))
$dir=Join-Path $stage 'payload'
$out=Join-Path $PSScriptRoot 'bin'
$windows="$dir\mikohime\configurator\windows"
$null=New-Item -ItemType Directory -Path $out,$obj -Force
if(!$Javac -and $env:JAVA_HOME){$Javac=Join-Path $env:JAVA_HOME 'bin\javac.exe'}
if(!$Javac){$Javac=(Get-Command javac.exe -ErrorAction Stop).Source}
$null=New-Item -ItemType Directory -Path $dir,"$stage\probes"
try {
# Compile the readers here so players can use a runtime without a Java compiler.
& $Javac --release 17 -encoding UTF-8 -proc:none -d "$stage\probes" MikoPerf.java MikoRecording.java LoadProfile.java "$root\mikohime\configurator\shared\java28\Report.java"
if($LASTEXITCODE){throw 'Performance and recording tools failed to compile.'}
$jar=Join-Path $obj 'MikoProbes.jar'
if(Test-Path -LiteralPath $jar){[IO.File]::Delete($jar)}
[IO.Compression.ZipFile]::CreateFromDirectory("$stage\probes",$jar)
Copy-Item "$root\mikohime" $dir -Recurse -Force
Get-ChildItem -LiteralPath "$PSScriptRoot\mikohime\bg" -File -Filter '*.jpg' |
    Copy-Item -Destination "$dir\mikohime\bg"
foreach($f in 'LICENSE','THIRD_PARTY_NOTICES.md','CHANGELOG.md','README.md'){
    Copy-Item "$root\$f" "$dir\mikohime\$f" -Force
}
function Read-Source($file){[IO.File]::ReadAllText($file).Replace("`r`n","`n")}
function Save-Source($file,$data){[IO.File]::WriteAllText($file,($data -replace "\r?\n","`r`n"),[Text.UTF8Encoding]::new($false))}
function Update-Text($s,$from,$to){
    if(!$s.Contains($from)){throw "Configurator source has changed at $from"}
    $s.Replace($from,$to)
}
$cmd=Read-Source "$root\Configure_Me.cmd"
# Keep existing automatic preferences. Fall back to the first compatible JVM
# if this install has none of the three version-specific presets.
$cmd=Update-Text $cmd 'if not defined JavaPath call :SelectRecommendedJavaVersion "17"' @'
if not defined JavaPath call :SelectRecommendedJavaVersion "17"
if not defined JavaPath if defined JavaOptionVersion[1] call :SelectRecommendedJavaVersion "!JavaOptionVersion[1]!"
'@
$cmd=Update-Text $cmd 'call "!EnvironmentModule!" IsSupportedJavaMajor "!JavaVersion!"' @'
if /i "%~1"=="--gui" if defined GUI_EXPECTED_JAVA if not "!JavaVersion!"=="!GUI_EXPECTED_JAVA!" (
    echo The Java version changed. Rescan the game and review your settings.
    goto :NonInteractiveFailed
)
call "!EnvironmentModule!" IsSupportedJavaMajor "!JavaVersion!"
'@
$environment=Read-Source "$windows\Configurator.Environment.cmd"
$oldVersions=@'
if "%~1"=="17" exit /b 0
if "%~1"=="27" exit /b 0
if "%~1"=="28" exit /b 0
exit /b 1
'@
$environment=Update-Text $environment ($oldVersions -replace '\r','') @'
set "MajorNumber=%~1"
if not defined MajorNumber exit /b 1
set "NonDigits=!MajorNumber!"
for %%N in (0 1 2 3 4 5 6 7 8 9) do if defined NonDigits set "NonDigits=!NonDigits:%%N=!"
if defined NonDigits exit /b 1
if not "!MajorNumber:~4!"=="" exit /b 1
if "!MajorNumber:~0,1!"=="0" exit /b 1
if !MajorNumber! LSS 17 exit /b 1
exit /b 0
'@
$environment=Update-Text $environment 'call :GetJavaMajor "%~1" ProbedJavaMajor' @'
for /L %%N in (1,1,!JavaOptionCount!) do if /I "!JavaOptionPath[%%N]!"=="%~1" exit /b 0
call :GetJavaMajor "%~1" ProbedJavaMajor
'@
$environment=Update-Text $environment 'set "CacheDefault="' 'set "CacheDefault=Invalid"'
$environment=Update-Text $environment '    for %%F in ("starsector-core\fr-resource-cache-agent.jar") do if %%~zF GTR 0 (' '    if not "!CacheDefault!"=="Invalid" ('
Save-Source "$windows\Configurator.Environment.cmd" $environment
$cmd=Update-Text $cmd 'if "!MIKO_RESOURCE_CACHE!"=="1" if /I "!ResourceCacheAvailable!"=="Yes" set "ResourceCacheStatus=Enabled"' @'
if "!MIKO_RESOURCE_CACHE!"=="1" if /I not "!ResourceCacheAvailable!"=="Yes" (
    echo FR Resource Cache is missing or invalid. Repair it in Downloads or turn it off.
    goto :NonInteractiveFailed
)
if "!MIKO_RESOURCE_CACHE!"=="1" set "ResourceCacheStatus=Enabled"
'@
$cmd=Update-Text $cmd 'set "NonInteractiveMode=No"' @'
if "%~1"=="" if exist "%~dp0Mikohime.exe" (
    start "" "%~dp0Mikohime.exe"
    exit /b 0
)
set "NonInteractiveMode=No"
if /i "%~1"=="--gui" (
    set "NonInteractiveMode=Yes"
    chcp 65001 >nul
) else (
    set "GUI_NETWORK_CONSENT=No"
    if /i not "%~1"=="--non-interactive" (
        "%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0mikohime\configurator\windows\InternetChoice.ps1"
        if not errorlevel 11 if errorlevel 10 set "GUI_NETWORK_CONSENT=Yes"
    )
)
'@
$cmd=Update-Text $cmd '    goto :RunNonInteractive' @'
    if /i "%~1"=="--gui" goto :Gui
    goto :RunNonInteractive
'@
$cmd=Update-Text $cmd '    call "!EnvironmentModule!" SelectPrepatcher "!PrepatcherCandidate[1]!"' @'
    set "PatchPick=!PrepatcherCandidate[1]!"
    if defined GUI_PATCH (
        set "PatchPick="
        for /L %%N in (1,1,!PrepatcherCount!) do if "!PrepatcherCandidate[%%N]!"=="!GUI_PATCH!" set "PatchPick=!GUI_PATCH!"
        if not defined PatchPick goto :NonInteractiveFailed
    )
    call "!EnvironmentModule!" SelectPrepatcher "!PatchPick!"
'@
$cmd=Update-Text $cmd "call `"!GenerationModule!`" CommitGeneratedFiles`nif errorlevel 1 goto :NonInteractiveFailed" @'
if /i "%~1"=="--gui" goto :GuiProof
:GuiCommit
call "!GenerationModule!" CommitGeneratedFiles
if errorlevel 1 goto :NonInteractiveFailed
call "!GenerationModule!" CleanupPendingFiles
'@
$cmd=Update-Text $cmd 'set "SelectedHeapDescription=!MIKO_HEAP_MIB! MB (non-interactive)"' @'
set "SelectedHeapDescription=!MIKO_HEAP_MIB! MB (non-interactive)"
    if /i "%~1"=="--gui" set "SelectedHeapDescription=!MIKO_HEAP_MIB! MiB"
'@
Save-Source "$dir\Configure_Me.cmd" ($cmd+"`nexit /b 0`n"+(Read-Source "$PSScriptRoot\Bridge.cmd"))
$af=Read-Source "$windows\AFAP.ps1"
$start=$af.IndexOf('function Get-OfficialRelease(')
$end=$af.IndexOf('function Get-ZipVersion(')
if($start -lt 0 -or $end -le $start){throw 'AFAP release helper changed'}
$sharedAfap=@'
. "$PSScriptRoot\Transfer.ps1"
. "$PSScriptRoot\Release.ps1"
. "$PSScriptRoot\ComponentPresence.ps1"
$trusted+=$script:MikoCatalog.AFAP.Hash
$knownAgents[$script:MikoCatalog.AFAP.Version]=$script:MikoCatalog.AFAP.AgentHash
function Get-OfficialRelease([string]$version){
    Get-StableRelease $script:MikoCatalog.AFAP $version
}
'@
$af=$af.Substring(0,$start)+$sharedAfap+[Environment]::NewLine+$af.Substring($end)
$af=Update-Text $af '    $knownAgents[$number]=$digest' @'
    $knownAgents[$number]=$digest
    if($releaseInfo.Hash -in $trusted){return}
'@
# Local installs are selected by identity and agent layout. Keep the original
# release checks for staged archives, independently of any existing mods.
$af=Update-Text $af 'function Read-Candidate($path){' 'function Read-Candidate($path,[switch]$Package){'
$af=Update-Text $af '    if($meta.id -cne ''afap'' -or $meta.version -isnot [string] -or $meta.version -notmatch $versionPattern){throw ''Invalid AFAP mod identity or release version''}' @'
    if($meta.id -isnot [string] -or $meta.id -cne 'afap'){throw 'Invalid AFAP mod identity'}
    $meta.version=Get-MikoAgentVersion $meta.version
    if($Package -and $meta.version -notmatch $versionPattern){throw 'Invalid AFAP archive version'}
'@
$af=Update-Text $af '    Confirm-AgentRelease $meta.version' '    if($Package){Confirm-AgentRelease $meta.version}'
$af=Update-Text $af 'if((Get-AfapHash $jar) -ne $knownAgents[[string]$meta.version])' 'if($Package -and (Get-AfapHash $jar) -ne $knownAgents[[string]$meta.version])'
$af=Update-Text $af 'if([version]$old.Version -gt [version]$incoming.Version)' 'if($old.Version -match ''^(\d+(?:\.\d+){1,3})'' -and [version]$Matches[1] -gt [version]$incoming.Version)'
$af=Update-Text $af 'Cannot verify AFAP. Use Manage AFAP or disable it in Advanced setup.' 'Cannot load the AFAP agent. Check the installed files or turn AFAP off in Mods & agents.'
$start=$af.IndexOf('function Get-AfapHash(')
$end=$af.IndexOf('function Assert-Regular(')
if($start -lt 0 -or $end -le $start){throw 'AFAP checksum helper changed'}
$af=$af.Substring(0,$start)+'if($Action -eq ''Import'' -and !$Archive){$Archive=$env:GUI_ARCHIVE}'+[Environment]::NewLine+$af.Substring($end)
$af=$af.Replace('Get-AfapHash','Get-Digest')
$af=Update-Text $af 'function Install-Afap([string]$file){' @'
function Install-Afap([string]$file){
    if(Test-MikoAlreadyPresent 'AFAP'){'@PRESENT';return}
'@
$af=Update-Text $af '        $incoming=Read-Candidate $stage' @'
        if(Test-MikoAlreadyPresent 'AFAP'){'@PRESENT';return}
        $incoming=Read-Candidate $stage -Package
'@
$af=Update-Text $af '            $old=Read-Candidate $dest' @'
            if($env:GUI_MISSING_ONLY -eq '1'){'@PRESENT';return}
            $old=Read-Candidate $dest
            if($env:GUI_UPDATE_FROM -and ($old.Version -ne $env:GUI_UPDATE_FROM -or $incoming.Version -ne $env:GUI_UPDATE_TO)){
                throw 'The installed or available AFAP version changed. Rescan before updating.'
            }
'@
$af=Update-Text $af '            $dest=Join-Path $mods ''AFAP''' @'
            if($env:GUI_UPDATE_FROM){throw 'AFAP moved or was removed. Rescan before updating.'}
            $dest=Join-Path $mods 'AFAP'
'@
$af=Update-Text $af '            $backup=Join-Path $root (''afap-backup-''+[guid]::NewGuid().ToString(''N''))' @'
            Assert-MikoGameClosed
            if($env:GUI_BACKUP_NAME){
                . "$PSScriptRoot\BackupPath.ps1"
                $backup=Join-Path (Get-MikoBackupPath $root Components 'AFAP-') ('mods\'+$existing[0].Name)
            }else{$backup=Join-Path $root ('afap-backup-'+[guid]::NewGuid().ToString('N'))}
'@
$af=Update-Text $af '            [IO.Directory]::Move($stage,$dest)' @'
            Assert-MikoGameClosed
            [IO.Directory]::Move($stage,$dest)
'@
$transfer=Read-Source "$PSScriptRoot\Transfer.ps1"
Save-Source "$windows\AFAP.ps1" $af
$helper=Read-Source "$windows\Configurator.Helpers.ps1"
$helper=Update-Text $helper '    $process=Get-CimInstance Win32_Process -Filter "ProcessId=$PID"' @'
    # The owner is the calling cmd.exe, not this short-lived PowerShell probe.
    try{
        $process=Get-CimInstance Win32_Process -Filter "ProcessId=$PID" -ErrorAction Stop
        if(!$process.ParentProcessId){throw 'Missing parent process'}
    }catch{
        Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class MikoOwner {
    [DllImport("ntdll.dll")]
    static extern int NtQueryInformationProcess(IntPtr process,int info,[Out] IntPtr[] data,int size,out int length);
    public static int Parent(){
        var data=new IntPtr[6];
        int size=IntPtr.Size*data.Length,length;
        if(NtQueryInformationProcess(new IntPtr(-1),0,data,size,out length)!=0||length!=size)
            throw new InvalidOperationException("Cannot identify the configurator process.");
        return data[5].ToInt32();
    }
}
"@
        $process=@{ParentProcessId=[MikoOwner]::Parent()}
    }
    if([int]$process.ParentProcessId -le 0){throw 'Missing configurator PID'}
'@
$helper=Update-Text $helper 'function Restore-Configuration {' ((Read-Source "$PSScriptRoot\ReviewedSettings.ps1")+[Environment]::NewLine+'function Restore-Configuration([int]$Written=6) {')
$helper=Update-Text $helper '        for ($i=0;$i -lt $rows.Count;$i++) {' @'
        Assert-RecoveryRows $rows $Written
        for ($i=0;$i -lt $rows.Count -and $i -lt $Written;$i++) {
'@
$helper=Update-Text $helper 'function Install-Configuration {' @'
function Install-Configuration {
    if($env:GUI_ACTION -eq 'apply'){Install-ReviewedSettings;return}
'@
$patchScan=@'
    $env:HELPER_MINIMUM_VERSION=$env:MinimumPrepatcherVersion
    foreach($folder in (Read-Probe ListPrepatcherFolders)){
        $env:HELPER_METADATA_PATH=Join-Path $PWD "mods\$folder\mod_info.json"
        "Patch|$folder|$(Read-Probe GetPrepatcherVersion)"
    }
'@
$helper=Update-Text $helper ($patchScan -replace '\r','') @'
    . "$PSScriptRoot\ComponentPresence.ps1"
    Get-MikoPrepatchers
'@
$helper=Update-Text $helper "Get-SafeComponentDirectories -Patterns @('jdk-27*', 'jdk-28*') |" @'
Get-SafeComponentDirectories -Patterns @('jdk-*') |
                Where-Object { $_.Name -match '^jdk-[1-9][0-9]+' -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) } |
'@
$schema=Import-Csv -Delimiter '|' -LiteralPath "$PSScriptRoot\JvmFlags.psv"
$names=@{}
$rules=foreach($flag in $schema){
    $key=$flag.Name
    if($key -cnotmatch '^[A-Za-z][A-Za-z0-9]+$' -or $names.ContainsKey($key) -or !$flag.Help){throw "Invalid flag catalog entry $key"}
    $names[$key]=$true
    if($flag.Example -in '+','-'){"$key=@()"}
    else{
        $min=[int]$flag.Min
        $max=[int]$flag.Max
        if($min -lt 0 -or [int]$flag.Example -lt $min -or [int]$flag.Example -gt $max){throw "Invalid flag range for $key"}
        "$key=@($min,$max)"
    }
}
$renderer=Update-Text (Read-Source "$PSScriptRoot\Compatibility.ps1") '# GENERATED_JVM_RULES' ($rules -join [Environment]::NewLine)
$helper=Update-Text $helper 'function Render-Profile {' ($renderer+[Environment]::NewLine+'function Render-Profile {')
$helper=Update-Text $helper '    # All profiles already unlock diagnostic options.' @'
    $text=Set-GuiProfile $text ([IO.Path]::GetFileName($profile) -eq 'java-compat.args')
    # All profiles already unlock diagnostic options.
'@
$helper=Update-Text $helper ('    if ($major -eq ''28'') {' + [char]10 + '        foreach ($line in @(') @'
    if ($major -eq 'compat' -or $env:GUI_JVM_FLAGS) { Test-SelectedFlags $lines $major }
    if ($major -eq '28') {
        foreach ($line in @(
'@
# Use only the existing Starsector system properties and module access rules.
# Leave JVM tuning and bytecode verification at the selected JDK's defaults.
$profiles="$windows\..\shared\jvm"
$portable=Get-Content -LiteralPath "$profiles\java-17.args" | Where-Object {$_ -match '^(-D|--add-opens=|--enable-native-access=)'}
if($portable.Count -lt 10){throw 'Missing portable Java arguments.'}
Save-Source "$profiles\java-compat.args" ($portable -join [Environment]::NewLine)
$helper=Update-Text $helper '^[A-Za-z0-9 _.-]+\.jpg$' '^[A-Za-z0-9 _().-]+\.jpg$'
$cacheCommit=@'
    if (Test-Path -LiteralPath $destination) {
        throw 'The destination file was created while the download was running.'
    }
    [IO.File]::Move($stagedJar, $destination)
'@
$helper=Update-Text $helper ($cacheCommit -replace '\r','') (Read-Source "$PSScriptRoot\CacheCommit.ps1")
$helper=Update-Text $helper 'function Install-ResourceCache {' ((Read-Source "$PSScriptRoot\CacheAgent.ps1")+[Environment]::NewLine+'function Install-ResourceCache {')
$helper=Update-Text $helper '        $version=Read-Probe GetJarVersion' @'
        if($jar -eq 'fr-resource-cache-agent.jar' -and !(Test-MikoCacheAgent $env:HELPER_JAR_PATH)){continue}
        $version=Read-Probe GetJarVersion
        if(!$version -and $jar -eq 'fr-resource-cache-agent.jar'){$version='version unknown'}
'@
$helper=Update-Text $helper 'function Install-Jdk' ($transfer+[Environment]::NewLine+'function Install-Jdk')
$helper=Update-Text $helper '    [IO.Directory]::Move($jdkHome, $destination)' @'
    Assert-MikoGameClosed
    [IO.Directory]::Move($jdkHome, $destination)
'@
$helper=Update-Text $helper '        [void](New-Item -ItemType Directory -Path $root.AddonRoot -Force)' @'
        Assert-MikoGameClosed
        [void](New-Item -ItemType Directory -Path $root.AddonRoot -Force)
'@
# Install, uninstall and recover take a snapshot before changing the live DLLs.
$helper=Update-Text $helper '    $snapshot = @()' @'
    Assert-MikoGameClosed
    $snapshot = @()
'@
$helper=Update-Text $helper 'Invoke-WebRequest -Uri $url -OutFile $archivePath' 'Receive-MikoArchive -Uri $url -OutFile $archivePath -TimeoutSec 300'
$helper=Update-Text $helper 'Invoke-WebRequest -UseBasicParsing -Uri $asset.browser_download_url' 'Receive-MikoArchive -Uri $asset.browser_download_url'
$helper=Update-Text $helper 'Invoke-WebRequest -UseBasicParsing -Uri $url.AbsoluteUri' 'Receive-MikoArchive -Uri $url.AbsoluteUri'
$helper=Update-Text $helper 'Invoke-RestMethod -Uri $api -Headers $headers' 'Invoke-RestMethod -Uri $api -Headers $headers -TimeoutSec 25'
$helper=Update-Text $helper '$release = Invoke-RestMethod' ('Assert-MikoInternet'+[Environment]::NewLine+'    $release = Invoke-RestMethod')
$helper=Update-Text $helper "'OpenUrl' {" ("'OpenUrl' {"+[Environment]::NewLine+'            Assert-MikoInternet')
$helper=$helper -replace '\(Get-FileHash -LiteralPath (\$\w+) -Algorithm SHA256\)\.Hash','(Get-ContentDigest $1)'
$helper=$helper.Replace('$startInfo.UseShellExecute = $false','$startInfo.CreateNoWindow = $true'+[Environment]::NewLine+'    $startInfo.UseShellExecute = $false')
Save-Source "$windows\Configurator.Helpers.ps1" $helper
# Silent uses the standalone DefaultPath unchanged. Only Rouge needs the
# direct-launch switches and the optional Mikohime.exe preference lookup.
Save-Source "$dir\mikohime\RougePath" @'
@ECHO OFF
setlocal DisableDelayedExpansion
TITLE Mikohime - Starsector
CD /D "%~dp0starsector-core" || exit /b 1
set "MIKO_START="
if /i "%~1"=="--launcher" goto MikoStart
set "MIKO_VIDEO=-DstartRes=1280x720 -DstartFS=false -DstartSound=true"
if exist "..\Mikohime.exe" for /f "delims=" %%V in ('..\Mikohime.exe --launch-options') do set "MIKO_VIDEO=%%V"
set "MIKO_START=-DlaunchDirect=true %MIKO_VIDEO%"
:MikoStart

'@
$generation=Read-Source "$windows\Configurator.Generation.cmd"
$generation=Update-Text $generation ':AcquireConfiguratorLock' @'
:AcquireConfiguratorLock
if exist ".miko-gui-install" goto :ConfiguratorLockExists
'@
$generation=Update-Text $generation 'if exist ".miko-recovery\." (' @'
if errorlevel 1 (
    echo Could not identify the setup process. No settings were written.
    call :ReleaseConfiguratorLock
    exit /b 1
)
if exist ".miko-gui-install" (
    call :ReleaseConfiguratorLock
    exit /b 1
)
if exist ".miko-recovery\." (
'@
# Keep JavaVersion as the actual probed version in Miko_Info and AFAP.
# All profile-specific branches use the effective profile instead.
$generation=Update-Text $generation '"!JavaVersion!"=="28"' '"!JavaProfile!"=="28"'
$generation=Update-Text $generation '"!JavaVersion!"=="27"' '"!JavaProfile!"=="27"'
$generation=Update-Text $generation 'call :LoadJvmProfile "!JavaVersion!"' 'call :LoadJvmProfile "!JavaProfile!"'
$generation=Update-Text $generation 'set "JVM_ARGS_MAJOR=!JavaVersion!"' 'set "JVM_ARGS_MAJOR=!JavaProfile!"'
$generation=Update-Text $generation 'if !SelectedHeapMiB! GTR 1048576 exit /b 1' @'
if !SelectedHeapMiB! GTR 1048576 exit /b 1
set "JavaProfile=compat"
if not "!MIKO_COMPAT!"=="1" for %%V in (17 27 28) do if "!JavaVersion!"=="%%V" set "JavaProfile=%%V"
if "!JavaProfile!"=="compat" (
    set "MIKO_AFAP=0"
    set "CollectorMode=default"
    if defined MIKO_GC set "CollectorMode=!MIKO_GC!"
)
'@
$generation=Update-Text $generation ') else if "!JavaVersion!"=="17" (' @'
) else if "!JavaProfile!"=="compat" (
    >>"!InfoOutputFile!" echo VM tuning            : Compatibility profile
    >>"!InfoOutputFile!" echo Garbage collector    : !CollectorMode!
) else if "!JavaProfile!"=="17" (
'@
$generation=Update-Text $generation 'call :AppendJvmDiagnosticLoggingOptions' 'if not "!JavaProfile!"=="compat" call :AppendJvmDiagnosticLoggingOptions'
$generation=Update-Text $generation 'call :AppendJvmLoggerOptions' 'if not "!JavaProfile!"=="compat" call :AppendJvmLoggerOptions'
# An external JDK may serve more than one game. Identify the argument file
# unambiguously even when running the BAT from outside Mikohime.
$launchSection=@'
:WriteLauncherPending
set "JavaHomeLaunch=..\!JavaPath!"
'@
$generation=Update-Text $generation ($launchSection -replace '\r','') @'
:SetJavaLaunchPaths
set "JavaHomeLaunch=..\!JavaPath!"
set "JavaArgFile=@..\Miko_Simple.txt"
if "!JavaPath:~1,1!"==":" set JavaArgFile="@%%~dp0Miko_Simple.txt"
set JavaArgSearch=!JavaArgFile:"=!
set "SilentJava=javaw.exe"
if not exist "!JavaPath!\bin\javaw.exe" set "SilentJava=java.exe"
'@
$generation=Update-Text $generation 'type nul >"!LauncherOutputFile!"' @'
exit /b 0
:WriteLauncherPending
call :SetJavaLaunchPaths
type nul >"!LauncherOutputFile!"
'@
$generation=Update-Text $generation 'type nul >"!SilentLauncherOutputFile!"' @'
call :SetJavaLaunchPaths
type nul >"!SilentLauncherOutputFile!"
'@
$generation=Update-Text $generation 'type "mikohime\DefaultPath">>"!LauncherOutputFile!"' 'type "mikohime\RougePath">>"!LauncherOutputFile!"'
$generation=Update-Text $generation '\bin\java.exe" @..\Miko_Simple.txt' '\bin\java.exe" %%MIKO_START%% !JavaArgFile!'
$generation=Update-Text $generation '\bin\javaw.exe" @..\Miko_Simple.txt' '\bin\javaw.exe" !JavaArgFile!'
$generation=Update-Text $generation 'findstr /L /C:"@..\Miko_Simple.txt"' 'findstr /L /C:"!JavaArgSearch!"'
$generation=Update-Text $generation '!JavaHomeLaunch!\bin\javaw.exe' '!JavaHomeLaunch!\bin\!SilentJava!'
$generation=Update-Text $generation '>>"!LauncherOutputFile!" echo if errorlevel 1 pause' '>>"!LauncherOutputFile!" echo if errorlevel 1 if defined MIKO_START pause'
Save-Source "$windows\Configurator.Generation.cmd" $generation
Copy-Item -LiteralPath Proof.ps1,CustomFlags.ps1,Transfer.ps1,ModInstaller.ps1,Release.ps1,ComponentPresence.ps1,InternetChoice.ps1,BackupPath.ps1 -Destination $windows -Force
$zip="$PSScriptRoot\obj\payload.zip"
if(Test-Path $zip){[IO.File]::Delete($zip)}
[IO.Compression.ZipFile]::CreateFromDirectory($dir,$zip)
}finally{
    $resolved=(Resolve-Path -LiteralPath $stage).Path
    if($resolved -cne $stage -or [IO.Path]::GetDirectoryName($resolved) -cne $obj -or
       (Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected staging directory.'}
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('PresentationCore','PresentationFramework','WindowsBase')|ForEach-Object {"/r:$fx\WPF\$_.dll"}
# Keep the release inputs explicit. Test suites are compiled only into GuiTests.exe.
$files=@(
    'App.cs','Backend.cs','Theme.cs','Scan.cs','NativeScan.cs','Hardware.cs','Recovery.cs'
    'Versions.cs','Launch.cs','SavedConfig.cs','FrResourceCache.cs','InstallAll.cs','ComponentActions.cs'
    'DownloadConfirmation.cs','ResultsDialog.cs','Backups.cs','JvmOptions.cs','JvmFlags.cs'
    'PerfTest.cs','Profiles.cs','ProfileHistory.cs','AgentSettings.cs','PrepatcherConfig.cs'
    'HomePage.cs','JavaPage.cs','PerformancePage.cs','ModsPage.cs','AfapPage.cs','PrepatcherPage.cs'
    'LoggingPage.cs','BackgroundPage.cs','DownloadsPage.cs','DiagnosticsPage.cs','AboutPage.cs','ReviewPage.cs'
    '/r:System.Net.Http.dll','/r:System.Runtime.Serialization.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll'
    '/resource:JvmFlags.psv,JvmFlags','/resource:obj\MikoProbes.jar,MikoProbes','/resource:PrepatcherHelp.txt,PrepatcherHelp'
)
$name='Mikohime'
if($TestBuild){
    $files+='Tests.cs'
    $files+=@(Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'Tests.*.cs' -File -Name | Sort-Object)
    $name='GuiTests'
}
& "$PSScriptRoot\Icon.ps1"
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 /win32icon:obj\Mikohime.ico @refs /r:System.Xaml.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /resource:Shell.xaml,Shell /resource:Classic.xaml,Classic /resource:Orbital.xaml,Orbital /resource:Orbit.png,Orbit /resource:Fox.png,Fox /resource:obj\payload.zip,Payload "/out:$out\$name.exe" "/main:$name" @files
if($LASTEXITCODE){throw 'Compilation failed'}
Get-Item "$out\$name.exe" | Select-Object FullName,Length
