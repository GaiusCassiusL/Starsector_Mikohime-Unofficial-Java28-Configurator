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

function Test-MikoAlreadyPresent([string]$component){
    $env:GUI_MISSING_ONLY -eq '1' -and @(Get-MikoComponentFiles) -contains $component
}
