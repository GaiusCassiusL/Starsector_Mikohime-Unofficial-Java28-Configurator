@ECHO OFF
if "%~1"=="" exit /b 64
set "ConfiguratorGenerationAction=%~1"
shift /1
goto :%ConfiguratorGenerationAction%

REM Generation, transaction, installation, and runtime validation helpers.

:BuildPendingFiles
set "RuntimeChecked="
rem Normalize once so the summary and the launcher describe the same effective options.
call :NormalizeSelections
if errorlevel 1 exit /b 1
call :CleanupPendingFiles
call :WriteInfoPending
if errorlevel 1 exit /b 1
call :WriteJvmArguments
if errorlevel 1 exit /b 1
call :WriteLoggingPending
if errorlevel 1 exit /b 1
call :WriteLauncherPending
if errorlevel 1 exit /b 1
call :WriteSilentLauncherPending
if errorlevel 1 exit /b 1
if defined BackgroundSource (
    call :WriteBackgroundPending
    if errorlevel 1 exit /b 1
)
call :ValidateAllPendingFiles
exit /b %errorlevel%

:ResolveJava28
set "CollectorMode=shenandoah"
if defined MIKO_GC (
    set "CollectorMode="
    for %%M in (shenandoah g1 zgc) do if /I "!MIKO_GC!"=="%%M" set "CollectorMode=%%M"
    if not defined CollectorMode (
        echo Invalid MIKO_GC. Choose shenandoah, g1 or zgc.
        exit /b 1
    )
)
rem An explicitly supplied Java version permits offline generation without running the JVM.
if "!CollectorMode!"=="shenandoah" if not defined MIKO_JAVA_VERSION (
    "!JavaPath!\bin\java.exe" -Xms64m -Xmx128m -XX:+UnlockExperimentalVMOptions -XX:+UseCompactObjectHeaders -XX:+UseShenandoahGC -XX:+UseStringDeduplication -version >nul 2>&1
    if errorlevel 1 (
        echo The selected Java 28 runtime could not start with Shenandoah. Choose G1 or another runtime.
        exit /b 1
    )
)
if not defined RuntimeChecked (
    set "RuntimeLogging="
    set "RuntimeDiagnostics="
    for /f %%K in ('powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action RuntimeFiles') do (
        if "%%K"=="Logging" set "RuntimeLogging=1"
        if "%%K"=="Diagnostics" set "RuntimeDiagnostics=1"
    )
    set "RuntimeChecked=1"
)
if not defined RuntimeLogging if not "!MIKO_ASYNC!"=="0" (
    echo Warning: Java 28 logging files missing or damaged. Using synchronous logging.
    set "MIKO_ASYNC=0"
)
if not defined RuntimeDiagnostics if "!MIKO_DIAGNOSTICS!"=="1" (
    echo Warning: diagnostic library missing or damaged. Using standard LWJGL.
    set "MIKO_DIAGNOSTICS=0"
)
set "HeapMode=!MIKO_MEMORY_MODE!"
if not defined HeapMode set "HeapMode=balanced"
set "Touch=-"
if /I "!HeapMode!"=="balanced" (
    set /a InitialHeap=SelectedHeapMiB/4
) else if /I "!HeapMode!"=="efficient" (
    set /a InitialHeap=SelectedHeapMiB/8
) else if /I "!HeapMode!"=="performance" (
    set "InitialHeap=!SelectedHeapMiB!"
    set "Touch=+"
) else exit /b 1
if !InitialHeap! LSS 512 set "InitialHeap=512"
if defined MIKO_INITIAL_MIB (
    set "HeapDigits=!MIKO_INITIAL_MIB!"
    for %%Z in (0 1 2 3 4 5 6 7 8 9) do if defined HeapDigits set "HeapDigits=!HeapDigits:%%Z=!"
    if defined HeapDigits exit /b 1
    if "!MIKO_INITIAL_MIB:~0,1!"=="0" exit /b 1
    if not "!MIKO_INITIAL_MIB:~7!"=="" exit /b 1
    set "InitialHeap=!MIKO_INITIAL_MIB!"
    if !InitialHeap! LSS 512 exit /b 1
    if !InitialHeap! GTR !SelectedHeapMiB! exit /b 1
)
if "!MIKO_PRETOUCH!"=="1" set "Touch=+"
if "!MIKO_PRETOUCH!"=="0" set "Touch=-"
for %%K in (MIKO_PRETOUCH MIKO_DIAGNOSTICS MIKO_ASYNC) do if defined %%K if not "!%%K!"=="1" if not "!%%K!"=="0" exit /b 1
exit /b 0

