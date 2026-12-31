param([Parameter(Mandatory)] [string]$GameRoot)
$ErrorActionPreference='Stop'
$package=(Get-Item "$PSScriptRoot/../../build/packages/*windows*.zip").FullName
$work=Join-Path $env:TEMP ('MikoSuffix-'+[guid]::NewGuid())
[IO.Compression.ZipFile]::ExtractToDirectory($package,$work)
Set-Location $work
$null=New-Item -ItemType File starsector.exe
$null=New-Item -ItemType Directory mods,starsector-core
$env:MIKO_HEAP_MIB='2048'
$env:MIKO_JAVA_VERSION=''
$unlock='-XX:+UnlockDiagnosticVMOptions'
$allow='-XX:+AllowUnverifiedAgentClasses'
foreach($name in 'jdk-28+29Miko','jdk-28+29','jdk-28+29Miko-backup','custom-MIKO'){
    $runtime=if($name -match 'Miko$'){'jdk-28+29Miko'}else{'jdk-28+29'}
    $target=(Resolve-Path "$GameRoot/$runtime").Path
    $link=New-Item -ItemType Junction -Path $name -Target $target
    $env:MIKO_JAVA=$name
    try {
        & cmd.exe /d /c "Configure_Me.cmd --non-interactive" > setup.log
        if($LASTEXITCODE){Get-Content setup.log -Tail 10;throw "Failed $name"}
        $lines=Get-Content Miko_Simple.txt
        $expected=[int]($name -match 'Miko$')
        foreach($flag in $unlock,'-XX:-BytecodeVerificationLocal','-XX:-BytecodeVerificationRemote'){
            if(@($lines -ceq $flag).Count -ne 1){throw "$name missing or duplicate $flag"}
        }
        if(@($lines -ceq $allow).Count -ne $expected -or ($expected -and $lines[1+[array]::IndexOf($lines,$unlock)] -cne $allow)){throw "Incorrect agent flag for $name"}
            # Probe only the selected VM switches so the test never starts the game or its agents.
            $flags=@($lines|Where-Object {$_ -in $unlock,$allow,'-XX:-BytecodeVerificationLocal','-XX:-BytecodeVerificationRemote'})
            & "$env:MIKO_JAVA/bin/java.exe" @flags -version
            if($LASTEXITCODE){throw "JVM rejected $name flags"}
        "PASS $name"
    } finally {
        if($link.LinkType -eq 'Junction'){[IO.Directory]::Delete($link.FullName,$false)}
    }
}
'JDK suffix checks passed'
