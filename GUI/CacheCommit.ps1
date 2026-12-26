    # Embedded at the end of Install-ResourceCache, after verification of
    # the GitHub archive digest and the staged agent's Premain-Class.
    if(!$env:GUI_UPDATE_FROM){
        if(Test-Path -LiteralPath $destination){throw 'The destination file was created while the download was running.'}
        [IO.File]::Move($stagedJar,$destination)
        return
    }
    $root=$PWD.Path
    $core=Join-Path $root 'starsector-core'
    if([IO.Path]::GetFullPath($destination) -ne (Join-Path $core 'fr-resource-cache-agent.jar')){
        throw 'Unexpected FR Resource Cache destination.'
    }
    foreach($path in $core,$destination){
        if((Test-Path -LiteralPath $path) -and ([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint)){
            throw "Linked paths are unsupported: $path"
        }
    }
    $before=Get-VersionFromJar $destination $true
    $after=Get-VersionFromJar $stagedJar $true
    if($release.draft -or $release.prerelease -or $before -ne $env:GUI_UPDATE_FROM -or
       $after -ne $env:GUI_UPDATE_TO -or $after -ne ([string]$release.tag_name).TrimStart('v') -or
       $before -notmatch '^\d+\.\d+\.\d+(?:\.\d+)?(?:[-+][0-9a-z.-]+)?$' -or $after -notmatch '^\d+\.\d+\.\d+$'){
        throw 'The installed or available FR Resource Cache version changed. Refresh versions before updating.'
    }
    $local=[version]($before -split '[-+]')[0]
    $remote=[version]("$after.0")
    if($local.Revision -lt 0){$local=[version]("$local.0")}
    if($local -gt $remote -or ($local -eq $remote -and $before -notmatch '^\d+(\.\d+){2,3}-')){
        throw 'A matching or newer version of FR Resource Cache is installed.'
    }
    . "$PSScriptRoot\BackupPath.ps1"
    $backups=Join-Path (Get-MikoBackupPath $root Components 'ResourceCache-') 'starsector-core'
    [void][IO.Directory]::CreateDirectory($backups)
    $backup=Join-Path $backups "fr-resource-cache-agent-$before.jar"
    [IO.File]::Replace($stagedJar,$destination,$backup)
    Write-Output "Updated FR Resource Cache to v$after. Previous agent saved in $backup."
