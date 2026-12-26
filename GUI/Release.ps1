# Validate the official download asset independently of the GUI's cached version label.
function Get-StableRelease($spec,[string]$tagVersion=''){
    Assert-MikoInternet
    if($tagVersion -and $tagVersion -cnotmatch '^\d{1,6}\.\d{1,6}\.\d{1,6}$'){throw 'Invalid release version.'}
    $endpoint=if($tagVersion){"tags/v$tagVersion"}else{'latest'}
    [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
    $repo=$spec.Repo
    $r=Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/$endpoint" -Headers @{'User-Agent'='Mikohime-Windows';Accept='application/vnd.github+json'} -TimeoutSec 25
    if($r.draft -or $r.prerelease -or $r.tag_name -cnotmatch '^v\d{1,6}\.\d{1,6}\.\d{1,6}$'){throw 'No supported stable release found.'}
    $version=$r.tag_name.Substring(1)
    if(!$tagVersion -and $env:GUI_UPDATE_TO -and $version -cne $env:GUI_UPDATE_TO){
        throw 'The latest release changed. Refresh versions and review the new update.'
    }
    if($tagVersion -and $version -cne $tagVersion){throw 'Unexpected release tag.'}
    $name=$spec.File -f $version
    $url="https://github.com/$repo/releases/download/v$version/$name"
    $files=@($r.assets|Where-Object {$_.name -ceq $name -and $_.browser_download_url -ceq $url})
    if($files.Count -ne 1 -or $files[0].digest -notmatch '^sha256:[a-f0-9]{64}$' -or [long]$files[0].size -le 0 -or [long]$files[0].size -gt $spec.Limit){
        throw "The official $name asset, file size or SHA-256 digest could not be verified."
    }
    $hash=$files[0].digest.Substring(7)
    if($version -eq $spec.Version -and $hash -ne $spec.Hash){throw 'The known release archive changed. Installation stopped.'}
    [pscustomobject]@{Version=$version;Url=$url;Hash=$hash;Size=[long]$files[0].size}
}
