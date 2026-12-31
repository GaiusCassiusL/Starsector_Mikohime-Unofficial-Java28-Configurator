param(
    [Parameter(Mandatory = $true)]
    [ValidateSet(
        'RuntimeFiles','RestoreConfiguration','InstallConfiguration','RegisterOwner','ClearStaleLock',
        'Snapshot','CheckComponentUpdates',
        'CompareVersions',
        'CopyCustomBackground',
        'DetectUnsafeNames',
        'DetectVramOptimizer',
        'GetJarVersion',
        'GetCustomBackgrounds',
        'GetMemorySummary',
        'GetOpenAlAddonStatus',
        'GetPrepatcherVersion',
        'GetSystemInfo',
        'InstallJdk',
        'InstallOpenAlAddon',
        'InstallResourceCache',
        'ListJavaFolders',
        'ListPrepatcherFolders',
        'OpenUrl',
        'OpenAudioConfigurator',
        'RecoverOpenAlAddon',
        'RemoveDirectory',
        'RenderProfile',
        'ResourceCacheUsesDefaultMemory',
        'SelectCustomBackground',
        'ValidateCustomBackgroundName',
        'TestUnsafeInput',
        'UninstallOpenAlAddon',
        'ValidateArgs'
    )]
    [string]$Action
)

$ErrorActionPreference = 'Stop'

function Get-RequiredEnvironmentValue {
    param([string]$Name)

    $value = [Environment]::GetEnvironmentVariable($Name)
    if ([string]::IsNullOrWhiteSpace($value)) {
        throw "Required environment variable is missing: $Name"
    }
    return $value
}

function Get-SafeComponentDirectories {
    param([string[]]$Patterns, [string]$Root = '.')

    $bad = [char[]](33, 34, 37, 38, 40, 41, 60, 62, 94, 124)
    foreach ($pattern in $Patterns) {
        Get-ChildItem -LiteralPath $Root -Directory -Filter $pattern -ErrorAction SilentlyContinue |
            Where-Object { $_.Name.IndexOfAny($bad) -lt 0 }
    }
}

function Get-CustomBackgroundFiles {
    param([string]$Root)

    if (-not (Test-Path -LiteralPath $Root -PathType Container)) {
        throw "Background directory was not found: $Root"
    }
    $builtInNames = @('default_bg.jpg', 'pather_bg.jpg', 'mimikko_bg.jpg', 'gamma_bg.jpg', 'toadsector.jpg')
    return @(
        Get-ChildItem -LiteralPath $Root -File |
            Where-Object { $_.Extension -ieq '.jpg' -and $_.Name -notin $builtInNames } |
            Sort-Object Name
    )
}

function Copy-CustomBackground {
    param([string]$Name, [string]$Root, [string]$Target)

    if ([string]::IsNullOrWhiteSpace($Name) -or [IO.Path]::GetFileName($Name) -cne $Name -or
        [IO.Path]::GetExtension($Name) -ine '.jpg') {
        throw 'Select a JPG filename from mikohime\bg.'
    }
    $source = Get-CustomBackgroundFiles -Root $Root |
        Where-Object { $_.Name -ceq $Name } |
        Select-Object -First 1
    if ($null -eq $source) {
        throw "Custom JPG background was not found in mikohime\bg: $Name"
    }

    $targetPath = [IO.Path]::GetFullPath($Target)
    $pendingPath = "$targetPath.$([guid]::NewGuid().ToString('N')).pending"
    try {
        Copy-Item -LiteralPath $source.FullName -Destination $pendingPath
        Move-Item -LiteralPath $pendingPath -Destination $targetPath -Force
    }
    finally {
        Remove-Item -LiteralPath $pendingPath -Force -ErrorAction SilentlyContinue
    }
    Write-Output "Installed custom background: $Name"
}

function Select-CustomBackground {
    param([string]$Root, [string]$Target)

    $backgrounds = @(Get-CustomBackgroundFiles -Root $Root)
    if ($backgrounds.Count -eq 0) {
        Write-Host 'No custom JPG backgrounds found in mikohime\bg.'
        return $false
    }
    Write-Host 'Custom JPG backgrounds:'
    for ($index = 0; $index -lt $backgrounds.Count; $index++) {
        Write-Host ("  {0}. {1}" -f ($index + 1), $backgrounds[$index].Name)
    }
    while ($true) {
        Write-Host -NoNewline 'Enter the number of the background to install, or B to return to the background menu: '
        $selection = [Console]::In.ReadLine()
        if ($selection -match '^[Bb]$') {
            Write-Host 'Returning to the launcher background menu.'
            return $false
        }
        if ($selection -notmatch '^[1-9][0-9]*$') {
            Write-Host 'Enter a listed number, or B to go back.'
            continue
        }
        $selectedIndex = [int]$selection - 1
        if ($selectedIndex -ge $backgrounds.Count) {
            Write-Host 'That number is not in the list. Try again, or enter B to go back.'
            continue
        }
        Copy-CustomBackground -Name $backgrounds[$selectedIndex].Name -Root $Root -Target $Target
        return $true
    }
}

function Test-SafeCustomBackgroundName {
    param([string]$Name)

    if ([string]::IsNullOrWhiteSpace($Name) -or
        # @gui-replace AllowArtwork
        $Name -notmatch '^[A-Za-z0-9 _.-]+\.jpg$' -or
        # @endgui
        [IO.Path]::GetFileName($Name) -cne $Name -or
        $Name -in @('.', '..')) {
        return $false
    }
    return $true
}

function Get-VersionFromJar {
    param([string]$Path, [bool]$Strict = $false)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $jar = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $manifest = $jar.GetEntry('META-INF/MANIFEST.MF')
        if ($null -ne $manifest) {
            $reader = [IO.StreamReader]::new($manifest.Open())
            try {
                $text = $reader.ReadToEnd()
            }
            finally {
                $reader.Dispose()
            }
            $attribute = [regex]::Match(
                $text,
                '(?im)^(?:Implementation-Version|Bundle-Version|Specification-Version):\s*([^\r\n]+)'
            )
            if ($attribute.Success) {
                if ($Strict) {
                    $version = [regex]::Match(
                        $attribute.Groups[1].Value,
                        '^\s*v?(\d+\.\d+\.\d+(?:\.\d+)?(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?)\s*$',
                        'IgnoreCase'
                    )
                    if ($version.Success) {
                        return $version.Groups[1].Value
                    }
                    return $null
                }
                $version = [regex]::Match(
                    $attribute.Groups[1].Value,
                    '\d+(?:\.\d+){1,3}(?:[-+][0-9A-Za-z.-]+)?'
                )
                if ($version.Success) {
                    return $version.Value
                }
            }
        }

        $rendererVersion = $jar.GetEntry('com/genir/renderer/Version.class')
        if ($null -ne $rendererVersion) {
            $stream = $rendererVersion.Open()
            try {
                $memory = [IO.MemoryStream]::new()
                $stream.CopyTo($memory)
                $text = [Text.Encoding]::ASCII.GetString($memory.ToArray())
            }
            finally {
                $stream.Dispose()
            }
            $version = [regex]::Match($text, 'v(\d+(?:\.\d+){1,3})')
            if ($version.Success) {
                return $version.Groups[1].Value
            }
        }
    }
    finally {
        $jar.Dispose()
    }
    return $null
}

function ConvertTo-Version {
    param([string]$Text)

    if ([string]::IsNullOrWhiteSpace($Text)) {
        return $null
    }
    $match = [regex]::Match($Text, '\d+(?:\.\d+){0,3}')
    if (-not $match.Success) {
        return $null
    }
    try {
        return [version]$match.Value
    }
    catch {
        return $null
    }
}

function Compare-ComponentVersions {
    param(
        [string]$Available,
        [string]$InstalledVersions,
        [string]$LatestVersion
    )

    $latest = ConvertTo-Version $LatestVersion
    if ($null -eq $latest) {
        return 'Unable to determine the latest release'
    }
    $latestLabel = "v$latest"
    if ($Available -ne 'Yes') {
        return "Not installed (latest $latestLabel)"
    }

    $installedParts = @($InstalledVersions.Trim(';').Split(';', [StringSplitOptions]::RemoveEmptyEntries))
    if ($installedParts.Count -eq 0) {
        return "Installed version unknown (latest $latestLabel)"
    }
    $installed = foreach ($part in $installedParts) {
        $version = ConvertTo-Version $part
        if ($null -eq $version) {
            return "Installed version unknown (latest $latestLabel)"
        }
        $version
    }
    if ($installed | Where-Object { $_ -lt $latest }) {
        return "Update available: $latestLabel"
    }
    if ($installed | Where-Object { $_ -gt $latest }) {
        return "Newer than published release $latestLabel"
    }
    return "Current ($latestLabel)"
}

