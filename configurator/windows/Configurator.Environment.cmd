@ECHO OFF
if "%~1"=="" exit /b 64
set "ConfiguratorEnvironmentAction=%~1"
shift /1
goto :%ConfiguratorEnvironmentAction%

REM Environment and component detection. Shared mutations must persist in the launcher.

:RefreshEnvironment
rem A new scan invalidates both the cached recommendation and the previous list of agent folders.
if defined UpdateStatusFile del /Q "!UpdateStatusFile!" 2>nul
set "AfapViewKey="
set "CachedHeapPath="
set "CachedHeapMiB="
set "CachedHeapEvidence="
call :DetectJavaInstallations
call :DetectOptionalComponents
call :ResetOptional
set "UnsafeComponentNamesFound=No"
set "PhysicalMemoryMiB="
set "PhysicalMemoryGiB="
set "SafeHeapMiB="
set "PhysicalCoreCount="
set "LogicalProcessorCount=%NUMBER_OF_PROCESSORS%"
set "SnapshotComplete="
rem @gui-replace InvalidCache
set "CacheDefault="
rem @endgui
for /f "tokens=1-4 delims=|" %%A in ('powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "!HelperScript!" -Action Snapshot') do (
    if "%%A"=="Unsafe" set "UnsafeComponentNamesFound=Yes"
    if "%%A"=="Java" if exist "%%B\bin\java.exe" call :ProbeJavaFolder "%%B" "Java installation"
    if "%%A"=="Patch" call :AddPrepatcherCandidate "%%B" "%%C" "%%D"
    if "%%A"=="Renderer" set "FastRenderingVersion=%%B"
    if "%%A"=="Legacy" if "!FastRenderingVersion!"=="version unknown" set "FastRenderingVersion=%%B"
    if "%%A"=="Cache" (
        set "ResourceCacheVersion=%%B"
        set "CacheDefault=%%C"
    )
    if "%%A"=="Audio" (
        set "OpenAlAddonStatus=%%B"
        set "OpenAlAddonVersion=%%C"
    )
    if "%%A"=="Vram" (
        set "VramOptimizerAvailable=%%B"
        set "VramOptimizerVersion=%%C"
        set "VramOptimizerFolder64=%%D"
    )
    if "%%A"=="System" (
        set "PhysicalMemoryMiB=%%B"
        set "PhysicalCoreCount=%%C"
        set "LogicalProcessorCount=%%D"
    )
    if "%%A"=="Memory" (
        set "PhysicalMemoryGiB=%%B"
        set "SafeHeapMiB=%%C"
    )
    if "%%A"=="Complete" set "SnapshotComplete=Yes"
)
if not defined SnapshotComplete (
    echo Component detection failed.
    exit /b 1
)
call :FinishComponents
call :DetectSystemResources
exit /b 0

:DetectJavaInstallations
for /L %%N in (1,1,!JavaOptionCount!) do (
    set "JavaOptionPath[%%N]="
    set "JavaOptionVersion[%%N]="
    set "JavaOptionDescription[%%N]="
)
set "JavaOptionCount=0"
set "ModernJavaAvailable=No"
if exist "jre\bin\java.exe" call :ProbeJavaFolder "jre" "Starsector bundled Java"
exit /b 0

:ProbeJavaFolder
rem @gui SkipDuplicateJava
call :GetJavaMajor "%~1" ProbedJavaMajor
if errorlevel 1 exit /b 0
call :IsSupportedJavaMajor "!ProbedJavaMajor!"
if errorlevel 1 exit /b 0
if "!ProbedJavaMajor!"=="27" set "ModernJavaAvailable=Yes"
if "!ProbedJavaMajor!"=="28" set "ModernJavaAvailable=Yes"
set /a JavaOptionCount+=1
set "JavaOptionPath[!JavaOptionCount!]=%~1"
set "JavaOptionVersion[!JavaOptionCount!]=!ProbedJavaMajor!"
set "JavaOptionLabel[!JavaOptionCount!]=!DetectedJavaLabel!"
set "JavaOptionDescription[!JavaOptionCount!]=%~2 - Java !DetectedJavaLabel!"
exit /b 0

:GetJavaMajor
set "DetectedJavaLabel="
set "DetectedJavaVersion="
set "DetectedJavaMajor="
del /Q "!JavaVersionOutput!" 2>nul
"%~1\bin\java.exe" -version >"!JavaVersionOutput!" 2>&1
if errorlevel 1 goto :GetJavaMajorFailed
for /f tokens^=2^ delims^=^" %%V in ('findstr /C:"version " "!JavaVersionOutput!"') do if not defined DetectedJavaVersion set "DetectedJavaVersion=%%V"
if not defined DetectedJavaVersion goto :GetJavaMajorFailed
for /f "tokens=1 delims=.-+" %%M in ("!DetectedJavaVersion!") do set "DetectedJavaMajor=%%M"
set "DetectedJavaLabel=!DetectedJavaMajor!"
if "!DetectedJavaMajor!"=="28" (
    findstr /L /C:"build !Jdk28RuntimeVersion!" "!JavaVersionOutput!" >nul
    if not errorlevel 1 set "DetectedJavaLabel=!Jdk28Version!"
)
del /Q "!JavaVersionOutput!" 2>nul
set "%~2=!DetectedJavaMajor!"
exit /b 0

