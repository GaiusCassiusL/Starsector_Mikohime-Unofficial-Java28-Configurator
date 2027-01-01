[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('FastRendering','Prepatcher','VramOptimizer')][string]$Component,
    [Parameter(Mandatory)][ValidateSet('Download','Import')][string]$Mode
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
. "$PSScriptRoot\Transfer.ps1"
. "$PSScriptRoot\Release.ps1"
. "$PSScriptRoot\ComponentPresence.ps1"

$spec=$script:MikoCatalog[$Component]
$game=$PWD.Path
function Receive-VerifiedZip([string]$path){
    if($Mode -eq 'Import'){
        $source=Get-Item -LiteralPath $env:GUI_ARCHIVE
        if($source.PSIsContainer -or $source.Length -lt 1 -or $source.Length -gt $spec.Limit){throw 'Invalid archive size.'}
        [IO.File]::Copy($source.FullName,$path)
        $digest=Get-Digest $path
        if($digest -eq $spec.Hash){return $spec.Version}
        if($spec.PreviousHashes){
            foreach($known in $spec.PreviousHashes.Keys){
                if($digest -eq $spec.PreviousHashes[$known]){return $known}
            }
        }
        $release=Get-StableRelease $spec
        Confirm-MikoArchive $path $release
    }else{
        $release=Get-StableRelease $spec
        Save-OfficialZip $release $path
    }
    return $release.Version
}
function Assert-LocalPath([string]$path){
    $full=[IO.Path]::GetFullPath($path)
    if(!$full.StartsWith($game+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Invalid installation location.'}
    while($full -ne $game){
        if([IO.File]::Exists($full) -or [IO.Directory]::Exists($full)){
            if([IO.File]::GetAttributes($full) -band [IO.FileAttributes]::ReparsePoint){throw "Linked paths are unsupported: $full"}
        }
        $full=[IO.Path]::GetDirectoryName($full)
    }
}
function Get-Target {
    if($Component -eq 'FastRendering'){return 'starsector-core'}
    $mods=Join-Path $game 'mods'
    Assert-LocalPath $mods
    $found=@()
    if([IO.Directory]::Exists($mods)){
        foreach($dir in Get-ChildItem -LiteralPath $mods -Directory -Force){
            $meta=Join-Path $dir.FullName 'mod_info.json'
            $isComponent=$false
            if([IO.File]::Exists($meta)){
                # IDs inside dependencies belong to other mods. Only the root ID owns this folder.
                $raw=[IO.File]::ReadAllText($meta)
                if($raw.IndexOf($spec.Id,[StringComparison]::OrdinalIgnoreCase) -ge 0 -and $raw -match '^\s*\{'){
                    try{
                        $info=ConvertFrom-Json -InputObject $raw -ErrorAction Stop
                        $isComponent=$info.id -is [string] -and $info.id -eq $spec.Id
                    }catch{
                        # Unrelated mods may use non-JSON syntax. The checks below still
                        # protect any existing component files we cannot identify.
                    }
                }
            }
            if($isComponent){$found+=$dir.Name}
            elseif($dir.Name -eq $spec.Folder -and [IO.Directory]::GetFileSystemEntries($dir.FullName).Length){
                throw "The destination $($dir.Name) already contains unrelated or incomplete files. Move it aside first."
            }elseif($Component -eq 'Prepatcher' -and [IO.File]::Exists("$($dir.FullName)\agent\StarsectorPrepatcherAgent.jar")){
                throw "Unrecognized Prepatcher directory: $($dir.Name). Check your mods folder before installing."
            }
        }
    }
    if($found.Count -gt 1){throw "Multiple $($spec.Label) installations found in mods. Keep one folder before updating. Detected folders are $($found -join ', ')."}
    $folder=if($found.Count){$found[0]}else{$spec.Folder}
    if($Component -eq 'Prepatcher' -and $folder -match '[!%&()^|<>"]'){
        throw "Choose a Prepatcher folder name without shell special characters."
    }
    return "mods\$folder"
}
# Recheck both files before transfer and again before replacing anything.
# A user-selected ZIP can repair a mixed installation without an automatic update.
function Get-InstalledVramVersion([string]$folder){
    $info=Join-Path $folder 'mod_info.json'
    if(![IO.File]::Exists($info)){
        if($env:GUI_UPDATE_FROM){throw 'VRAM Optimizer moved or was removed. Rescan before updating.'}
        return
    }
    Assert-LocalPath $info
    $metadata=[IO.File]::ReadAllText($info)|ConvertFrom-Json
    if($metadata.id -ne $spec.Id){throw 'VRAM Optimizer moved or was replaced. Rescan before updating.'}
    $version=Get-MikoAgentVersion $metadata.version
    if($Mode -eq 'Import'){return $version}
    $marker=Join-Path $folder 'VOpt.version'
    Assert-LocalPath $marker
    $reported='unknown'
    if([IO.File]::Exists($marker)){
        try{$reported=Get-MikoAgentVersion ([IO.File]::ReadAllText($marker)|ConvertFrom-Json -ErrorAction Stop).modVersion}
        catch [System.ArgumentException]{}
    }
    if($reported -eq 'unknown'){
        $marker=Join-Path $folder 'VOpt_VERSION.txt'
        Assert-LocalPath $marker
        $reported=if([IO.File]::Exists($marker)){[regex]::Match([IO.File]::ReadAllText($marker),'(?i)\bv?(\d+(?:\.\d+){1,3})\b').Groups[1].Value}
    }
    if($reported -and $reported -ne $version){
        throw "VRAM Optimizer versions disagree. Check mod_info.json and $([IO.Path]::GetFileName($marker)), then rescan."
    }
    if($version -eq 'unknown' -or ($env:GUI_UPDATE_FROM -and $env:GUI_UPDATE_FROM -ne $version)){
        throw 'VRAM Optimizer changed or its version is unreadable. Check mod_info.json and rescan.'
    }
    return $version
}
function Expand-VerifiedZip([string]$archive,[string]$dest,[string]$version){
    $prefix=($spec.Folder -f $version)+'/'
    # Fast Rendering 1.1.0 changed both archive layout and platform selection.
    $platformZip=$Component -eq 'FastRendering' -and [version]$version -ge [version]'1.1.0'
    if($Component -eq 'FastRendering' -and !$platformZip){$prefix="fast_rendering_v$version/"}
    $seen=@{}
    $total=0L
    $z=[IO.Compression.ZipFile]::OpenRead($archive)
    try{
        if($z.Entries.Count -gt 2048){throw 'Unexpected archive entry count.'}
        foreach($entry in $z.Entries){
            if(!$entry.FullName.StartsWith($prefix,[StringComparison]::Ordinal)){throw 'Unexpected release folder.'}
            $name=$entry.FullName.Substring($prefix.Length)
            if($entry.Name -eq ''){continue}
            if($platformZip){
                # Extract only Windows payload files from the shared Windows/Linux ZIP.
                if($name -cin 'README.txt','LICENSE','ASM-LICENSE.txt' -or $name.StartsWith('Linux/',[StringComparison]::Ordinal)){continue}
                if(!$name.StartsWith('Windows/',[StringComparison]::Ordinal)){throw "Unexpected Fast Rendering entry: $name"}
                $name=$name.Substring('Windows/'.Length)
            }
            if(!$name -or $seen.ContainsKey($name) -or (($entry.ExternalAttributes -shr 16) -band 0xF000) -eq 0xA000){throw 'Invalid or duplicate ZIP entry.'}
            foreach($segment in $name.Split('/')){
                if($segment -notmatch '^[A-Za-z0-9_.+() -]+$' -or $segment -match '[. ]$|^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)'){throw "Unsupported file name: $name"}
            }
            if($Component -eq 'FastRendering' -and $name -cnotin 'fr.jar','fr.readme.txt','fr.version.txt','fr.vmparams','fr.bat','fr.exe'){throw "Unexpected Fast Rendering file: $name"}
            $total+=$entry.Length
            if($total -gt 512MB){throw 'Extracted files exceed the package limit.'}
            $path=[IO.Path]::GetFullPath((Join-Path $dest $name))
            if(!$path.StartsWith($dest+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Unexpected ZIP path.'}
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$path)
            $seen[$name]=$true
        }
    }finally{$z.Dispose()}
    if($Component -eq 'FastRendering' -and (!$seen.ContainsKey('fr.jar') -or !$seen.ContainsKey('fr.version.txt'))){
        throw 'The Fast Rendering archive is missing the Windows agent or its version file.'
    }
    return $seen.Keys|Sort-Object
}
function Assert-Agent([string]$path,[string]$entry,[string]$version){
    $jar=[IO.Compression.ZipFile]::OpenRead($path)
    try{
        $reader=[IO.StreamReader]::new($jar.GetEntry('META-INF/MANIFEST.MF').Open())
        try{$manifest=$reader.ReadToEnd()}finally{$reader.Dispose()}
        if($manifest -cnotmatch ('(?m)^Premain-Class: '+[regex]::Escape($entry)+'\r?$') -or !$jar.GetEntry($entry.Replace('.','/')+'.class')){throw 'Unexpected Java agent entry point.'}
        if($Component -eq 'FastRendering'){
            $stream=$jar.GetEntry('com/genir/renderer/Version.class').Open()
            $mem=[IO.MemoryStream]::new()
            try{$stream.CopyTo($mem);$text=[Text.Encoding]::ASCII.GetString($mem.ToArray())}finally{$stream.Dispose();$mem.Dispose()}
            if($text -notmatch ('v'+[regex]::Escape($version)+'(?![\d.])')){throw 'Unexpected renderer JAR version.'}
        }elseif($manifest -notmatch ('(?m)^Implementation-Version: '+[regex]::Escape($version)+'\r?$')){throw 'Prepatcher agent version mismatch.'}
    }finally{$jar.Dispose()}
}
function Assert-Payload([string]$dir,[string]$version){
    if($Component -eq 'FastRendering'){
        if([version]$version -lt [version]'1.0.0' -or [IO.File]::ReadAllText("$dir\fr.version.txt").Trim() -ne "v$version"){throw 'Expected a modern Fast Rendering release.'}
        Assert-Agent "$dir\fr.jar" 'com.genir.renderer.agent.Agent' $version
        return
    }
    $info=[IO.File]::ReadAllText("$dir\mod_info.json")|ConvertFrom-Json
    if($info.id -cne $spec.Id){throw 'Unexpected mod identity.'}
    if($Component -eq 'Prepatcher'){
        if($info.version -ne $version -or [version]$version -lt [version]'0.18.4'){throw 'Incompatible Prepatcher release.'}
        Assert-Agent "$dir\agent\StarsectorPrepatcherAgent.jar" 'com.starsector.prepatcher.agent.PrepatcherAgent' $version
        $required='jars\StarsectorPrepatcherBootstrap.jar','prepatcher.properties'
    }else{
        $marker=[IO.File]::ReadAllText("$dir\VOpt.version")|ConvertFrom-Json
        foreach($v in @($info.version,$marker.modVersion)){
            if("$($v.major).$($v.minor).$($v.patch)" -ne $version){throw 'VRAM Optimizer version mismatch.'}
        }
        $required='jars\VOpt.jar','jars\GameFunctions.jar','bin\DDSCreator.exe'
    }
    foreach($file in $required){if((Get-Item -LiteralPath "$dir\$file").Length -le 0){throw "Missing $file"}}
}

function Install-Payload([string]$dir,[string]$target,[string[]]$names,[string]$version){
    $dest=Join-Path $game $target
    Assert-LocalPath $dest
    $previous=$null
    if($Component -eq 'FastRendering'){
        if([IO.File]::Exists("$dest\fr.version.txt")){
            Assert-LocalPath "$dest\fr.version.txt"
            if(([IO.FileInfo]::new("$dest\fr.version.txt")).Length -gt 1024){throw 'Fast Rendering version file is too large. Check fr.version.txt in starsector-core.'}
            $previous=[IO.File]::ReadAllText("$dest\fr.version.txt").Trim().TrimStart([char[]]'vV')
        }
    }elseif($Component -eq 'VramOptimizer'){
        $previous=Get-InstalledVramVersion $dest
    }elseif([IO.File]::Exists("$dest\mod_info.json")){
        $v=([IO.File]::ReadAllText("$dest\mod_info.json")|ConvertFrom-Json).version
        $previous=if($v -is [string]){$v.TrimStart('v')}else{"$($v.major).$($v.minor).$($v.patch)"}
    }
    # Compare the approved version with the fresh scan. Some older renderer installs
    # lack a version marker, so check the marker for disagreement only when it exists.
    if($env:GUI_UPDATE_FROM){
        if($Component -eq 'FastRendering'){
            $detected=([string]$env:FastRenderingVersion).TrimStart('v')
            if($detected -ne $env:GUI_UPDATE_FROM){throw 'Fast Rendering changed. Rescan and try again.'}
            if($previous -and $previous -ne $detected){
                throw 'Fast Rendering files disagree. Check fr.jar and fr.version.txt in starsector-core or import a matching official ZIP from Downloads.'
            }
            if(!$previous){$previous=$detected}
        }
        if($previous -ne $env:GUI_UPDATE_FROM -or $version -ne $env:GUI_UPDATE_TO){
            throw "The installed or available version of $($spec.Label) changed. Rescan before updating."
        }
    }
    $baseVersion=if($Component -eq 'FastRendering'){($previous -split '[-+]',2)[0]}else{$previous}
    if($baseVersion -match '^\d+\.\d+\.\d+$' -and [version]$baseVersion -gt [version]$version){throw "A newer version ($previous) is already installed. Downgrade skipped."}

    . "$PSScriptRoot\BackupPath.ps1"
    $backup=Get-MikoBackupPath $game Components "$Component-"
    $plan=@()
    foreach($name in $names){
        $path=[IO.Path]::GetFullPath((Join-Path $dest $name))
        Assert-LocalPath $path
        $source=Join-Path $dir $name
        if([IO.Directory]::Exists($path)){throw "File path occupied by a directory: $path"}
        $exists=[IO.File]::Exists($path)
        if($exists -and ($name -eq $spec.Keep -or (Get-Digest $source) -eq (Get-Digest $path))){continue}
        if($exists -and $env:GUI_MISSING_ONLY -eq '1'){throw "Existing file left unchanged: $path. Review this component in Downloads."}
        $plan+=[pscustomobject]@{Path=$path;Source=$source;Existing=$exists;Old=(Join-Path "$backup\$target" $name)}
    }
    # Record files and new directories separately. Rollback must remove installed files
    # before it can remove the directories created for them.
    $done=[Collections.Stack]::new()
    $created=[Collections.Stack]::new()
    Assert-MikoGameClosed
    try{
        foreach($row in $plan){
            $parent=[IO.Path]::GetDirectoryName($row.Path)
            $missing=@()
            while(![IO.Directory]::Exists($parent)){
                $missing=@($parent)+$missing
                $parent=[IO.Path]::GetDirectoryName($parent)
            }
            foreach($folder in $missing){[void][IO.Directory]::CreateDirectory($folder);$created.Push($folder)}
            if($row.Existing){
                [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($row.Old))
                [IO.File]::Replace($row.Source,$row.Path,$row.Old)
            }else{[IO.File]::Move($row.Source,$row.Path)}
            $done.Push($row)
        }
        Assert-Payload $dest $version
    }catch{
        $message=$_.Exception.Message
        $failures=@()
        while($done.Count){
            $row=$done.Pop()
            try{
                # Windows PowerShell converts a null backup name to an empty path.
                # Put the discarded new file back in staging for normal cleanup.
                if($row.Existing){[IO.File]::Replace($row.Old,$row.Path,$row.Source)}
                else{[IO.File]::Delete($row.Path)}
            }catch{$failures+=$row.Path}
        }
        while($created.Count){try{[IO.Directory]::Delete($created.Pop())}catch{}}
        if($failures.Count){throw "$message Rollback incomplete. Check $backup and $($failures -join ', ')."}
        throw "$message No component files were changed."
    }
    if($plan.Count){"Installed $($spec.Label) v$version in $target."}else{"$($spec.Label) v$version is already installed."}
    if([IO.Directory]::Exists($backup)){"Replaced files were backed up in $backup"}
}

try{
    if(![IO.File]::Exists("$game\starsector.exe") -or ![IO.Directory]::Exists("$game\starsector-core")){throw 'Choose a Starsector installation first.'}
    if(Test-MikoAlreadyPresent $Component){'@PRESENT';exit 0}
    # The setup process redetects the renderer. A stale GUI scan must not bypass the handoff notice.
    if($Component -eq 'FastRendering' -and $Mode -eq 'Download' -and
       $env:FastRenderingVersion -match '^v?1\.0\.10$' -and $env:GUI_FR_SWITCH -ne '1'){
        throw 'Fast Rendering v1.0.10 needs a new download source. Rescan and review the new maintainer before downloading.'
    }
    $target=Get-Target
    if($Component -eq 'VramOptimizer' -and $Mode -eq 'Download'){
        $null=Get-InstalledVramVersion (Join-Path $game $target)
    }
    $work=Join-Path $game ('.miko-component-'+[guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($work)
    try{
        $archive=Join-Path $work 'release.zip'
        $version=Receive-VerifiedZip $archive
        $dir=Join-Path $work 'files'
        $names=@(Expand-VerifiedZip $archive $dir $version)
        Assert-Payload $dir $version
        if(Test-MikoAlreadyPresent $Component){'@PRESENT';exit 0}
        Install-Payload $dir $target $names $version
    }finally{if([IO.Directory]::Exists($work)){[IO.Directory]::Delete($work,$true)}}
    exit 0
}catch{[Console]::Error.WriteLine($_.Exception.Message);exit 1}
