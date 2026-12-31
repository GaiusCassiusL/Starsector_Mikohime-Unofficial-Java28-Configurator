# The pinned hashes also allow importing these exact stable releases offline.
$script:MikoCatalog=@{
    AFAP=@{Label='AFAP';Repo='cyrrp/AFAP';File='AFAP-{0}-Windows.zip';Limit=32MB
        LegacyFile='AFAP-{0}.zip';SplitVersion='0.5.0'
        Version='0.5.1';Hash='5704EF3D42CF37F20FCE687224C9293BF97BC01322B937EF5022D4BB94910B87'
        AgentHash='C4D9B689F68BB2131472F2657D181C4DF3512E1E54A332119F1B7AA3D0A387BA'
        PreviousHashes=@{'0.4.2'='E75EA5F755DF9BF4688F48D390B4BA78D810E3BCA542B5468B2AC66FB70E19DA'}}
    FastRendering=@{Repo='cyrrp/starsector-render';Label='Fast Rendering';File='FastRendering-v{0}.zip';Folder='FastRendering-v{0}';Limit=16MB
        Version='1.1.1';Hash='156EAA01C8D31077A14C657530DB22A89506F78C9F518BE99032E40908405B26';Keep='fr.vmparams'
        PreviousHashes=@{
            '1.1.0'='2B4CF451453CAB5E31FC29413A5FDBB39498111EA28A7260043108BE99EB213C'
            '1.0.10'='AE26BCB62645686741CD39F1A466409C550A49E3F804C2F55DB302A8E825C55D'
        }}
    Prepatcher=@{Repo='cyrrp/StarsectorPrepatcher';Label='Starsector Prepatcher';File='StarsectorPrepatcher-{0}.zip';Folder='StarsectorPrepatcher';Limit=64MB
        Version='0.24.2';Hash='18EFED0DD1CDE42E4EB4C3781E2E07D38A4602166DECDE0DC35C7CEE6F8A48F8';Id='starsector_prepatcher';Keep='prepatcher.properties'}
    VramOptimizer=@{Repo='DeCEll-1/VramOptimizer';Label='VRAM Optimizer';File='VramOptimizer-win-x64-sc.zip';Folder='VramOptimizer';Limit=160MB
        Version='1.0.51';Hash='332AE52BFBECF041E1FE339BD57BFFCA01894423051F2E0F47A6801990B48029';Id='VramOptimizer';Keep='data/config/settings.json'}
}
function Get-Digest([string]$path){
    $sha=[Security.Cryptography.SHA256]::Create()
    try{
        $s=[IO.File]::OpenRead($path)
        try{[BitConverter]::ToString($sha.ComputeHash($s)).Replace('-','')}finally{$s.Dispose()}
    }finally{$sha.Dispose()}
}
function Confirm-MikoArchive($path,$release){
    if((Get-Item -LiteralPath $path).Length -ne $release.Size -or (Get-Digest $path) -ne $release.Hash){
        throw 'The ZIP does not match the official release. Use the unmodified Windows archive.'
    }
}
function Save-OfficialZip($releaseInfo,$file){
    Receive-MikoArchive -Uri $releaseInfo.Url -MaxBytes $releaseInfo.Size -OutFile $file -TimeoutSec 120
    Confirm-MikoArchive $file $releaseInfo
}

# Validate the official download asset independently of the GUI's cached version label.
function Get-StableRelease($spec,[string]$tagVersion=''){
    Assert-MikoInternet
    if($tagVersion -and $tagVersion -cnotmatch '^[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}\z'){throw 'Invalid release version.'}
    $endpoint=if($tagVersion){"tags/v$tagVersion"}else{'latest'}
    [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
    $repo=$spec.Repo
    $base="https://api.github.com/repos/$repo/releases"
    $headers=@{'User-Agent'='Mikohime-Windows';Accept='application/vnd.github+json'}
    try{
        $r=Invoke-RestMethod -Uri "$base/$endpoint" -Headers $headers -TimeoutSec 25
    }catch{
        # AFAP can request an exact older tag. Only try the bare spelling
        # when GitHub says the prefixed tag does not exist.
        if(!$tagVersion -or $_.Exception.Response.StatusCode -ne 404){throw}
        $r=Invoke-RestMethod -Uri "$base/tags/$tagVersion" -Headers $headers -TimeoutSec 25
    }
    $tag=$r.tag_name
    if($r.draft -or $r.prerelease -or $tag -isnot [string] -or $tag -cnotmatch '^v?[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}\z'){throw 'No supported stable release found.'}
    $version=$tag.TrimStart('v')
    if(!$tagVersion -and $env:GUI_UPDATE_TO -and $version -cne $env:GUI_UPDATE_TO){
        throw 'The latest release changed. Refresh versions and review the new update.'
    }
    if($tagVersion -and $version -cne $tagVersion){throw 'Unexpected release tag.'}
    $name=$spec.File -f $version
    # AFAP publishes separate Windows and Linux archives starting with 0.5.0.
    if($spec.SplitVersion -and [version]$version -lt [version]$spec.SplitVersion){
        $name=$spec.LegacyFile -f $version
    }
    $url="https://github.com/$repo/releases/download/$tag/$name"
    $files=@($r.assets|Where-Object {$_.name -ceq $name})
    if($files.Count -ne 1 -or $files[0].browser_download_url -cne $url){
        throw "Expected one official Windows archive named $name for v$version. Check the release page."
    }
    if([long]$files[0].size -le 0 -or [long]$files[0].size -gt $spec.Limit){throw "Invalid archive size for $name."}
    if($files[0].digest -notmatch '^sha256:[a-f0-9]{64}$'){throw "GitHub did not provide a valid SHA-256 digest for $name."}
    $hash=$files[0].digest.Substring(7)
    # Metadata for a known tag must still match the digest shipped with this build.
    $pinned=if($version -eq $spec.Version){$spec.Hash}elseif($spec.PreviousHashes){$spec.PreviousHashes[$version]}
    if($pinned -and $hash -ne $pinned){throw 'The known release archive changed. Installation stopped.'}
    [pscustomobject]@{Version=$version;Url=$url;Hash=$hash;Size=[long]$files[0].size}
}
