[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$helper = Join-Path $repoRoot 'configurator\windows\Configurator.Helpers.ps1'
$profiles = Join-Path $repoRoot 'configurator\shared\jvm'
$work = Join-Path $repoRoot 'src\build\windows-config-tests'
$passed = 0

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) {
        throw "FAILED: $Message"
    }
    $script:passed++
    Write-Host "  [PASS] $Message"
}

function Invoke-Helper {
    param([string]$Action)
    $output = & $helper -Action $Action
    if (-not $?) {
        throw "Helper action failed: $Action"
    }
    return $output
}

function New-TestJar {
    param([string]$Path, [string]$Entry, [string]$Content)
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $jar = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        $writer = [IO.StreamWriter]::new($jar.CreateEntry($Entry).Open())
        try {
            $writer.Write($Content)
        }
        finally {
            $writer.Dispose()
        }
    }
    finally {
        $jar.Dispose()
    }
}

try {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Path $work | Out-Null

    $tokens = $null
    $parseErrors = $null
    [void][Management.Automation.Language.Parser]::ParseFile(
        $helper,
        [ref]$tokens,
        [ref]$parseErrors
    )
    Assert-True ($parseErrors.Count -eq 0) 'helper script parses'

    $cmdSource = Join-Path $repoRoot 'configurator\windows'
    foreach ($cmdPath in Get-ChildItem -LiteralPath $cmdSource -Filter '*.cmd') {
        $cmdLines = [IO.File]::ReadAllLines($cmdPath.FullName)
        $labels = @(
            $cmdLines |
                Where-Object { $_ -match '^:([A-Za-z0-9_]+)\s*$' } |
                ForEach-Object { $Matches[1].ToLowerInvariant() }
        )
        $references = @(
            foreach ($line in $cmdLines) {
                foreach ($match in [regex]::Matches($line, '(?i)\b(?:call|goto)\s+:([A-Za-z0-9_]+)')) {
                    $match.Groups[1].Value.ToLowerInvariant()
                }
            }
        )
        $missingLabels = @($references | Where-Object { $_ -notin $labels } | Sort-Object -Unique)
        Assert-True ($missingLabels.Count -eq 0) "$($cmdPath.Name) label references resolve: $($missingLabels -join ', ')"
    }
    $mainCmd = [IO.File]::ReadAllText((Join-Path $cmdSource 'Configure_Me.cmd'))
    $uiCmd = [IO.File]::ReadAllText((Join-Path $cmdSource 'Configurator.Ui.cmd'))
    Assert-True ($mainCmd.Contains('call "!UiModule!" ChooseComponentDownload')) 'component manager opens the selection page'
    Assert-True ($uiCmd.Contains(':ChooseComponentDownload')) 'component download selection action exists'
    $screen = Get-Content (Join-Path $cmdSource 'Home.ps1') -Raw
    foreach ($action in 'Quick','Advanced','Tools','Art','Exit') {
        Assert-True ($screen.Contains('Name="'+$action+'"')) "Home action $action"
    }
    foreach ($option in '1. Apply recommended settings','2. Advanced setup','J. Get mods and Java','S. Review and save','X. Discard and return','8. Starting heap','L. Async logging','D. Diagnostics') {
        Assert-True ($mainCmd.Contains($option)) "Menu option $option"
    }
    Assert-True ($mainCmd.Contains('if "!SetupBlocked!"=="java" goto :InstallJava')) 'Missing Java directs to installer'
    Assert-True ($mainCmd.Contains('if defined SetupBlocked goto :Advanced')) 'Unconfirmed budget prevents immediate apply'
    Assert-True ($mainCmd.Contains('set "MIKO_DIAGNOSTICS=0"')) 'Reset diagnostics'
    Assert-True (!$mainCmd.Contains('MIKO_COMPILER') -and $mainCmd.Contains('set "Keys=1234567SRX8LDGA"')) 'Advanced menu uses JVM compiler defaults'
    Assert-True ($mainCmd.Contains('set "MIKO_MEMORY_MODE=balanced"')) 'Reset memory mode'
    Assert-True ($mainCmd.Contains('set "MIKO_ASYNC=1"')) 'Reset asynchronous logging'
    foreach ($label in @('Detected physical CPU cores  :', 'Available logical processors :', 'Recommended low-core tuning  :')) {
        Assert-True ($uiCmd.Contains($label)) "CPU menu label is aligned: $label"
    }
    Assert-True ($mainCmd.Contains('Java 27 or 28     :')) 'component manager Java label aligns with component rows'
    $generationCmd = [IO.File]::ReadAllText((Join-Path $cmdSource 'Configurator.Generation.cmd'))
    foreach ($label in @(
        'Memory allocation    :'
        'Java installation    :'
        'VM tuning            :'
        'Compact headers      :'
        'CPU management       :'
        'Physical CPU cores   :'
        'Logical processors   :'
        'CPU instructions     :'
        'Large Pages          :'
        'Logging              :'
        'Launcher background  :'
        'Fast Rendering       :'
        'FR Resource Cache    :'
        'StarsectorPrepatcher :'
    )) {
        Assert-True ($generationCmd.Contains($label)) "advanced review label is aligned: $label"
    }
    Assert-True (-not $mainCmd.Contains(':OfferRecommendedResourceCache')) 'Quick setup does not prompt for optional downloads'
    Assert-True ($mainCmd.Contains('call "!UiModule!" InstallResourceCache')) 'Tools offers cache installation'
    foreach ($project in 'FastRendering','ResourceCache','Prepatcher','VramOptimizer') {
        Assert-True ($uiCmd.Contains('call :OpenDownloadPage "!'+$project+'ReleasesUrl!"')) "Download link for $project"
    }
    Assert-True ("$mainCmd`n$uiCmd" -notmatch '(?im)^echo B\..*(?:main menu)') 'main-menu returns do not use B'
    Assert-True ($uiCmd.Contains('echo X. Back to the main menu')) 'background menu uses X to return to main'
    Assert-True ($uiCmd.Contains('-Action OpenUrl')) 'download pages use the URL-opening helper'
    Assert-True ($uiCmd -notmatch '(?im)^\s*start\s+""') 'download pages do not inspect stale START status'
    Assert-True ($uiCmd.Contains('echo 5. Toadsector')) 'background menu includes Toadsector'
    Assert-True ($uiCmd.Contains('echo 6. Custom JPG from mikohime\bg')) 'background menu includes custom JPG selection'
    Assert-True ($uiCmd.Contains('-Action SelectCustomBackground')) 'custom background selection uses the safe file picker'
    Assert-True ($uiCmd.Contains('if errorlevel 2 goto :BackgroundMenu')) 'custom background cancellation returns to the background menu'
    Assert-True ($uiCmd.Contains('call :CopyBackground "mikohime\bg\toadsector.jpg" "Toadsector"')) 'background menu installs Toadsector'
    Assert-True ($mainCmd.Contains('if /I "!MIKO_BACKGROUND!"=="toadsector"')) 'non-interactive mode supports Toadsector'
    Assert-True ($mainCmd.Contains('if /I "!MIKO_BACKGROUND:~0,7!"=="custom:"')) 'non-interactive mode supports custom JPG backgrounds'
    $toadsectorBackground = Join-Path $repoRoot 'distribution\shared\resources\bg\toadsector.jpg'
    Assert-True (Test-Path -LiteralPath $toadsectorBackground -PathType Leaf) 'Toadsector background is packaged'
    Assert-True ((Get-FileHash -LiteralPath $toadsectorBackground -Algorithm SHA256).Hash -eq '8674FE23355ECAE0E5A3568A3C0461E9F8CA1902BD0669E379CE6E90105E4C09') 'Toadsector background matches the supplied image'
    Assert-True ($mainCmd.Contains('echo A. Manage OpenAL Soft audio add-on')) 'component manager exposes OpenAL management'
    Assert-True ($uiCmd.Contains(':ManageOpenAlAddon')) 'OpenAL management menu exists'
    Assert-True ($uiCmd.Contains('Playback ^> Sample Format       : 32-bit float')) 'OpenAL utility screen recommends 32-bit float playback'
    Assert-True ($uiCmd.Contains('Playback ^> Resampler Quality   : Maximum quality')) 'OpenAL utility screen recommends maximum resampler quality'
    Assert-True ($uiCmd.Contains('HRTF ^> HRTF Render Method      : Maximum quality')) 'OpenAL utility screen recommends maximum HRTF quality'
    foreach ($label in @('Fast Rendering    :', 'FR Resource Cache :', 'Prepatcher        :', 'VRAM Optimizer    :', 'OpenAL Soft       :')) {
        Assert-True ($uiCmd.Contains($label)) "optional component label is aligned: $label"
    }

    $components = [IO.File]::ReadAllText((Join-Path $repoRoot 'configurator\shared\components.properties'))
    Assert-True ($components.Contains('OpenAlAddonDownloadUrl=https://github.com/GaiusCassiusL/Starsector_Mikohime-OpenAL-Addon/releases/download/')) 'OpenAL download uses the pinned GitHub release'
    Assert-True ($components.Contains('OpenAlAddonDownloadSha256=FEDD0546B0D5E7E86F65BE496CA27FF072E25D57C6436E8DA4357BE785C9977F')) 'OpenAL download pins the release checksum'
    Assert-True ($uiCmd.Contains('The 17 MB add-on will be downloaded from GitHub before installation.')) 'OpenAL menu discloses the optional download'
    $helperText = [IO.File]::ReadAllText($helper)
    Assert-True ($helperText.Contains('Enter the number of the background to install, or B to return to the background menu:')) 'custom background picker explains number selection and back option'
    Assert-True ($helperText.Contains('Returning to the launcher background menu.')) 'custom background picker confirms when it returns to the menu'
    Assert-True ($helperText.Contains('function Download-OpenAlAddon')) 'OpenAL helper supports on-demand download'
    Assert-True ($helperText.Contains('The OpenAL add-on archive contains an unexpected file set.')) 'OpenAL download rejects unexpected archive entries'
    Assert-True ($helperText.Contains('Download-OpenAlAddon')) 'OpenAL installation downloads a missing payload'
    Assert-True ($helperText.Contains('Download-OpenAlAddon -Force')) 'OpenAL repair redownloads an invalid cached payload'

    $unsafeInput = Join-Path $work 'input.txt'
    [IO.File]::WriteAllText($unsafeInput, 'unsafe&name')
    $env:HELPER_INPUT_PATH = $unsafeInput
    Assert-True ((Invoke-Helper TestUnsafeInput) -eq 'Yes') 'unsafe CMD input is rejected'
    [IO.File]::WriteAllText($unsafeInput, 'jdk-28+13Miko')
    Assert-True ($null -eq (Invoke-Helper TestUnsafeInput)) 'safe CMD input is accepted'

    $customBackgroundRoot = Join-Path $work 'custom-backgrounds'
    $customBackgroundTarget = Join-Path $work 'selected-background.jpg'
    New-Item -ItemType Directory -Path $customBackgroundRoot | Out-Null
    [IO.File]::WriteAllText((Join-Path $customBackgroundRoot 'custom image.JPG'), 'CUSTOM JPG')
    [IO.File]::WriteAllText((Join-Path $customBackgroundRoot 'custom & image.jpg'), 'SPECIAL NAME')
    [IO.File]::WriteAllText((Join-Path $customBackgroundRoot 'not-a-background.png'), 'PNG')
    [IO.File]::WriteAllText((Join-Path $customBackgroundRoot 'default_bg.jpg'), 'BUILT-IN')
    $env:HELPER_BACKGROUND_DIRECTORY = $customBackgroundRoot
    $customBackgroundNames = @(Invoke-Helper GetCustomBackgrounds)
    Assert-True ($customBackgroundNames -contains 'custom image.JPG') 'custom background discovery accepts JPG case-insensitively'
    Assert-True ($customBackgroundNames -contains 'custom & image.jpg') 'custom background discovery preserves special filenames'
    Assert-True ($customBackgroundNames -notcontains 'not-a-background.png') 'custom background discovery excludes non-JPG files'
    Assert-True ($customBackgroundNames -notcontains 'default_bg.jpg') 'custom background discovery avoids duplicate built-in choices'
    $env:HELPER_BACKGROUND_NAME = 'custom & image.jpg'
    $env:HELPER_BACKGROUND_TARGET = $customBackgroundTarget
    Invoke-Helper CopyCustomBackground | Out-Null
    Assert-True ([IO.File]::ReadAllText($customBackgroundTarget) -eq 'SPECIAL NAME') 'custom background copy handles special filenames'

    foreach ($major in 17, 27, 28) {
        $rendered = Join-Path $work "java-$major.rendered.args"
        $env:JVM_PROFILE_PATH = Join-Path $profiles "java-$major.args"
        $env:JVM_PROFILE_OUTPUT = $rendered
        # Render each preset independently to catch compiler directives returning through a shared template.
        Invoke-Helper RenderProfile | Out-Null
        $text = [IO.File]::ReadAllText($rendered)
        Assert-True ($text -notmatch '(?m)^-XX:.*(Compiler|Tiered|CodeCache)') "Java $major profile uses JVM compiler defaults"
        Assert-True ($text.Length -gt 0) "Java $major profile renders"
        if ($major -eq 28) {
            Assert-True ($text.Contains('-Xlog:async')) 'Java 28 profile enables asynchronous JVM logging'
            Assert-True ($text.Contains('-XX:+UseShenandoahGC')) 'Java 28 profile renders Shenandoah by default'
        }
    }

    $argsPath = Join-Path $work 'Miko_Simple.txt'
    @(
        '-XX:-BytecodeVerificationLocal'
        '-XX:-BytecodeVerificationRemote'
        '-XX:+UseShenandoahGC'
        '-Xlog:async'
        '#-DAsyncLogger.WaitStrategy=busyspin'
        '-Xms8192m'
        '-Xmx8192m'
        '-classpath example.jar'
        'com.fs.starfarer.StarfarerLauncher'
    ) | Set-Content -LiteralPath $argsPath -Encoding UTF8
    $env:JVM_ARGS_PATH = $argsPath
    $env:JVM_ARGS_MAJOR = '28'
    Invoke-Helper ValidateArgs | Out-Null
    Assert-True $true 'valid Java 28 generated arguments pass validation'

    Add-Content -LiteralPath $argsPath -Value '-Xmx4096m'
    & $helper -Action ValidateArgs *> $null
    Assert-True ($LASTEXITCODE -ne 0) 'duplicate heap arguments fail validation'

    $recommendations = Get-Content (Join-Path $repoRoot 'configurator\shared\memory-recommendations.tsv') |
        Where-Object { $_ -and -not $_.StartsWith('#') }
    Assert-True ($recommendations -contains '0|4096|4 GB - recommended for this system') 'below 8 GB recommends 4 GB'
    Assert-True ($recommendations -contains '8000|6144|6 GB - recommended for this system') '8-13 GB recommends 6 GB'
    Assert-True ($recommendations -contains '14000|8192|8 GB - recommended for this system') '14-28 GB recommends 8 GB'
    Assert-True ($recommendations -contains '29000|16384|16 GB - recommended for this system') '29 GB or more recommends 16 GB'
    $env:HELPER_MEMORY_MIB = '8192'
    Assert-True ((Invoke-Helper GetMemorySummary) -eq '8|6144') '8 GB memory summary does not round up'
    $env:UPDATE_TEST_AVAILABLE = 'Yes'
    $env:UPDATE_TEST_INSTALLED = 'v1.0.37'
    $env:UPDATE_TEST_LATEST = 'v1.0.40'
    Assert-True ((Invoke-Helper CompareVersions) -eq 'Update available: v1.0.40') 'older component reports an available update'
    $env:UPDATE_TEST_INSTALLED = 'v1.0.40'
    Assert-True ((Invoke-Helper CompareVersions) -eq 'Current (v1.0.40)') 'matching component reports current'
    $env:UPDATE_TEST_INSTALLED = 'v1.1.0'
    Assert-True ((Invoke-Helper CompareVersions) -eq 'Newer than published release v1.0.40') 'newer local component is distinguished'
    $env:UPDATE_TEST_INSTALLED = 'version unknown'
    Assert-True ((Invoke-Helper CompareVersions) -eq 'Installed version unknown (latest v1.0.40)') 'unknown local version is reported'
    $env:UPDATE_TEST_AVAILABLE = 'No'
    Assert-True ((Invoke-Helper CompareVersions) -eq 'Not installed (latest v1.0.40)') 'missing component reports latest release'

    $openAlGame = Join-Path $work 'openal-game'
    $openAlAddon = Join-Path $openAlGame 'mikohime\openal'
    $openAlPayload = Join-Path $openAlAddon 'payload'
    New-Item -ItemType Directory -Path @(
        (Join-Path $openAlPayload 'root')
        (Join-Path $openAlPayload 'win')
        (Join-Path $openAlGame 'mikohime\windows')
    ) -Force | Out-Null
    $openAlScriptSource = Join-Path $openAlPayload 'root\Configure_Audio.bat'
    $openAlDllSource = Join-Path $openAlPayload 'win\OpenAL32.dll'
    $openAlDllDestination = Join-Path $openAlGame 'mikohime\windows\OpenAL32.dll'
    [IO.File]::WriteAllText($openAlScriptSource, 'packaged script')
    [IO.File]::WriteAllText($openAlDllSource, 'OpenAL replacement')
    [IO.File]::WriteAllText($openAlDllDestination, 'original OpenAL')
    $openAlManifest = [ordered]@{
        name = 'OpenAL test payload'
        version = '1.25.1'
        files = @(
            [ordered]@{
                source = 'root/Configure_Audio.bat'
                destination = 'Configure_Audio.bat'
                sha256 = (Get-FileHash -LiteralPath $openAlScriptSource -Algorithm SHA256).Hash
            }
            [ordered]@{
                source = 'win/OpenAL32.dll'
                destination = 'mikohime/windows/OpenAL32.dll'
                sha256 = (Get-FileHash -LiteralPath $openAlDllSource -Algorithm SHA256).Hash
            }
        )
    }
    [IO.File]::WriteAllText(
        (Join-Path $openAlAddon 'addon-manifest.json'),
        ($openAlManifest | ConvertTo-Json -Depth 5),
        [Text.UTF8Encoding]::new($false)
    )
    $env:OPENAL_ADDON_ROOT = $openAlAddon
    Push-Location $openAlGame
    try {
        Assert-True ((Invoke-Helper GetOpenAlAddonStatus) -eq 'Not installed|1.25.1') 'OpenAL reports not installed before deployment'
        Invoke-Helper InstallOpenAlAddon | Out-Null
        Assert-True ((Invoke-Helper GetOpenAlAddonStatus) -eq 'Installed|1.25.1') 'OpenAL reports installed after deployment'
        Assert-True ([IO.File]::ReadAllText($openAlDllDestination) -eq 'OpenAL replacement') 'OpenAL installation replaces the DLL'
        $openAlBackup = Join-Path $openAlAddon 'DLLBK\mikohime\windows\OpenAL32.dll'
        Assert-True ([IO.File]::ReadAllText($openAlBackup) -eq 'original OpenAL') 'OpenAL installation backs up the original DLL'
        $backupHash = (Get-FileHash -LiteralPath $openAlBackup -Algorithm SHA256).Hash
        [IO.File]::WriteAllText($openAlDllDestination, 'locally modified')
        Assert-True ((Invoke-Helper GetOpenAlAddonStatus) -eq 'Modified|1.25.1') 'OpenAL detects modified installed files'
        Invoke-Helper InstallOpenAlAddon | Out-Null
        Assert-True ((Get-FileHash -LiteralPath $openAlBackup -Algorithm SHA256).Hash -eq $backupHash) 'OpenAL repair preserves the first original backup'
        Assert-True ([IO.File]::ReadAllText($openAlDllDestination) -eq 'OpenAL replacement') 'OpenAL repair reapplies the payload'
        Invoke-Helper UninstallOpenAlAddon | Out-Null
        Assert-True ([IO.File]::ReadAllText($openAlDllDestination) -eq 'original OpenAL') 'OpenAL uninstall restores the original DLL'
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $openAlGame 'Configure_Audio.bat'))) 'OpenAL uninstall removes files created by the add-on'
        Assert-True (Test-Path -LiteralPath $openAlDllSource) 'OpenAL uninstall preserves the packaged payload'
        Assert-True ((Invoke-Helper GetOpenAlAddonStatus) -eq 'Not installed|1.25.1') 'OpenAL reports not installed after restoration'
        Invoke-Helper InstallOpenAlAddon | Out-Null
        Remove-Item -LiteralPath (Join-Path $openAlAddon 'install-state.json') -Force
        Assert-True ((Invoke-Helper GetOpenAlAddonStatus) -eq 'Incomplete installation|1.25.1') 'OpenAL detects an orphaned backup'
        Invoke-Helper RecoverOpenAlAddon | Out-Null
        Assert-True ([IO.File]::ReadAllText($openAlDllDestination) -eq 'original OpenAL') 'OpenAL recovery restores available originals'
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $openAlGame 'Configure_Audio.bat'))) 'OpenAL recovery removes unchanged created files'
        Assert-True ((Invoke-Helper GetOpenAlAddonStatus) -eq 'Not installed|1.25.1') 'OpenAL reports not installed after recovery'
        Invoke-Helper InstallOpenAlAddon | Out-Null
        [IO.File]::WriteAllText((Join-Path $openAlAddon 'install-state.json'), '{ invalid state')
        Assert-True ((Invoke-Helper GetOpenAlAddonStatus) -eq 'Incomplete installation|1.25.1') 'OpenAL treats corrupt state with backups as incomplete'
        Invoke-Helper RecoverOpenAlAddon | Out-Null
        Assert-True ([IO.File]::ReadAllText($openAlDllDestination) -eq 'original OpenAL') 'OpenAL recovery restores originals when state is corrupt'
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $openAlAddon 'install-state.json'))) 'OpenAL recovery removes corrupt state'
        Invoke-Helper InstallOpenAlAddon | Out-Null
        $openAlManifest.version = '1.25.2'
        [IO.File]::WriteAllText(
            (Join-Path $openAlAddon 'addon-manifest.json'),
            ($openAlManifest | ConvertTo-Json -Depth 5),
            [Text.UTF8Encoding]::new($false)
        )
        Assert-True ((Invoke-Helper GetOpenAlAddonStatus) -eq 'Different version|1.25.1') 'OpenAL detects an installation from a different payload version'
        Invoke-Helper UninstallOpenAlAddon | Out-Null
        Assert-True ([IO.File]::ReadAllText($openAlDllDestination) -eq 'original OpenAL') 'OpenAL uninstalls a recorded older payload version'
        $openAlManifest.version = '1.25.1'
        [IO.File]::WriteAllText(
            (Join-Path $openAlAddon 'addon-manifest.json'),
            ($openAlManifest | ConvertTo-Json -Depth 5),
            [Text.UTF8Encoding]::new($false)
        )
        Invoke-Helper InstallOpenAlAddon | Out-Null
        [IO.File]::WriteAllText((Join-Path $openAlGame 'Configure_Audio.bat'), 'user replacement')
        Invoke-Helper UninstallOpenAlAddon | Out-Null
        Assert-True ([IO.File]::ReadAllText((Join-Path $openAlGame 'Configure_Audio.bat')) -eq 'user replacement') 'OpenAL uninstall preserves modified files it did not replace originally'
        Remove-Item -LiteralPath (Join-Path $openAlGame 'Configure_Audio.bat') -Force
    }
    finally {
        Pop-Location
        Remove-Item Env:OPENAL_ADDON_ROOT -ErrorAction SilentlyContinue
    }

    $fixture = Join-Path $work 'game'
    New-Item -ItemType Directory -Path @(
        $fixture
        (Join-Path $fixture 'starsector-core')
        (Join-Path $fixture 'mikohime')
        (Join-Path $fixture 'mikohime\bg')
        (Join-Path $fixture 'mikohime\configurator')
        (Join-Path $fixture 'mikohime\configurator\windows')
    ) -Force | Out-Null
    New-Item -ItemType File -Path (Join-Path $fixture 'starsector.exe') | Out-Null
    Copy-Item -LiteralPath (Join-Path $cmdSource 'Configure_Me.cmd') -Destination $fixture
    Get-ChildItem -LiteralPath $cmdSource -File |
        Where-Object { $_.Name -ne 'Configure_Me.cmd' } |
        Copy-Item -Destination (Join-Path $fixture 'mikohime\configurator\windows')
    Copy-Item -LiteralPath (Join-Path $repoRoot 'src\build\dist\windows\mikohime\configurator\shared') -Destination (Join-Path $fixture 'mikohime\configurator') -Recurse
    Get-ChildItem -LiteralPath (Join-Path $fixture 'mikohime\configurator\shared\logging') -File |
        ForEach-Object {
            $text = [IO.File]::ReadAllText($_.FullName) -replace "`r`n", "`n"
            [IO.File]::WriteAllText($_.FullName, $text, [Text.UTF8Encoding]::new($false))
        }
    Copy-Item -LiteralPath (Join-Path $repoRoot 'distribution\windows\configuration\DefaultPath') -Destination (Join-Path $fixture 'mikohime\DefaultPath')
    [IO.File]::WriteAllText((Join-Path $fixture 'mikohime\bg\gamma_bg.jpg'), 'GAMMA')
    [IO.File]::WriteAllText((Join-Path $fixture 'mikohime\bg\toadsector.jpg'), 'TOADSECTOR')

    foreach ($major in 17, 27, 28) {
        $javaFolder = "jdk-test-$major"
        $javaBin = Join-Path $fixture "$javaFolder\bin"
        New-Item -ItemType Directory -Path $javaBin -Force | Out-Null
        New-Item -ItemType File -Path (Join-Path $javaBin 'java.exe') -Force | Out-Null
        New-Item -ItemType File -Path (Join-Path $javaBin 'javaw.exe') -Force | Out-Null
        $env:MIKO_JAVA = $javaFolder
        $env:MIKO_JAVA_VERSION = "$major"
        $env:MIKO_HEAP_MIB = '8192'
        $env:MIKO_LOGGING = if ($major -eq 28) { 'Minimal' } else { 'Full' }
        $env:MIKO_BACKGROUND = if ($major -eq 28) { 'toadsector' } else { '' }
        Push-Location $fixture
        try {
            $runOutput = (& cmd.exe /d /c 'call .\Configure_Me.cmd --non-interactive' 2>&1 | Out-String).Trim()
            $exitCode = $LASTEXITCODE
        }
        finally {
            Pop-Location
        }
        Assert-True ($exitCode -eq 0) "Java $major non-interactive generation succeeds ($runOutput)"
        $generated = Get-Content -LiteralPath (Join-Path $fixture 'Miko_Simple.txt')
        Assert-True (!($generated -match '^-XX:.*(Compiler|Tiered|CodeCache)')) "Java $major leaves the compiler at default settings"
        $expectedMin = if ($major -eq 28) { '-Xms2048m' } else { '-Xms8192m' }
        Assert-True ($generated -contains $expectedMin) "Java $major generated minimum heap"
        Assert-True ($generated -contains '-Xmx8192m') "Java $major generated maximum heap"
        Assert-True ($generated -contains 'com.fs.starfarer.StarfarerLauncher') "Java $major generated launcher class"
        $silentLauncherPath = Join-Path $fixture 'Miko_Silent.bat'
        Assert-True (Test-Path -LiteralPath $silentLauncherPath) "Java $major generated silent launcher"
        $silentLauncher = [IO.File]::ReadAllText($silentLauncherPath)
        Assert-True ($silentLauncher.Contains("start """" ""..\$javaFolder\bin\javaw.exe"" @..\Miko_Simple.txt")) "Java $major silent launcher uses its selected javaw and generated arguments"
        Assert-True ($silentLauncher.Contains("exit /b")) "Java $major silent launcher exits after starting the game"
        if ($major -eq 28) {
            Assert-True ($generated -contains '-XX:+UseShenandoahGC' -and $generated -notcontains '-XX:+UseG1GC') 'Java 28 defaults to Shenandoah'
            Assert-True ($generated -contains '-Xlog:async') 'Java 28 keeps asynchronous logging enabled'
            Assert-True ($generated -contains '#-DAsyncLogger.WaitStrategy=busyspin') 'Java 28 keeps busy-spin disabled'
            Assert-True ((Get-Content -LiteralPath (Join-Path $fixture 'mikohime\launcher_bg.jpg') -Raw) -eq 'TOADSECTOR') 'Toadsector background is committed with configuration'
        }
    }

    # GitHub Actions extracts the JDK into a directory named _temp.
    $runnerJava = Join-Path $work '_temp\runtime28\jdk-28+29'
    New-Item -ItemType Directory -Path "$runnerJava\bin" -Force | Out-Null
    New-Item -ItemType File -Path "$runnerJava\bin\java.exe", "$runnerJava\bin\javaw.exe" | Out-Null
    $previousJava = $env:MIKO_JAVA
    Push-Location $fixture
    try {
        $env:MIKO_JAVA = $runnerJava
        $runOutput = (& cmd.exe /d /c 'call .\Configure_Me.cmd --non-interactive' 2>&1 | Out-String).Trim()
        Assert-True ($LASTEXITCODE -eq 0) "Generation with an absolute JDK path under _temp succeeds ($runOutput)"
        $silentLauncher = [IO.File]::ReadAllText($silentLauncherPath)
        Assert-True ($silentLauncher.Contains("start """" ""$runnerJava\bin\javaw.exe"" @..\Miko_Simple.txt")) 'Silent launcher preserves the absolute JDK path under _temp'
    } finally {
        $env:MIKO_JAVA = $previousJava
        Pop-Location
    }

    $previousGC=$env:MIKO_GC
    $beforeGC=[IO.File]::ReadAllText((Join-Path $fixture 'Miko_Simple.txt'))
    Push-Location $fixture
    try {
        $env:MIKO_GC='tuned'
        & cmd.exe /d /c 'call .\Configure_Me.cmd --non-interactive' | Out-Null
        Assert-True ($LASTEXITCODE -ne 0 -and [IO.File]::ReadAllText((Join-Path $fixture 'Miko_Simple.txt')) -ceq $beforeGC) 'Retired collector rejected without overwriting launcher settings'
    } finally {
        $env:MIKO_GC=$previousGC
        Pop-Location
    }
    try {
        $env:MIKO_COMPILER='combat'
        Push-Location $fixture
        try { & cmd.exe /d /c 'call .\Configure_Me.cmd --non-interactive' | Out-Null; $status=$LASTEXITCODE }
        finally { Pop-Location }
        $generated=Get-Content (Join-Path $fixture 'Miko_Simple.txt')
        Assert-True ($status -eq 0 -and !($generated -match '^-XX:.*Compiler')) 'Legacy compiler setting is ignored'
        Assert-True ((Get-Content (Join-Path $fixture 'Miko_Info.txt') -Raw) -notmatch 'Compiler profile') 'Compiler profile omitted from summary'
    } finally { Remove-Item Env:MIKO_COMPILER -ErrorAction SilentlyContinue }

    try {
        foreach ($mode in 'efficient','balanced','performance','custom','invalid') {
            $env:MIKO_MEMORY_MODE = $mode
            if ($mode -in 'custom','invalid') {
                $env:MIKO_MEMORY_MODE='balanced'
                $env:MIKO_INITIAL_MIB=if ($mode -eq 'invalid') { '9999' } else { '768' }
                $env:MIKO_ASYNC='0'
                $env:MIKO_PRETOUCH='1'
                $env:MIKO_DIAGNOSTICS='1'
            }
            Push-Location $fixture
            try { & cmd.exe /d /c 'call .\Configure_Me.cmd --non-interactive' | Out-Null; $result=$LASTEXITCODE }
            finally { Pop-Location }
            if ($mode -eq 'invalid') {
                Assert-True ($result -ne 0) 'Oversized initial heap rejected'
                continue
            }
            Assert-True ($result -eq 0) "Generation: $mode"
            $generated=Get-Content (Join-Path $fixture 'Miko_Simple.txt')
            $min=@{efficient=1024;balanced=2048;performance=8192;custom=768}[$mode]
            $sign=if ($mode -in 'performance','custom') { '+' } else { '-' }
            Assert-True ($generated -contains "-Xms${min}m") "Minimum: $mode"
            Assert-True ($generated -contains "-XX:${sign}AlwaysPreTouch") "Pre-touch: $mode"
            if ($mode -eq 'custom') {
                Assert-True (($generated -join ' ') -match 'diagnostics.jar' -and ($generated -join ' ') -notmatch 'logging.jar') 'Diagnostics with synchronous logging'
            }
        }
    } finally {
        Remove-Item Env:MIKO_MEMORY_MODE,Env:MIKO_INITIAL_MIB,Env:MIKO_ASYNC,Env:MIKO_DIAGNOSTICS,Env:MIKO_PRETOUCH -ErrorAction SilentlyContinue
    }
    $frJar = Join-Path $fixture 'starsector-core\fr.jar'
    $frAgentJar = Join-Path $fixture 'starsector-core\fr.agent.jar'
    $env:MIKO_FAST_RENDERING = '1'
    $frCases = @(
        @{ Name = '1.0.0rc1 single jar'; Entry = 'com/genir/renderer/Version.class'; Content = "v1.0.0rc1`0"; LegacyAgent = $false; Expected = '-javaagent:fr.jar' }
        @{ Name = '1.0.0 with stale legacy agent'; Entry = 'com/genir/renderer/Version.class'; Content = "v1.0.0rc1`0"; LegacyAgent = $true; Expected = '-javaagent:fr.jar' }
        @{ Name = '1.0.0 prerelease manifest'; Entry = 'META-INF/MANIFEST.MF'; Content = "Implementation-Version: 1.0.0-rc1`r`n"; LegacyAgent = $false; Expected = '-javaagent:fr.jar' }
        @{ Name = '1.0.2 single jar'; Entry = 'com/genir/renderer/Version.class'; Content = "v1.0.2`0"; LegacyAgent = $false; Expected = '-javaagent:fr.jar' }
        @{ Name = '1.1.0 with stale legacy agent'; Entry = 'META-INF/MANIFEST.MF'; Content = "Implementation-Version: 1.1.0`r`n"; LegacyAgent = $true; Expected = '-javaagent:fr.jar' }
        @{ Name = '2.0.0 single jar'; Entry = 'com/genir/renderer/Version.class'; Content = "v2.0.0`0"; LegacyAgent = $false; Expected = '-javaagent:fr.jar' }
        @{ Name = 'older version with agent'; Entry = 'com/genir/renderer/Version.class'; Content = "v0.8.7`0"; LegacyAgent = $true; Expected = '-javaagent:fr.agent.jar' }
        @{ Name = 'older version without agent'; Entry = 'com/genir/renderer/Version.class'; Content = "v0.8.7`0"; LegacyAgent = $false; Expected = '' }
        @{ Name = 'unknown version with agent'; Entry = 'META-INF/MANIFEST.MF'; Content = "Manifest-Version: 1.0`r`n"; LegacyAgent = $true; Expected = '-javaagent:fr.agent.jar' }
        @{ Name = 'unknown version without agent'; Entry = 'META-INF/MANIFEST.MF'; Content = "Manifest-Version: 1.0`r`n"; LegacyAgent = $false; Expected = '' }
    )
    foreach ($case in $frCases) {
        Remove-Item -LiteralPath $frJar, $frAgentJar -Force -ErrorAction SilentlyContinue
        New-TestJar $frJar $case.Entry $case.Content
        if ($case.LegacyAgent) {
            New-TestJar $frAgentJar 'META-INF/MANIFEST.MF' "Manifest-Version: 1.0`r`n"
        }
        Push-Location $fixture
        try {
            $frOutput = (& cmd.exe /d /c 'call .\Configure_Me.cmd --non-interactive' 2>&1 | Out-String).Trim()
            $frExit = $LASTEXITCODE
        }
        finally {
            Pop-Location
        }
        Assert-True ($frExit -eq 0) "$($case.Name) generation succeeds ($frOutput)"
        $generated = Get-Content -LiteralPath (Join-Path $fixture 'Miko_Simple.txt')
        $frAgents = @($generated | Where-Object { $_ -in @('-javaagent:fr.jar', '-javaagent:fr.agent.jar') })
        if ($case.Expected) {
            Assert-True ($frAgents.Count -eq 1 -and $frAgents[0] -eq $case.Expected) "$($case.Name) selects the correct agent"
            Assert-True (@($generated | Where-Object { $_ -like '-classpath fr.jar;*' }).Count -eq 1) "$($case.Name) includes fr.jar on the classpath"
        }
        else {
            Assert-True ($frAgents.Count -eq 0) "$($case.Name) does not enable Fast Rendering"
            Assert-True (@($generated | Where-Object { $_ -like '-classpath fr.jar;*' }).Count -eq 0) "$($case.Name) excludes fr.jar from the classpath"
        }
    }
    Remove-Item -LiteralPath $frJar, $frAgentJar -Force -ErrorAction SilentlyContinue
    Remove-Item Env:MIKO_FAST_RENDERING -ErrorAction SilentlyContinue

    New-TestJar $frJar 'META-INF/MANIFEST.MF' "Implementation-Version: 1.0.0`r`n"
    $cacheJar = Join-Path $fixture 'starsector-core\fr-resource-cache-agent.jar'
    $env:MIKO_FAST_RENDERING = '1'
    $env:MIKO_RESOURCE_CACHE = '1'
    $cachePrefix = '-javaagent:fr-resource-cache-agent.jar=gameRoot=.,installRoot=..,cacheDir=..\\fr-resource-cache,flushDelaySeconds=30'
    $cacheCases = @(
        @{ Name = 'older'; Version = '0.5.9'; Memory = ',memoryCacheMiB=128' }
        @{ Name = 'boundary prerelease'; Version = '0.6.0-rc1'; Memory = ',memoryCacheMiB=128' }
        @{ Name = 'boundary'; Version = '0.6.0'; Memory = '' }
        @{ Name = 'newer'; Version = '0.6.1'; Memory = '' }
        @{ Name = 'newer major'; Version = '1.0.0'; Memory = '' }
        @{ Name = 'unknown'; Version = 'unknown'; Memory = ',memoryCacheMiB=128' }
        @{ Name = 'unparseable'; Version = '999999999999999999999.6.0'; Memory = ',memoryCacheMiB=128' }
        @{ Name = 'malformed suffix'; Version = '0.6.1broken'; Memory = ',memoryCacheMiB=128' }
    )
    foreach ($case in $cacheCases) {
        Remove-Item -LiteralPath $cacheJar -Force -ErrorAction SilentlyContinue
        New-TestJar $cacheJar 'META-INF/MANIFEST.MF' "Implementation-Version: $($case.Version)`r`n"
        Push-Location $fixture
        try {
            $cacheOutput = (& cmd.exe /d /c 'call .\Configure_Me.cmd --non-interactive' 2>&1 | Out-String).Trim()
            $cacheExit = $LASTEXITCODE
        }
        finally {
            Pop-Location
        }
        Assert-True ($cacheExit -eq 0) "$($case.Name) Resource Cache generation succeeds ($cacheOutput)"
        $generated = @(Get-Content -LiteralPath (Join-Path $fixture 'Miko_Simple.txt'))
        $cacheAgents = @($generated | Where-Object { $_ -like '-javaagent:fr-resource-cache-agent.jar=*' })
        $expected = "$cachePrefix$($case.Memory),maxFileSize=1048576"
        Assert-True ($cacheAgents.Count -eq 1 -and $cacheAgents[0] -ceq $expected) "$($case.Name) Resource Cache argument matches exactly"
        Assert-True ([array]::IndexOf($generated, $expected) -lt [array]::IndexOf($generated, '-javaagent:fr.jar')) "$($case.Name) Resource Cache agent precedes Fast Rendering"
    }
    Remove-Item -LiteralPath $frJar, $cacheJar -Force
    Remove-Item Env:MIKO_FAST_RENDERING, Env:MIKO_RESOURCE_CACHE -ErrorAction SilentlyContinue

    [IO.File]::WriteAllText((Join-Path $fixture 'mikohime\bg\Community background.JPG'), 'CUSTOM BACKGROUND')
    $env:MIKO_JAVA = 'jdk-test-28'
    $env:MIKO_JAVA_VERSION = '28'
    $env:MIKO_HEAP_MIB = '8192'
    $env:MIKO_BACKGROUND = 'custom:Community background.JPG'
    Push-Location $fixture
    try {
        $customBackgroundOutput = (& cmd.exe /d /c 'call .\Configure_Me.cmd --non-interactive' 2>&1 | Out-String).Trim()
        $customBackgroundExit = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    Assert-True ($customBackgroundExit -eq 0) "custom JPG background generation succeeds ($customBackgroundOutput)"
    Assert-True ([IO.File]::ReadAllText((Join-Path $fixture 'mikohime\launcher_bg.jpg')) -eq 'CUSTOM BACKGROUND') 'non-interactive configuration installs a custom JPG background'
    Assert-True ((Get-Content -LiteralPath (Join-Path $fixture 'Miko_Info.txt') -Raw).Contains('Custom (Community background.JPG)')) 'configuration summary records the custom background'

    New-Item -ItemType Directory -Path (Join-Path $fixture '.configure_me.lock') | Out-Null
    Push-Location $fixture
    try {
        $lockedOutput = (& cmd.exe /d /c 'call .\Configure_Me.cmd --non-interactive' 2>&1 | Out-String)
        $lockedExit = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    Assert-True ($lockedExit -ne 0) 'non-interactive mode rejects an existing lock'
    Assert-True (-not $lockedOutput.Contains('Press any key')) 'non-interactive lock failure does not pause'
    Remove-Item -LiteralPath (Join-Path $fixture '.configure_me.lock') -Recurse -Force

    Remove-Item -LiteralPath (Join-Path $fixture 'starsector.exe')
    Push-Location $fixture
    try {
        $invalidOutput = (& cmd.exe /d /c 'call .\Configure_Me.cmd --non-interactive' 2>&1 | Out-String)
        $invalidExit = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    Assert-True ($invalidExit -ne 0) 'non-interactive mode rejects an invalid installation'
    Assert-True (-not $invalidOutput.Contains('Press any key')) 'non-interactive installation failure does not pause'

    Write-Host "`nAll $passed Windows configurator checks passed."
    $global:LASTEXITCODE = 0
}
finally {
    Remove-Item Env:MIKO_JAVA -ErrorAction SilentlyContinue
    Remove-Item Env:MIKO_JAVA_VERSION -ErrorAction SilentlyContinue
    Remove-Item Env:MIKO_HEAP_MIB -ErrorAction SilentlyContinue
    Remove-Item Env:MIKO_LOGGING -ErrorAction SilentlyContinue
    Remove-Item Env:MIKO_BACKGROUND -ErrorAction SilentlyContinue
    Remove-Item Env:MIKO_FAST_RENDERING -ErrorAction SilentlyContinue
    Remove-Item Env:UPDATE_TEST_AVAILABLE -ErrorAction SilentlyContinue
    Remove-Item Env:UPDATE_TEST_INSTALLED -ErrorAction SilentlyContinue
    Remove-Item Env:UPDATE_TEST_LATEST -ErrorAction SilentlyContinue
    Remove-Item Env:OPENAL_ADDON_ROOT -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
