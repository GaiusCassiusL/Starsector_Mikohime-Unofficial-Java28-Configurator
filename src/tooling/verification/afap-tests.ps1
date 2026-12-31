param([string]$Package,[string]$AfapZip,[string]$ReferenceGame,[string]$JdkRoot,[switch]$Update)
$ErrorActionPreference='Stop'
$base=Join-Path $env:TEMP ('Miko090-'+[guid]::NewGuid())
[IO.Compression.ZipFile]::ExtractToDirectory($Package,$base)
Set-Location $base
Write-Output $base
$pre='StarsectorPrepatcher-0.24.0'
$null=New-Item -ItemType Directory starsector-core,"mods/$pre/agent" -Force
$null=New-Item -ItemType File starsector.exe
Copy-Item "$ReferenceGame/starsector-core/fr.jar","$ReferenceGame/starsector-core/fr-resource-cache-agent.jar" starsector-core
Copy-Item "$ReferenceGame/mods/$pre/mod_info.json" "mods/$pre"
Copy-Item "$ReferenceGame/mods/$pre/agent/StarsectorPrepatcherAgent.jar" "mods/$pre/agent"
$manager='mikohime/configurator/windows/AFAP.ps1'
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $manager -Action Import -Archive $AfapZip
if($LASTEXITCODE -or (Test-Path mods/AFAP/cache) -or (Test-Path mods/AFAP/afap.log)){throw 'Import failed'}
Rename-Item mods/AFAP AFAP-0.3.5
$env:MIKO_JAVA=$JdkRoot
$env:MIKO_JAVA_VERSION='28'
$env:MIKO_HEAP_MIB='2048'
$env:MIKO_FAST_RENDERING='1'
$env:MIKO_PREPATCHER='1'
$env:MIKO_RESOURCE_CACHE='1'
function Generate($mode,$expect){
    $env:MIKO_AFAP=$mode
    # On rejection the old launcher must survive byte for byte, even if the exit status is correct.
    $old=if(Test-Path Miko_Simple.txt){(Get-FileHash Miko_Simple.txt).Hash}
    & cmd.exe /d /c 'Configure_Me.cmd --non-interactive' > output.log
    if($expect -eq 'reject'){
        if(!$LASTEXITCODE -or $old -ne (Get-FileHash Miko_Simple.txt).Hash){throw 'Failed to preserve launcher'}
    }else{
        if($LASTEXITCODE){Get-Content output.log -Tail 12;throw "Setup failed $mode"}
        $lines=Get-Content Miko_Simple.txt
        $agents=@($lines|ForEach-Object {$_.Trim('"')}|Where-Object {$_ -like '-javaagent:*'})
        if($expect -eq 'match'){
            # Keep the expected order independent of the user's active launcher settings.
            $ref=@('-javaagent:../mikohime/configurator/shared/java28/logging.jar',
                '-javaagent:fr-resource-cache-agent.jar=gameRoot=.,installRoot=..,cacheDir=..\\fr-resource-cache,flushDelaySeconds=30,maxFileSize=1048576',
                '-javaagent:fr.jar','-javaagent:../mods/AFAP-0.3.5/agent/AFAPAgent.jar',
                "-javaagent:../mods/$pre/agent/StarsectorPrepatcherAgent.jar")
            if(($agents -join '|') -cne ($ref -join '|')){$agents;throw 'Reference mismatch'}
        }
        if($expect -eq 'off' -and ($agents -match 'AFAPAgent')){throw 'Unexpected AFAP'}
        if($expect -eq 'custom' -and $agents[-1] -ne '-javaagent:../mods/(OPTIMIZATION) AFAP/agent/AFAPAgent.jar'){throw 'Custom selection'}
        foreach($flag in '-XX:-BytecodeVerificationLocal','-XX:-BytecodeVerificationRemote'){if($flag -notin $lines){throw $flag}}
    }
    "PASS $mode $expect"
}
Generate auto match
Generate 1 match
Generate auto match
$env:MIKO_FAST_RENDERING='0'
Generate 1 reject
$env:MIKO_FAST_RENDERING='1'
Copy-Item mods/AFAP-0.3.5 'mods/(OPTIMIZATION) AFAP' -Recurse
Generate 1 reject
$env:MIKO_AFAP_FOLDER='(OPTIMIZATION) AFAP'
$env:MIKO_PREPATCHER='0'
Generate 1 custom
Generate 0 off
Move-Item 'mods/(OPTIMIZATION) AFAP' disabled
$env:MIKO_AFAP_FOLDER=''
$env:MIKO_PREPATCHER='1'
$props='mods/AFAP-0.3.5/afap.properties'
Add-Content $props "`nenabled=false"
Generate 1 reject
if($Update){
    $old=(Get-FileHash $props).Hash
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $manager -Action Download
    if($LASTEXITCODE -or $old -ne (Get-FileHash $props).Hash){throw 'Upgrade failed'}
    'PASS update'
}
'AFAP tests passed'