:ResolveAfap
set "AfapFolder="
set "AfapState=Off"
set "AfapMessage=Not installed"
set "AfapPresent="
for /d %%F in ("mods\*") do if exist "%%~fF\agent\AFAPAgent.jar" set "AfapPresent=1"
if not defined AfapPresent if not defined MIKO_AFAP exit /b 0
if not defined AfapPresent if /I "!MIKO_AFAP!"=="auto" exit /b 0
set "AfapState=Error"
set "AfapMessage=Unable to check AFAP"
for /f "usebackq tokens=1,2,3 delims=|" %%A in (`powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\AFAP.ps1" -Action Resolve`) do (
    set "AfapState=%%A"
    set "AfapMessage=%%B"
    set "AfapFolder=%%C"
)
if "!AfapState!"=="Error" exit /b 1
exit /b 0

:NormalizeSelections
if not defined JavaPath exit /b 1
call "!EnvironmentModule!" IsSupportedJavaMajor "!JavaVersion!"
if errorlevel 1 exit /b 1
call :ValidatePositiveInteger "!SelectedHeapMiB!"
if errorlevel 1 exit /b 1
if !SelectedHeapMiB! LSS 512 exit /b 1
if !SelectedHeapMiB! GTR 1048576 exit /b 1
rem The runtime version identifies Java. The profile selects the argument template and validation rules.
rem @gui-replace SelectProfile
set "JavaProfile=!JavaVersion!"
rem @endgui
set "InitialHeap=!SelectedHeapMiB!"
if "!JavaProfile!"=="28" (
    call :ResolveJava28
    if errorlevel 1 exit /b 1
)
if /I not "!FastRenderingAvailable!"=="Yes" set "FastRenderingStatus=Disabled"
if /I not "!FastRenderingStatus!"=="Enabled" set "ResourceCacheStatus=Disabled"
if /I not "!ResourceCacheAvailable!"=="Yes" set "ResourceCacheStatus=Disabled"
call :ResolveAfap
if errorlevel 1 (
    echo AFAP: !AfapMessage!
    exit /b 1
)
if /I "!PrepatcherStatus!"=="Enabled" (
    if not defined PrepatcherFolder exit /b 1
    if not exist "mods\!PrepatcherFolder!\agent\StarsectorPrepatcherAgent.jar" exit /b 1
)
if /I not "!LowCoreMode!"=="Yes" set "OldCpuMode=No"
if /I "!LargePagesEnabled!"=="Yes" if /I "!LargePagesPrivilegeStatus!"=="Not assigned" exit /b 1
if /I "!LoggingMode!"=="Full" exit /b 0
if /I "!LoggingMode!"=="Reduced" exit /b 0
if /I "!LoggingMode!"=="Minimal" exit /b 0
exit /b 1

