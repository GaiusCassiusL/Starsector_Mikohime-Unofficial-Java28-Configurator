@ECHO OFF
SETLOCAL EnableExtensions DisableDelayedExpansion
TITLE Mikohime Java Configurator v1.1.5
rem @gui OpenApplication
set "NonInteractiveMode=No"
rem @gui InitializeGui
if /I "%~1"=="--non-interactive" set "NonInteractiveMode=Yes"
CD /D "%~dp0"
if not "%CD:!=%"=="%CD%" (
    echo This configurator cannot safely run from a path containing an exclamation mark.
    echo Move or rename the Starsector folder, then run the configurator again.
    exit /b 1
)
SETLOCAL EnableDelayedExpansion

REM ============================================================================
REM Constants and generated JVM arguments
REM ============================================================================

set "SharedConfigRoot=mikohime\configurator\shared"
if not exist "!SharedConfigRoot!\components.properties" set "SharedConfigRoot=%~dp0..\shared"
if not exist "!SharedConfigRoot!\components.properties" (
    echo Missing shared configurator data: components.properties
    exit /b 1
)
set "WindowsConfigRoot=!SharedConfigRoot!\..\windows"
set "HelperScript=!WindowsConfigRoot!\Configurator.Helpers.ps1"
set "UiModule=!WindowsConfigRoot!\Configurator.Ui.cmd"
set "EnvironmentModule=!WindowsConfigRoot!\Configurator.Environment.cmd"
set "GenerationModule=!WindowsConfigRoot!\Configurator.Generation.cmd"
if not exist "!HelperScript!" (
    echo Missing Windows configurator helper: !HelperScript!
    exit /b 1
)
if not exist "!UiModule!" (
    echo Missing Windows configurator module: !UiModule!
    exit /b 1
)
if not exist "!EnvironmentModule!" (
    echo Missing Windows configurator module: !EnvironmentModule!
    exit /b 1
)
if not exist "!GenerationModule!" (
    echo Missing Windows configurator module: !GenerationModule!
    exit /b 1
)
if not exist "!SharedConfigRoot!\memory-recommendations.tsv" (
    echo Missing shared configurator data: memory-recommendations.tsv
    exit /b 1
)

set "MinHeapPrefix=-Xms"
set "MaxHeapPrefix=-Xmx"
set "ThreadStackSize=-Xss4m"
set "LargePagesArgument=-XX:+UseLargePages"

for /f "usebackq eol=# tokens=1,2,* delims=|" %%A in ("!SharedConfigRoot!\memory-presets.tsv") do (
    set "HeapValue[%%A]=%%B"
    set "HeapDescription[%%A]=%%C"
)
for /f "usebackq eol=# tokens=1,* delims==" %%A in ("!SharedConfigRoot!\components.properties") do set "%%A=%%B"
for /f "usebackq eol=# tokens=1,* delims==" %%A in ("!SharedConfigRoot!\java-versions.properties") do set "%%A=%%B"

set "BaseClassPath="
for /f "usebackq eol=# delims=" %%A in ("!SharedConfigRoot!\classpath.entries") do set "BaseClassPath=!BaseClassPath!;%%A"
set "BaseClassPath=!BaseClassPath:~1!"
set "FastRenderingAgent=-javaagent:fr.agent.jar"
set "ResourceCacheAgentPrefix=-javaagent:fr-resource-cache-agent.jar=gameRoot=.,installRoot=..,cacheDir=..\\fr-resource-cache,flushDelaySeconds=30"
set "ResourceCacheAgentSuffix=,maxFileSize=1048576"
set "ResourceCacheAgentLegacy=!ResourceCacheAgentPrefix!,memoryCacheMiB=128!ResourceCacheAgentSuffix!"
set "ResourceCacheAgent=!ResourceCacheAgentLegacy!"
set "ResourceCacheDestination=starsector-core\fr-resource-cache-agent.jar"
set "Jdk27DownloadUrl=!Jdk27WindowsUrl!"
set "Jdk27Sha256=!Jdk27WindowsSha256!"
set "Jdk28DownloadUrl=!Jdk28WindowsUrl!"
set "Jdk28RuntimeVersion=!Jdk28Version:28+=28-beta+!"
set "Jdk28Sha256=!Jdk28WindowsSha256!"

rem The launcher changes into starsector-core before resolving these game paths.
set "SavesPathArgument=-Dcom.fs.starfarer.settings.paths.saves=..\\saves"
set "ScreenshotsPathArgument=-Dcom.fs.starfarer.settings.paths.screenshots=..\\screenshots"
set "ModsPathArgument=-Dcom.fs.starfarer.settings.paths.mods=..\\mods"
set "LogsPathArgument=-Dcom.fs.starfarer.settings.paths.logs=."
set "LauncherClass=com.fs.starfarer.StarfarerLauncher"

set "TransactionId=!RANDOM!_!RANDOM!_!RANDOM!"
set "LockDirectory=.configure_me.lock"
set "SimpleOutputFile=Miko_Simple.!TransactionId!.pending"
set "LauncherOutputFile=Miko_Rouge.!TransactionId!.pending"
set "SilentLauncherOutputFile=Miko_Silent.!TransactionId!.pending"
set "LoggingOutputFile=mikohime\mikohime.properties.!TransactionId!.pending"
set "InfoOutputFile=Miko_Info.!TransactionId!.pending"
set "BackgroundOutputFile=mikohime\launcher_bg.!TransactionId!.pending"
set "JavaVersionOutput=JavaVersionCheck_!TransactionId!.pending"
set "InputTransferFile=.configure_input.!TransactionId!.tmp"
set "UpdateStatusFile=.component_updates.!TransactionId!.tmp"
set "JavaOptionCount=0"
set "PrepatcherCount=0"

