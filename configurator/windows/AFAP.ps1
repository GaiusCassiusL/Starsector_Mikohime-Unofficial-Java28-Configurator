[CmdletBinding()]
param([ValidateSet('Resolve','List','Manage','Validate','Import','Download')][string]$Action='Resolve',[string]$Archive)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root=(Get-Location).Path
$mods=Join-Path $root 'mods'
$legacyAgent='D6252B7D853862F593F7C8169D166584BD02B393AB4E529B71026CE54D22DAA2'
$knownAgents=@{
    '0.3.5'=$legacyAgent
    '0.3.6'=$legacyAgent
    '0.4.0'='A2D27EF1FBA1EF5D6C98E759A1054C5600645FD305039BCDDE9469F530774539'
    '0.4.1'='2AA4FB53B82BFDF6AC8ACE9EB88BE3051F9513529EE234110ECD6CF9C3CD7B1F'
    '0.4.2'='C1812562126F3A9B091E27FC2E032518B1EDA6C6D7AC194F842D690C3AF31B44'
}
$trusted=@('E75EA5F755DF9BF4688F48D390B4BA78D810E3BCA542B5468B2AC66FB70E19DA','E9F1CA2F4A5CD364891D3A27CA3EA799D00CB5DAA1A7D32D643774931C6B1877','E48BA7E029EC4744629B6A5AF6D19BCB6344CC12AD7DE3E9D1D79E5DE14C2272','581EDB2EDE255DC76995B33E75410CC6CB4EF6CE563E1B1EE909ADA9E3A439FA','262C8C0B50AD8AED60D97B63AC5F69F9E804703516486B455B14F5795FF91232','E81C910656D6799BD50707B9B988C262A8067C67D6B965FDB29F285B8D786734')
# Only stable numeric releases from this repository are eligible for automatic trust.
$versionPattern='^[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}$'
$releaseCache=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Mikohime\AFAP\verified-v1'
# @gui SharedReleaseChecks
function Get-OfficialRelease([string]$version){
    # @gui-replace OfficialRelease
    if($version -and $version -notmatch $versionPattern){throw 'Invalid AFAP release version'}
    $endpoint=if($version){"tags/v$version"}else{'latest'}
    [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
    $result=Invoke-RestMethod -Uri "https://api.github.com/repos/cyrrp/AFAP/releases/$endpoint" -TimeoutSec 12 -Headers @{'User-Agent'='Mikohime-AFAP'}
    if($result.draft -or $result.prerelease -or $result.tag_name -cnotmatch '^v([0-9]+\.[0-9]+\.[0-9]+)$'){throw 'Expected a stable AFAP release'}
    $number=$result.tag_name.Substring(1)
    if($number -notmatch $versionPattern -or ($version -and $number -cne $version)){throw 'Unexpected AFAP release tag'}
    $name="AFAP-$number.zip"
    $url="https://github.com/cyrrp/AFAP/releases/download/v$number/$name"
    $asset=@($result.assets|Where-Object {$_.name -ceq $name -and $_.browser_download_url -ceq $url})
    if($asset.Count -ne 1 -or $asset[0].size -le 0 -or $asset[0].size -gt 32MB -or $asset[0].digest -notmatch '^sha256:[a-f0-9]{64}$'){
        throw 'Official AFAP archive or SHA-256 unavailable'
    }
    [pscustomobject]@{Version=$number;Url=$url;Hash=$asset[0].digest.Substring(7);Size=$asset[0].size}
}
function Save-OfficialZip($releaseInfo,$file){
    Invoke-WebRequest -UseBasicParsing -Uri $releaseInfo.Url -OutFile $file -TimeoutSec 45
    if((Get-Item -LiteralPath $file).Length -ne $releaseInfo.Size -or (Get-Digest $file) -ne $releaseInfo.Hash){throw 'AFAP download checksum mismatch'}
    # @endgui
}
function Get-ZipVersion($zip){
    $entry=@($zip.Entries|Where-Object {$_.FullName -cmatch '^[^/]+/mod_info\.json$'})
    if($entry.Count -ne 1 -or $entry[0].Length -gt 64KB){throw 'Invalid AFAP metadata'}
    $reader=[IO.StreamReader]::new($entry[0].Open())
    try{$metadata=$reader.ReadToEnd()|ConvertFrom-Json}finally{$reader.Dispose()}
    if($metadata.id -cne 'afap' -or $metadata.version -isnot [string] -or $metadata.version -notmatch $versionPattern){throw 'Invalid AFAP identity'}
    return $metadata.version
}
# Associate the agent digest with its version only after verifying the entire distribution ZIP.
function Register-VerifiedZip($file,$releaseInfo){
    if((Get-Digest $file) -ne $releaseInfo.Hash){throw 'ZIP does not match the official AFAP release'}
    $zip=[IO.Compression.ZipFile]::OpenRead($file)
    try{
        $number=Get-ZipVersion $zip
        if($number -cne $releaseInfo.Version){throw 'AFAP version mismatch'}
        $agent=@($zip.Entries|Where-Object {$_.FullName -cmatch '^[^/]+/agent/AFAPAgent\.jar$'})
        if($agent.Count -ne 1 -or $agent[0].Length -gt 8MB){throw 'Unexpected AFAP agent layout'}
        $stream=$agent[0].Open()
        $sha=[Security.Cryptography.SHA256]::Create()
        try{$digest=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}
        finally{$sha.Dispose();$stream.Dispose()}
    }finally{$zip.Dispose()}
    if($knownAgents.ContainsKey($number) -and $knownAgents[$number] -ne $digest){throw 'Agent changed for a previously verified release'}
    $knownAgents[$number]=$digest
    # @gui UseKnownAgent
    try{
        $null=[IO.Directory]::CreateDirectory($releaseCache)
        Assert-Regular $releaseCache
        $target=Join-Path $releaseCache "$number.json"
        $tmp="$target.$([guid]::NewGuid()).tmp"
        $record=@{Version=$number;Agent=$digest;Archive=$releaseInfo.Hash}|ConvertTo-Json -Compress
        [IO.File]::WriteAllText($tmp,$record)
        if([IO.File]::Exists($target)){Assert-Regular $target;[IO.File]::Replace($tmp,$target,"$tmp.bak");[IO.File]::Delete("$tmp.bak")}
        else{[IO.File]::Move($tmp,$target)}
    }catch{[Console]::Error.WriteLine('Could not cache AFAP verification for offline use.')}
}
function Read-VerifiedRelease([string]$number){
    if($number -notmatch $versionPattern){throw 'Invalid release number'}
    $path=Join-Path $releaseCache "$number.json"
    if([IO.File]::Exists($path)){
        try{
            Assert-Regular $releaseCache
            Assert-Regular $path
            $rec=[IO.File]::ReadAllText($path)|ConvertFrom-Json
            if($rec.Version -ceq $number -and $rec.Agent -match '^[a-f0-9]{64}$' -and $rec.Archive -match '^[a-f0-9]{64}$'){
                if(!$knownAgents.ContainsKey($number)){$knownAgents[$number]=$rec.Agent}
                return $rec.Archive
            }
        }catch{}
    }
}
function Confirm-AgentRelease([string]$number){
    if($knownAgents.ContainsKey($number)){return}
    $null=Read-VerifiedRelease $number
    if($knownAgents.ContainsKey($number)){return}
    # A manually installed version has no trusted local ZIP yet. Verify once without executing it.
    $releaseInfo=Get-OfficialRelease $number
    $tempFile=Join-Path ([IO.Path]::GetTempPath()) ("miko-afap-"+[guid]::NewGuid()+".zip")
    try{
        Save-OfficialZip $releaseInfo $tempFile
        Register-VerifiedZip $tempFile $releaseInfo
    }finally{if([IO.File]::Exists($tempFile)){[IO.File]::Delete($tempFile)}}
}
# @gui-replace ImportArchive
function Get-Digest($path){
    $hash=[Security.Cryptography.SHA256]::Create()
    try{
        $stream=[IO.File]::OpenRead($path)
        try{return [BitConverter]::ToString($hash.ComputeHash($stream)).Replace('-','')}
        finally{$stream.Dispose()}
    }finally{$hash.Dispose()}
}
# @endgui
function Assert-Regular($path){
    $f=Get-Item -LiteralPath $path -Force
    if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Linked path is unsupported: $path"}
}
function Get-Option($text,$name,$default){
    $hits=[regex]::Matches($text,'(?m)^[ \t]*'+[regex]::Escape($name)+'[ \t]*[=:][ \t]*([^\r\n]*)')
    if(!$hits.Count){return $default}
    $hits[$hits.Count-1].Groups[1].Value.Trim()
}
# @gui-replace CandidateMode
function Read-Candidate($path){
# @endgui
    $folder=Split-Path $path -Leaf
    if($folder -notmatch '^[a-zA-Z0-9_.() +,-]+$'){throw 'Use a simple ASCII folder name'}
    foreach($f in $path,"$path/mod_info.json","$path/agent","$path/agent/AFAPAgent.jar"){Assert-Regular $f}
    $meta=[IO.File]::ReadAllText("$path/mod_info.json")|ConvertFrom-Json
    # @gui-replace CandidateIdentity
    if($meta.id -cne 'afap' -or $meta.version -isnot [string] -or $meta.version -notmatch $versionPattern){throw 'Invalid AFAP mod identity or release version'}
    Confirm-AgentRelease $meta.version
    # @endgui
    $jar="$path/agent/AFAPAgent.jar"
    # @gui-replace CandidateDigest
    if((Get-Digest $jar) -ne $knownAgents[[string]$meta.version]){throw 'Unrecognized agent hash'}
    # @endgui
    $zip=[IO.Compression.ZipFile]::OpenRead($jar)
    try{
        $reader=[IO.StreamReader]::new($zip.GetEntry('META-INF/MANIFEST.MF').Open())
        try{$manifest=$reader.ReadToEnd()}finally{$reader.Dispose()}
        if($manifest -cnotmatch '(?m)^Premain-Class: io\.github\.cyrrp\.afap\.AfapAgent\r?$' -or !$zip.GetEntry('io/github/cyrrp/afap/AfapAgent.class')){throw 'Wrong premain class'}
    }finally{$zip.Dispose()}
    $props="$path/afap.properties"
    $text=''
    if(Test-Path -LiteralPath $props){Assert-Regular $props;$text=[IO.File]::ReadAllText($props)}
    [pscustomobject]@{Folder=$folder;Version=$meta.version;Path=$path;Text=$text;Enabled=((Get-Option $text 'enabled' 'true') -eq 'true');Arg="-javaagent:../mods/$folder/agent/AFAPAgent.jar"}
}
function Find-Candidates {
    if(!(Test-Path -LiteralPath $mods)){return}
    Assert-Regular $mods
    foreach($dir in Get-ChildItem -LiteralPath $mods -Directory |Sort-Object Name){
        if(!(Test-Path -LiteralPath "$($dir.FullName)/agent/AFAPAgent.jar" -PathType Leaf)){continue}
        try { Read-Candidate $dir.FullName } catch { $script:invalid++;if($Action -eq 'Manage'){Write-Host "Ignored $($dir.Name) - $($_.Exception.Message)"} }
    }
}
function Resolve-Choice {
    $requested=$env:MIKO_AFAP
    if(!$requested){$requested='auto'}
    if($requested -notin '0','1','auto'){return 'Error|Invalid MIKO_AFAP. Use auto, 0 or 1.'}
    if($requested -eq '0'){return 'Off|Disabled'}
    # An explicit request must report a missing agent. Automatic mode can continue without it.
    $skip=if($requested -eq '1'){'Error'}else{'Off'}
    if(!$items.Count){
        # @gui-replace InvalidAgentMessage
        if($invalid){return 'Error|Cannot verify AFAP. Use Manage AFAP or disable it in Advanced setup.'}
        # @endgui
        return "$skip|Not installed"
    }
    if($env:JavaVersion -ne '28' -or ![Environment]::Is64BitOperatingSystem){return "$skip|Requires Windows x64 and Java 28 in Mikohime"}
    if($env:FastRenderingStatus -ne 'Enabled' -or $env:FastRenderingAgent -ne '-javaagent:fr.jar'){return "$skip|Requires modern Fast Rendering enabled"}
    $selected=$items
    if($env:MIKO_AFAP_FOLDER){$selected=@($items|Where-Object Folder -eq $env:MIKO_AFAP_FOLDER)}
    if($selected.Count -ne 1){return "Error|Select one installation in Advanced setup - A"}
    $item=$selected[0]
    if(!$item.Enabled){return "$skip|Disabled in afap.properties"}
    "On|Enabled $($item.Version)|$($item.Folder)"
}
function Validate-Agent {
    $candidate=@($items|Where-Object Folder -eq $env:AfapFolder)
    if($candidate.Count -ne 1 -or !$candidate[0].Enabled){throw 'AFAP installation changed. Review setup.'}
    $lines=@([IO.File]::ReadAllLines((Resolve-Path -LiteralPath $env:SimpleOutputFile).Path)|ForEach-Object {$_.Trim().Trim('"')})
    $agents=@($lines|Where-Object {$_ -match '^-javaagent:'})
    $i=[array]::IndexOf($agents,$candidate[0].Arg)
    if($i -lt 1 -or $agents[$i-1] -ne '-javaagent:fr.jar' -or @($agents|Where-Object {$_ -match '/AFAPAgent\.jar'}).Count -ne 1){throw 'Invalid AFAP order'}
    $expected=if($env:PrepatcherStatus -eq 'Enabled'){$agents.Count-2}else{$agents.Count-1}
    if($i -ne $expected -or ($env:PrepatcherStatus -eq 'Enabled' -and $agents[-1] -notmatch '/StarsectorPrepatcherAgent\.jar$')){throw 'Prepatcher must be last'}
    if(!($lines -match '^-Djava.xml.config.file=') -or ($lines -match '^-Djdk.xml.maxElementDepth=')){throw 'Unexpected XML settings'}
}
function Install-Afap([string]$file){
    # @gui SkipExisting
    if(![Environment]::Is64BitOperatingSystem){throw 'Windows x64 is required'}
    if(!(Test-Path -LiteralPath $mods)){[void][IO.Directory]::CreateDirectory($mods)}
    Assert-Regular $mods
    $stage=Join-Path $root ('miko-afap-'+[guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory("$stage/agent")
    try{
        $stagedZip="$stage/download.zip"
        if(!$file){
            $releaseInfo=Get-OfficialRelease
            Save-OfficialZip $releaseInfo $stagedZip
            Register-VerifiedZip $stagedZip $releaseInfo
        }else{
            $source=(Resolve-Path -LiteralPath $file).Path
            if((Get-Item -LiteralPath $source).Length -gt 32MB){throw 'AFAP archive exceeds 32 MiB'}
            [IO.File]::Copy($source,$stagedZip)
            $hash=Get-Digest $stagedZip
            if($hash -notin $trusted){
                $inspect=[IO.Compression.ZipFile]::OpenRead($stagedZip)
                try{$number=Get-ZipVersion $inspect}finally{$inspect.Dispose()}
                if((Read-VerifiedRelease $number) -ne $hash){
                    $releaseInfo=Get-OfficialRelease $number
                    Register-VerifiedZip $stagedZip $releaseInfo
                }
            }
        }
        $zip=[IO.Compression.ZipFile]::OpenRead($stagedZip)
        try{
            $files='agent/AFAPAgent.jar','afap.properties','AFAP.bat','install.ps1','uninstall.ps1','launch.ps1','mod_info.json','README.md','LICENSE'
            foreach($name in $files){
                $e=@($zip.Entries|Where-Object {$_.FullName -match ('^[^/]+/'+[regex]::Escape($name)+'$')})
                if($e.Count -ne 1 -or $e[0].Length -gt 8MB){throw "Bad AFAP package entry $name"}
                [IO.Compression.ZipFileExtensions]::ExtractToFile($e[0],"$stage/$name")
            }
        }finally{$zip.Dispose()}
        if(Test-Path "$stage/download.zip"){[IO.File]::Delete("$stage/download.zip")}
        # @gui-replace CheckIncoming
        $incoming=Read-Candidate $stage
        # @endgui
        $existing=@(Get-ChildItem -LiteralPath $mods -Directory|Where-Object {Test-Path -LiteralPath "$($_.FullName)/agent/AFAPAgent.jar"})
        if($existing.Count -gt 1){throw 'Move duplicate AFAP installations outside mods before upgrading.'}
        if(!$existing.Count){
            # @gui CheckMissing
            $dest=Join-Path $mods 'AFAP'
            if(Test-Path -LiteralPath $dest){throw 'mods/AFAP already exists. Review it before installing.'}
            # @gui BeforeAgentInstall
            [IO.Directory]::Move($stage,$dest)
        }else{
            $dest=$existing[0].FullName
            # @gui ProtectExisting
            $old=Read-Candidate $dest
            # @gui-replace UpdateAgent
            if([version]$old.Version -gt [version]$incoming.Version){throw 'Downgrades are not supported'}
            $backup=Join-Path $root ('afap-backup-'+[guid]::NewGuid().ToString('N'))
            # @endgui
            [void][IO.Directory]::CreateDirectory("$backup/agent")
            $done=@()
            try{
                foreach($name in $files){
                    $path="$dest/$name"
                    if(Test-Path -LiteralPath $path){
                        Assert-Regular $path
                        # Preserve the player's compression and cache choices when updating an existing agent.
                        if($name -eq 'afap.properties'){continue}
                        [IO.File]::Replace("$stage/$name",$path,"$backup/$name")
                    }else{[IO.File]::Move("$stage/$name",$path)}
                    $done+=$name
                }
                $null=Read-Candidate $dest
            }catch{
                foreach($name in $done){
                    if([IO.File]::Exists("$backup/$name")){[IO.File]::Copy("$backup/$name","$dest/$name",$true)}
                    else{[IO.File]::Move("$dest/$name","$stage/$name")}
                }
                throw
            }
            Write-Host "Previous files in $backup"
        }
        Write-Host "Installed AFAP $($incoming.Version). Apply launcher settings to activate it."
    }finally{
        if(Test-Path -LiteralPath $stage){Remove-Item -LiteralPath $stage -Recurse -Force}
    }
}
function Set-Option($item,$name,$value){
    $path="$($item.Path)/afap.properties"
    $pattern='(?m)^[ \t]*'+[regex]::Escape($name)+'[ \t]*[=:][^\r\n]*'
    $text=$item.Text
    if($text -match $pattern){$text=[regex]::Replace($text,$pattern,"$name=$value")}
    else{$text+=[Environment]::NewLine+"$name=$value"+[Environment]::NewLine}
    $tmp="$path.$([guid]::NewGuid()).tmp"
    [IO.File]::WriteAllText($tmp,$text,[Text.UTF8Encoding]::new($false))
    if(Test-Path -LiteralPath $path){
        Assert-Regular $path
        if([IO.File]::ReadAllText($path) -cne $item.Text){throw 'Settings changed, reopen AFAP settings'}
        [IO.File]::Replace($tmp,$path,$path+'.miko-backup')
    }else{[IO.File]::Move($tmp,$path)}
}
function Manage-Afap {
    while($true){
        $found=@(Find-Candidates)
        Write-Host "`nAFAP startup cache   /   Windows x64, Java 28 and modern FR"
        Write-Host 'Close Starsector first. Changes here take effect immediately, outside the launcher draft.'
        for($i=0;$i -lt $found.Count;$i++){Write-Host "$($i+1). $($found[$i].Folder)   v$($found[$i].Version)"}
        Write-Host 'D. Download / update to latest stable release from cyrrp/AFAP    I. Import ZIP    X. Back'
        $key=Read-Host 'Select an installation number for settings, or a letter'
        if(!$key -or $key -eq 'x'){return}
        if($key -in 'd','i'){
            $file=''
            if($key -eq 'i'){$file=(Read-Host 'Full path to AFAP ZIP').Trim().Trim('"');if(!$file){continue}}
            if((Read-Host 'Install now, preserving existing settings and cache? [y/N]') -eq 'y'){Install-Afap $file}
            continue
        }
        if($key -notmatch '^[1-9]\d?$' -or [int]$key -gt $found.Count){continue}
        $item=$found[[int]$key-1]
        $names='enabled','overlay','forceRebuild','verboseLog'
        $defaults='true','true','false','false'
        for($i=0;$i -lt 4;$i++){Write-Host "$($i+1). $($names[$i]) = $(Get-Option $item.Text $names[$i] $defaults[$i])"}
        Write-Host "5. compressionLevel = $(Get-Option $item.Text 'compressionLevel' '1')"
        Write-Host '6. Read recent log    7. Open cache    8. Reset standard options    X. Back'
        Write-Host 'forceRebuild stays enabled until switched off. Changing Java or flags can rebuild snapshots.'
        $action=Read-Host 'Toggle or select'
        if($action -match '^[1-4]$'){
            $i=[int]$action-1
            $value=if((Get-Option $item.Text $names[$i] $defaults[$i]) -eq 'true'){'false'}else{'true'}
            Set-Option $item $names[$i] $value
        }elseif($action -eq '5'){
            $level=Read-Host 'Compression 1-22'
            if($level -match '^([1-9]|1[0-9]|2[0-2])$'){Set-Option $item 'compressionLevel' $level}
        }elseif($action -eq '6'){
            $log="$($item.Path)/afap.log"
            if(Test-Path -LiteralPath $log){Get-Content -LiteralPath $log -Tail 20|Out-Host}else{Write-Host 'No AFAP log yet.'}
        }elseif($action -eq '7'){
            $path=Get-Option $item.Text 'cacheDir' ''
            if(!$path){$path="$($item.Path)/cache"}
            if(![IO.Path]::IsPathRooted($path)){Write-Host "Custom relative cache path: $path"}
            elseif($path -match '^[a-z]:[\\/]' -and (Test-Path -LiteralPath $path -PathType Container)){Invoke-Item -LiteralPath $path}
            else{Write-Host 'No local cache folder yet.'}
        }elseif($action -eq '8' -and (Read-Host 'Reset five options, keeping cacheDir and custom keys? [y/N]') -eq 'y'){
            for($i=0;$i -lt 4;$i++){Set-Option (Read-Candidate $item.Path) $names[$i] $defaults[$i]}
            Set-Option (Read-Candidate $item.Path) 'compressionLevel' '1'
        }
    }
}
try{
    $invalid=0
    if($Action -eq 'Import'){if(!$Archive){throw 'ZIP path required'};Install-Afap $Archive;exit 0}
    if($Action -eq 'Download'){Install-Afap '';exit 0}
    if($Action -eq 'Manage'){Manage-Afap;exit 0}
    if($Action -eq 'Resolve' -and $env:MIKO_AFAP -eq '0'){'Off|Disabled';exit 0}
    $items=@(Find-Candidates)
    if($Action -eq 'Resolve'){Resolve-Choice}
    if($Action -eq 'List'){foreach($item in $items){$item.Folder}}
    if($Action -eq 'Validate'){Validate-Agent}
}catch{[Console]::Error.WriteLine($_.Exception.Message);exit 1}