:WriteInfoPending
type nul >"!InfoOutputFile!"
>>"!InfoOutputFile!" echo Memory allocation    : !SelectedHeapDescription!
if "!JavaProfile!"=="28" (
    >>"!InfoOutputFile!" echo Garbage collector    : !CollectorMode!
    >>"!InfoOutputFile!" echo Heap mode            : !HeapMode!, initial !InitialHeap! MiB, pre-touch !Touch!
    if "!MIKO_ASYNC!"=="0" (>>"!InfoOutputFile!" echo Logger request       : Synchronous) else >>"!InfoOutputFile!" echo Logger request       : Asynchronous
    if "!MIKO_DIAGNOSTICS!"=="1" >>"!InfoOutputFile!" echo Diagnostics          : JFR frame and OpenAL recording
)
>>"!InfoOutputFile!" echo Java installation    : !JavaPath! ^(Java !JavaVersion!^)
if "!JavaProfile!"=="28" (
    >>"!InfoOutputFile!" echo VM tuning            : Java 28 !CollectorMode! preset
    >>"!InfoOutputFile!" echo AFAP startup cache   : !AfapMessage!
    if "!AfapState!"=="On" >>"!InfoOutputFile!" echo AFAP installation    : !AfapFolder!
    >>"!InfoOutputFile!" echo Compact headers      : Enabled
rem @gui-replace CompatibilitySummary
) else if "!JavaVersion!"=="17" (
rem @endgui
    >>"!InfoOutputFile!" echo VM tuning            : Java 17 safe G1 preset
) else (
    >>"!InfoOutputFile!" echo VM tuning            : Mikohime Java 27 preset
)
if /I "!LowCoreMode!"=="Yes" (
    >>"!InfoOutputFile!" echo CPU management       : Low-core tuning enabled
) else (
    >>"!InfoOutputFile!" echo CPU management       : Normal automatic tuning
)
if defined PhysicalCoreCount (
>>"!InfoOutputFile!" echo Physical CPU cores   : !PhysicalCoreCount!
) else (
>>"!InfoOutputFile!" echo Physical CPU cores   : Unable to detect
)
>>"!InfoOutputFile!" echo Logical processors   : !LogicalProcessorCount!
if /I "!OldCpuMode!"=="Yes" (
    >>"!InfoOutputFile!" echo CPU instructions     : AVX disabled for older CPU compatibility
) else (
    >>"!InfoOutputFile!" echo CPU instructions     : Automatic
)
if /I "!LargePagesEnabled!"=="Yes" (
    >>"!InfoOutputFile!" echo Large Pages          : Enabled
) else (
    >>"!InfoOutputFile!" echo Large Pages          : Disabled
)
>>"!InfoOutputFile!" echo Logging              : !LoggingMode!
if defined BackgroundLabel >>"!InfoOutputFile!" echo Launcher background  : !BackgroundLabel!
>>"!InfoOutputFile!" echo Fast Rendering       : !FastRenderingStatus!
if /I "!FastRenderingStatus!"=="Enabled" >>"!InfoOutputFile!" echo FR Resource Cache    : !ResourceCacheStatus!
if /I "!PrepatcherStatus!"=="Enabled" (
    >>"!InfoOutputFile!" echo StarsectorPrepatcher : Enabled ^(!PrepatcherFolder!^)
) else if not "!PrepatcherCount!"=="0" (
    >>"!InfoOutputFile!" echo StarsectorPrepatcher : Disabled
) else (
    >>"!InfoOutputFile!" echo StarsectorPrepatcher : Not installed
)
call :ValidatePendingFile "!InfoOutputFile!"
exit /b %errorlevel%

:WriteJvmArguments
call :LoadJvmProfile "!JavaProfile!"
if errorlevel 1 exit /b 1
if "!JavaProfile!"=="27" (
    >>"!SimpleOutputFile!" echo -XX:ThreadPriorityPolicy=1
    >>"!SimpleOutputFile!" echo #-XX:MaxGCPauseMillis=100
)
rem @gui-replace DiagnosticOptions
call :AppendJvmDiagnosticLoggingOptions
rem @endgui
if /I "!OldCpuMode!"=="Yes" (
    >>"!SimpleOutputFile!" echo -XX:UseAVX=0
)
if /I "!LowCoreMode!"=="Yes" (
    >>"!SimpleOutputFile!" echo -XX:ConcGCThreads=1
)
if /I "!LargePagesEnabled!"=="Yes" >>"!SimpleOutputFile!" echo !LargePagesArgument!
rem @gui-replace LoggerOptions
call :AppendJvmLoggerOptions
rem @endgui
call :AppendPlatformSystemProperties
>>"!SimpleOutputFile!" echo !ThreadStackSize!
>>"!SimpleOutputFile!" echo !MinHeapPrefix!!InitialHeap!m
>>"!SimpleOutputFile!" echo !MaxHeapPrefix!!SelectedHeapMiB!m
call :AppendAgentsAndClasspath
call :AppendGamePaths
exit /b 0