call "!UiModule!" InitializeColors
call "!GenerationModule!" ValidateInstallation
if errorlevel 1 exit /b 1
call "!GenerationModule!" CheckWriteAccess
if errorlevel 1 exit /b 1
call "!GenerationModule!" AcquireConfiguratorLock
if errorlevel 1 exit /b 1
set "CachedHeapMiB="
set "NeedDetection=1"
set "AfapViewKey="
set "ConsoleOnly="
if /I "%~1"=="--console" set "ConsoleOnly=1"
if /I "!NonInteractiveMode!"=="Yes" (
    call "!EnvironmentModule!" RefreshEnvironment
    if errorlevel 1 goto :NonInteractiveFailed
    rem @gui DispatchGui
    goto :RunNonInteractive
)

REM ============================================================================
REM Main menu and configuration workflow
REM ============================================================================
:MainMenu
cls
call "!UiModule!" PrintHeader
set "PendingHome="
if not defined ResetToEditor if not defined ConsoleOnly if not defined CachedHeapMiB (
    set "PendingHome=.miko-home.!TransactionId!"
    start "" /b powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\Home.ps1" -Pending
)
if defined ConsoleOnly (
    echo 1. Recommended settings    2. Advanced setup
    echo J. Get mods and Java    G. Background    X. Exit
)
if defined NeedDetection (
    echo Checking Java and installed components in the background...
    call "!EnvironmentModule!" RefreshEnvironment
    if errorlevel 1 (
        set "SetupBlocked=memory"
        set "SetupSummary=Component detection failed"
        set "SetupDetails=Close the configurator and retry."
        set "SetupHint=No changes were made."
        if defined PendingHome call :FinishHome
        goto :ExitConfigurator
    )
    set "NeedDetection="
)
for %%K in (MIKO_INITIAL_MIB MIKO_PRETOUCH ManualHeap HeapEvidence RuntimeChecked SetupBlocked BackgroundSource) do set "%%K="
set "MIKO_MEMORY_MODE=balanced"
set "MIKO_ASYNC=1"
set "MIKO_DIAGNOSTICS=0"
set "MIKO_GC=shenandoah"
set "MIKO_AFAP=auto"
set "MIKO_AFAP_FOLDER="
call :SetRecommendedDefaults
if defined PendingHome if exist "!PendingHome!.choice" (
    call :FinishHome
    goto :ExitConfigurator
)
call :ReadAfapView
set "SetupSummary=Java !JavaVersion!   /   !SelectedHeapMiB! MiB maximum"
set "SetupDetails=!JavaPath!   -   Automatic CPU settings. Installed enhancements will be enabled."
if "!JavaVersion!"=="28" set "SetupDetails=!JavaPath!   -   Balanced memory and installed enhancements."
set "SetupHint=Applies recommended settings and verified installed components."
if defined HeapEvidence if not "!HeapEvidence:INSUFFICIENT RAM=!"=="!HeapEvidence!" set "SetupBlocked=memory"
if defined HeapEvidence if not "!HeapEvidence:fallback=!"=="!HeapEvidence!" set "SetupBlocked=memory"
if defined SafeHeapMiB if !SelectedHeapMiB! GTR !SafeHeapMiB! set "SetupBlocked=memory"
if defined SetupBlocked (
    set "SetupSummary=Check available memory"
    set "SetupDetails=The automatic memory budget could not be confirmed."
    set "SetupHint=Free some memory or choose a manual limit in Advanced setup."
)
if not defined JavaPath (
    set "SetupBlocked=java"
    set "SetupSummary=Java is required"
    set "SetupDetails=Install Java !Jdk28Version! or choose a local Java folder in Advanced setup."
    set "SetupHint=You will be asked before downloading anything."
)
if defined ResetToEditor (
    set "ResetToEditor="
    goto :Advanced
)
if defined ConsoleOnly goto :ConsoleHome
if defined PendingHome (
    call :FinishHome
) else (
    powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\Home.ps1"
    set "HomeAction=!errorlevel!"
)
if "!HomeAction!"=="10" goto :Quick
if "!HomeAction!"=="20" goto :Advanced
if "!HomeAction!"=="30" goto :Tools
if "!HomeAction!"=="40" goto :Art
if "!HomeAction!"=="50" goto :ExitConfigurator
if "!HomeAction!"=="60" goto :InstallJava

goto :ConsoleHome

REM Cache display state only. Review and generation always revalidate the agent.
:ReadAfapView
set "ViewKey=!JavaVersion!;!FastRenderingStatus!;!FastRenderingAgent!;!MIKO_AFAP!;!MIKO_AFAP_FOLDER!"
if "!ViewKey!"=="!AfapViewKey!" (
    set "AfapState=!ViewState!"
    set "AfapMessage=!ViewMessage!"
    set "AfapFolder=!ViewFolder!"
    exit /b 0
)
call "!GenerationModule!" ResolveAfap
set "AfapViewKey=!ViewKey!"
set "ViewState=!AfapState!"
set "ViewMessage=!AfapMessage!"
set "ViewFolder=!AfapFolder!"
exit /b 0

:FinishHome
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\Home.ps1" -Publish
set "HomeAction=!errorlevel!"
for %%S in (ready pid choice) do del /q "!PendingHome!.%%S" 2>nul
set "PendingHome="
exit /b 0