function Get-LatestReleaseVersion {
    param([string]$ApiUrl)

    $headers = @{
        Accept = 'application/vnd.github+json'
        'User-Agent' = 'Mikohime-Java-Configurator'
        'X-GitHub-Api-Version' = '2022-11-28'
    }
    # @gui RequireInternet
    $release = Invoke-RestMethod -Uri $ApiUrl -Headers $headers -TimeoutSec 15
    $version = ConvertTo-Version ([string]$release.tag_name)
    if ($null -eq $version) {
        throw "Release tag does not contain a version: $($release.tag_name)"
    }
    return "v$version"
}

function Write-ComponentUpdateStatus {
    param(
        [string]$Name,
        [string]$AvailableVariable,
        [string]$InstalledVariable,
        [string]$ApiVariable
    )

    $available = Get-RequiredEnvironmentValue $AvailableVariable
    $installed = [Environment]::GetEnvironmentVariable($InstalledVariable)
    try {
        $latest = Get-LatestReleaseVersion (Get-RequiredEnvironmentValue $ApiVariable)
        $status = Compare-ComponentVersions $available $installed $latest
    }
    catch {
        $status = 'Unable to check'
    }
    Write-Output ('{0,-18}: {1}' -f $Name, $status)
}

function Get-VramOptimizer {
    if (-not (Test-Path -LiteralPath 'mods' -PathType Container)) {
        return
    }

    foreach ($directory in Get-ChildItem -LiteralPath 'mods' -Directory) {
        $metadata = Join-Path $directory.FullName 'mod_info.json'
        if (-not (Test-Path -LiteralPath $metadata -PathType Leaf)) {
            continue
        }
        $raw = [IO.File]::ReadAllText($metadata)
        if ($raw -notmatch '(?im)"id"\s*:\s*"VramOptimizer"' -or $raw -notmatch '^\s*\{') { continue }
        try { $info = ConvertFrom-Json -InputObject $raw -ErrorAction Stop }
        catch { continue }
        if ($info.id -isnot [string] -or $info.id -ne 'VramOptimizer') { continue }

        $version = 'version unknown'
        $versionFile = Join-Path $directory.FullName 'VOpt.version'
        if (Test-Path -LiteralPath $versionFile -PathType Leaf) {
            try {
                $data = Get-Content -LiteralPath $versionFile -Raw | ConvertFrom-Json
                $value = $data.modVersion
                if ([int]$value.major -ge 0 -and [int]$value.minor -ge 0 -and [int]$value.patch -ge 0) {
                    $version = "v$($value.major).$($value.minor).$($value.patch)"
                }
            }
            catch {
                $version = 'version unknown'
            }
        }
        if ($version -eq 'version unknown') {
            $label = Join-Path $directory.FullName 'VOpt_VERSION.txt'
            if (Test-Path -LiteralPath $label -PathType Leaf) {
                $match = [regex]::Match([IO.File]::ReadAllText($label), '(?i)\bv?(\d+(?:\.\d+){1,3})\b')
                if ($match.Success) {
                    $version = "v$($match.Groups[1].Value)"
                }
            }
        }
        if ($env:GUI_ACTION -eq 'scan') {
            # Keep Unicode and CMD metacharacters out of the batch protocol.
            $folder = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($directory.Name))
            Write-Output "Yes|$version|$folder"
        } else { Write-Output "Yes|$version" }
        return
    }
}

# @gui TransferHelpers
function Install-Jdk {
    $url = Get-RequiredEnvironmentValue 'JDK_INSTALL_URL'
    $expectedHash = Get-RequiredEnvironmentValue 'JDK_INSTALL_HASH'
    $archivePath = Get-RequiredEnvironmentValue 'JDK_INSTALL_ZIP'
    $extractPath = Get-RequiredEnvironmentValue 'JDK_INSTALL_EXTRACT'
    $destination = Get-RequiredEnvironmentValue 'JDK_INSTALL_DESTINATION'
    $major = Get-RequiredEnvironmentValue 'JDK_INSTALL_MAJOR'

    $ProgressPreference = 'SilentlyContinue'
    # @gui-replace JavaTransfer
    Invoke-WebRequest -Uri $url -OutFile $archivePath
    # @endgui
    if ($major -eq '28') {
        # Embedded PowerShell environments may not expose Get-FileHash.
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            $stream = [IO.File]::OpenRead($archivePath)
            try {
                $actualHash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '')
            } finally { $stream.Dispose() }
        } finally { $sha.Dispose() }
    } else {
        $actualHash = (Get-ContentDigest $archivePath)
    }
    # Do not expand the JDK until its bytes match the pinned archive for this platform.
    if ($actualHash -ne $expectedHash) {
        throw 'The downloaded JDK checksum does not match.'
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($archivePath, $extractPath)
    $javaFiles = @(
        Get-ChildItem -LiteralPath $extractPath -Filter java.exe -Recurse |
            Where-Object { -not $_.PSIsContainer -and $_.Directory.Name -eq 'bin' }
    )
    if ($javaFiles.Count -ne 1) {
        throw 'Unable to locate exactly one JDK installation in the archive.'
    }

    $java = $javaFiles[0]
    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $java.FullName
    $startInfo.Arguments = '-version'
    # @gui HideJavaProbe
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardError = $true
    $startInfo.RedirectStandardOutput = $true
    $process = [Diagnostics.Process]::Start($startInfo)
    $versionText = $process.StandardError.ReadToEnd() + $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()
    $versionMatch = [regex]::Match($versionText, 'version "(\d+)')
    if ($process.ExitCode -ne 0 -or -not $versionMatch.Success -or $versionMatch.Groups[1].Value -ne $major) {
        throw 'The downloaded archive contains the wrong Java version.'
    }

    $jdkHome = $java.Directory.Parent.FullName
    if (Test-Path -LiteralPath $destination) {
        throw 'The JDK destination was created while the download was running.'
    }
    # @gui BeforeJavaCommit
    [IO.Directory]::Move($jdkHome, $destination)
}