:LoadJvmProfile
set "JvmProfilePath=!SharedConfigRoot!\jvm\java-%~1.args"
if not exist "!JvmProfilePath!" (
    echo Missing JVM profile: !JvmProfilePath!
    exit /b 1
)
set "JVM_PROFILE_PATH=!CD!\!JvmProfilePath!"
set "JVM_PROFILE_OUTPUT=!CD!\!SimpleOutputFile!"
powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action RenderProfile
if errorlevel 1 exit /b 1
call :ValidatePendingFile "!SimpleOutputFile!"
exit /b 0

:AppendJvmDiagnosticLoggingOptions
set "JvmLoggingPrefix="
if /I "!LoggingMode!"=="Minimal" set "JvmLoggingPrefix=#"
if "!JavaProfile!"=="28" if not "!MIKO_DIAGNOSTICS!"=="1" set "JvmLoggingPrefix=#"
>>"!SimpleOutputFile!" echo !JvmLoggingPrefix!-XX:+ShowCodeDetailsInExceptionMessages
>>"!SimpleOutputFile!" echo !JvmLoggingPrefix!-XX:+ExtensiveErrorReports
if "!JavaProfile!"=="28" >>"!SimpleOutputFile!" echo !JvmLoggingPrefix!-XX:+ErrorLogSecondaryErrorDetails
>>"!SimpleOutputFile!" echo !JvmLoggingPrefix!-XX:+PrintCommandLineFlags
if not "!JavaProfile!"=="28" >>"!SimpleOutputFile!" echo -Xlog:async
>>"!SimpleOutputFile!" echo !JvmLoggingPrefix!-Xlog:gc+init
exit /b 0

:AppendJvmLoggerOptions
set "JvmLoggingPrefix="
if /I "!LoggingMode!"=="Minimal" set "JvmLoggingPrefix=#"
if "!JavaProfile!"=="28" if not "!MIKO_DIAGNOSTICS!"=="1" set "JvmLoggingPrefix=#"
set "BusySpinPrefix=!JvmLoggingPrefix!"
if "!JavaProfile!"=="28" set "BusySpinPrefix=#"
>>"!SimpleOutputFile!" echo !BusySpinPrefix!-DAsyncLogger.WaitStrategy=busyspin
>>"!SimpleOutputFile!" echo !JvmLoggingPrefix!-Dsun.java2d.renderer.useLogger=true
exit /b 0

:AppendPlatformSystemProperties
>>"!SimpleOutputFile!" echo -Djava.library.path="..\\mikohime/windows"
>>"!SimpleOutputFile!" echo -Dlog4j.configuration=..\\mikohime/mikohime.properties
>>"!SimpleOutputFile!" echo -Djava.xml.config.file=..\\mikohime/miko_jxp.properties
>>"!SimpleOutputFile!" echo -Dcom.fs.starfarer.launcher_bg=..\\mikohime/launcher_bg.jpg
exit /b 0

