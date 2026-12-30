# Run with Windows PowerShell 5.1 in a fresh process for each image.
param([Parameter(Mandatory)][string]$Image,[Parameter(Mandatory)][string]$Jdk,
    [Parameter(Mandatory)][string]$Fixture,[switch]$Initialize,[int]$Count=3)
$ErrorActionPreference='Stop'
$area=[IO.Path]::GetFullPath("$PSScriptRoot\..\build\")
$game=[IO.Path]::GetFullPath($Fixture)
if(!$game.StartsWith($area,[StringComparison]::OrdinalIgnoreCase)){throw 'Use a private build fixture.'}
if($Initialize){
    if(Test-Path -LiteralPath $game){throw 'Choose an empty test location.'}
    $null=New-Item -ItemType Directory -Path "$game\starsector-core","$game\mods"
    $null=New-Item -ItemType File -Path "$game\starsector.exe"
}
if((Get-Item -LiteralPath "$game\starsector.exe").Length -ne 0){throw 'Expected an empty test marker.'}
$app=[Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $Image).Path)
$package=$app.GetType('Package')
$changes=$package.GetMethod('Changes')
$run=$app.GetType('Engine').GetMethod('Run')
$read=$app.GetType('SavedConfig').GetMethod('Read')
# Provision the fixture outside the timed process. Otherwise a first scan also measures installation.
if($Initialize){
    $list=$changes.Invoke($null,@($game))
    $null=$package.GetMethod('Install').Invoke($null,@($game,$list))
    return
}
for($i=1;$i -le $Count;$i++){
    $t=[Diagnostics.Stopwatch]::StartNew()
    $list=$changes.Invoke($null,@($game))
    if($list.Count){throw "Unexpected differences in $game"}
    $verify=$t.ElapsedMilliseconds
    $saved=$read.Invoke($null,@($game))
    $f=[Activator]::CreateInstance($app.GetType('Fields'))
    $f.Add('GUI_EXTRA',$Jdk)
    $f.Add('GUI_SELECTED',$Jdk)
    $before=$t.ElapsedMilliseconds
    $result=$run.Invoke($null,@($game,'scan',$f,$null,$false)).GetAwaiter().GetResult()
    $total=$t.ElapsedMilliseconds
    if(!$result.Contains('@DATA|JavaVersion|28')){throw 'No Java 28 detected.'}
    $proc=[Diagnostics.Process]::GetCurrentProcess()
    $ws=[Math]::Round($proc.WorkingSet64/1MB,2)
    $private=[Math]::Round($proc.PrivateMemorySize64/1MB,2)
    $proc.Dispose()
    '{0},{1},{2},{3},{4},{5},{6}' -f $app.GetName().Version,$i,$verify,($total-$before),$total,$ws,$private
    if($i -eq 1){[IO.File]::WriteAllText("$game\scan-output.txt",$result)}
}