# @gui CacheHelpers
function Install-ResourceCache {
    $api = Get-RequiredEnvironmentValue 'RESOURCE_CACHE_API'
    $assetPrefix = Get-RequiredEnvironmentValue 'RESOURCE_CACHE_ASSET_PREFIX'
    $archivePath = Get-RequiredEnvironmentValue 'RESOURCE_CACHE_ZIP'
    $stagedJar = Get-RequiredEnvironmentValue 'RESOURCE_CACHE_STAGED_JAR'
    $destination = Get-RequiredEnvironmentValue 'RESOURCE_CACHE_DESTINATION'

    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $headers = @{
        Accept = 'application/vnd.github+json'
        'User-Agent' = 'Mikohime-Java-Configurator'
        'X-GitHub-Api-Version' = '2022-11-28'
    }
    # @gui-replace CacheRelease
    $release = Invoke-RestMethod -Uri $api -Headers $headers
    # @endgui
    $assets = @($release.assets | Where-Object { $_.name -like '*.zip' })
    if ($assets.Count -ne 1) {
        throw 'The latest release must contain exactly one ZIP asset.'
    }
    $asset = $assets[0]
    if (-not ([string]$asset.browser_download_url).StartsWith($assetPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The release asset URL is not trusted.'
    }
    $digestMatch = [regex]::Match([string]$asset.digest, '^sha256:([0-9a-fA-F]{64})$')
    if (-not $digestMatch.Success) {
        throw 'GitHub did not provide a valid SHA-256 digest for the release asset.'
    }
    if ([long]$asset.size -le 0 -or [long]$asset.size -gt 10MB) {
        throw 'The release asset size is invalid.'
    }

    # @gui-replace CacheTransfer
    Invoke-WebRequest -UseBasicParsing -Uri $asset.browser_download_url -OutFile $archivePath
    # @endgui
    if ((Get-ContentDigest $archivePath) -ne $digestMatch.Groups[1].Value) {
        throw 'The downloaded release checksum does not match GitHub digest.'
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        $entries = @(
            $archive.Entries |
                Where-Object {
                    [IO.Path]::GetFileName($_.FullName) -eq 'fr-resource-cache-agent.jar' -and
                    $_.Length -gt 0 -and $_.Length -le 10MB
                }
        )
        if ($entries.Count -ne 1) {
            throw 'The release does not contain exactly one valid agent JAR.'
        }
        $input = $entries[0].Open()
        $output = [IO.File]::Create($stagedJar)
        try {
            $input.CopyTo($output)
        }
        finally {
            $output.Dispose()
            $input.Dispose()
        }
    }
    finally {
        $archive.Dispose()
    }

    $jar = [IO.Compression.ZipFile]::OpenRead($stagedJar)
    try {
        $manifest = $jar.GetEntry('META-INF/MANIFEST.MF')
        if ($null -eq $manifest) {
            throw 'The agent JAR has no manifest.'
        }
        $reader = [IO.StreamReader]::new($manifest.Open())
        try {
            $manifestText = $reader.ReadToEnd()
        }
        finally {
            $reader.Dispose()
        }
        if ($manifestText -notmatch '(?m)^Premain-Class:\s*dev\.frresourcecache\.FrResourceCacheAgent\s*$') {
            throw 'The agent JAR manifest is not valid.'
        }
    }
    finally {
        $jar.Dispose()
    }

    # @gui-replace CacheCommit
    if (Test-Path -LiteralPath $destination) {
        throw 'The destination file was created while the download was running.'
    }
    [IO.File]::Move($stagedJar, $destination)
    # @endgui
}

function Resolve-ContainedPath {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$Relative
    )

    if ([IO.Path]::IsPathRooted($Relative) -or
        $Relative.Split([char[]]'\/') -contains '..') {
        throw "Unsafe relative path: $Relative"
    }
    $rootPath = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    $path = [IO.Path]::GetFullPath((Join-Path $rootPath $Relative))
    if (-not $path.StartsWith($rootPath, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path escapes its required root: $Relative"
    }
    return $path
}

function Get-OpenAlRoot {
    $gameRoot = [IO.Path]::GetFullPath((Get-Location).Path)
    $gameRootPrefix = $gameRoot.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    $configuredRoot = [Environment]::GetEnvironmentVariable('OPENAL_ADDON_ROOT')
    $addonRoot = if ([string]::IsNullOrWhiteSpace($configuredRoot)) {
        Join-Path $gameRoot 'mikohime\openal'
    }
    else {
        [IO.Path]::GetFullPath($configuredRoot)
    }
    if (-not ($addonRoot.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar).StartsWith(
        $gameRootPrefix,
        [StringComparison]::OrdinalIgnoreCase
    )) {
        throw 'The OpenAL add-on folder must be inside the game root.'
    }
    return [pscustomobject]@{
        GameRoot = $gameRoot
        AddonRoot = $addonRoot
        ManifestPath = Join-Path $addonRoot 'addon-manifest.json'
        StatePath = Join-Path $addonRoot 'install-state.json'
        BackupRoot = Join-Path $addonRoot 'DLLBK'
    }
}

function Download-OpenAlAddon {
    param([switch]$Force)

    $root = Get-OpenAlRoot
    if (-not $Force -and (Test-Path -LiteralPath $root.ManifestPath -PathType Leaf)) {
        return
    }

    $url = [Uri](Get-RequiredEnvironmentValue 'OpenAlAddonDownloadUrl')
    if ($url.Scheme -ne 'https' -or $url.Host -ne 'github.com') {
        throw 'The OpenAL add-on download URL is not trusted.'
    }
    $expectedHash = Get-RequiredEnvironmentValue 'OpenAlAddonDownloadSha256'
    if ($expectedHash -notmatch '^[0-9A-Fa-f]{64}$') {
        throw 'The OpenAL add-on download checksum is invalid.'
    }
    $version = Get-RequiredEnvironmentValue 'OpenAlAddonDownloadVersion'
    $mappings = @(
        [pscustomobject]@{ archive = 'mikohime/alsoft-config/alsoft-config.exe'; source = 'cfg/alsoft-config.exe'; destination = 'mikohime/alsoft-config/alsoft-config.exe' }
        [pscustomobject]@{ archive = 'mikohime/alsoft-config/libgcc_s_seh-1.dll'; source = 'cfg/libgcc_s_seh-1.dll'; destination = 'mikohime/alsoft-config/libgcc_s_seh-1.dll' }
        [pscustomobject]@{ archive = 'mikohime/alsoft-config/libstdc++-6.dll'; source = 'cfg/libstdc++-6.dll'; destination = 'mikohime/alsoft-config/libstdc++-6.dll' }
        [pscustomobject]@{ archive = 'mikohime/alsoft-config/libwinpthread-1.dll'; source = 'cfg/libwinpthread-1.dll'; destination = 'mikohime/alsoft-config/libwinpthread-1.dll' }
        [pscustomobject]@{ archive = 'mikohime/alsoft-config/platforms/qwindows.dll'; source = 'cfg/platforms/qwindows.dll'; destination = 'mikohime/alsoft-config/platforms/qwindows.dll' }
        [pscustomobject]@{ archive = 'mikohime/alsoft-config/Qt6Core.dll'; source = 'cfg/Qt6Core.dll'; destination = 'mikohime/alsoft-config/Qt6Core.dll' }
        [pscustomobject]@{ archive = 'mikohime/alsoft-config/Qt6Gui.dll'; source = 'cfg/Qt6Gui.dll'; destination = 'mikohime/alsoft-config/Qt6Gui.dll' }
        [pscustomobject]@{ archive = 'mikohime/alsoft-config/Qt6Widgets.dll'; source = 'cfg/Qt6Widgets.dll'; destination = 'mikohime/alsoft-config/Qt6Widgets.dll' }
        [pscustomobject]@{ archive = 'mikohime/alsoft-config/zlib1.dll'; source = 'cfg/zlib1.dll'; destination = 'mikohime/alsoft-config/zlib1.dll' }
        [pscustomobject]@{ archive = 'mikohime/windows/OpenAL32.dll'; source = 'win/OpenAL32.dll'; destination = 'mikohime/windows/OpenAL32.dll' }
        [pscustomobject]@{ archive = 'mikohime/windows/OpenAL64.dll'; source = 'win/OpenAL64.dll'; destination = 'mikohime/windows/OpenAL64.dll' }
        [pscustomobject]@{ archive = 'Configure_Audio.bat'; source = 'root/Configure_Audio.bat'; destination = 'Configure_Audio.bat' }
        [pscustomobject]@{ archive = 'oalinst.exe'; source = 'root/oalinst.exe'; destination = 'oalinst.exe' }
    )

    $transactionRoot = Join-Path $root.GameRoot ('mikohime\.openal-download-' + [guid]::NewGuid().ToString('N'))
    $archivePath = Join-Path $transactionRoot 'openal.zip'
    $stagedRoot = Join-Path $transactionRoot 'staged'
    $previousPayload = Join-Path $transactionRoot 'previous-payload'
    [void](New-Item -ItemType Directory -Path $stagedRoot -Force)
    try {
        $ProgressPreference = 'SilentlyContinue'
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        # @gui-replace AudioTransfer
        Invoke-WebRequest -UseBasicParsing -Uri $url.AbsoluteUri -OutFile $archivePath
        # @endgui
        if ((Get-Item -LiteralPath $archivePath).Length -le 0 -or
            (Get-Item -LiteralPath $archivePath).Length -gt 25MB -or
            (Get-ContentDigest $archivePath) -ne $expectedHash) {
            throw 'The downloaded OpenAL add-on archive failed validation.'
        }

        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [IO.Compression.ZipFile]::OpenRead($archivePath)
        try {
            $files = @($archive.Entries | Where-Object { -not [string]::IsNullOrEmpty($_.Name) })
            $expectedEntries = @($mappings.archive | Sort-Object)
            $actualEntries = @($files.FullName | ForEach-Object { $_.Replace('\', '/') } | Sort-Object)
            if (($expectedEntries -join "`n") -ne ($actualEntries -join "`n")) {
                throw 'The OpenAL add-on archive contains an unexpected file set.'
            }

            $manifestFiles = foreach ($mapping in $mappings) {
                $entry = $archive.GetEntry([string]$mapping.archive)
                if ($null -eq $entry -or $entry.Length -le 0 -or $entry.Length -gt 15MB) {
                    throw "The OpenAL add-on archive entry is invalid: $($mapping.archive)"
                }
                $destination = Resolve-ContainedPath (Join-Path $stagedRoot 'payload') ([string]$mapping.source)
                $parent = Split-Path -Parent $destination
                [void](New-Item -ItemType Directory -Path $parent -Force)
                $input = $entry.Open()
                $output = [IO.File]::Create($destination)
                try {
                    $input.CopyTo($output)
                }
                finally {
                    $output.Dispose()
                    $input.Dispose()
                }
                [pscustomobject]@{
                    source = [string]$mapping.source
                    destination = [string]$mapping.destination
                    sha256 = (Get-ContentDigest $destination)
                }
            }
        }
        finally {
            $archive.Dispose()
        }

        $manifest = [pscustomobject]@{
            name = 'OpenAL Soft Windows add-on'
            version = $version
            downloadUrl = $url.AbsoluteUri
            downloadSha256 = $expectedHash.ToUpperInvariant()
            files = @($manifestFiles)
        }
        [IO.File]::WriteAllText(
            (Join-Path $stagedRoot 'addon-manifest.json'),
            ($manifest | ConvertTo-Json -Depth 6) + "`r`n",
            [Text.UTF8Encoding]::new($false)
        )
        [IO.File]::WriteAllText(
            (Join-Path $stagedRoot 'README.txt'),
            "Downloaded OpenAL Soft $version add-on.`r`nSource: $($url.AbsoluteUri)`r`n`r`nRecommended settings:`r`n  Playback > Sample Format       : 32-bit float`r`n  Playback > Resampler Quality   : Maximum quality`r`n  HRTF > HRTF Render Method      : Maximum quality`r`n",
            [Text.UTF8Encoding]::new($false)
        )

        # @gui BeforeAudioSetup
        [void](New-Item -ItemType Directory -Path $root.AddonRoot -Force)
        $payloadPath = Join-Path $root.AddonRoot 'payload'
        if (Test-Path -LiteralPath $payloadPath) {
            [IO.Directory]::Move($payloadPath, $previousPayload)
        }
        try {
            [IO.Directory]::Move((Join-Path $stagedRoot 'payload'), $payloadPath)
            [IO.File]::Copy((Join-Path $stagedRoot 'addon-manifest.json'), $root.ManifestPath, $true)
            [IO.File]::Copy((Join-Path $stagedRoot 'README.txt'), (Join-Path $root.AddonRoot 'README.txt'), $true)
        }
        catch {
            Remove-Item -LiteralPath $payloadPath -Recurse -Force -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath $root.ManifestPath -Force -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath (Join-Path $root.AddonRoot 'README.txt') -Force -ErrorAction SilentlyContinue
            if (Test-Path -LiteralPath $previousPayload) {
                [IO.Directory]::Move($previousPayload, $payloadPath)
            }
            throw
        }
    }
    finally {
        Remove-Item -LiteralPath $transactionRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Get-OpenAlContext {
    param([switch]$VerifyPayload)

    $root = Get-OpenAlRoot
    $gameRoot = $root.GameRoot
    $addonRoot = $root.AddonRoot
    $manifestPath = $root.ManifestPath
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
        throw "OpenAL add-on manifest is missing: $manifestPath"
    }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ([string]::IsNullOrWhiteSpace([string]$manifest.version) -or @($manifest.files).Count -eq 0) {
        throw 'The OpenAL add-on manifest is invalid.'
    }

    $destinations = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in @($manifest.files)) {
        if ([string]::IsNullOrWhiteSpace([string]$file.source) -or
            [string]::IsNullOrWhiteSpace([string]$file.destination) -or
            [string]$file.sha256 -notmatch '^[0-9A-Fa-f]{64}$') {
            throw 'The OpenAL add-on manifest contains an invalid file entry.'
        }
        $source = Resolve-ContainedPath (Join-Path $addonRoot 'payload') ([string]$file.source)
        [void](Resolve-ContainedPath $gameRoot ([string]$file.destination))
        if (-not $destinations.Add([string]$file.destination)) {
            throw "The OpenAL add-on manifest repeats a destination: $($file.destination)"
        }
        if (-not (Test-Path -LiteralPath $source -PathType Leaf) -or
            ($VerifyPayload -and
                (Get-ContentDigest $source) -ne [string]$file.sha256)) {
            throw "OpenAL payload validation failed: $($file.source)"
        }
    }

    return [pscustomobject]@{
        GameRoot = $gameRoot
        AddonRoot = $addonRoot
        Manifest = $manifest
        StatePath = Join-Path $addonRoot 'install-state.json'
        BackupRoot = Join-Path $addonRoot 'DLLBK'
    }
}

function Read-OpenAlState {
    param($Context, [switch]$RequireCurrentManifest, [switch]$VerifyBackups)

    if (-not (Test-Path -LiteralPath $Context.StatePath -PathType Leaf)) {
        throw 'The OpenAL add-on installation state is missing.'
    }
    $state = Get-Content -LiteralPath $Context.StatePath -Raw | ConvertFrom-Json
    if ([string]::IsNullOrWhiteSpace([string]$state.version) -or @($state.files).Count -eq 0) {
        throw 'The OpenAL add-on installation state is invalid.'
    }
    if ($RequireCurrentManifest -and (
        [string]$state.version -ne [string]$Context.Manifest.version -or
        @($state.files).Count -ne @($Context.Manifest.files).Count
    )) {
        throw 'The OpenAL add-on installation state does not match this payload.'
    }
    $destinations = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in @($state.files)) {
        if ([string]::IsNullOrWhiteSpace([string]$entry.destination) -or
            [string]$entry.sha256 -notmatch '^[0-9A-Fa-f]{64}$' -or
            -not $destinations.Add([string]$entry.destination)) {
            throw 'The OpenAL add-on installation state contains an invalid file entry.'
        }
        [void](Resolve-ContainedPath $Context.GameRoot ([string]$entry.destination))
        if ([bool]$entry.existed) {
            if ([string]$entry.originalSha256 -notmatch '^[0-9A-Fa-f]{64}$') {
                throw "The OpenAL backup state is invalid: $($entry.destination)"
            }
            $backup = Resolve-ContainedPath $Context.BackupRoot ([string]$entry.destination)
            if (-not (Test-Path -LiteralPath $backup -PathType Leaf) -or
                ($VerifyBackups -and
                    (Get-ContentDigest $backup) -ne [string]$entry.originalSha256)) {
                throw "The OpenAL backup is missing or damaged: $($entry.destination)"
            }
        }
    }
    if ($RequireCurrentManifest) {
        foreach ($manifestFile in @($Context.Manifest.files)) {
            $matches = @($state.files | Where-Object {
                [string]$_.destination -eq [string]$manifestFile.destination -and
                [string]$_.sha256 -eq [string]$manifestFile.sha256
            })
            if ($matches.Count -ne 1) {
                throw "The OpenAL add-on state is missing a file: $($manifestFile.destination)"
            }
        }
    }
    return $state
}

function Copy-FileWithParent {
    param([string]$Source, [string]$Destination)

    $parent = Split-Path -Parent $Destination
    if (-not (Test-Path -LiteralPath $parent -PathType Container)) {
        [void](New-Item -ItemType Directory -Path $parent -Force)
    }
    [IO.File]::Copy($Source, $Destination, $true)
}

function Restore-OpenAlSnapshot {
    param($Context, [array]$Snapshot)

    for ($index = $Snapshot.Count - 1; $index -ge 0; $index--) {
        $item = $Snapshot[$index]
        $destination = Resolve-ContainedPath $Context.GameRoot ([string]$item.destination)
        if ([bool]$item.existed) {
            Copy-FileWithParent ([string]$item.snapshot) $destination
        }
        elseif (Test-Path -LiteralPath $destination -PathType Leaf) {
            Remove-Item -LiteralPath $destination -Force
        }
    }
}

function Install-OpenAlAddon {
    $root = Get-OpenAlRoot
    $downloadRequired = -not (Test-Path -LiteralPath $root.ManifestPath -PathType Leaf)
    if (-not $downloadRequired) {
        try {
            [void](Get-OpenAlContext -VerifyPayload)
        }
        catch {
            $downloadRequired = $true
        }
    }
    if ($downloadRequired) {
        Download-OpenAlAddon -Force
    }
    $context = Get-OpenAlContext -VerifyPayload
    $isRepair = Test-Path -LiteralPath $context.StatePath -PathType Leaf
    if (-not $isRepair -and (Test-Path -LiteralPath $context.BackupRoot)) {
        throw 'An incomplete OpenAL installation backup exists. Restore or remove it before installing.'
    }

    $state = $null
    if ($isRepair) {
        $state = Read-OpenAlState $context -RequireCurrentManifest -VerifyBackups
    }
    else {
        [void](New-Item -ItemType Directory -Path $context.BackupRoot -Force)
        try {
            $stateFiles = foreach ($file in @($context.Manifest.files)) {
                $destination = Resolve-ContainedPath $context.GameRoot ([string]$file.destination)
                if (Test-Path -LiteralPath $destination -PathType Container) {
                    throw "A directory blocks the OpenAL destination: $($file.destination)"
                }
                $existed = Test-Path -LiteralPath $destination -PathType Leaf
                $originalHash = $null
                if ($existed) {
                    $originalHash = (Get-ContentDigest $destination)
                    $backup = Resolve-ContainedPath $context.BackupRoot ([string]$file.destination)
                    Copy-FileWithParent $destination $backup
                }
                [pscustomobject]@{
                    source = [string]$file.source
                    destination = [string]$file.destination
                    sha256 = [string]$file.sha256
                    existed = $existed
                    originalSha256 = $originalHash
                }
            }
            $state = [pscustomobject]@{
                version = [string]$context.Manifest.version
                installedAt = [DateTime]::UtcNow.ToString('o')
                files = @($stateFiles)
            }
        }
        catch {
            Remove-Item -LiteralPath $context.BackupRoot -Recurse -Force -ErrorAction SilentlyContinue
            throw
        }
    }

    $transactionRoot = Join-Path $context.AddonRoot ('.openal-transaction-' + [guid]::NewGuid().ToString('N'))
    $snapshotRoot = Join-Path $transactionRoot 'current'
    [void](New-Item -ItemType Directory -Path $snapshotRoot -Force)
    # @gui BeforeAudioUpdate
    $snapshot = @()
    try {
        foreach ($file in @($context.Manifest.files)) {
            $destination = Resolve-ContainedPath $context.GameRoot ([string]$file.destination)
            $existed = Test-Path -LiteralPath $destination -PathType Leaf
            $snapshotPath = Resolve-ContainedPath $snapshotRoot ([string]$file.destination)
            if ($existed) {
                Copy-FileWithParent $destination $snapshotPath
            }
            $snapshot += [pscustomobject]@{
                destination = [string]$file.destination
                existed = $existed
                snapshot = $snapshotPath
            }
        }
        foreach ($file in @($context.Manifest.files)) {
            $source = Resolve-ContainedPath (Join-Path $context.AddonRoot 'payload') ([string]$file.source)
            $destination = Resolve-ContainedPath $context.GameRoot ([string]$file.destination)
            Copy-FileWithParent $source $destination
            if ((Get-ContentDigest $destination) -ne [string]$file.sha256) {
                throw "OpenAL installation verification failed: $($file.destination)"
            }
        }
        if (-not $isRepair) {
            $stateTemp = Join-Path $transactionRoot 'install-state.json'
            [IO.File]::WriteAllText(
                $stateTemp,
                ($state | ConvertTo-Json -Depth 6) + "`r`n",
                [Text.UTF8Encoding]::new($false)
            )
            [IO.File]::Copy($stateTemp, $context.StatePath, $true)
        }
    }
    catch {
        $originalError = $_
        try {
            Restore-OpenAlSnapshot $context $snapshot
        }
        catch {
            throw "$($originalError.Exception.Message) Rollback also failed: $($_.Exception.Message)"
        }
        if (-not $isRepair) {
            Remove-Item -LiteralPath $context.StatePath -Force -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath $context.BackupRoot -Recurse -Force -ErrorAction SilentlyContinue
        }
        throw $originalError
    }
    finally {
        Remove-Item -LiteralPath $transactionRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Uninstall-OpenAlAddon {
    $context = Get-OpenAlContext
    $state = Read-OpenAlState $context -VerifyBackups
    $transactionRoot = Join-Path $context.AddonRoot ('.openal-transaction-' + [guid]::NewGuid().ToString('N'))
    $snapshotRoot = Join-Path $transactionRoot 'current'
    [void](New-Item -ItemType Directory -Path $snapshotRoot -Force)
    # @gui BeforeAudioRestore
    $snapshot = @()
    try {
        foreach ($entry in @($state.files)) {
            $destination = Resolve-ContainedPath $context.GameRoot ([string]$entry.destination)
            $existed = Test-Path -LiteralPath $destination -PathType Leaf
            $snapshotPath = Resolve-ContainedPath $snapshotRoot ([string]$entry.destination)
            if ($existed) {
                Copy-FileWithParent $destination $snapshotPath
            }
            $snapshot += [pscustomobject]@{
                destination = [string]$entry.destination
                existed = $existed
                snapshot = $snapshotPath
            }
        }
        $stateFiles = @($state.files)
        for ($index = $stateFiles.Count - 1; $index -ge 0; $index--) {
            $entry = $stateFiles[$index]
            $destination = Resolve-ContainedPath $context.GameRoot ([string]$entry.destination)
            if ([bool]$entry.existed) {
                $backup = Resolve-ContainedPath $context.BackupRoot ([string]$entry.destination)
                Copy-FileWithParent $backup $destination
            }
            elseif (Test-Path -LiteralPath $destination -PathType Leaf) {
                # A file that the add-on introduced may have been replaced manually since installation.
                # Only remove it when it still matches the installed copy.
                if ((Get-ContentDigest $destination) -eq [string]$entry.sha256) {
                    Remove-Item -LiteralPath $destination -Force
                }
                else {
                    Write-Host "Preserved modified file: $($entry.destination)" -ForegroundColor Yellow
                }
            }
        }
    }
    catch {
        $originalError = $_
        try {
            Restore-OpenAlSnapshot $context $snapshot
        }
        catch {
            throw "$($originalError.Exception.Message) Rollback also failed: $($_.Exception.Message)"
        }
        throw $originalError
    }
    finally {
        Remove-Item -LiteralPath $transactionRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    Remove-Item -LiteralPath $context.StatePath -Force
    Remove-Item -LiteralPath $context.BackupRoot -Recurse -Force
}

function Recover-OpenAlAddon {
    $context = Get-OpenAlContext
    if (Test-Path -LiteralPath $context.StatePath -PathType Leaf) {
        $validState = $false
        try {
            [void](Read-OpenAlState $context -VerifyBackups)
            $validState = $true
        }
        catch {
            $validState = $false
        }
        if ($validState) {
            throw 'A valid installation state exists. Use uninstall instead of recovery.'
        }
    }
    if (-not (Test-Path -LiteralPath $context.BackupRoot -PathType Container)) {
        throw 'No incomplete OpenAL installation backup was found.'
    }

    $transactionRoot = Join-Path $context.AddonRoot ('.openal-transaction-' + [guid]::NewGuid().ToString('N'))
    $snapshotRoot = Join-Path $transactionRoot 'current'
    [void](New-Item -ItemType Directory -Path $snapshotRoot -Force)
    # @gui BeforeAudioRecovery
    $snapshot = @()
    try {
        foreach ($file in @($context.Manifest.files)) {
            $destination = Resolve-ContainedPath $context.GameRoot ([string]$file.destination)
            $existed = Test-Path -LiteralPath $destination -PathType Leaf
            $snapshotPath = Resolve-ContainedPath $snapshotRoot ([string]$file.destination)
            if ($existed) {
                Copy-FileWithParent $destination $snapshotPath
            }
            $snapshot += [pscustomobject]@{
                destination = [string]$file.destination
                existed = $existed
                snapshot = $snapshotPath
            }
        }
        foreach ($file in @($context.Manifest.files)) {
            $destination = Resolve-ContainedPath $context.GameRoot ([string]$file.destination)
            $backup = Resolve-ContainedPath $context.BackupRoot ([string]$file.destination)
            if (Test-Path -LiteralPath $backup -PathType Leaf) {
                Copy-FileWithParent $backup $destination
            }
            elseif ((Test-Path -LiteralPath $destination -PathType Leaf) -and
                (Get-ContentDigest $destination) -eq [string]$file.sha256) {
                Remove-Item -LiteralPath $destination -Force
            }
        }
        Remove-Item -LiteralPath $context.StatePath -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $context.BackupRoot -Recurse -Force
    }
    catch {
        $originalError = $_
        try {
            Restore-OpenAlSnapshot $context $snapshot
        }
        catch {
            throw "$($originalError.Exception.Message) Rollback also failed: $($_.Exception.Message)"
        }
        throw $originalError
    }
    finally {
        Remove-Item -LiteralPath $transactionRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Get-OpenAlAddonStatus {
    try {
        $root = Get-OpenAlRoot
        if (-not (Test-Path -LiteralPath $root.ManifestPath -PathType Leaf)) {
            $version = [Environment]::GetEnvironmentVariable('OpenAlAddonDownloadVersion')
            if ([string]::IsNullOrWhiteSpace($version)) {
                $version = 'unknown'
            }
            $status = if ((Test-Path -LiteralPath $root.StatePath) -or
                (Test-Path -LiteralPath $root.BackupRoot)) { 'Payload missing' } else { 'Not downloaded' }
            Write-Output "$status|$version"
            return
        }
        $context = Get-OpenAlContext
        if (-not (Test-Path -LiteralPath $context.StatePath -PathType Leaf)) {
            if (Test-Path -LiteralPath $context.BackupRoot) {
                Write-Output "Incomplete installation|$($context.Manifest.version)"
            }
            else {
                Write-Output "Not installed|$($context.Manifest.version)"
            }
            return
        }
        $state = Read-OpenAlState $context
        if ([string]$state.version -ne [string]$context.Manifest.version) {
            Write-Output "Different version|$($state.version)"
            return
        }
        foreach ($entry in @($state.files)) {
            $destination = Resolve-ContainedPath $context.GameRoot ([string]$entry.destination)
            if (-not (Test-Path -LiteralPath $destination -PathType Leaf) -or
                (Get-ContentDigest $destination) -ne [string]$entry.sha256) {
                Write-Output "Modified|$($context.Manifest.version)"
                return
            }
        }
        Write-Output "Installed|$($context.Manifest.version)"
    }
    catch {
        if ($null -ne $root -and (Test-Path -LiteralPath $root.BackupRoot -PathType Container)) {
            $version = [Environment]::GetEnvironmentVariable('OpenAlAddonDownloadVersion')
            try {
                if (Test-Path -LiteralPath $root.ManifestPath -PathType Leaf) {
                    $version = [string](Get-Content -LiteralPath $root.ManifestPath -Raw | ConvertFrom-Json).version
                }
            }
            catch {
            }
            if ([string]::IsNullOrWhiteSpace($version)) {
                $version = 'unknown'
            }
            Write-Output "Incomplete installation|$version"
        }
        else {
            Write-Output 'Unavailable|unknown'
        }
    }
}

function Open-AudioConfigurator {
    $context = Get-OpenAlContext
    [void](Read-OpenAlState $context -RequireCurrentManifest)
    $executable = Resolve-ContainedPath $context.GameRoot 'mikohime\alsoft-config\alsoft-config.exe'
    if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
        throw 'The OpenAL Soft configuration utility is not installed.'
    }
    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $executable
    $startInfo.WorkingDirectory = Split-Path -Parent $executable
    $startInfo.UseShellExecute = $true
    [Diagnostics.Process]::Start($startInfo) | Out-Null
}

# @gui JvmHelpers
function Render-Profile {
    $profile = Get-RequiredEnvironmentValue 'JVM_PROFILE_PATH'
    $output = Get-RequiredEnvironmentValue 'JVM_PROFILE_OUTPUT'
    $text = [IO.File]::ReadAllText($profile)
    # @gui RenderGuiProfile
    # All profiles already unlock diagnostic options. Match only the chosen JDK directory.
    if ($env:JavaPath -match 'Miko[\\/]*$') {
        $text = $text.Replace('-XX:+UnlockDiagnosticVMOptions', "-XX:+UnlockDiagnosticVMOptions`n-XX:+AllowUnverifiedAgentClasses")
    }
    if ([IO.Path]::GetFileName($profile) -eq 'java-28.args') {
        switch ($env:CollectorMode) {
            'g1'    { $text = $text.Replace('-XX:+UseShenandoahGC','-XX:+UseG1GC') }
            'zgc'   { $text = $text.Replace('-XX:+UseShenandoahGC','-XX:+UseZGC') }
        }
    }
    $unresolved = [regex]::Match($text, '@[A-Z][A-Z0-9_]*@')
    if ($unresolved.Success) {
        throw "Unresolved JVM profile token: $($unresolved.Value)"
    }
    if ([string]::IsNullOrWhiteSpace($text)) {
        throw 'The JVM profile is empty.'
    }
    $normalized = ($text -replace "\r\n?", "`n").TrimEnd("`n") -replace "`n", "`r`n"
    [IO.File]::WriteAllText($output, "$normalized`r`n", [Text.UTF8Encoding]::new($false))
}

# Check the generated text before launching Java. A leftover template token is a build error.
function Validate-Args {
    $path = Get-RequiredEnvironmentValue 'JVM_ARGS_PATH'
    $major = Get-RequiredEnvironmentValue 'JVM_ARGS_MAJOR'
    $lines = @([IO.File]::ReadAllLines($path))
    if ($lines | Where-Object { $_ -match '@[A-Z][A-Z0-9_]*@' }) {
        throw 'The generated JVM arguments contain an unresolved profile token.'
    }
    foreach ($pattern in @('^-Xms', '^-Xmx', '^-classpath\s', '^com\.fs\.starfarer\.StarfarerLauncher$')) {
        if (@($lines | Where-Object { $_ -match $pattern }).Count -ne 1) {
            throw "Expected exactly one generated argument matching $pattern"
        }
    }
    # @gui ValidateGuiFlags
    if ($major -eq '28') {
        foreach ($line in @(
            '-XX:-BytecodeVerificationLocal',
            '-XX:-BytecodeVerificationRemote',
            '-Xlog:async',
            '#-DAsyncLogger.WaitStrategy=busyspin'
        )) {
            if (@($lines | Where-Object { $_ -eq $line }).Count -ne 1) {
                throw "Expected exactly one Java 28 argument: $line"
            }
        }
        $collector = switch ($env:CollectorMode) {
            'g1'    { '-XX:+UseG1GC' }
            'zgc'   { '-XX:+UseZGC' }
            default { '-XX:+UseShenandoahGC' }
        }
        $enabled = @($lines | Where-Object { $_ -cmatch '^-XX:\+Use\w+GC$' })
        if ($enabled.Count -ne 1 -or $enabled[0] -cne $collector) {
            throw "Expected a single Java 28 collector flag matching $collector."
        }
        if ($lines -contains '-DAsyncLogger.WaitStrategy=busyspin') {
            throw 'Java 28 busy-spin logger wait must remain disabled.'
        }
    }
}

function Get-ContentDigest([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $stream = [IO.File]::OpenRead($Path)
        try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
        finally { $stream.Dispose() }
    } finally { $sha.Dispose() }
}

function Test-RuntimeFile([string]$Name) {
    try {
        $dir = Join-Path $PSScriptRoot '..\shared\java28'
        $actual = Get-ContentDigest (Join-Path $dir $Name)
        return [IO.File]::ReadAllLines((Join-Path $dir 'checksums.txt')) -contains "$actual  $Name"
    } catch { return $false }
}

# The recovery journal stores only indices and hashes. Never take target paths from disk.
$targets = @('Miko_Simple.txt','Miko_Rouge.bat','mikohime\mikohime.properties','Miko_Info.txt','Miko_Silent.bat','mikohime\launcher_bg.jpg')
$journal = Join-Path $PWD '.miko-recovery'
function Close-Journal {
    $archive = "$journal.done.$([guid]::NewGuid().ToString('N'))"
    [IO.Directory]::Move($journal,$archive)
    foreach ($entry in [IO.Directory]::GetFiles($archive)) {
        # @gui-replace JournalFiles
        if ([IO.Path]::GetFileName($entry) -match '^([0-5]\.(old|restore|replaced)|ready|draft)$') {
        # @endgui
            [IO.File]::Delete($entry)
        }
    }
    [IO.Directory]::Delete($archive)
}
# @gui-replace RecoveryHelpers
function Restore-Configuration {
# @endgui
    if (![IO.Directory]::Exists($journal)) { return }
    if ((Get-Item -Force -LiteralPath $journal).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected recovery link' }
    if ([IO.File]::Exists("$journal\ready")) {
        $rows = [IO.File]::ReadAllLines("$journal\ready")
        # @gui-replace LimitRecovery
        if ($rows.Count -notin 5,6) { throw 'Incomplete journal. Backups retained.' }
        for ($i=0;$i -lt $rows.Count;$i++) {
        # @endgui
            $dest = Join-Path $PWD $targets[$i]
            $old,$new = $rows[$i].Split(' ')
            $current = if ([IO.File]::Exists($dest)) { Get-ContentDigest $dest } else { '-' }
            if ($current -eq $old) { continue }
            if ($current -ne $new -and $current -ne '-') { throw "Conflicting edits to $dest. Backups retained." }
            if ($old -eq '-') { [IO.File]::Delete($dest); continue }
            if ((Get-ContentDigest "$journal\$i.old") -ne $old) { throw 'Damaged backup. Journal retained.' }
            [IO.File]::Copy("$journal\$i.old","$journal\$i.restore",$true)
            if ([IO.File]::Exists($dest)) { [IO.File]::Replace("$journal\$i.restore",$dest,"$journal\$i.replaced"); [IO.File]::Delete("$journal\$i.replaced") }
            else { [IO.File]::Move("$journal\$i.restore",$dest) }
            if ((Get-ContentDigest $dest) -ne $old) { throw 'Restore failed. Journal retained.' }
        }
    }
    Close-Journal
}
function Install-Configuration {
    # @gui CommitReview
    Restore-Configuration
    # The recovery journal stores row numbers. Keep this sequence aligned with the targets
    # and append optional artwork last so older five-file journals remain usable.
    $pending = @($env:SimpleOutputFile,$env:LauncherOutputFile,$env:LoggingOutputFile,$env:InfoOutputFile,$env:SilentLauncherOutputFile)
    if ($env:BackgroundSource) { $pending += $env:BackgroundOutputFile }
    [IO.Directory]::CreateDirectory($journal) | Out-Null
    try {
        $rows = for ($i=0;$i -lt $pending.Count;$i++) {
            $dest = Join-Path $PWD $targets[$i]
            $old = '-'
            if ([IO.File]::Exists($dest)) {
                [IO.File]::Copy($dest,"$journal\$i.old")
                $old = Get-ContentDigest "$journal\$i.old"
            }
            "$old $(Get-ContentDigest (Join-Path $PWD $pending[$i]))"
        }
        [IO.File]::WriteAllLines("$journal\draft",[string[]]$rows)
        # A ready journal means all originals can be recovered, even if the next move fails.
        [IO.File]::Move("$journal\draft","$journal\ready")
        for ($i=0;$i -lt $pending.Count;$i++) {
            $dest = Join-Path $PWD $targets[$i]
            $src = Join-Path $PWD $pending[$i]
            if ([IO.File]::Exists($dest)) { [IO.File]::Replace($src,$dest,"$journal\$i.replaced"); [IO.File]::Delete("$journal\$i.replaced") }
            else { [IO.File]::Move($src,$dest) }
        }
    } catch { Restore-Configuration; throw }
    Close-Journal
}

# The parent CMD process outlives this helper and owns the lock until commit or cleanup.
function Register-Owner {
    $owner=Join-Path $PWD '.configure_me.lock\owner.pid'
    # @gui-replace GetWriter
    $process=Get-CimInstance Win32_Process -Filter "ProcessId=$PID"
    # @endgui
    [IO.File]::WriteAllText($owner,[string]$process.ParentProcessId)
}
function Clear-StaleLock {
    $lock=Join-Path $PWD '.configure_me.lock'
    $owner=Join-Path $lock 'owner.pid'
    if (![IO.File]::Exists($owner)) { throw 'Unknown lock owner' }
    $id=[int][IO.File]::ReadAllText($owner)
    if ($id -le 0 -or (Get-Process -Id $id -ErrorAction SilentlyContinue)) { throw 'Active configurator' }
    if ([IO.File]::ReadAllText($owner) -ne "$id") { throw 'Lock changed' }
    [IO.File]::Delete($owner)
    [IO.File]::Delete((Join-Path $lock 'owner.txt'))
    [IO.Directory]::Delete($lock)
}

function Read-Probe([string]$Name) {
    try { Invoke-ConfiguratorAction $Name }
    catch { [Console]::Error.WriteLine("Skipped $Name - $($_.Exception.Message)") }
}

# Configurator.Environment.cmd parses these records by tag and column position.
# Keep status messages off the data stream.
function Get-DetectionSnapshot {
    if(Read-Probe DetectUnsafeNames){'Unsafe|Yes'}
    foreach($folder in (Read-Probe ListJavaFolders)){"Java|$folder"}
    foreach($entry in (Read-Probe GetOpenAlAddonStatus)){"Audio|$entry"}
    foreach($entry in (Read-Probe DetectVramOptimizer)){"Vram|$entry"}
    foreach($entry in (Read-Probe GetSystemInfo)){
        "System|$entry"
        $env:HELPER_MEMORY_MIB=$entry.Split('|')[0]
        "Memory|$(Read-Probe GetMemorySummary)"
    }
    # @gui-replace DetectPrepatchers
    $env:HELPER_MINIMUM_VERSION=$env:MinimumPrepatcherVersion
    foreach($folder in (Read-Probe ListPrepatcherFolders)){
        $env:HELPER_METADATA_PATH=Join-Path $PWD "mods\$folder\mod_info.json"
        "Patch|$folder|$(Read-Probe GetPrepatcherVersion)"
    }
    # @endgui
    foreach($jar in 'fr.jar','fr.agent.jar','fr-resource-cache-agent.jar'){
        $env:HELPER_JAR_PATH=Join-Path $PWD "starsector-core\$jar"
        if(!(Test-Path -LiteralPath $env:HELPER_JAR_PATH -PathType Leaf)){continue}
        $env:HELPER_JAR_VERSION_STRICT=if($jar -eq 'fr-resource-cache-agent.jar'){'Strict'}else{''}
        # @gui VerifyCache
        $version=Read-Probe GetJarVersion
        # @gui UnknownCacheVersion
        if(!$version){continue}
        if($jar -eq 'fr-resource-cache-agent.jar'){
            $env:ResourceCacheVersion=$version
            "Cache|$version|$(Read-Probe ResourceCacheUsesDefaultMemory)"
        }elseif($jar -eq 'fr.jar'){
            # Match the GUI scan when Version.class reports the base of a qualified build.
            $marker=Join-Path $PWD 'starsector-core\fr.version.txt'
            if($version -match '^v[0-9]+\.[0-9]+\.[0-9]+$' -and [IO.File]::Exists($marker)){
                try{
                    $file=[IO.FileInfo]::new($marker)
                    if($file.Length -le 1024 -and !($file.Attributes -band [IO.FileAttributes]::ReparsePoint)){
                        $text=[IO.File]::ReadAllText($marker).Trim()
                        if($text -cmatch '^[vV]?([0-9]+\.[0-9]+\.[0-9]+)([-+][A-Za-z0-9][A-Za-z0-9.-]{0,63})$' -and $version -eq "v$($Matches[1])"){
                            $version+=$Matches[2]
                        }
                    }
                }catch [IO.IOException]{}catch [UnauthorizedAccessException]{}
            }
            "Renderer|$version"
        }
        else{"Legacy|$version"}
    }
    'Complete|Yes'
}

function Invoke-ConfiguratorAction([string]$Action) {
    switch ($Action) {
        'InstallConfiguration' { Install-Configuration }
        'RestoreConfiguration' { Restore-Configuration }
        'RegisterOwner' { Register-Owner }
        'ClearStaleLock' { Clear-StaleLock }
        'RuntimeFiles' {
            if ((Test-RuntimeFile 'logging.jar') -and (Test-RuntimeFile 'disruptor-3.4.4.jar')) { 'Logging' }
            if (Test-RuntimeFile 'diagnostics.jar') { 'Diagnostics' }
        }
        'CheckComponentUpdates' {
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            Write-ComponentUpdateStatus 'Fast Rendering' 'UPDATE_FAST_RENDERING_AVAILABLE' 'UPDATE_FAST_RENDERING_VERSION' 'UPDATE_FAST_RENDERING_API'
            Write-ComponentUpdateStatus 'FR Resource Cache' 'UPDATE_RESOURCE_CACHE_AVAILABLE' 'UPDATE_RESOURCE_CACHE_VERSION' 'UPDATE_RESOURCE_CACHE_API'
            Write-ComponentUpdateStatus 'Prepatcher' 'UPDATE_PREPATCHER_AVAILABLE' 'UPDATE_PREPATCHER_VERSIONS' 'UPDATE_PREPATCHER_API'
            Write-ComponentUpdateStatus 'VRAM Optimizer' 'UPDATE_VRAM_AVAILABLE' 'UPDATE_VRAM_VERSION' 'UPDATE_VRAM_API'
        }
        'CompareVersions' {
            Write-Output (Compare-ComponentVersions `
                (Get-RequiredEnvironmentValue 'UPDATE_TEST_AVAILABLE') `
                ([Environment]::GetEnvironmentVariable('UPDATE_TEST_INSTALLED')) `
                (Get-RequiredEnvironmentValue 'UPDATE_TEST_LATEST'))
        }
        'ResourceCacheUsesDefaultMemory' {
            $text = [Environment]::GetEnvironmentVariable('ResourceCacheVersion')
            $match = [regex]::Match($text, '^v?(\d+\.\d+\.\d+(?:\.\d+)?)(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?$', 'IgnoreCase')
            $version = $null
            if ($match.Success -and [version]::TryParse($match.Groups[1].Value, [ref]$version)) {
                $minimum = [version]'0.6.0'
                if ($version -gt $minimum -or ($version -eq $minimum -and -not $match.Groups[2].Success)) {
                    Write-Output 'Yes'
                }
            }
        }
        'CopyCustomBackground' {
            Copy-CustomBackground `
                (Get-RequiredEnvironmentValue 'HELPER_BACKGROUND_NAME') `
                (Get-RequiredEnvironmentValue 'HELPER_BACKGROUND_DIRECTORY') `
                (Get-RequiredEnvironmentValue 'HELPER_BACKGROUND_TARGET')
        }
        'DetectUnsafeNames' {
            $bad = [char[]](33, 34, 37, 38, 40, 41, 60, 62, 94, 124)
            $unsafe = Get-ChildItem -Directory |
                Where-Object {
                    ($_.Name -like 'jdk-27*' -or $_.Name -like 'jdk-28*') -and
                    $_.Name.IndexOfAny($bad) -ge 0
                }
            if (-not $unsafe -and (Test-Path -LiteralPath 'mods' -PathType Container)) {
                $unsafe = Get-ChildItem -LiteralPath 'mods' -Directory -Filter 'StarsectorPrepatcher*' |
                    Where-Object { $_.Name.IndexOfAny($bad) -ge 0 }
            }
            if ($unsafe) {
                Write-Output 'Yes'
            }
        }
        'DetectVramOptimizer' {
            Get-VramOptimizer
        }
        'GetJarVersion' {
            $version = Get-VersionFromJar (Get-RequiredEnvironmentValue 'HELPER_JAR_PATH') `
                ([Environment]::GetEnvironmentVariable('HELPER_JAR_VERSION_STRICT') -eq 'Strict')
            if ($version) {
                Write-Output "v$version"
            }
        }
        'GetCustomBackgrounds' {
            Get-CustomBackgroundFiles (Get-RequiredEnvironmentValue 'HELPER_BACKGROUND_DIRECTORY') |
                Select-Object -ExpandProperty Name
        }
        'GetMemorySummary' {
            $memory = [int64](Get-RequiredEnvironmentValue 'HELPER_MEMORY_MIB')
            Write-Output "$([int64][Math]::Ceiling($memory / 1024.0))|$([int64][Math]::Floor($memory * 0.75))"
        }
        'GetOpenAlAddonStatus' {
            Get-OpenAlAddonStatus
        }
        'GetPrepatcherVersion' {
            $minimum = [version](Get-RequiredEnvironmentValue 'HELPER_MINIMUM_VERSION')
            $path = Get-RequiredEnvironmentValue 'HELPER_METADATA_PATH'
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
                Write-Output 'Unreadable|'
                break
            }
            try {
                $raw = [string](Get-Content -LiteralPath $path -Raw | ConvertFrom-Json).version
                $match = [regex]::Match($raw, '\d+(?:\.\d+){1,3}')
                if (-not $match.Success) {
                    Write-Output 'Unreadable|'
                }
                else {
                    $version = [version]$match.Value
                    $status = if ($version -ge $minimum) { 'Compatible' } else { 'Incompatible' }
                    Write-Output "$status|$($version.ToString())"
                }
            }
            catch {
                Write-Output 'Unreadable|'
            }
        }
        'GetSystemInfo' {
            $cpu = Get-CimInstance Win32_Processor
            $memory = [int64]((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1MB)
            $cores = [int](($cpu | Measure-Object NumberOfCores -Sum).Sum)
            $logical = ([Convert]::ToString((Get-Process -Id $PID).ProcessorAffinity.ToInt64(), 2) -replace '0', '').Length
            Write-Output "$memory|$cores|$logical"
        }
        'InstallJdk' {
            Install-Jdk
        }
        'InstallOpenAlAddon' {
            Install-OpenAlAddon
        }
        'InstallResourceCache' {
            Install-ResourceCache
        }
        'ListJavaFolders' {
            # @gui-replace CustomJdks
            Get-SafeComponentDirectories -Patterns @('jdk-27*', 'jdk-28*') |
            # @endgui
                Select-Object -ExpandProperty Name -Unique
        }
        'ListPrepatcherFolders' {
            if (Test-Path -LiteralPath 'mods' -PathType Container) {
                Get-SafeComponentDirectories -Patterns @('StarsectorPrepatcher*') -Root 'mods' |
                    Select-Object -ExpandProperty Name -Unique
            }
        }
        'OpenUrl' {
            # @gui BeforeBrowser
            $url = [Uri](Get-RequiredEnvironmentValue 'HELPER_OPEN_URL')
            if ($url.Scheme -notin @('http', 'https')) {
                throw 'Only HTTP and HTTPS URLs may be opened.'
            }
            $startInfo = [Diagnostics.ProcessStartInfo]::new()
            $startInfo.FileName = $url.AbsoluteUri
            $startInfo.UseShellExecute = $true
            [Diagnostics.Process]::Start($startInfo) | Out-Null
        }
        'OpenAudioConfigurator' {
            Open-AudioConfigurator
        }
        'RecoverOpenAlAddon' {
            Recover-OpenAlAddon
        }
        'RemoveDirectory' {
            $path = [IO.Path]::GetFullPath((Get-RequiredEnvironmentValue 'HELPER_REMOVE_PATH'))
            $root = [IO.Path]::GetFullPath((Get-Location).Path) + [IO.Path]::DirectorySeparatorChar
            if (-not $path.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Refusing to remove a directory outside the game root.'
            }
            if (Test-Path -LiteralPath $path -PathType Container) {
                Remove-Item -LiteralPath $path -Recurse -Force
            }
        }
        'RenderProfile' {
            Render-Profile
        }
        'SelectCustomBackground' {
            $selected = Select-CustomBackground `
                (Get-RequiredEnvironmentValue 'HELPER_BACKGROUND_DIRECTORY') `
                (Get-RequiredEnvironmentValue 'HELPER_BACKGROUND_TARGET')
            if (-not $selected) {
                exit 2
            }
        }
        'ValidateCustomBackgroundName' {
            $name = Get-RequiredEnvironmentValue 'HELPER_BACKGROUND_NAME'
            $root = Get-RequiredEnvironmentValue 'HELPER_BACKGROUND_DIRECTORY'
            if (-not (Test-SafeCustomBackgroundName $name)) {
                throw 'Custom MIKO_BACKGROUND must use a safe JPG filename from mikohime\bg.'
            }
            if (-not (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf)) {
                throw "Custom JPG background was not found in mikohime\bg: $name"
            }
        }
        'TestUnsafeInput' {
            $text = [IO.File]::ReadAllText((Get-RequiredEnvironmentValue 'HELPER_INPUT_PATH'))
            if ($text.IndexOfAny([char[]](33, 34, 37, 38, 40, 41, 60, 62, 94, 124)) -ge 0) {
                Write-Output 'Yes'
            }
        }
        'UninstallOpenAlAddon' {
            Uninstall-OpenAlAddon
        }
        'ValidateArgs' {
            Validate-Args
        }
    }
}

try {
    if($Action -eq 'Snapshot'){Get-DetectionSnapshot}
    else{Invoke-ConfiguratorAction $Action}
} catch {
    Write-Host "Error: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
