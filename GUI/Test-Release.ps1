# The WPF harness creates fixtures relative to its binary. Give every run a
# fresh directory so an old log or installed mod cannot satisfy a later test.
param(
    [Parameter(Mandatory)][string]$Work,
    [Parameter(Mandatory)][string]$Reports,
    [string]$Java17
)
$ErrorActionPreference='Stop'
$suite=(New-Item -ItemType Directory -Path "$Work\GUI").FullName
Get-ChildItem -LiteralPath $PSScriptRoot -File | Copy-Item -Destination $suite
Copy-Item -LiteralPath "$PSScriptRoot\mikohime" -Destination $suite -Recurse
$dist=(Resolve-Path -LiteralPath "$PSScriptRoot\..\src\build\dist\windows").Path
function Invoke-GuiCheck([string]$Name,[scriptblock]$Run){
    $log="$suite\obj\test.log"
    # The harness writes DONE only after every assertion has completed.
    [IO.File]::WriteAllText($log,'')
    try{
        & $Run | Out-Null
        if($LASTEXITCODE -ne 0 -or (Get-Content -LiteralPath $log -Tail 1) -ne 'DONE'){
            throw "GUI suite failed ($Name)."
        }
        $count=(Select-String -LiteralPath $log -Pattern '^PASS').Count
        if(!$count){throw "No checks ran for $Name."}
        Write-Host "PASS $Name ($count checks)"
    }catch{
        Get-Content -LiteralPath $log -Tail 32 | Write-Host
        throw
    }finally{
        Copy-Item -LiteralPath $log -Destination "$Reports\$Name.log" -Force
    }
}
Push-Location $suite
try{
    & .\Build.ps1 -TestBuild -Distribution $dist
    & .\Test-ReleaseAssets.ps1 | Tee-Object -FilePath "$Reports\release-assets.log"
    & .\Test-Transactions.ps1 | Tee-Object -FilePath "$Reports\transactions.log"
    # Keep these checks sequential. Legacy lock recovery inspects running shells, so a
    # simultaneous launcher test can legitimately block a stale-lock recovery.
    # A native GUI executable must be piped directly so pwsh waits for it to exit.
    foreach($test in 'native','backups','theme','launch-menu','consent','updates','cache','dds','views','versions','all','prepatcher'){
        Invoke-GuiCheck $test { & .\bin\GuiTests.exe "--$test" | Out-Null }
    }
    Invoke-GuiCheck 'app-update' { & .\Test-AppUpdate.ps1 }
    Invoke-GuiCheck 'launch' { & .\Test-Launch.ps1 -UseBuiltTests }
    Invoke-GuiCheck 'perf' { & .\Test-Perf.ps1 -UseBuiltTests -Jre17 $Java17 }
    Invoke-GuiCheck 'java21' { & .\bin\GuiTests.exe --custom-java "$env:JAVA_HOME\bin\java.exe" 21 | Out-Null }
    if($Java17){
        Invoke-GuiCheck 'java-batch' { & .\Test-JavaBatch.ps1 -UseBuiltTests -Jre17 $Java17 }
    }else{Write-Host 'Optional Java 17 checks skipped. Supply -Java17 to enable them.'}
    if($env:MIKO_TEST_RELEASES){
        & .\Test-ModInstaller.ps1 -Archives $env:MIKO_TEST_RELEASES | Out-File "$Reports\mod-installer.log"
    }
    Invoke-GuiCheck 'settings' { & .\Test.ps1 -UseBuiltTests }
}finally{Pop-Location}
