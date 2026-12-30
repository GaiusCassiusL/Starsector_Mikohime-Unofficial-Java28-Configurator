param([Parameter(Mandatory)][string]$Before,[Parameter(Mandatory)][string]$After,
      [Parameter(Mandatory)][string]$Game,[Parameter(Mandatory)][string]$Jdk)
$ErrorActionPreference='Stop'
$lab=(Resolve-Path "$PSScriptRoot\..").Path
Set-Location -LiteralPath $lab
if((Get-Item -LiteralPath "$Game\starsector.exe").Length -ne 0 -or !(Test-Path "$Game\mods\AFAP\agent\AFAPAgent.jar")){
    throw 'Use a completed offline GUI integration test with four imported components.'
}
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /platform:x64 /optimize+ "/r:$fx\WPF\PresentationFramework.dll" "/r:$fx\WPF\PresentationCore.dll" "/r:$fx\WPF\WindowsBase.dll" /r:System.Xaml.dll /out:build\Startup.exe benchmarks\Startup.cs
if($LASTEXITCODE){throw 'Build failed'}
$area=(New-Item -ItemType Directory -Path "$lab\build\startup-$(Get-Date -Format HHmmss)").FullName
$log="$area\results.csv"
'set,version,pass,shell,verify,readAndScan,load,total,workingMiB,privateMiB,heapMiB' | Set-Content $log
foreach($image in $Before,$After){
    $v=(Get-Item -LiteralPath $image).VersionInfo.FileVersion
    $gameCopy="$area\$v"
    & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$PSScriptRoot\Scan.ps1" -Image $image -Fixture $gameCopy -Jdk $Jdk -Initialize
    if($LASTEXITCODE){throw 'Package installation failed'}
    Copy-Item -LiteralPath $Jdk -Destination "$gameCopy\jdk-28+29" -Recurse
    foreach($file in 'Miko_Simple.txt','Miko_Info.txt','Miko_Silent.bat','Miko_Rouge.bat'){
        Copy-Item -LiteralPath "$Game\$file" -Destination $gameCopy
    }
}
foreach($case in 'empty','populated'){
    foreach($image in $Before,$After){
        $v=(Get-Item -LiteralPath $image).VersionInfo.FileVersion
        $gameCopy="$area\$v"
        if($case -eq 'populated'){
            foreach($mod in 'AFAP','StarsectorPrepatcher','VramOptimizer'){
                Copy-Item -LiteralPath "$Game\mods\$mod" -Destination "$gameCopy\mods" -Recurse
            }
            Copy-Item -LiteralPath "$Game\starsector-core\fr.jar" -Destination "$gameCopy\starsector-core"
            # Use the same synthetic inventory for each image so file count and mod sizes stay comparable.
            $ids=foreach($i in 1..150){
                $id="fixture_$i"
                $dir=[IO.Directory]::CreateDirectory("$gameCopy\mods\$id").FullName
                [IO.File]::WriteAllText("$dir\mod_info.json",('{"id":"'+$id+'","dependencies":[{"id":"afap"}]}'))
                foreach($j in 1..10){[IO.File]::WriteAllBytes("$dir\$j.bin",[byte[]]::new(1024))}
                $id
            }
            [IO.File]::WriteAllText("$gameCopy\mods\enabled_mods.json",(@{enabledMods=$ids}|ConvertTo-Json -Compress))
        }
        & .\build\Startup.exe $image $gameCopy | ForEach-Object { "$case,$_" } | Tee-Object -FilePath $log -Append
        if($LASTEXITCODE){throw "Benchmark failed on $v"}
    }
}
Write-Output $log
