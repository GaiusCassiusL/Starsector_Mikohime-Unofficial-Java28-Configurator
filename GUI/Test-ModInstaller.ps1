param([string]$Archives="$PSScriptRoot\obj\ReleaseChecks")
$ErrorActionPreference='Stop'
$installer=Join-Path $PSScriptRoot 'ModInstaller.ps1'
$Archives=(Resolve-Path -LiteralPath $Archives).Path
$fixture=Join-Path $PSScriptRoot ('obj\component-check-'+[guid]::NewGuid().ToString('N').Substring(0,8))
$null=New-Item -ItemType Directory -Path "$fixture\starsector-core"
$null=New-Item -ItemType File -Path "$fixture\starsector.exe"
function Assert-Result($ok,$message){
    if(!$ok){throw "FAIL $message"}
    "PASS $message"
}
function Import-Component($key,$filter,[switch]$ShouldFail){
    $env:GUI_ARCHIVE=(Get-ChildItem -LiteralPath $Archives -Filter $filter | Select-Object -First 1).FullName
    if(!$env:GUI_ARCHIVE){throw "Missing release $filter"}
    $output=& powershell.exe -NonInteractive -NoProfile -ExecutionPolicy Bypass -File $installer -Component $key -Mode Import 2>&1
    if(($LASTEXITCODE -ne 0) -ne [bool]$ShouldFail){throw "Unexpected result $key -- $output"}
    $output|ForEach-Object {"  $_"}
}
Push-Location $fixture
try{
    $renderer='fast_rendering_v*.zip'
    $current=Get-ChildItem -LiteralPath $Archives -Filter 'FastRendering-v*.zip' -File |
        Sort-Object {[version]$_.BaseName.Substring('FastRendering-v'.Length)} -Descending | Select-Object -First 1
    $legacy=Test-Path -LiteralPath "$Archives\fast_rendering_v1.0.10.zip"
    if($current){
        if($legacy){
            Import-Component FastRendering 'fast_rendering_v1.0.10.zip'
            Set-Content -LiteralPath 'starsector-core\fr.vmparams' -NoNewline -Value 'custom args'
        }
        $renderer=$current.Name
    }
    Import-Component FastRendering $renderer
    if($current){
        Assert-Result ((Get-Content 'starsector-core\fr.version.txt' -Raw).Trim() -ceq $current.BaseName.Substring('FastRendering-'.Length)) 'renderer upgraded to selected version'
        $expected='fr.bat','fr.exe','fr.jar','fr.readme.txt','fr.version.txt','fr.vmparams'
        Assert-Result (!(Compare-Object $expected (Get-ChildItem 'starsector-core' -Name))) 'only Windows renderer files installed'
        if($legacy){
            Assert-Result ((Get-Content 'starsector-core\fr.vmparams' -Raw) -eq 'custom args') 'renderer upgrade preserves custom VM arguments'
        }
    }
    Import-Component Prepatcher 'StarsectorPrepatcher-*.zip'
    Import-Component VramOptimizer 'VramOptimizer-win-x64-sc.zip'
    $preferences='starsector-core\fr.vmparams','mods\StarsectorPrepatcher\prepatcher.properties','mods\VramOptimizer\data\config\settings.json'
    foreach($file in $preferences){Set-Content -LiteralPath $file -NoNewline -Value 'keep these settings'}
    Set-Content -LiteralPath 'starsector-core\fr.bat' -NoNewline -Value 'previous launcher'
    Set-Content -LiteralPath 'starsector-core\fr.version.txt' -NoNewline -Value 'v1.0.0'
    # Lock a file late in the installation plan to force rollback of files replaced earlier.
    $lock=[IO.File]::Open("$fixture\starsector-core\fr.version.txt",'Open','Read','Read')
    try{Import-Component FastRendering $renderer -ShouldFail}finally{$lock.Dispose()}
    Assert-Result ((Get-Content 'starsector-core\fr.bat' -Raw) -eq 'previous launcher') 'earlier replacement rolled back on late write failure'
    Import-Component FastRendering $renderer
    Assert-Result (@(Get-ChildItem -LiteralPath 'mikohime\backups\Components' -Filter fr.bat -Recurse|Where-Object {(Get-Content -LiteralPath $_.FullName -Raw) -eq 'previous launcher'}).Count -eq 1) 'backup retained on successful update'
    Rename-Item -LiteralPath 'mods\StarsectorPrepatcher' -NewName 'StarsectorPrepatcher-0.24.1'
    $patch='mods\StarsectorPrepatcher-0.24.1'
    $preferences[1]="$patch\prepatcher.properties"
    Set-Content -LiteralPath "$patch\README.md" -Value 'outdated'
    $old=(Get-Content -LiteralPath "$patch\mod_info.json" -Raw).Replace('0.24.2','0.24.1')
    Set-Content -LiteralPath "$patch\mod_info.json" -Value $old
    $null=New-Item -ItemType Directory -Path 'mods\Dependent','mods\Unrelated'
    $dep='{"dependencies":[{"id":"starsector_prepatcher"},{"id":"VramOptimizer"}],"id":"different_mod"}'
    Set-Content -LiteralPath 'mods\Dependent\mod_info.json' -Value $dep -NoNewline
    Set-Content -LiteralPath 'mods\Unrelated\mod_info.json' -Value '{# "id":"starsector_prepatcher" }'
    Set-Content -LiteralPath 'mods\VramOptimizer\README.md' -Value 'outdated'
    Import-Component Prepatcher 'StarsectorPrepatcher-*.zip'
    Import-Component VramOptimizer 'VramOptimizer-win-x64-sc.zip'
    Assert-Result (!(Test-Path 'mods\StarsectorPrepatcher')) 'versioned mod updated in place'
    Assert-Result (((Get-Content "$patch\mod_info.json" -Raw|ConvertFrom-Json).version -eq '0.24.2') -and
        (Get-Content 'mods\Dependent\mod_info.json' -Raw) -ceq $dep -and !(Test-Path 'mods\Dependent\agent')) 'update ignores Prepatcher and VRAM dependency IDs'
    $null=New-Item -ItemType Directory -Path 'mods\StarsectorPrepatcher-copy'
    Copy-Item -LiteralPath "$patch\mod_info.json" -Destination 'mods\StarsectorPrepatcher-copy'
    $reason=Import-Component Prepatcher 'StarsectorPrepatcher-*.zip' -ShouldFail
    Assert-Result ("$reason" -match 'StarsectorPrepatcher-0\.24\.1' -and "$reason" -match 'StarsectorPrepatcher-copy') 'genuine Prepatcher duplicates are blocked and named'
    foreach($file in $preferences){Assert-Result ((Get-Content -LiteralPath $file -Raw) -eq 'keep these settings') "preserved $file"}
    $null=New-Item -ItemType Directory -Path 'mods\Other'
    Copy-Item 'mods\VramOptimizer\mod_info.json' 'mods\Other'
    Import-Component VramOptimizer 'VramOptimizer-win-x64-sc.zip' -ShouldFail
    Assert-Result (!(Test-Path 'mods\Other\bin')) 'duplicate installation rejected'
    Set-Content 'starsector-core\fr.version.txt' -Value 'v99.0.0'
    Import-Component FastRendering $renderer -ShouldFail
    Assert-Result ((Get-Content 'starsector-core\fr.version.txt') -eq 'v99.0.0') 'downgrade blocked'
    Set-Content 'starsector-core\fr.version.txt' -Value 'v99.0.0-cyrrp-rc1'
    Import-Component FastRendering $renderer -ShouldFail
    Assert-Result ((Get-Content 'starsector-core\fr.version.txt') -eq 'v99.0.0-cyrrp-rc1') 'downgrade from newer prerelease blocked'
    Assert-Result (@(Get-ChildItem -Force -Filter '.miko-component-*').Count -eq 0) 'temporary downloads removed'
}finally{
    Pop-Location
    Remove-Item Env:GUI_ARCHIVE -ErrorAction SilentlyContinue
}