:ConsoleHome
echo(
echo !SetupSummary!
echo !SetupDetails!
echo !SetupHint!
echo AFAP: !AfapMessage!
echo(
if not defined SetupBlocked echo 1. Apply recommended settings
if "!SetupBlocked!"=="java" echo 1. Choose a Java download
if "!SetupBlocked!"=="memory" echo 1. Review memory settings
echo 2. Advanced setup
echo(
echo J. Get mods and Java    G. Background    X. Exit
choice /c 12JGX /n /m "Select an option: "
if errorlevel 5 goto :ExitConfigurator
if errorlevel 4 goto :Art
if errorlevel 3 goto :Tools
if errorlevel 2 goto :Advanced
if not errorlevel 1 goto :ExitConfigurator
:Quick
if "!SetupBlocked!"=="java" goto :InstallJava
if defined SetupBlocked goto :Advanced
if "!AfapState!"=="Error" goto :Advanced

echo Applying recommended settings...
goto :ApplyReviewedConfiguration

:InstallJava
call "!UiModule!" InstallJavaMenu
set "NeedDetection=1"
goto :MainMenu
:Tools
call :ManageComponents
goto :MainMenu
:Art
call "!UiModule!" BackgroundMenu
goto :MainMenu


:SetHeapRecommendation
rem Reuse a recommendation when revisiting the menu. RefreshEnvironment invalidates this cache.
set "HeapEvidence="
if "!JavaVersion!"=="28" (
    if defined CachedHeapMiB if /I "!CachedHeapPath!"=="!JavaPath!" (
        set "RecommendedHeapMiB=!CachedHeapMiB!"
        set "HeapEvidence=!CachedHeapEvidence!"
        set "RecommendedHeapDescription=!CachedHeapMiB! MiB - !CachedHeapEvidence!"
        exit /b 0
    )
    if defined PendingHome if exist "!PendingHome!.choice" exit /b 1
    if /I not "!NonInteractiveMode!"=="Yes" echo Calculating memory recommendation for enabled mods...
    set HeapCommand="!SharedConfigRoot!\java28\Heap.java"
    if exist "!SharedConfigRoot!\java28\heap.jar" set HeapCommand=-jar "!SharedConfigRoot!\java28\heap.jar"
    set "RecommendedHeapMiB=2048"
    set "HeapEvidence=automatic estimate unavailable - conservative fallback"
    for /f "tokens=1,* delims=|" %%A in ('""!JavaPath!\bin\java.exe" -Xmx128m !HeapCommand! 2^>nul"') do (
        if not "%%B"=="" (
            call "!GenerationModule!" ValidatePositiveInteger "%%A"
            if not errorlevel 1 (
                set "RecommendedHeapMiB=%%A"
                set "HeapEvidence=%%B"
                set "CachedHeapPath=!JavaPath!"
                set "CachedHeapMiB=%%A"
                set "CachedHeapEvidence=%%B"
            )
        )
    )
    set "RecommendedHeapDescription=!RecommendedHeapMiB! MiB - !HeapEvidence!"
    exit /b 0
)
set "RecommendedHeapMiB="
set "RecommendedHeapDescription="
set "RecommendationMemoryMiB=0"
if defined PhysicalMemoryMiB set "RecommendationMemoryMiB=!PhysicalMemoryMiB!"
for /f "usebackq eol=# tokens=1,2,* delims=|" %%A in ("!SharedConfigRoot!\memory-recommendations.tsv") do (
    if !RecommendationMemoryMiB! GEQ %%A (
        set "RecommendedHeapMiB=%%B"
        set "RecommendedHeapDescription=%%C"
    )
)
if not defined RecommendedHeapMiB exit /b 1
exit /b 0

:SetRecommendedDefaults
call "!UiModule!" ResetSelections
for /L %%N in (1,1,!JavaOptionCount!) do if not defined JavaPath if "!JavaOptionLabel[%%N]!"=="!Jdk28Version!" (
    set "JavaPath=!JavaOptionPath[%%N]!"
    set "JavaVersion=28"
)
if not defined JavaPath call :SelectRecommendedJavaVersion "28"
if not defined JavaPath call :SelectRecommendedJavaVersion "27"
if not defined JavaPath call :SelectRecommendedJavaVersion "17"
rem @gui SelectCustomJava
call :SetHeapRecommendation
set "SelectedHeapMiB=!RecommendedHeapMiB!"
set "SelectedHeapDescription=!RecommendedHeapDescription!"
if !LogicalProcessorCount! LEQ 4 set "LowCoreMode=Yes"
call :EnableRecommendedEnhancements
exit /b 0

:EnableRecommendedEnhancements
if /I "!FastRenderingAvailable!"=="Yes" set "FastRenderingStatus=Enabled"
if /I "!FastRenderingStatus!"=="Enabled" if /I "!ResourceCacheAvailable!"=="Yes" set "ResourceCacheStatus=Enabled"
if !PrepatcherCount! GTR 0 (
    rem @gui-replace PickInteractivePatch
    call "!EnvironmentModule!" SelectPrepatcher "!PrepatcherCandidate[1]!"
    rem @endgui
    set "PrepatcherStatus=Enabled"
)
exit /b 0

:SelectRecommendedJavaVersion
for /L %%N in (1,1,!JavaOptionCount!) do if not defined JavaPath if "!JavaOptionVersion[%%N]!"=="%~1" (
    set "JavaPath=!JavaOptionPath[%%N]!"
    set "JavaVersion=!JavaOptionVersion[%%N]!"
)
exit /b 0

:ManageComponents
:ManageComponentsAgain
cls
call "!UiModule!" PrintHeader
echo Manage Java and optional components
echo --------------------------------------------------------------------------
echo Java 27 or 28     : !ModernJavaAvailable!
call "!UiModule!" PrintComponentStatus "Management"
echo(
echo J. Download and install Java
echo R. Download and install Fast Rendering resource cache
echo U. Check installed component versions
echo D. Get missing mods - Fast Rendering, Resource Cache, Prepatcher, VRAM Optimizer
echo A. Manage OpenAL Soft audio add-on
echo F. AFAP startup cache - download, update, import ZIP or manage settings
echo X. Back to the main menu
echo H. Help
choice /c JRUDAXHF /n /m "Select an option: "
if "!errorlevel!"=="8" (
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\AFAP.ps1" -Action Manage
    set "AfapViewKey="
    if errorlevel 1 pause
    goto :ManageComponentsAgain
)
if errorlevel 7 (
    echo(
    echo Optional components are not required to create a working launcher.
    echo Install only the enhancements you want, then return to configuration.
    pause
    goto :ManageComponentsAgain
)
if errorlevel 6 exit /b 0
if errorlevel 5 (
    call "!UiModule!" ManageOpenAlAddon
    set "OpenAlMenuResult=!errorlevel!"
    call "!EnvironmentModule!" RefreshEnvironment
    if "!OpenAlMenuResult!"=="2" exit /b 0
    goto :ManageComponentsAgain
)
if errorlevel 4 (
    call "!UiModule!" ChooseComponentDownload
    call "!EnvironmentModule!" RefreshEnvironment
    goto :ManageComponentsAgain
)
if errorlevel 3 (
    call "!UiModule!" CheckComponentUpdates
    goto :ManageComponentsAgain
)
if errorlevel 2 (
    call "!UiModule!" InstallResourceCache
    call "!EnvironmentModule!" RefreshEnvironment
    goto :ManageComponentsAgain
)
call "!UiModule!" InstallJavaMenu
call "!EnvironmentModule!" RefreshEnvironment
goto :ManageComponentsAgain

:Advanced
if not defined JavaPath (
    call :ChooseJava
    if errorlevel 1 goto :MainMenu
    call :SetHeapRecommendation
    set "SelectedHeapMiB=!RecommendedHeapMiB!"
    set "SelectedHeapDescription=!RecommendedHeapDescription!"
)
cls
call "!UiModule!" PrintHeader
call :ReadAfapView
echo ADVANCED SETUP    /    Start with recommendations, then change any setting.
echo(
echo 1. Java                 !JavaPath! ^(Java !JavaVersion!^)
echo 2. Maximum heap         !SelectedHeapMiB! MiB
if defined HeapEvidence if "!JavaVersion!"=="28" echo    !HeapEvidence!
echo 3. Rendering            !FastRenderingStatus!    Cache: !ResourceCacheStatus!
echo 4. Prepatcher           !PrepatcherStatus!
echo 5. Low-core CPU mode    !LowCoreMode!    Older CPU: !OldCpuMode!
echo 6. Windows Large Pages  !LargePagesEnabled!
echo 7. Logging              !LoggingMode!
set "Keys=1234567SRX"
if "!JavaVersion!"=="28" (
    set "Keys=1234567SRX8LDGA"
    echo A. AFAP startup cache   !AfapMessage!
    echo G. Garbage collector    !MIKO_GC!
    echo 8. Starting heap        !MIKO_MEMORY_MODE!
    if "!MIKO_ASYNC!"=="1" (echo L. Async logging        On) else echo L. Async logging        Off
    if "!MIKO_DIAGNOSTICS!"=="1" (echo D. Diagnostics          On) else echo D. Diagnostics          Off
)
echo(
echo S. Review and save    R. Reset to defaults    X. Discard and return
choice /c !Keys! /n /m "Edit an option: "
set "Pick=!errorlevel!"
if "!Pick!"=="8" goto :ReviewConfiguration
if "!Pick!"=="9" goto :ResetAdvanced
if "!Pick!"=="10" goto :MainMenu
if "!Pick!"=="11" goto :StartHeap
if "!Pick!"=="14" goto :Collector
if "!Pick!"=="15" goto :AfapMenu
if "!Pick!"=="12" (
    set /a MIKO_ASYNC=1-MIKO_ASYNC >nul
    goto :Advanced
)
if "!Pick!"=="13" (
    set /a MIKO_DIAGNOSTICS=1-MIKO_DIAGNOSTICS >nul
    goto :Advanced
)
if "!Pick!"=="1" (
    call :ChooseJava
    if errorlevel 2 goto :MainMenu
    if errorlevel 1 goto :Advanced
    call :SetHeapRecommendation
    if not defined ManualHeap (
        set "SelectedHeapMiB=!RecommendedHeapMiB!"
        set "SelectedHeapDescription=!RecommendedHeapDescription!"
    )
    goto :Advanced
)
if "!Pick!"=="2" (
    call :ChooseMemory
    if errorlevel 2 goto :MainMenu
    if not errorlevel 1 set "ManualHeap=1"
    goto :Advanced
)
if "!Pick!"=="3" call "!UiModule!" ChooseRendering
if "!Pick!"=="4" (
    if "!PrepatcherCount!"=="0" (
        echo Prepatcher is missing. Use Get mods and Java, then D.
        pause
        goto :Advanced
    )
    call "!UiModule!" ResolvePrepatcherSelection
)
if "!Pick!"=="5" call "!UiModule!" ChooseCpuSettings
if "!Pick!"=="6" call "!UiModule!" ChooseSystemSettings
if "!Pick!"=="7" call "!UiModule!" ChooseLogging
if errorlevel 2 goto :MainMenu
goto :Advanced

:ResetAdvanced
set "ResetToEditor=1"
goto :MainMenu

:StartHeap
echo(
echo 1. Balanced      Start at 25 percent, minimum 512 MiB
echo 2. Efficient     Start at 12.5 percent, minimum 512 MiB
echo 3. Performance   Commit and touch the full heap at startup
choice /c 123B /n /m "Select 1-3 or B to go back: "
if errorlevel 4 goto :Advanced
if errorlevel 3 (set "MIKO_MEMORY_MODE=performance") else if errorlevel 2 (set "MIKO_MEMORY_MODE=efficient") else set "MIKO_MEMORY_MODE=balanced"
goto :Advanced

:AfapMenu
echo(
echo AFAP - !AfapMessage!
echo Requires modern Fast Rendering. Changing Java or JVM flags can rebuild the cache.
echo 0. Disable for this launcher
set "AfapChoices=0"
set "AfapCount=0"
for /f "usebackq delims=" %%F in (`powershell.exe -NoProfile -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\AFAP.ps1" -Action List`) do (
    if !AfapCount! LSS 9 (
        set /a AfapCount+=1 >nul
        set "AfapCandidate[!AfapCount!]=%%F"
        set "AfapChoices=!AfapChoices!!AfapCount!"
        echo !AfapCount!. Use %%F
    )
)
echo M. Install or manage AFAP settings now    X. Back
choice /c !AfapChoices!MX /n /m "Choose: "
set /a AfapPick=!errorlevel!-1 >nul
if "!AfapPick!"=="0" (
    set "MIKO_AFAP=0"
    set "MIKO_AFAP_FOLDER="
    goto :Advanced
)
if !AfapPick! GEQ 1 if !AfapPick! LEQ !AfapCount! (
    for %%N in (!AfapPick!) do set "MIKO_AFAP_FOLDER=!AfapCandidate[%%N]!"
    set "MIKO_AFAP=1"
    goto :Advanced
)
set /a AfapCount+=1 >nul
if "!AfapPick!"=="!AfapCount!" (
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\AFAP.ps1" -Action Manage
    set "AfapViewKey="
    if errorlevel 1 pause
    goto :AfapMenu
)
goto :Advanced

:Collector
echo(
echo 1. G1
echo 2. ZGC         Experimental, monitor memory and CPU usage
echo 3. Shenandoah  Recommended default
choice /c 123B /n /m "Select 1-3 or B to go back: "
if errorlevel 4 goto :Advanced
if errorlevel 3 (set "MIKO_GC=shenandoah") else if errorlevel 2 (set "MIKO_GC=zgc") else set "MIKO_GC=g1"
goto :Advanced

:ReviewConfiguration
call "!GenerationModule!" ResolveAfap
if "!AfapState!"=="Error" (
    echo AFAP: !AfapMessage!
    pause
    goto :Advanced
)
call "!GenerationModule!" NormalizeSelections
if errorlevel 1 goto :ConfigurationBuildFailed
call "!GenerationModule!" WriteInfoPending
if errorlevel 1 goto :ConfigurationBuildFailed
cls
call "!UiModule!" PrintHeader
echo Review launcher settings
type "!InfoOutputFile!"
call "!GenerationModule!" CleanupPendingFiles
if "!JavaVersion!"=="28" if "!MIKO_DIAGNOSTICS!"=="0" echo Diagnostics          : Off
if "!JavaVersion!"=="28" if !SelectedHeapMiB! GTR !RecommendedHeapMiB! echo Warning: above the suggested !RecommendedHeapMiB! MiB heap.
if "!JavaVersion!"=="28" if defined HeapEvidence echo !HeapEvidence!
choice /c YBX /n /m "Y. Save    B. Edit    X. Discard: "
if errorlevel 3 goto :MainMenu
if errorlevel 2 goto :Advanced
if not errorlevel 1 goto :MainMenu
goto :ApplyReviewedConfiguration


:ApplyReviewedConfiguration
rem Regenerate the complete pending set from the reviewed selections before replacing any files.
call "!GenerationModule!" BuildPendingFiles
if errorlevel 1 goto :ConfigurationBuildFailed
call "!GenerationModule!" CommitGeneratedFiles
if errorlevel 1 goto :ConfigurationCommitFailed
goto :ConfigurationComplete

:RunNonInteractive
call "!UiModule!" ResetSelections
if not defined MIKO_JAVA (
    echo MIKO_JAVA must name a Java folder beside starsector.exe.
    goto :NonInteractiveFailed
)
set "JavaPath=!MIKO_JAVA!"
if not exist "!JavaPath!\bin\java.exe" (
    echo MIKO_JAVA does not contain bin\java.exe: !JavaPath!
    goto :NonInteractiveFailed
)
if defined MIKO_JAVA_VERSION (
    set "JavaVersion=!MIKO_JAVA_VERSION!"
) else (
    call "!EnvironmentModule!" GetJavaMajor "!JavaPath!" JavaVersion
    if errorlevel 1 goto :NonInteractiveFailed
)
rem @gui ValidateRuntime
call "!EnvironmentModule!" IsSupportedJavaMajor "!JavaVersion!"
if errorlevel 1 goto :NonInteractiveFailed
if not defined MIKO_HEAP_MIB (
    call :SetHeapRecommendation
    set "SelectedHeapMiB=!RecommendedHeapMiB!"
    set "SelectedHeapDescription=!RecommendedHeapDescription!"
) else (
    call "!GenerationModule!" ValidatePositiveInteger "!MIKO_HEAP_MIB!"
    if errorlevel 1 goto :NonInteractiveFailed
    if !MIKO_HEAP_MIB! LSS 512 goto :NonInteractiveFailed
    if !MIKO_HEAP_MIB! GTR 1048576 goto :NonInteractiveFailed
    set "SelectedHeapMiB=!MIKO_HEAP_MIB!"
    set "SelectedHeapDescription=!MIKO_HEAP_MIB! MB (non-interactive)"
rem @gui ShowHeapUnit
)
if "!MIKO_FAST_RENDERING!"=="1" if /I "!FastRenderingAvailable!"=="Yes" set "FastRenderingStatus=Enabled"
rem @gui-replace RequireCache
if "!MIKO_RESOURCE_CACHE!"=="1" if /I "!ResourceCacheAvailable!"=="Yes" set "ResourceCacheStatus=Enabled"
rem @endgui
if "!MIKO_PREPATCHER!"=="1" if !PrepatcherCount! GTR 0 (
    rem @gui-replace PickUnattendedPatch
    call "!EnvironmentModule!" SelectPrepatcher "!PrepatcherCandidate[1]!"
    rem @endgui
    set "PrepatcherStatus=Enabled"
)
if "!MIKO_LOW_CORE!"=="1" set "LowCoreMode=Yes"
if "!MIKO_OLD_CPU!"=="1" set "OldCpuMode=Yes"
if "!MIKO_LARGE_PAGES!"=="1" set "LargePagesEnabled=Yes"
if defined MIKO_LOGGING set "LoggingMode=!MIKO_LOGGING!"
set "BackgroundSource="
set "BackgroundLabel="
if /I "!MIKO_BACKGROUND!"=="default" (
    set "BackgroundSource=mikohime\bg\default_bg.jpg"
    set "BackgroundLabel=Default Mikohime 25+"
)
if /I "!MIKO_BACKGROUND!"=="pather" (
    set "BackgroundSource=mikohime\bg\pather_bg.jpg"
    set "BackgroundLabel=Mikosector"
)
if /I "!MIKO_BACKGROUND!"=="mimikko" (
    set "BackgroundSource=mikohime\bg\mimikko_bg.jpg"
    set "BackgroundLabel=Mimikko"
)
if /I "!MIKO_BACKGROUND!"=="gamma" (
    set "BackgroundSource=mikohime\bg\gamma_bg.jpg"
    set "BackgroundLabel=Gamma"
)
if /I "!MIKO_BACKGROUND!"=="toadsector" (
    set "BackgroundSource=mikohime\bg\toadsector.jpg"
    set "BackgroundLabel=Toadsector"
)
if /I "!MIKO_BACKGROUND:~0,7!"=="custom:" (
    set "BackgroundFileName=!MIKO_BACKGROUND:~7!"
    set "HELPER_BACKGROUND_NAME=!BackgroundFileName!"
    set "HELPER_BACKGROUND_DIRECTORY=%CD%\mikohime\bg"
    powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action ValidateCustomBackgroundName >nul
    if errorlevel 1 goto :NonInteractiveFailed
    set "BackgroundSource=mikohime\bg\!BackgroundFileName!"
    set "BackgroundLabel=Custom (!BackgroundFileName!)"
)
if defined MIKO_BACKGROUND if not defined BackgroundSource goto :NonInteractiveFailed
call "!GenerationModule!" BuildPendingFiles
if errorlevel 1 goto :NonInteractiveFailed
rem The GUI needs the same generation path for Review and Apply. Only Apply reaches the commit.
rem @gui ReviewBeforeCommit
call "!GenerationModule!" CommitGeneratedFiles
if errorlevel 1 goto :NonInteractiveFailed
rem @gui CleanPending
call "!GenerationModule!" ReleaseConfiguratorLock
exit /b 0

:NonInteractiveFailed
call "!GenerationModule!" CleanupPendingFiles
call "!GenerationModule!" ReleaseConfiguratorLock
exit /b 1

:ConfigurationBuildFailed
call "!GenerationModule!" CleanupPendingFiles
echo(
echo !ColorRed!Unable to build or validate the pending configuration.!ColorReset!
echo Existing configuration files were not replaced.
echo Check the installation files, free disk space, and folder permissions.
pause
goto :MainMenu

:ConfigurationCommitFailed
call "!GenerationModule!" CleanupPendingFiles
echo(
echo !ColorRed!Unable to install the new configuration.!ColorReset!
echo Previous files were restored where possible.
echo Check free disk space and folder permissions before trying again.
pause
goto :MainMenu

:ConfigurationComplete
cls
call "!UiModule!" PrintHeader
echo !ColorGreen!Configuration completed successfully.!ColorReset!
echo(
echo Created or updated:
echo   Miko_Simple.txt
echo   Miko_Rouge.bat
echo   Miko_Silent.bat
echo   Miko_Info.txt
echo   mikohime\mikohime.properties
echo(
echo Launch Starsector with Miko_Rouge.bat, or use Miko_Silent.bat without a terminal window.
echo Administrator access is only needed when Windows protects the installation folder.
echo(
echo X. Return to the main menu
echo E. Exit
choice /c XE /n /m "Select an option: "
if errorlevel 2 goto :ExitConfigurator
set "NeedDetection=1"
goto :MainMenu

:ExitConfigurator
call "!UiModule!" CleanupJdkInstallation
call "!UiModule!" CleanupResourceCacheInstallation
call "!GenerationModule!" CleanupPendingFiles
del /Q "!UpdateStatusFile!" 2>nul
call "!GenerationModule!" ReleaseConfiguratorLock
exit /b 0

REM ============================================================================
REM Main workflow input routines requiring local delayed-expansion control
REM ============================================================================

:ChooseJava
:ChooseJavaAgain
cls
call "!UiModule!" PrintHeader
echo Java
echo --------------------------------------------------------------------------
set "DisplayedJavaOptionCount=0"
if "!JavaOptionCount!"=="0" (
    echo No supported Java installations were detected automatically.
) else (
    set "DisplayedJavaOptionCount=!JavaOptionCount!"
    if !DisplayedJavaOptionCount! GTR 9 set "DisplayedJavaOptionCount=9"
    for /L %%N in (1,1,!DisplayedJavaOptionCount!) do (
        echo %%N. !JavaOptionDescription[%%N]! - !JavaOptionPath[%%N]!
    )
    if !JavaOptionCount! GTR 9 echo Additional installations are available through the custom-folder option.
)
echo C. Specify a Java folder manually
echo X. Cancel and return to the main menu
echo(
echo B. Back to advanced setup
choice /c 123456789CXB /n /m "Select an option: "
set "MenuChoice=!errorlevel!"
if "!MenuChoice!"=="12" exit /b 1
if "!MenuChoice!"=="11" exit /b 2
if "!MenuChoice!"=="10" goto :ChooseCustomJava
if !MenuChoice! GTR !DisplayedJavaOptionCount! (
    echo !ColorYellow!Invalid selection.!ColorReset!
    pause
    goto :ChooseJavaAgain
)
set "JavaPath=!JavaOptionPath[%MenuChoice%]!"
set "JavaVersion=!JavaOptionVersion[%MenuChoice%]!"
exit /b 0

:ChooseCustomJava
cls
call "!UiModule!" PrintHeader
echo Custom Java folder
echo --------------------------------------------------------------------------
echo Type one folder name located directly inside the Starsector folder, then
echo press Enter. Do not enter a full path. Enter X to cancel.
echo(
set "CustomJavaPath="
setlocal DisableDelayedExpansion
set "CustomJavaInput="
set /p "CustomJavaInput=Folder name: "
> "%InputTransferFile%" set CustomJavaInput 2>nul
endlocal
set "UnsafeInputFound=No"
set "HELPER_INPUT_PATH=!CD!\!InputTransferFile!"
for /f %%U in ('powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action TestUnsafeInput 2^>nul') do set "UnsafeInputFound=%%U"
if /I "!UnsafeInputFound!"=="Yes" (
    del /Q "!InputTransferFile!" 2>nul
    goto :UnsafeCustomJava
)
for /f "usebackq tokens=1,* delims==" %%A in ("!InputTransferFile!") do if /I "%%A"=="CustomJavaInput" set "CustomJavaPath=%%B"
del /Q "!InputTransferFile!" 2>nul
if /I "!CustomJavaPath!"=="X" exit /b 2
if not defined CustomJavaPath goto :InvalidCustomJava
if "!CustomJavaPath!"=="." goto :InvalidCustomJava
if "!CustomJavaPath!"==".." goto :InvalidCustomJava
if not "!CustomJavaPath:\=!"=="!CustomJavaPath!" goto :InvalidCustomJava
if not "!CustomJavaPath:/=!"=="!CustomJavaPath!" goto :InvalidCustomJava
if not "!CustomJavaPath::=!"=="!CustomJavaPath!" goto :InvalidCustomJava
if not exist "!CustomJavaPath!\bin\java.exe" goto :InvalidCustomJava
call "!EnvironmentModule!" GetJavaMajor "!CustomJavaPath!" DetectedCustomJavaMajor
if errorlevel 1 (
    echo Unable to run "!CustomJavaPath!\bin\java.exe" and determine its version.
    pause
    goto :ChooseCustomJava
)
call "!EnvironmentModule!" IsSupportedJavaMajor "!DetectedCustomJavaMajor!"
if errorlevel 1 (
    echo Java !DetectedCustomJavaMajor! is not supported by this configurator.
    echo Supported versions: Java 17, Java 27, and Java 28.
    pause
    goto :ChooseCustomJava
)
set "JavaPath=!CustomJavaPath!"
set "JavaVersion=!DetectedCustomJavaMajor!"
exit /b 0

:InvalidCustomJava
echo !ColorYellow!Invalid Java folder.!ColorReset!
echo Use one immediate folder name containing bin\java.exe.
pause
goto :ChooseCustomJava

:UnsafeCustomJava
echo !ColorYellow!Folder names containing CMD metacharacters are not supported.!ColorReset!
echo Rename the Java folder or choose another installation.
pause
goto :ChooseCustomJava

:ChooseMemory
:ChooseMemoryAgain
if "!JavaVersion!"=="28" call :SetHeapRecommendation
cls
call "!UiModule!" PrintHeader
echo Memory
echo --------------------------------------------------------------------------
if defined PhysicalMemoryMiB (
    echo Detected physical memory: approximately !PhysicalMemoryGiB! GB
) else (
    echo Physical memory could not be detected.
)
echo(
for /L %%N in (1,1,6) do call "!UiModule!" PrintHeapPreset "%%N" "%%N"
echo C. Enter a custom amount
echo A. Advanced memory options ^(11-26 GB^)
echo B. Back
echo X. Cancel and return to the main menu
echo(
if "!JavaVersion!"=="28" (
    echo R. !RecommendedHeapDescription!
    choice /c 123456CABXR /n /m "Select an option: "
) else choice /c 123456CABX /n /m "Select an option: "
set "MenuChoice=!errorlevel!"
if "!MenuChoice!"=="11" (
    set "SelectedHeapMiB=!RecommendedHeapMiB!"
    set "SelectedHeapDescription=!RecommendedHeapDescription!"
    call :ConfirmMemorySelection
    if errorlevel 1 goto :ChooseMemoryAgain
    exit /b 0
)
if "!MenuChoice!"=="10" exit /b 2
if "!MenuChoice!"=="9" exit /b 1
if "!MenuChoice!"=="8" goto :ChooseAdvancedMemory
if "!MenuChoice!"=="7" goto :ChooseCustomMemory
call :SetHeapSelection "!MenuChoice!"
call :ConfirmMemorySelection
if errorlevel 1 goto :ChooseMemoryAgain
exit /b 0

:ChooseCustomMemory
echo(
echo Type the memory limit in MB, from 512 through 1048576, then press Enter.
echo Enter B to return to the memory menu.
set "CustomHeapMiB="
setlocal DisableDelayedExpansion
set "CustomHeapInput="
set /p "CustomHeapInput=Memory in MB: "
> "%InputTransferFile%" set CustomHeapInput 2>nul
endlocal
set "UnsafeInputFound=No"
set "HELPER_INPUT_PATH=!CD!\!InputTransferFile!"
for /f %%U in ('powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action TestUnsafeInput 2^>nul') do set "UnsafeInputFound=%%U"
if /I "!UnsafeInputFound!"=="Yes" (
    del /Q "!InputTransferFile!" 2>nul
    goto :InvalidCustomMemory
)
for /f "usebackq tokens=1,* delims==" %%A in ("!InputTransferFile!") do if /I "%%A"=="CustomHeapInput" set "CustomHeapMiB=%%B"
del /Q "!InputTransferFile!" 2>nul
if /I "!CustomHeapMiB!"=="B" goto :ChooseMemoryAgain
call "!GenerationModule!" ValidatePositiveInteger "!CustomHeapMiB!"
if errorlevel 1 goto :InvalidCustomMemory
if !CustomHeapMiB! LSS 512 goto :InvalidCustomMemory
if !CustomHeapMiB! GTR 1048576 goto :InvalidCustomMemory
set "SelectedHeapMiB=!CustomHeapMiB!"
set "SelectedHeapDescription=!CustomHeapMiB! MB (custom)"
call :ConfirmMemorySelection
if errorlevel 1 goto :ChooseMemoryAgain
exit /b 0

:InvalidCustomMemory
echo !ColorYellow!Invalid memory amount. Enter a whole number from 512 through 1048576.!ColorReset!
pause
goto :ChooseCustomMemory

:ChooseAdvancedMemory
cls
call "!UiModule!" PrintHeader
echo Advanced memory
echo --------------------------------------------------------------------------
echo These settings are intended for unusually large mod lists and systems
echo with substantially more physical RAM than the selected heap.
echo(
call "!UiModule!" PrintHeapPreset "1" "11"
call "!UiModule!" PrintHeapPreset "2" "12"
call "!UiModule!" PrintHeapPreset "3" "13"
call "!UiModule!" PrintHeapPreset "4" "14"
echo E. Extreme memory options ^(64/128 GB; not recommended^)
echo B. Back
echo X. Cancel and return to the main menu
echo(
choice /c 1234EBX /n /m "Select an option: "
set "MenuChoice=!errorlevel!"
if "!MenuChoice!"=="7" exit /b 2
if "!MenuChoice!"=="6" goto :ChooseMemoryAgain
if "!MenuChoice!"=="5" goto :ChooseExtremeMemory
set /a "HeapIndex=MenuChoice+10"
call :SetHeapSelection "!HeapIndex!"
call :ConfirmMemorySelection
if errorlevel 1 goto :ChooseAdvancedMemory
exit /b 0

:ChooseExtremeMemory
cls
call "!UiModule!" PrintHeader
echo Extreme memory
echo --------------------------------------------------------------------------
echo !ColorYellow!WARNING: These heap sizes are unnecessary for almost all Starsector setups.!ColorReset!
echo They require substantially more physical RAM than the selected heap and
echo may reduce performance by increasing garbage-collection work.
echo(
call "!UiModule!" PrintHeapPreset "1" "15"
call "!UiModule!" PrintHeapPreset "2" "16"
echo B. Back
echo X. Cancel and return to the main menu
choice /c 12BX /n /m "Select an option: "
if errorlevel 4 exit /b 2
if errorlevel 3 goto :ChooseAdvancedMemory
set "MenuChoice=!errorlevel!"
set /a "HeapIndex=MenuChoice+14"
call :SetHeapSelection "!HeapIndex!"
call :ConfirmMemorySelection
if errorlevel 1 goto :ChooseExtremeMemory
exit /b 0

:SetHeapSelection
set "SelectedHeapMiB=!HeapValue[%~1]!"
set "SelectedHeapDescription=!HeapDescription[%~1]!"
exit /b 0

:ConfirmMemorySelection
if not defined PhysicalMemoryMiB exit /b 0
if not defined SafeHeapMiB exit /b 0
if !SelectedHeapMiB! LEQ !SafeHeapMiB! exit /b 0
echo(
echo !ColorYellow!WARNING: The selected heap is !SelectedHeapMiB! MB. The recommended maximum
echo for this system is !SafeHeapMiB! MB ^(75%% of !PhysicalMemoryMiB! MB physical RAM^).
echo Windows, JVM native memory, mods, and other programs need the remaining RAM.
echo !ColorReset!
echo 1. Choose a different amount
echo 2. Use this amount anyway
choice /c 12 /n /m "Select an option: "
if errorlevel 2 exit /b 0
exit /b 1
rem @gui GuiEntryPoints
