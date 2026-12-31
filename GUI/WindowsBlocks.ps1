# Named extensions for the packaged GUI. Keep the standalone scripts runnable without these entries.
function Get-GuiBlocks([string]$renderer) {
    # Both menu and unattended generation must honor the same explicit folder choice.
    # A missing choice must not silently redirect the launcher to a different agent.
    $selectPrepatcher = @'
    set "PatchPick=!PrepatcherCandidate[1]!"
    if defined GUI_PATCH (
        set "PatchPick="
        for /L %%N in (1,1,!PrepatcherCount!) do if "!PrepatcherCandidate[%%N]!"=="!GUI_PATCH!" set "PatchPick=!GUI_PATCH!"
        if not defined PatchPick goto :NonInteractiveFailed
    )
    call "!EnvironmentModule!" SelectPrepatcher "!PatchPick!"
'@
    @{
        # AFAP.ps1
        SharedReleaseChecks = @'
. "$PSScriptRoot\Transfer.ps1"
. "$PSScriptRoot\Release.ps1"
. "$PSScriptRoot\ComponentPresence.ps1"
$trusted+=$script:MikoCatalog.AFAP.Hash
$knownAgents[$script:MikoCatalog.AFAP.Version]=$script:MikoCatalog.AFAP.AgentHash
'@
        OfficialRelease = '    Get-StableRelease $script:MikoCatalog.AFAP $version'
        UseKnownAgent = '    if($releaseInfo.Hash -in $trusted){return}'
        ImportArchive = 'if($Action -eq ''Import'' -and !$Archive){$Archive=$env:GUI_ARCHIVE}'
        CandidateMode = 'function Read-Candidate($path,[switch]$Package){'
        CandidateIdentity = @'
    if($meta.id -isnot [string] -or $meta.id -cne 'afap'){throw 'Invalid AFAP mod identity'}
    $meta.version=Get-MikoAgentVersion $meta.version
    if($Package -and $meta.version -notmatch $versionPattern){throw 'Invalid AFAP archive version'}
    if($Package){Confirm-AgentRelease $meta.version}
'@
        CandidateDigest = '    if($Package -and (Get-Digest $jar) -ne $knownAgents[[string]$meta.version]){throw ''Unrecognized agent hash''}'
        InvalidAgentMessage = '        if($invalid){return ''Error|Cannot load the AFAP agent. Check the installed files or turn AFAP off in Mods & agents.''}'
        SkipExisting = '    if(Test-MikoAlreadyPresent ''AFAP''){''@PRESENT'';return}'
        CheckIncoming = @'
        if(Test-MikoAlreadyPresent 'AFAP'){'@PRESENT';return}
        $incoming=Read-Candidate $stage -Package
'@
        CheckMissing = '            if($env:GUI_UPDATE_FROM){throw ''AFAP moved or was removed. Rescan before updating.''}'
        BeforeAgentInstall = '            Assert-MikoGameClosed'
        ProtectExisting = '            if($env:GUI_MISSING_ONLY -eq ''1''){''@PRESENT'';return}'
        UpdateAgent = @'
            if($env:GUI_UPDATE_FROM -and ($old.Version -ne $env:GUI_UPDATE_FROM -or $incoming.Version -ne $env:GUI_UPDATE_TO)){
                throw 'The installed or available AFAP version changed. Rescan before updating.'
            }
            if($old.Version -match '^(\d+(?:\.\d+){1,3})' -and [version]$Matches[1] -gt [version]$incoming.Version){throw 'Downgrades are not supported'}
            Assert-MikoGameClosed
            if($env:GUI_BACKUP_NAME){
                . "$PSScriptRoot\BackupPath.ps1"
                $backup=Join-Path (Get-MikoBackupPath $root Components 'AFAP-') ('mods\'+$existing[0].Name)
            }else{$backup=Join-Path $root ('afap-backup-'+[guid]::NewGuid().ToString('N'))}
'@
        # Configurator.Environment.cmd
        InvalidCache = 'set "CacheDefault=Invalid"'
        SkipDuplicateJava = 'for /L %%N in (1,1,!JavaOptionCount!) do if /I "!JavaOptionPath[%%N]!"=="%~1" exit /b 0'
        CompatibleJava = @'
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
        CheckCache = '    if not "!CacheDefault!"=="Invalid" ('
        # Configurator.Generation.cmd
        SelectProfile = @'
set "JavaProfile=compat"
if not "!MIKO_COMPAT!"=="1" for %%V in (17 27 28) do if "!JavaVersion!"=="%%V" set "JavaProfile=%%V"
if "!JavaProfile!"=="compat" (
    set "MIKO_AFAP=0"
    set "CollectorMode=default"
    if defined MIKO_GC set "CollectorMode=!MIKO_GC!"
)
'@
        CompatibilitySummary = @'
) else if "!JavaProfile!"=="compat" (
    >>"!InfoOutputFile!" echo VM tuning            : Compatibility profile
    >>"!InfoOutputFile!" echo Garbage collector    : !CollectorMode!
) else if "!JavaProfile!"=="17" (
'@
        DiagnosticOptions = 'if not "!JavaProfile!"=="compat" call :AppendJvmDiagnosticLoggingOptions'
        LoggerOptions = 'if not "!JavaProfile!"=="compat" call :AppendJvmLoggerOptions'
        LauncherWriters = @'
:SetJavaLaunchPaths
set "JavaHomeLaunch=..\!JavaPath!"
set "JavaArgFile=@..\Miko_Simple.txt"
if "!JavaPath:~1,1!"==":" set JavaArgFile="@%%~dp0Miko_Simple.txt"
set JavaArgSearch=!JavaArgFile:"=!
set "SilentJava=javaw.exe"
if not exist "!JavaPath!\bin\javaw.exe" set "SilentJava=java.exe"
if "!JavaPath:~1,1!"==":" set "JavaHomeLaunch=!JavaPath!"
if "!JavaPath:~0,2!"=="\\" set "JavaHomeLaunch=!JavaPath!"
exit /b 0
:WriteLauncherPending
call :SetJavaLaunchPaths
type nul >"!LauncherOutputFile!"
type "mikohime\RougePath">>"!LauncherOutputFile!"
if errorlevel 1 exit /b 1
>>"!LauncherOutputFile!" echo(
>>"!LauncherOutputFile!" echo "!JavaHomeLaunch!\bin\java.exe" %%MIKO_START%% !JavaArgFile!
>>"!LauncherOutputFile!" echo if errorlevel 1 if defined MIKO_START pause
call :ValidatePendingFile "!LauncherOutputFile!"
exit /b %errorlevel%

:WriteSilentLauncherPending
call :SetJavaLaunchPaths
type nul >"!SilentLauncherOutputFile!"
type "mikohime\DefaultPath">>"!SilentLauncherOutputFile!"
if errorlevel 1 exit /b 1
>>"!SilentLauncherOutputFile!" echo(
>>"!SilentLauncherOutputFile!" echo start "" "!JavaHomeLaunch!\bin\!SilentJava!" !JavaArgFile!
>>"!SilentLauncherOutputFile!" echo exit /b
call :ValidatePendingFile "!SilentLauncherOutputFile!"
exit /b %errorlevel%
'@
        CheckArgFile = 'findstr /L /C:"!JavaArgSearch!" "!LauncherOutputFile!" >nul'
        CheckSilentJava = 'find /I "!JavaHomeLaunch!\bin\!SilentJava!" "!SilentLauncherOutputFile!" >nul'
        CheckSilentArgFile = 'findstr /L /C:"!JavaArgSearch!" "!SilentLauncherOutputFile!" >nul'
        RespectGuiInstall = 'if exist ".miko-gui-install" goto :ConfiguratorLockExists'
        RecoverWriter = @'
if errorlevel 1 (
    echo Could not identify the setup process. No settings were written.
    call :ReleaseConfiguratorLock
    exit /b 1
)
if exist ".miko-gui-install" (
    call :ReleaseConfiguratorLock
    exit /b 1
)
'@
        # Configurator.Helpers.ps1
        AllowArtwork = '        $Name -notmatch ''^[A-Za-z0-9 _().-]+\.jpg$'' -or'
        RequireInternet = '    Assert-MikoInternet'
        TransferHelpers = (Read-Source "$PSScriptRoot\Transfer.ps1")
        JavaTransfer = '    Receive-MikoArchive -Uri $url -OutFile $archivePath -TimeoutSec 300'
        HideJavaProbe = '    $startInfo.CreateNoWindow = $true'
        BeforeJavaCommit = '    Assert-MikoGameClosed'
        CacheHelpers = (Read-Source "$PSScriptRoot\CacheAgent.ps1")
        CacheRelease = @'
    Assert-MikoInternet
    $release = Invoke-RestMethod -Uri $api -Headers $headers -TimeoutSec 25
'@
        CacheTransfer = '    Receive-MikoArchive -Uri $asset.browser_download_url -OutFile $archivePath'
        CacheCommit = (Read-Source "$PSScriptRoot\CacheCommit.ps1")
        AudioTransfer = '        Receive-MikoArchive -Uri $url.AbsoluteUri -OutFile $archivePath'
        BeforeAudioSetup = '        Assert-MikoGameClosed'
        BeforeAudioUpdate = '    Assert-MikoGameClosed'
        BeforeAudioRestore = '    Assert-MikoGameClosed'
        BeforeAudioRecovery = '    Assert-MikoGameClosed'
        JvmHelpers = $renderer
        RenderGuiProfile = '    $text=Set-GuiProfile $text ([IO.Path]::GetFileName($profile) -eq ''java-compat.args'')'
        ValidateGuiFlags = '    if ($major -eq ''compat'' -or $env:GUI_JVM_FLAGS) { Test-SelectedFlags $lines $major }'
        JournalFiles = @'
        if ([IO.Path]::GetFileName($entry) -match '^([0-6]\.(old|restore|replaced)|ready|draft)$') {
'@
        RecoveryHelpers = ((Read-Source "$PSScriptRoot\ReviewedSettings.ps1") + [Environment]::NewLine + 'function Restore-Configuration([int]$Written=7) {')
        LimitRecovery = @'
        if ($rows.Count -notin 5,6,7) { throw 'Incomplete journal. Backups retained.' }
        Assert-RecoveryRows $rows $Written
        for ($i=0;$i -lt $rows.Count -and $i -lt $Written;$i++) {
            if ($rows[$i] -eq '- -') { continue }
'@
        CommitReview = '    if($env:GUI_ACTION -eq ''apply''){Install-ReviewedSettings;return}'
        GetWriter = @'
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
        DetectPrepatchers = @'
    . "$PSScriptRoot\ComponentPresence.ps1"
    Get-MikoPrepatchers
'@
        VerifyCache = '        if($jar -eq ''fr-resource-cache-agent.jar'' -and !(Test-MikoCacheAgent $env:HELPER_JAR_PATH)){continue}'
        UnknownCacheVersion = '        if(!$version -and $jar -eq ''fr-resource-cache-agent.jar''){$version=''version unknown''}'
        CustomJdks = @'
            Get-SafeComponentDirectories -Patterns @('jdk-*') |
                Where-Object { $_.Name -match '^jdk-[1-9][0-9]+' -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) } |
'@
        BeforeBrowser = '            Assert-MikoInternet'
        # Configure_Me.cmd
        OpenApplication = @'
if "%~1"=="" if exist "%~dp0Mikohime.exe" (
    start "" "%~dp0Mikohime.exe"
    exit /b 0
)
'@
        InitializeGui = @'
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
        DispatchGui = '    if /i "%~1"=="--gui" goto :Gui'
        SelectCustomJava = 'if not defined JavaPath if defined JavaOptionVersion[1] call :SelectRecommendedJavaVersion "!JavaOptionVersion[1]!"'
        PickInteractivePatch = $selectPrepatcher
        ValidateRuntime = @'
if /i "%~1"=="--gui" if defined GUI_EXPECTED_JAVA if not "!JavaVersion!"=="!GUI_EXPECTED_JAVA!" (
    echo The Java version changed. Rescan the game and review your settings.
    goto :NonInteractiveFailed
)
'@
        ShowHeapUnit = '    if /i "%~1"=="--gui" set "SelectedHeapDescription=!MIKO_HEAP_MIB! MiB"'
        RequireCache = @'
if "!MIKO_RESOURCE_CACHE!"=="1" if /I not "!ResourceCacheAvailable!"=="Yes" (
    echo FR Resource Cache is missing or invalid. Repair it in Downloads or turn it off.
    goto :NonInteractiveFailed
)
if "!MIKO_RESOURCE_CACHE!"=="1" set "ResourceCacheStatus=Enabled"
'@
        PickUnattendedPatch = $selectPrepatcher
        ReviewBeforeCommit = @'
if /i "%~1"=="--gui" goto :GuiProof
:GuiCommit
'@
        CleanPending = 'call "!GenerationModule!" CleanupPendingFiles'
        GuiEntryPoints = ([Environment]::NewLine + "exit /b 0" + [Environment]::NewLine + (Read-Source "$PSScriptRoot\Bridge.cmd").TrimEnd())
    }
}
