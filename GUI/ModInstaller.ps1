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

# The pinned hashes also allow importing these exact stable releases offline.
$catalog=@{
    FastRendering=@{Repo='Halke1986/starsector-render';Label='Fast Rendering';File='fast_rendering_v{0}.zip';Folder='fast_rendering_v{0}';Limit=16MB
        Version='1.0.10';Hash='AE26BCB62645686741CD39F1A466409C550A49E3F804C2F55DB302A8E825C55D';Keep='fr.vmparams'}
    Prepatcher=@{Repo='cyrrp/StarsectorPrepatcher';Label='Starsector Prepatcher';File='StarsectorPrepatcher-{0}.zip';Folder='StarsectorPrepatcher';Limit=64MB
        Version='0.24.2';Hash='18EFED0DD1CDE42E4EB4C3781E2E07D38A4602166DECDE0DC35C7CEE6F8A48F8';Id='starsector_prepatcher';Keep='prepatcher.properties'}
    VramOptimizer=@{Repo='DeCEll-1/VramOptimizer';Label='VRAM Optimizer';File='VramOptimizer-win-x64-sc.zip';Folder='VramOptimizer';Limit=160MB
        Version='1.0.51';Hash='332AE52BFBECF041E1FE339BD57BFFCA01894423051F2E0F47A6801990B48029';Id='VramOptimizer';Keep='data/config/settings.json'}
}
$spec=$catalog[$Component]
$game=$PWD.Path
function Get-Digest([string]$path){
    $sha=[Security.Cryptography.SHA256]::Create()
    try{
        $s=[IO.File]::OpenRead($path)
        try{[BitConverter]::ToString($sha.ComputeHash($s)).Replace('-','')}finally{$s.Dispose()}
    }finally{$sha.Dispose()}
}
function Receive-VerifiedZip([string]$path){
    if($Mode -eq 'Import'){
        $source=Get-Item -LiteralPath $env:GUI_ARCHIVE
        if($source.PSIsContainer -or $source.Length -lt 1 -or $source.Length -gt $spec.Limit){throw 'Invalid archive size.'}
        [IO.File]::Copy($source.FullName,$path)
        $hash=Get-Digest $path
        if($hash -eq $spec.Hash){return $spec.Version}
        $release=Get-StableRelease $spec
    }else{
        $release=Get-StableRelease $spec
        Receive-MikoArchive -Uri $release.Url -OutFile $path -TimeoutSec 120 -MaxBytes $release.Size
        $hash=Get-Digest $path
    }
    if($hash -ne $release.Hash -or (Get-Item -LiteralPath $path).Length -ne $release.Size){
        throw "The ZIP does not match the official $($spec.Label) release. Use the latest unmodified Windows x64 ZIP."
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
    if($Component -eq 'Prepatcher' -and $folder -notmatch '^StarsectorPrepatcher[ a-zA-Z0-9_+.,-]*$'){
        throw "Rename $folder to StarsectorPrepatcher so the launcher can detect it."
    }
    return "mods\$folder"
}
function Expand-VerifiedZip([string]$archive,[string]$dest,[string]$version){
    $prefix=($spec.Folder -f $version)+'/'
    $seen=@{}
    $total=0L
    $z=[IO.Compression.ZipFile]::OpenRead($archive)
    try{
        if($z.Entries.Count -gt 2048){throw 'Unexpected archive entry count.'}
        foreach($entry in $z.Entries){
            if(!$entry.FullName.StartsWith($prefix,[StringComparison]::Ordinal)){throw 'Unexpected release folder.'}
            $name=$entry.FullName.Substring($prefix.Length)
            if($entry.Name -eq ''){continue}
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
            $previous=[IO.File]::ReadAllText("$dest\fr.version.txt").Trim().TrimStart('v')
        }
    }elseif([IO.File]::Exists("$dest\mod_info.json")){
        $v=([IO.File]::ReadAllText("$dest\mod_info.json")|ConvertFrom-Json).version
        $previous=if($v -is [string]){$v.TrimStart('v')}else{"$($v.major).$($v.minor).$($v.patch)"}
    }
    if($env:GUI_UPDATE_FROM){
        if($Component -eq 'FastRendering'){
            $detected=([string]$env:FastRenderingVersion).TrimStart('v')
            if($detected -ne $env:GUI_UPDATE_FROM){throw 'Fast Rendering changed. Rescan and try again.'}
            if(!$previous){$previous=$detected}
        }
        if($previous -ne $env:GUI_UPDATE_FROM -or $version -ne $env:GUI_UPDATE_TO){
            throw "The installed or available version of $($spec.Label) changed. Rescan before updating."
        }
    }
    if($previous -match '^\d+\.\d+\.\d+$' -and [version]$previous -gt [version]$version){throw "A newer version ($previous) is already installed. Downgrade skipped."}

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
    $done=[Collections.Stack]::new()
    $created=[Collections.Stack]::new()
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
    $target=Get-Target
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