:AppendAgentsAndClasspath
set "LaunchClasspath=!BaseClassPath!"
if "!JavaProfile!"=="28" (
    >>"!SimpleOutputFile!" echo -XX:!Touch!AlwaysPreTouch
    >>"!SimpleOutputFile!" echo -XX:!Touch!AlwaysPreTouchStacks
    if not "!MIKO_ASYNC!"=="0" (
        set "LaunchClasspath=!LaunchClasspath:disruptor-4.0.0.jar=configurator/shared/java28/disruptor-3.4.4.jar!"
        >>"!SimpleOutputFile!" echo -javaagent:../mikohime/configurator/shared/java28/logging.jar
    )
    if "!MIKO_DIAGNOSTICS!"=="1" (
        set "LaunchClasspath=!LaunchClasspath:lwjgl.jar=configurator/shared/java28/diagnostics.jar!"
        >>"!SimpleOutputFile!" echo -XX:NativeMemoryTracking=summary
        >>"!SimpleOutputFile!" echo "-XX:StartFlightRecording=settings=profile,maxsize=256m,dumponexit=true,jdk.Compilation#threshold=0ms,jdk.DirectBufferStatistics#period=1s,jdk.ThreadCPULoad#period=1s"
    )
)
if /I "!ResourceCacheStatus!"=="Enabled" >>"!SimpleOutputFile!" echo !ResourceCacheAgent!
if /I "!FastRenderingStatus!"=="Enabled" >>"!SimpleOutputFile!" echo !FastRenderingAgent!
if "!AfapState!"=="On" >>"!SimpleOutputFile!" echo "-javaagent:../mods/!AfapFolder!/agent/AFAPAgent.jar"
if /I "!PrepatcherStatus!"=="Enabled" >>"!SimpleOutputFile!" echo "!PrepatcherAgent!"
if /I "!FastRenderingStatus!"=="Enabled" (
    >>"!SimpleOutputFile!" echo -classpath fr.jar;!LaunchClasspath!
) else (
    >>"!SimpleOutputFile!" echo -classpath !LaunchClasspath!
)
exit /b 0

:AppendGamePaths
>>"!SimpleOutputFile!" echo !SavesPathArgument!
>>"!SimpleOutputFile!" echo !ScreenshotsPathArgument!
>>"!SimpleOutputFile!" echo !ModsPathArgument!
>>"!SimpleOutputFile!" echo !LogsPathArgument!
>>"!SimpleOutputFile!" echo !LauncherClass!
exit /b 0

:WriteLoggingPending
set "LoggingTemplate=!SharedConfigRoot!\logging\!LoggingMode!.properties"
if not exist "!LoggingTemplate!" exit /b 1
copy /Y "!LoggingTemplate!" "!LoggingOutputFile!" >nul
if errorlevel 1 exit /b 1
call :ValidatePendingFile "!LoggingOutputFile!"
exit /b %errorlevel%