:GetJavaMajorFailed
del /Q "!JavaVersionOutput!" 2>nul
set "%~2="
exit /b 1

:IsSupportedJavaMajor
rem @gui-replace CompatibleJava
if "%~1"=="17" exit /b 0
if "%~1"=="27" exit /b 0
if "%~1"=="28" exit /b 0
exit /b 1
rem @endgui

:DetectOptionalComponents
set "FastRenderingAvailable=No"
set "FastRenderingVersion=version unknown"
set "FastRenderingAgent=-javaagent:fr.agent.jar"
set "ResourceCacheVersion=version unknown"
exit /b 0

:FinishComponents
if exist "starsector-core\fr.jar" (
    if /I not "!FastRenderingVersion!"=="version unknown" for /f "tokens=1 delims=." %%V in ("!FastRenderingVersion:~1!") do if %%V GEQ 1 set "FastRenderingAgent=-javaagent:fr.jar"
    if /I "!FastRenderingAgent!"=="-javaagent:fr.jar" (
        set "FastRenderingAvailable=Yes"
    ) else if exist "starsector-core\fr.agent.jar" (
        set "FastRenderingAvailable=Yes"
    )
)

set "ResourceCacheAvailable=No"
set "ResourceCacheAgent=!ResourceCacheAgentLegacy!"
if exist "starsector-core\fr-resource-cache-agent.jar" (
    rem @gui-replace CheckCache
    for %%F in ("starsector-core\fr-resource-cache-agent.jar") do if %%~zF GTR 0 (
    rem @endgui
        set "ResourceCacheAvailable=Yes"
        if "!CacheDefault!"=="Yes" set "ResourceCacheAgent=!ResourceCacheAgentPrefix!!ResourceCacheAgentSuffix!"
    )
)

exit /b 0

:ResetOptional
set "OpenAlAddonStatus=Unavailable"
set "OpenAlAddonVersion=unknown"
set "VramOptimizerAvailable=No"
set "VramOptimizerVersion=version unknown"
set "VramOptimizerFolder64="

for /L %%N in (1,1,!PrepatcherCount!) do (
    set "PrepatcherCandidate[%%N]="
    set "PrepatcherCandidateVersion[%%N]="
)
set "PrepatcherCount=0"
set "IncompatiblePrepatcherCount=0"
set "PrepatcherFolder="
set "PrepatcherAgent="
set "PrepatcherStatus=Disabled"
exit /b 0

:AddPrepatcherCandidate
rem A matching folder name alone is insufficient. Require the launcher agent before adding a choice.
if not exist "mods\%~1\agent\StarsectorPrepatcherAgent.jar" exit /b 0
for %%F in ("mods\%~1\agent\StarsectorPrepatcherAgent.jar") do if %%~zF LEQ 0 exit /b 0
set "PrepatcherVersionStatus=%~2"
set "DetectedPrepatcherVersion=%~3"
if /I not "!PrepatcherVersionStatus!"=="Compatible" (
    set /a IncompatiblePrepatcherCount+=1
    exit /b 0
)
set /a PrepatcherCount+=1
set "PrepatcherCandidate[!PrepatcherCount!]=%~1"
set "PrepatcherCandidateVersion[!PrepatcherCount!]=!DetectedPrepatcherVersion!"
exit /b 0

:SetAutomaticPrepatcherSelection
set "PrepatcherFolder="
set "PrepatcherAgent="
set "PrepatcherStatus=Disabled"
exit /b 0

:SelectPrepatcher
set "PrepatcherFolder=%~1"
set "PrepatcherAgent=-javaagent:../mods/%~1/agent/StarsectorPrepatcherAgent.jar"
set "PrepatcherStatus=Disabled"
exit /b 0

:DetectSystemResources
if defined PhysicalMemoryMiB (
    call "!GenerationModule!" ValidatePositiveInteger "!PhysicalMemoryMiB!"
    if errorlevel 1 set "PhysicalMemoryMiB="
)
if defined PhysicalCoreCount (
    call "!GenerationModule!" ValidatePositiveInteger "!PhysicalCoreCount!"
    if errorlevel 1 set "PhysicalCoreCount="
)
if defined LogicalProcessorCount (
    call "!GenerationModule!" ValidatePositiveInteger "!LogicalProcessorCount!"
    if errorlevel 1 set "LogicalProcessorCount="
)
if not defined LogicalProcessorCount set "LogicalProcessorCount=1"
rem Memory summary is supplied by the shared snapshot.
whoami /priv 2>nul | findstr /I /C:"SeLockMemoryPrivilege" >nul
if not errorlevel 1 (
    set "LargePagesPrivilegeStatus=Assigned (a new process enables it when requested)"
) else (
    set "LargePagesPrivilegeStatus=Not assigned"
)
exit /b 0

REM ============================================================================
REM Pending file generation
REM ============================================================================
