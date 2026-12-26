# Included by Build.ps1 in the existing profile renderer and validator.
function Get-CompatibilityCollector {
    switch ($env:CollectorMode) {
        'default'    { return }
        'g1'         { '-XX:+UseG1GC' }
        'tuned'      { '-XX:+UseG1GC'; '-XX:+ExplicitGCInvokesConcurrent'; '-XX:MaxGCPauseMillis=20' }
        'zgc'        { '-XX:+UseZGC' }
        'shenandoah' { '-XX:+UseShenandoahGC' }
        default      { throw 'Unknown collector. Select a collector in Performance.' }
    }
}

function Test-CompatibilityFlags([string[]]$lines) {
    # Start only a small, empty VM. Never load mods, argument files or agents.
    $flags=@(Get-CompatibilityCollector)
    $flags+=@($lines | Where-Object { $_ -cin @('-XX:ConcGCThreads=1','-XX:UseAVX=0','-XX:+UseLargePages') })
    $actual=@($lines | Where-Object { $_ -cmatch '^-XX:' })
    if(($flags -join ' ') -cne ($actual -join ' ')){throw 'Unexpected VM flags in the compatibility profile.'}
    $start=New-Object Diagnostics.ProcessStartInfo
    $start.FileName=[IO.Path]::GetFullPath((Join-Path $env:JavaPath 'bin\java.exe'))
    $start.Arguments=(@('-Xms64m','-Xmx128m')+$flags+@('-version')) -join ' '
    $start.UseShellExecute=$false
    $start.CreateNoWindow=$true
    $start.RedirectStandardError=$true
    $start.RedirectStandardOutput=$true
    $vm=[Diagnostics.Process]::Start($start)
    try {
        $errors=$vm.StandardError.ReadToEndAsync()
        $output=$vm.StandardOutput.ReadToEndAsync()
        if(!$vm.WaitForExit(15000)){$vm.Kill();throw 'The Java compatibility check timed out.'}
        if($vm.ExitCode -ne 0){
            $reason=($errors.Result+$output.Result).Trim().Split([char]10)[0]
            throw "Java $env:JavaVersion rejected the selected settings. Try JDK default and standard CPU mode. $reason"
        }
    }finally{$vm.Dispose()}
}
