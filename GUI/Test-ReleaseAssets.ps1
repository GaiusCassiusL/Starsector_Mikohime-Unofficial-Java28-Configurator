# Exercise the installer against synthetic GitHub responses, without network access.
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Transfer.ps1"
. "$PSScriptRoot\Release.ps1"
function Invoke-RestMethod($Uri,$Headers,$TimeoutSec){
    $script:lastUri=$Uri
    if($script:tagError -and $Uri.Contains('/tags/v')){
        $failure=[Exception]::new('Tag request failed')
        $failure | Add-Member -NotePropertyName Response -NotePropertyValue @{StatusCode=$script:tagError}
        throw $failure
    }
    $script:response
}
function Asset([string]$name){
    @{name=$name;size=1053373;digest='sha256:'+$script:MikoCatalog.AFAP.Hash.ToLowerInvariant()
      browser_download_url="https://github.com/cyrrp/AFAP/releases/download/$($script:response.tag_name)/$name"}
}
function Check-Result($ok,[string]$message){
    if(!$ok){throw "FAIL $message"}
    "PASS $message"
}
function Check-Rejected([string]$reason,$component=$script:MikoCatalog.AFAP){
    try{$null=Get-StableRelease $component}
    catch{
        if($_.Exception.Message -notlike "*$reason*"){throw}
        "PASS rejected $reason"
        return
    }
    throw "Unexpected acceptance for $reason"
}
$priorConsent=$env:GUI_NETWORK_CONSENT
$priorTarget=$env:GUI_UPDATE_TO
try{
    $env:GUI_NETWORK_CONSENT='Yes'
    $env:GUI_UPDATE_TO='0.5.1'
    $spec=$script:MikoCatalog.AFAP
    $script:response=@{tag_name='v0.5.1';draft=$false;prerelease=$false}
    $windows=Asset 'AFAP-0.5.1-Windows.zip'
    $linux=Asset 'AFAP-0.5.1-Linux.zip'
    # Put Linux first to catch code that picks the first ZIP instead of matching the Windows asset.
    $script:response.assets=@($linux,$windows)
    $release=Get-StableRelease $spec
    Check-Result ($release.Url -ceq $windows.browser_download_url -and $release.Size -eq 1053373 -and
        $release.Hash -eq $spec.Hash -and $script:lastUri -ceq 'https://api.github.com/repos/cyrrp/AFAP/releases/latest') 'Windows selected with Linux listed first'
    $script:response.assets=@($linux,(Asset 'AFAP-0.5.1.zip'))
    Check-Rejected 'one official Windows archive'
    $script:response.assets=@($windows,$windows)
    Check-Rejected 'one official Windows archive'
    $script:response.assets=@($windows)
    $windows.browser_download_url=$linux.browser_download_url
    Check-Rejected 'one official Windows archive'
    $windows=Asset 'AFAP-0.5.1-Windows.zip'
    $script:response.assets=@($windows)
    $windows.size=33MB
    Check-Rejected 'Invalid archive size'
    $windows.size=1053373
    $windows.digest=$null
    Check-Rejected 'valid SHA-256 digest'
    $windows.digest='sha256:'+('0'*64)
    Check-Rejected 'known release archive changed'
    $env:GUI_UPDATE_TO=$null
    foreach($number in '0.4.2','0.4.4','0.5.0','0.6.0'){
        $script:response.tag_name="v$number"
        $name=if($number.StartsWith('0.4.')){"AFAP-$number.zip"}else{"AFAP-$number-Windows.zip"}
        $item=Asset $name
        if($number -eq '0.4.2'){$item.digest='sha256:'+$spec.PreviousHashes[$number]}
        $script:response.assets=@($item)
        $release=Get-StableRelease $spec $number
        Check-Result ($release.Url -ceq $item.browser_download_url -and $script:lastUri.EndsWith("/tags/v$number")) "tagged release $name"
    }
    $script:response.tag_name='0.5.1'
    $bare=Asset 'AFAP-0.5.1-Windows.zip'
    $script:response.assets=@($bare)
    $env:GUI_UPDATE_TO='0.5.1'
    $release=Get-StableRelease $spec
    Check-Result ($release.Url -ceq $bare.browser_download_url -and $release.Version -ceq '0.5.1') 'latest bare tag keeps its download path'
    $script:tagError=404
    $release=Get-StableRelease $spec '0.5.1'
    Check-Result ($script:lastUri.EndsWith('/tags/0.5.1') -and $release.Url -ceq $bare.browser_download_url) 'exact lookup retries a missing prefixed tag'
    $script:tagError=403
    try{$null=Get-StableRelease $spec '0.5.1';throw 'Unexpected retry'}catch{if($_.Exception.Message -ne 'Tag request failed'){throw}}
    Check-Result ($script:lastUri.EndsWith('/tags/v0.5.1')) 'permission failures never retry the bare tag'
    $script:tagError=$null
    $env:GUI_UPDATE_TO=$null
    $script:response.tag_name='v0.5.1'
    Check-Rejected 'one official Windows archive'
    $script:response.tag_name='0.5.1-rc1'
    Check-Rejected 'supported stable release'
    $renderer=$script:MikoCatalog.FastRendering
    $url='https://github.com/cyrrp/starsector-render/releases/download/v1.1.1/FastRendering-v1.1.1.zip'
    $asset=@{name='FastRendering-v1.1.1.zip';browser_download_url=$url;size=1616439;digest='sha256:'+$renderer.Hash}
    $script:response=@{tag_name='v1.1.1';draft=$false;prerelease=$false;assets=@($asset)}
    $release=Get-StableRelease $renderer
    Check-Result ($release.Url -ceq $url -and $release.Version -eq '1.1.1' -and
        $script:lastUri -ceq 'https://api.github.com/repos/cyrrp/starsector-render/releases/latest') 'Fast Rendering shared release archive'
    $asset.browser_download_url=$url.Replace('/cyrrp/','/another-owner/')
    Check-Rejected 'one official Windows archive' $renderer
    $asset.browser_download_url=$url
    $asset.digest='sha256:'+('0'*64)
    Check-Rejected 'known release archive changed' $renderer
    $env:GUI_NETWORK_CONSENT='No'
    $script:lastUri=$null
    Check-Rejected 'Internet access is off'
    Check-Rejected 'Internet access is off' $renderer
    Check-Result ($null -eq $script:lastUri) 'offline mode skips release requests'

    # Run the real installer offline. A version conflict must stop before
    # the internet gate. Matching versions should reach that gate.
    $fixture=Join-Path $PSScriptRoot "obj\vram-check-$([guid]::NewGuid().ToString('N'))"
    $mod=Join-Path $fixture 'mods\VramOptimizer'
    $null=New-Item -ItemType Directory -Path $mod,"$fixture\starsector-core"
    [IO.File]::WriteAllText("$fixture\starsector.exe",'')
    [IO.File]::WriteAllText("$mod\mod_info.json",'{"id":"VramOptimizer","version":{"major":1,"minor":0,"patch":51}}')
    $shell=Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $priorFrom=$env:GUI_UPDATE_FROM
    $priorMissing=$env:GUI_MISSING_ONLY
    Push-Location -LiteralPath $fixture
    try{
        $env:GUI_MISSING_ONLY=$null
        $env:GUI_UPDATE_FROM='1.0.51'
        foreach($number in '1.0.50','1.0.52','1.0.51'){
            [IO.File]::WriteAllText("$mod\VOpt.version",'{"modVersion":"v'+$number+'"}')
            $output=& $shell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$PSScriptRoot\ModInstaller.ps1" -Component VramOptimizer -Mode Download 2>&1
            $expected=if($number -eq '1.0.51'){'Internet access is off'}else{'VRAM Optimizer versions disagree'}
            Check-Result ($LASTEXITCODE -eq 1 -and "$output".Contains($expected)) "VRAM check for $number stopped at the expected guard ($expected)"
        }
    }finally{
        Pop-Location
        $env:GUI_UPDATE_FROM=$priorFrom
        $env:GUI_MISSING_ONLY=$priorMissing
    }
}finally{
    $env:GUI_NETWORK_CONSENT=$priorConsent
    $env:GUI_UPDATE_TO=$priorTarget
}
