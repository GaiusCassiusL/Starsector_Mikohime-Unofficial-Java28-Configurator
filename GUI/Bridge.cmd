
:Gui
set "GuiResult=1"
if not "!GUI_NETWORK_CONSENT!"=="Yes" (
    set "GUI_NETWORK_CONSENT=No"
    for %%A in (cache jdk27 jdk28 InstallOpenAlAddon Download_FastRendering Download_Prepatcher Download_VramOptimizer Download_AFAP) do if /i "!GUI_ACTION!"=="%%A" (
        echo Internet access is off. Enable it in Mikohime before downloading.
        goto :GuiDone
    )
)
if /i "!GUI_ACTION!"=="scan" goto :GuiScan
if /i "!GUI_ACTION!"=="review" goto :RunNonInteractive
if /i "!GUI_ACTION!"=="apply" goto :RunNonInteractive
for %%M in (FastRendering Prepatcher VramOptimizer) do for %%A in (Download Import) do if /i "!GUI_ACTION!"=="%%A_%%M" (
    powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\ModInstaller.ps1" -Component %%M -Mode %%A
    set "GuiResult=!errorlevel!"
    goto :GuiDone
)
if /i "!GUI_ACTION!"=="cache" (
    if not defined GUI_UPDATE_FROM if exist "!ResourceCacheDestination!" (
        if "!GUI_MISSING_ONLY!"=="1" (
            echo @PRESENT
            set "GuiResult=0"
            goto :GuiDone
        )
        echo FR Resource Cache is already present. Refresh versions before updating.
        goto :GuiDone
    )
    call "!UiModule!" DownloadLatestResourceCache
    set "GuiResult=!errorlevel!"
    goto :GuiDone
)
for %%V in (27 28) do if /i "!GUI_ACTION!"=="jdk%%V" (
    rem The Home batch is conditional. Recheck the inventory under the install lock.
    if "%%V"=="28" if "!GUI_MISSING_ONLY!"=="1" if /i not "!JavaOptionCount!:!JavaOptionPath[1]!:!JavaOptionVersion[1]!"=="1:jre:17" (
        echo @JAVA_SKIPPED
        set "GuiResult=0"
        goto :GuiDone
    )
    set "SelectedJdkName=Java %%V"
    set "SelectedJdkMajor=%%V"
    set "SelectedJdkUrl=!Jdk%%VDownloadUrl!"
    set "SelectedJdkSha256=!Jdk%%VSha256!"
    set "SelectedJdkFolder=!Jdk%%VFolder!"
    if exist "!SelectedJdkFolder!" (
        echo The destination !SelectedJdkFolder! already exists. It has been left unchanged.
        goto :GuiDone
    )
    call "!UiModule!" DownloadSelectedJdk
    set "GuiResult=!errorlevel!"
    goto :GuiDone
)
for %%A in (InstallOpenAlAddon RecoverOpenAlAddon UninstallOpenAlAddon OpenAudioConfigurator) do if /i "!GUI_ACTION!"=="%%A" (
    powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action %%A
    set "GuiResult=!errorlevel!"
    goto :GuiDone
)
for %%A in (Download Import Options CacheFolder Log) do if /i "!GUI_ACTION!"=="%%A_AFAP" (
    powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\AFAP.ps1" -Action %%A
    set "GuiResult=!errorlevel!"
    goto :GuiDone
)
goto :GuiDone

:GuiScan
call :SetRecommendedDefaults
if defined GUI_EXTRA (
    call "!EnvironmentModule!" ProbeJavaFolder "!GUI_EXTRA!" "Custom Java"
)
if defined GUI_SELECTED (
    for /L %%N in (1,1,!JavaOptionCount!) do if /i "!JavaOptionPath[%%N]!"=="!GUI_SELECTED!" (
        set "JavaPath=!JavaOptionPath[%%N]!"
        set "JavaVersion=!JavaOptionVersion[%%N]!"
        call :SetHeapRecommendation
    )
)
for %%K in (JavaPath JavaVersion RecommendedHeapMiB HeapEvidence SafeHeapMiB PhysicalMemoryMiB LogicalProcessorCount PhysicalCoreCount LowCoreMode LargePagesPrivilegeStatus FastRenderingAvailable FastRenderingVersion FastRenderingAgent ResourceCacheAvailable ResourceCacheVersion VramOptimizerAvailable VramOptimizerVersion VramOptimizerFolder64 OpenAlAddonStatus OpenAlAddonVersion IncompatiblePrepatcherCount UnsafeComponentNamesFound) do echo @DATA^|%%K^|!%%K!
for /L %%N in (1,1,!JavaOptionCount!) do echo @JAVA^|!JavaOptionPath[%%N]!^|!JavaOptionVersion[%%N]!^|!JavaOptionLabel[%%N]!
for /L %%N in (1,1,!PrepatcherCount!) do echo @PATCH^|!PrepatcherCandidate[%%N]!^|!PrepatcherCandidateVersion[%%N]!
powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\AFAP.ps1" -Action Inspect
if errorlevel 1 goto :GuiDone
set "GuiResult=0"
goto :GuiDone

:GuiProof
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\Proof.ps1"
if errorlevel 1 goto :NonInteractiveFailed
if /i "!GUI_ACTION!"=="apply" goto :GuiCommit
echo @INFO
type "!InfoOutputFile!"
echo @ARGS
type "!SimpleOutputFile!"
set "GuiResult=0"
:GuiDone
call "!GenerationModule!" CleanupPendingFiles
call "!GenerationModule!" ReleaseConfiguratorLock
exit /b !GuiResult!
