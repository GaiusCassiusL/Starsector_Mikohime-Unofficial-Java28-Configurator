# The launcher checks compatibility. Home must also skip old, disabled,
# incomplete and manually renamed installations.
function Get-MikoComponentFiles {
    $core=Join-Path $PWD.Path 'starsector-core'
    $mods=Join-Path $PWD.Path 'mods'
    $seen=@{}
    foreach($name in 'fr.jar','fr.agent.jar','fr.version.txt'){
        if([IO.File]::Exists("$core\$name")){$seen.FastRendering=$true}
    }
    if([IO.File]::Exists("$core\fr-resource-cache-agent.jar")){$seen.ResourceCache=$true}
    if([IO.Directory]::Exists($mods)){
        foreach($folder in [IO.Directory]::GetDirectories($mods)){
            $name=[IO.Path]::GetFileName($folder)
            if($name -eq 'AFAP' -or [IO.File]::Exists("$folder\agent\AFAPAgent.jar")){$seen.AFAP=$true}
            if([IO.File]::Exists("$folder\agent\StarsectorPrepatcherAgent.jar")){$seen.Prepatcher=$true}
            if([IO.File]::Exists("$folder\VOpt.version") -or [IO.File]::Exists("$folder\jars\VOpt.jar")){$seen.VramOptimizer=$true}
            if($seen.AFAP -and $seen.Prepatcher -and $seen.VramOptimizer){break}
            $meta="$folder\mod_info.json"
            if(![IO.File]::Exists($meta)){continue}
            $raw=[IO.File]::ReadAllText($meta)
            if($raw -notmatch '"(afap|starsector_prepatcher|VramOptimizer)"'){continue}
            # A dependency id belongs to another mod. Check the root id only.
            try{$info=ConvertFrom-Json -InputObject $raw -ErrorAction Stop}catch{continue}
            if($info.id -isnot [string]){continue}
            switch($info.id){
                'afap' {$seen.AFAP=$true}
                'starsector_prepatcher' {$seen.Prepatcher=$true}
                'VramOptimizer' {$seen.VramOptimizer=$true}
            }
        }
    }
    $seen.Keys
}

# Repeat detection inside the installer. Another tool may have installed the component since confirmation.
function Test-MikoAlreadyPresent([string]$component){
    $env:GUI_MISSING_ONLY -eq '1' -and @(Get-MikoComponentFiles) -contains $component
}

# Installed agents can be development builds. Read their identity locally,
# without running a JAR or making the stable release list a launch requirement.
function Get-MikoAgentVersion($version){
    if($version -is [pscustomobject]){$version="$($version.major).$($version.minor).$($version.patch)"}
    if($version -is [string] -and $version -match '^v?(\d{1,6}(?:\.\d{1,6}){1,3}(?:[-+]?[a-z0-9][a-z0-9.-]{0,30})?)\z'){
        return $Matches[1]
    }
    # Never pass free-form mod metadata to cmd.exe.
    return 'unknown'
}

function Get-MikoPrepatchers {
    $modsPath=Join-Path $PWD.Path 'mods'
    if(![IO.Directory]::Exists($modsPath) -or ([IO.File]::GetAttributes($modsPath) -band [IO.FileAttributes]::ReparsePoint)){return}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    foreach($folder in Get-SafeComponentDirectories -Patterns @('*') -Root 'mods'){
        if($folder.Attributes -band [IO.FileAttributes]::ReparsePoint){continue}
        $name=$folder.Name
        $agentDir=Join-Path $folder.FullName 'agent'
        $jar=Join-Path $agentDir 'StarsectorPrepatcherAgent.jar'
        $meta=Join-Path $folder.FullName 'mod_info.json'
        if(![IO.Directory]::Exists($agentDir)){continue}
        try{
            if([IO.File]::GetAttributes($agentDir) -band [IO.FileAttributes]::ReparsePoint){continue}
            if(![IO.File]::Exists($jar)){continue}
            if(([IO.File]::GetAttributes($jar) -bor [IO.File]::GetAttributes($meta)) -band [IO.FileAttributes]::ReparsePoint){continue}
            $info=[IO.File]::ReadAllText($meta) | ConvertFrom-Json -ErrorAction Stop
            if($info.id -isnot [string] -or $info.id -cne 'starsector_prepatcher'){continue}
            $version=Get-MikoAgentVersion $info.version
            $zip=[IO.Compression.ZipFile]::OpenRead($jar)
            try{
                $entry=$zip.GetEntry('META-INF/MANIFEST.MF')
                if(!$entry -or $entry.Length -gt 64KB){throw 'Invalid agent manifest'}
                $reader=[IO.StreamReader]::new($entry.Open())
                try{$manifest=$reader.ReadToEnd()}finally{$reader.Dispose()}
                if($manifest -cnotmatch '(?m)^Premain-Class: com\.starsector\.prepatcher\.agent\.PrepatcherAgent\r?$' -or
                    !$zip.GetEntry('com/starsector/prepatcher/agent/PrepatcherAgent.class')){throw 'Invalid agent entry point'}
            }finally{$zip.Dispose()}
            "Patch|$name|Compatible|$version"
        }catch{
            "Patch|$name|Unreadable|unknown"
        }
    }
}
