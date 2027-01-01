# Only the release coordinator and isolated package tests supply a staged distribution.
param(
    [switch]$TestBuild,
    [string]$Javac,
    [string]$Distribution,
    [switch]$Offline,
    [ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+-test\.[1-9][0-9]*\z')]
    [string]$PreviewVersion
)
$ErrorActionPreference='Stop'
if(!$Distribution){
    Push-Location -LiteralPath "$PSScriptRoot\..\src"
    try{
        $options=@('assembleWindowsDistribution','--no-daemon','--console=plain')
        if($Offline){$options+='--offline'}
        & .\gradlew.bat @options
        if($LASTEXITCODE){throw 'Windows distribution build failed.'}
        $Distribution=Join-Path $PWD 'build\dist\windows'
    }finally{Pop-Location}
}
$root=(Resolve-Path -LiteralPath $Distribution).Path
if(!(Test-Path -LiteralPath "$root\Configure_Me.cmd" -PathType Leaf)){throw "Missing Windows distribution under $root"}
Set-Location $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression.FileSystem
$obj=Join-Path $PSScriptRoot 'obj'
$out=Join-Path $PSScriptRoot 'bin'
# Publish-Package compares embedded resources with files in obj. A preview
# must leave both sets intact. The test harness runs in a separate fixture.
if($PreviewVersion -and !$TestBuild){
    $out=Join-Path $out $PreviewVersion
    $obj=Join-Path $obj $PreviewVersion
}
$stage=Join-Path $obj ('payload-'+[Guid]::NewGuid().ToString('N'))
$dir=Join-Path $stage 'payload'
$windows="$dir\mikohime\configurator\windows"
$null=New-Item -ItemType Directory -Path $out,$obj -Force
if(!$Javac -and $env:JAVA_HOME){$Javac=Join-Path $env:JAVA_HOME 'bin\javac.exe'}
if(!$Javac){$Javac=(Get-Command javac.exe -ErrorAction Stop).Source}
$null=New-Item -ItemType Directory -Path $dir,"$stage\probes"
try {
    # Compile the readers here so players can use a runtime without a Java compiler.
    & $Javac --release 17 -encoding UTF-8 -proc:none -d "$stage\probes" MikoPerf.java MikoRecording.java LoadProfile.java "$root\mikohime\configurator\shared\java28\Report.java"
    if($LASTEXITCODE){throw 'Performance and recording tools failed to compile.'}
    $jar=Join-Path $obj 'MikoProbes.jar'
    if(Test-Path -LiteralPath $jar){[IO.File]::Delete($jar)}
    [IO.Compression.ZipFile]::CreateFromDirectory("$stage\probes",$jar)
    Copy-Item "$root\mikohime" $dir -Recurse -Force
    Get-ChildItem -LiteralPath "$PSScriptRoot\mikohime\bg" -File -Filter '*.jpg' |
        Copy-Item -Destination "$dir\mikohime\bg"
    foreach($f in 'LICENSE','THIRD_PARTY_NOTICES.md','CHANGELOG.md','README.md'){
        Copy-Item "$root\$f" "$dir\mikohime\$f" -Force
    }
    # Normalize on read for template processing. CMD needs CRLF and no UTF-8 byte order mark.
    function Read-Source($file){[IO.File]::ReadAllText($file).Replace("`r`n","`n")}
    function Save-Source($file,$data){[IO.File]::WriteAllText($file,($data -replace "\r?\n","`r`n"),[Text.UTF8Encoding]::new($false))}
    . "$PSScriptRoot\WindowsBlocks.ps1"
    . "$PSScriptRoot\Compose-Windows.ps1"

    # Generate the same numeric bounds used by the GUI editor in the packaged verifier.
    $schema=Import-Csv -Delimiter '|' -LiteralPath "$PSScriptRoot\JvmFlags.psv"
    $names=@{}
    $rules=foreach($flag in $schema){
        $key=$flag.Name
        if($key -cnotmatch '^[A-Za-z][A-Za-z0-9]+$' -or $names.ContainsKey($key) -or !$flag.Help){throw "Invalid flag catalog entry $key"}
        $names[$key]=$true
        if($flag.Example -in '+','-'){"$key=@()"}
        else{
            $min=[int]$flag.Min
            $max=[int]$flag.Max
            if($min -lt 0 -or [int]$flag.Example -lt $min -or [int]$flag.Example -gt $max){throw "Invalid flag range for $key"}
            "$key=@($min,$max)"
        }
    }
    $renderer=Read-Source "$PSScriptRoot\Compatibility.ps1"
    if([regex]::Matches($renderer, '(?m)^ +# GENERATED_JVM_RULES$').Count -ne 1){
        throw 'Expected one JVM rules insertion point.'
    }
    $renderer=$renderer.Replace('# GENERATED_JVM_RULES', ($rules -join [Environment]::NewLine))
    Copy-Item -LiteralPath "$root\Configure_Me.cmd" -Destination $dir
    Write-GuiScripts $dir $windows $renderer

    # Use only the existing Starsector system properties and module access rules.
    # Leave JVM tuning and bytecode verification at the selected JDK's defaults.
    $profiles="$windows\..\shared\jvm"
    $portable=Get-Content -LiteralPath "$profiles\java-17.args" | Where-Object {$_ -match '^(-D|--add-opens=|--enable-native-access=)'}
    if($portable.Count -lt 10){throw 'Missing portable Java arguments.'}
    Save-Source "$profiles\java-compat.args" ($portable -join [Environment]::NewLine)
    # Silent uses the standalone DefaultPath unchanged. Only Rouge needs the
    # direct-launch switches and the optional Mikohime.exe preference lookup.
    Save-Source "$dir\mikohime\RougePath" @'
@ECHO OFF
setlocal DisableDelayedExpansion
TITLE Mikohime - Starsector
CD /D "%~dp0starsector-core" || exit /b 1
set "MIKO_START="
if /i "%~1"=="--launcher" goto MikoStart
set "MIKO_VIDEO=-DstartRes=1280x720 -DstartFS=false -DstartSound=true"
if exist "..\Mikohime.exe" for /f "delims=" %%V in ('..\Mikohime.exe --launch-options') do set "MIKO_VIDEO=%%V"
set "MIKO_START=-DlaunchDirect=true %MIKO_VIDEO%"
:MikoStart

'@
    Copy-Item -LiteralPath Proof.ps1,CustomFlags.ps1,Transfer.ps1,ModInstaller.ps1,Release.ps1,ComponentPresence.ps1,InternetChoice.ps1,BackupPath.ps1 -Destination $windows -Force
    $zip=Join-Path $obj 'payload.zip'
    if(Test-Path $zip){[IO.File]::Delete($zip)}
    [IO.Compression.ZipFile]::CreateFromDirectory($dir,$zip)
}finally{
    $resolved=(Resolve-Path -LiteralPath $stage).Path
    if($resolved -cne $stage -or [IO.Path]::GetDirectoryName($resolved) -cne $obj -or
       (Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected staging directory.'}
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('PresentationCore','PresentationFramework','WindowsBase')|ForEach-Object {"/r:$fx\WPF\$_.dll"}
# Keep the release inputs explicit. Test suites are compiled only into GuiTests.exe.
$files=@(
    'App.cs','Backend.cs','Theme.cs','Scan.cs','NativeScan.cs','Hardware.cs','Recovery.cs'
    'Versions.cs','AppUpdate.cs','UpdateControls.cs','Launch.cs','SavedConfig.cs','FrameSettings.cs','FrResourceCache.cs','InstallAll.cs','ComponentActions.cs','ComponentPlan.cs'
    'DownloadConfirmation.cs','ResultsDialog.cs','Backups.cs','JvmOptions.cs','JvmFlags.cs'
    'PerfTest.cs','Profiles.cs','ProfileHistory.cs','AgentSettings.cs','PrepatcherConfig.cs'
    'HomePage.cs','JavaPage.cs','PerformancePage.cs','ModsPage.cs','AfapPage.cs','PrepatcherPage.cs'
    'LoggingPage.cs','BackgroundPage.cs','DownloadsPage.cs','DiagnosticsPage.cs','AboutPage.cs','ReviewPage.cs'
    '/r:System.Net.Http.dll','/r:System.Runtime.Serialization.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll'
    '/resource:JvmFlags.psv,JvmFlags',"/resource:$jar,MikoProbes",'/resource:PrepatcherHelp.txt,PrepatcherHelp'
)
if($PreviewVersion){
    $number=$PreviewVersion.Split('-')[0]
    @(
        'using System.Reflection;'
        "[assembly: AssemblyVersion(""$number.0"")]"
        "[assembly: AssemblyInformationalVersion(""$PreviewVersion"")]"
    ) | Set-Content -LiteralPath "$obj\PreviewVersion.cs" -Encoding ascii
    $files+="$obj\PreviewVersion.cs"
}else{
    $files+='Version.cs'
}
$name='Mikohime'
if($TestBuild){
    $files+=@('Tests.cs','/resource:HeapCases.tsv,HeapCases')
    $files+=@(Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'Tests.*.cs' -File -Name | Sort-Object)
    $name='GuiTests'
}
. "$PSScriptRoot\ThemeBanners.ps1"
$bannerDir=Join-Path $obj 'banners'
Write-ThemeBanners $bannerDir
foreach($ship in $shipThemes){
    $files+="/resource:$ship.xaml,$ship"
}
foreach($banner in $themeBanners.GetEnumerator()){
    $files+="/resource:$bannerDir\$($banner.Value),$($banner.Key)"
}
$icon=Join-Path $obj 'Mikohime.ico'
& "$PSScriptRoot\Icon.ps1" -Destination $icon
$compilerOptions=@(
    '/nologo','/target:winexe','/platform:x64','/optimize+','/utf8output','/codepage:65001'
    "/win32icon:$icon","/out:$out\$name.exe","/main:$name"
    '/r:System.Xaml.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll'
    '/resource:Shell.xaml,Shell','/resource:Classic.xaml,Classic','/resource:Orbital.xaml,Orbital'
    '/resource:Femboysector.xaml,Femboysector'
    '/resource:Toadsector.xaml,Toadsector'
    '/resource:Latinasector.xaml,Latinasector'
    '/resource:LatinasectorMiami.xaml,LatinasectorMiami'
    '/resource:Italiasector.xaml,Italiasector'
    '/resource:Egfsector.xaml,e-girlfeetsector'
    '/resource:Orbit.png,Orbit','/resource:Fox.png,Fox',"/resource:$zip,Payload"
)
& "$fx\csc.exe" @compilerOptions @refs @files
if($LASTEXITCODE){throw 'Compilation failed'}
Get-Item "$out\$name.exe" | Select-Object FullName,Length
