#Requires -Version 7.2
# Build and validate both Windows packages. No game installation is needed.
[CmdletBinding()]
param(
    [string]$Jdk21=$env:JAVA_HOME,
    [string]$Jdk28=$env:MIKO_JDK28,
    [string]$Java17=$env:MIKO_JAVA17_HOME,
    [switch]$Offline
)
$ErrorActionPreference='Stop'
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use 64-bit PowerShell 7 on Windows.'}
if(!$Jdk21 -or !(Test-Path -LiteralPath "$Jdk21\bin\javac.exe") -or
   !(Select-String -LiteralPath "$Jdk21\release" -Pattern '^JAVA_VERSION="21([.+-]|")' -Quiet)){
    throw 'Supply the build JDK with -Jdk21 or JAVA_HOME.'
}
if(!$Jdk28){throw 'Supply the test JDK with -Jdk28 or MIKO_JDK28.'}
if($Java17){
    $Java17=(Resolve-Path -LiteralPath $Java17).Path
    if(!(Select-String -LiteralPath "$Java17\release" -Pattern '^JAVA_VERSION="17([.+-]|")' -Quiet)){
        throw 'Expected Java 17 for the optional bundled runtime checks.'
    }
}
$Jdk21=(Resolve-Path -LiteralPath $Jdk21).Path
$Jdk28=(Resolve-Path -LiteralPath $Jdk28).Path
$gui=Join-Path $PSScriptRoot 'GUI'
$dist=Join-Path $PSScriptRoot 'src\build\dist\windows'
$build=Join-Path $PSScriptRoot 'build'
# GitHub's checkout includes the repository name twice. Use the shorter runner
# temp path for the deeply nested .NET Framework game fixtures.
$workRoot=if($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_TEMP){
    (Get-Item -LiteralPath $env:RUNNER_TEMP).FullName
}else{$build}
$work=Join-Path $workRoot ('windows-'+[guid]::NewGuid().ToString('N'))
$reports=Join-Path $build 'reports'
$oldJava,$oldPath,$old28=$env:JAVA_HOME,$env:Path,$env:MIKO_JDK28
Push-Location -LiteralPath $PSScriptRoot
try{
    $env:JAVA_HOME=$Jdk21
    $env:Path="$Jdk21\bin;$oldPath"
    $env:MIKO_JDK28=$Jdk28
    $null=& "$gui\Test-Jdk.ps1"
    $null=New-Item -ItemType Directory -Path $work,$reports -Force
    Push-Location src
    try{
        $options=@('clean','verify','packageWindowsDistribution','--no-daemon','--console=plain')
        if($Offline){$options+='--offline'}
        & .\gradlew.bat @options
        if($LASTEXITCODE){throw 'Runtime build or verification failed.'}
    }finally{Pop-Location}

    # Isolate the inherited configurator tests from the release environment.
    & "$PSHOME\pwsh.exe" -NoProfile -NonInteractive -File .\src\tooling\verification\windows-configurator-tests.ps1
    if($LASTEXITCODE){throw 'Windows configurator checks failed.'}
    & "$Jdk28\bin\java.exe" src/tooling/verification/CheckPackage.java
    if($LASTEXITCODE){throw 'Java 28 package checks failed.'}
    & "$gui\Build.ps1" -Distribution $dist
    Set-Location -LiteralPath $PSScriptRoot
    & "$gui\Test-Package.ps1"
    # Run the harness in its own copy. Compiling it beside the release EXE would replace
    # the intermediate JAR and ZIP that the package verifier compares with the EXE.
    & "$gui\Test-Release.ps1" -Work $work -Reports $reports -Java17 $Java17
    & "$gui\Publish-Package.ps1" -Work $work -Distribution $dist -Destination "$build\release"
}finally{
    Pop-Location
    $env:JAVA_HOME=$oldJava
    $env:Path=$oldPath
    $env:MIKO_JDK28=$old28
    # Only discard our unique fixture tree, never a user-supplied JDK or game.
    if(Test-Path -LiteralPath $work){
        $item=Get-Item -LiteralPath $work -Force
        if($item.FullName -ne $work -or $item.Parent.FullName -ne $workRoot -or
           $item.Name -notmatch '^windows-[a-f0-9]{32}$' -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){
            throw 'Unexpected release working directory.'
        }
        try{Remove-Item -LiteralPath $item.FullName -Recurse -Force}
        catch{Write-Warning "Could not clean up the temporary test directory $work. $_"}
    }
}