rem @gui-replace LauncherWriters
:WriteLauncherPending
rem Relative Java paths are rooted at the game folder. The launcher runs one directory deeper.
set "JavaHomeLaunch=..\!JavaPath!"
if "!JavaPath:~1,1!"==":" set "JavaHomeLaunch=!JavaPath!"
if "!JavaPath:~0,2!"=="\\" set "JavaHomeLaunch=!JavaPath!"
type nul >"!LauncherOutputFile!"
type "mikohime\DefaultPath">>"!LauncherOutputFile!"
if errorlevel 1 exit /b 1
>>"!LauncherOutputFile!" echo(
>>"!LauncherOutputFile!" echo "!JavaHomeLaunch!\bin\java.exe" @..\Miko_Simple.txt
>>"!LauncherOutputFile!" echo if errorlevel 1 pause
call :ValidatePendingFile "!LauncherOutputFile!"
exit /b %errorlevel%

:WriteSilentLauncherPending
type nul >"!SilentLauncherOutputFile!"
type "mikohime\DefaultPath">>"!SilentLauncherOutputFile!"
if errorlevel 1 exit /b 1
>>"!SilentLauncherOutputFile!" echo(
>>"!SilentLauncherOutputFile!" echo start "" "!JavaHomeLaunch!\bin\javaw.exe" @..\Miko_Simple.txt
>>"!SilentLauncherOutputFile!" echo exit /b
call :ValidatePendingFile "!SilentLauncherOutputFile!"
exit /b %errorlevel%
rem @endgui

:WriteBackgroundPending
if not exist "!BackgroundSource!" exit /b 1
copy /Y "!BackgroundSource!" "!BackgroundOutputFile!" >nul
if errorlevel 1 exit /b 1
call :ValidatePendingFile "!BackgroundOutputFile!"
exit /b %errorlevel%

REM ============================================================================
REM Validation and transactional commit
REM ============================================================================

:ValidateAllPendingFiles
rem Validate the whole pending set before the first file can replace an active launcher.
call :ValidatePendingFile "!SimpleOutputFile!"
if errorlevel 1 exit /b 1
call :ValidatePendingFile "!LauncherOutputFile!"
if errorlevel 1 exit /b 1
call :ValidatePendingFile "!SilentLauncherOutputFile!"
if errorlevel 1 exit /b 1
call :ValidatePendingFile "!LoggingOutputFile!"
if errorlevel 1 exit /b 1
call :ValidatePendingFile "!InfoOutputFile!"
if errorlevel 1 exit /b 1
if defined BackgroundSource (
    call :ValidatePendingFile "!BackgroundOutputFile!"
    if errorlevel 1 exit /b 1
)
if "!AfapState!"=="On" (
    powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!WindowsConfigRoot!\AFAP.ps1" -Action Validate
    if errorlevel 1 exit /b 1
) else (
    find /I "AFAPAgent.jar" "!SimpleOutputFile!" >nul
    if not errorlevel 1 exit /b 1
)
set "JVM_ARGS_PATH=!CD!\!SimpleOutputFile!"
set "JVM_ARGS_MAJOR=!JavaProfile!"
powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action ValidateArgs
if errorlevel 1 exit /b 1

findstr /X /L /C:"!LauncherClass!" "!SimpleOutputFile!" >nul
if errorlevel 1 exit /b 1
findstr /B /L /C:"-Xms" "!SimpleOutputFile!" >nul
if errorlevel 1 exit /b 1
findstr /B /L /C:"-Xmx" "!SimpleOutputFile!" >nul
if errorlevel 1 exit /b 1
findstr /B /L /C:"-classpath" "!SimpleOutputFile!" >nul
if errorlevel 1 exit /b 1
rem @gui-replace CheckArgFile
findstr /L /C:"@..\Miko_Simple.txt" "!LauncherOutputFile!" >nul
rem @endgui
if errorlevel 1 exit /b 1
findstr /L /C:"start" "!SilentLauncherOutputFile!" >nul
if errorlevel 1 exit /b 1
rem FINDSTR can misread \_ in paths such as the GitHub runner's \_temp directory.
rem @gui-replace CheckSilentJava
find /I "!JavaHomeLaunch!\bin\javaw.exe" "!SilentLauncherOutputFile!" >nul
rem @endgui
if errorlevel 1 exit /b 1
rem @gui-replace CheckSilentArgFile
findstr /L /C:"@..\Miko_Simple.txt" "!SilentLauncherOutputFile!" >nul
rem @endgui
if errorlevel 1 exit /b 1
findstr /L /X /C:"exit /b" "!SilentLauncherOutputFile!" >nul
if errorlevel 1 exit /b 1
findstr /L /C:"log4j.appender.file.MaxBackupIndex=3" "!LoggingOutputFile!" >nul
if errorlevel 1 exit /b 1

if /I "!ResourceCacheStatus!"=="Enabled" (
    if /I not "!FastRenderingStatus!"=="Enabled" exit /b 1
    call :ValidatePendingFile "starsector-core\fr-resource-cache-agent.jar"
    if errorlevel 1 exit /b 1
    find /I "!ResourceCacheAgent!" "!SimpleOutputFile!" >nul
    if errorlevel 1 exit /b 1
) else (
    find /I "-javaagent:fr-resource-cache-agent.jar" "!SimpleOutputFile!" >nul
    if not errorlevel 1 exit /b 1
)

if /I "!PrepatcherStatus!"=="Enabled" (
    call :ValidatePendingFile "mods\!PrepatcherFolder!\agent\StarsectorPrepatcherAgent.jar"
    if errorlevel 1 exit /b 1
    find /I "!PrepatcherAgent!" "!SimpleOutputFile!" >nul
    if errorlevel 1 exit /b 1
) else (
    find /I "StarsectorPrepatcherAgent.jar" "!SimpleOutputFile!" >nul
    if not errorlevel 1 exit /b 1
)
exit /b 0

:ValidatePendingFile
if not exist "%~1" exit /b 1
for %%F in ("%~1") do if %%~zF LEQ 0 exit /b 1
exit /b 0

:CommitGeneratedFiles
powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action InstallConfiguration
exit /b !errorlevel!
:CleanupPendingFiles
del /Q "!SimpleOutputFile!" "!LauncherOutputFile!" "!SilentLauncherOutputFile!" "!LoggingOutputFile!" "!InfoOutputFile!" "!BackgroundOutputFile!" 2>nul
del /Q "!JavaVersionOutput!" 2>nul
del /Q "!InputTransferFile!" 2>nul
exit /b 0

REM ============================================================================
REM Installation and input validation
REM ============================================================================

:AcquireConfiguratorLock
rem An owner may be starting up. Let the helper decide whether an existing lock can be reclaimed.
rem @gui RespectGuiInstall
if exist "!LockDirectory!\owner.pid" powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action ClearStaleLock >nul
if exist "!LockDirectory!\." goto :ConfiguratorLockExists
mkdir "!LockDirectory!" >nul 2>&1
if errorlevel 1 (
    if exist "!LockDirectory!\." goto :ConfiguratorLockExists
    goto :WriteAccessFailed
)
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action RegisterOwner >nul 2>&1
rem @gui RecoverWriter
if exist ".miko-recovery\." (
    powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action RestoreConfiguration
    if errorlevel 1 (
        call :ReleaseConfiguratorLock
        exit /b 1
    )
)
>"!LockDirectory!\owner.txt" echo Started !DATE! !TIME! by !USERNAME! on !COMPUTERNAME!
exit /b 0

:ConfiguratorLockExists
echo Another configurator instance is already running, or a stale lock exists:
echo   !CD!\!LockDirectory!
echo Close the other instance. If none is running, remove that directory manually.
if /I not "!NonInteractiveMode!"=="Yes" pause
exit /b 1

:ReleaseConfiguratorLock
if defined LockDirectory del /Q "!LockDirectory!\owner.pid" 2>nul
if defined LockDirectory if exist "!LockDirectory!\owner.txt" del /Q "!LockDirectory!\owner.txt" 2>nul
if defined LockDirectory if exist "!LockDirectory!\." rmdir "!LockDirectory!" 2>nul
exit /b 0

:ValidateInstallation
if not exist "starsector.exe" goto :InvalidInstallation
if not exist "starsector-core\." goto :InvalidInstallation
if not exist "mikohime\." goto :InvalidInstallation
if not exist "mikohime\DefaultPath" goto :InvalidInstallation
exit /b 0

:InvalidInstallation
echo This is not a complete Starsector installation.
echo Required: starsector.exe, starsector-core, mikohime, and mikohime\DefaultPath
echo Place this script in the Starsector installation folder and restore missing files.
if /I not "!NonInteractiveMode!"=="Yes" pause
exit /b 1

:CheckWriteAccess
set "WriteTest=.configure_write_test_!RANDOM!_!RANDOM!.tmp"
del /Q "!WriteTest!" >nul 2>&1
copy /Y nul "!WriteTest!" >nul 2>&1
if not exist "!WriteTest!" goto :WriteAccessFailed
del /Q "!WriteTest!" 2>nul
set "WriteTest=mikohime\.configure_write_test_!RANDOM!_!RANDOM!.tmp"
del /Q "!WriteTest!" >nul 2>&1
copy /Y nul "!WriteTest!" >nul 2>&1
if not exist "!WriteTest!" goto :WriteAccessFailed
del /Q "!WriteTest!" 2>nul
exit /b 0

:WriteAccessFailed
del /Q "!WriteTest!" 2>nul
echo Administrator access is required for this Starsector installation.
echo If Starsector is installed under Program Files or Program Files (x86),
echo close this window,
echo right-click Configure_Me.cmd, and select "Run as administrator".
echo Alternatively, move Starsector to a folder your account can write to.
if /I not "!NonInteractiveMode!"=="Yes" pause
exit /b 1

:ValidatePositiveInteger
if "%~1"=="" exit /b 1
for /f "delims=0123456789" %%A in ("%~1") do exit /b 1
if "%~1"=="0" exit /b 1
exit /b 0
