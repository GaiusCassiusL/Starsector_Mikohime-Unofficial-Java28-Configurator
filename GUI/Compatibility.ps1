# Included by Build.ps1 in the existing profile renderer and validator.
function Get-CompatibilityCollector {
    switch ($env:CollectorMode) {
        'default'    { return }
        'g1'         { '-XX:+UseG1GC' }
        'zgc'        { '-XX:+UseZGC' }
        'shenandoah' { '-XX:+UseShenandoahGC' }
        default      { throw 'Unknown collector. Select a collector in Performance.' }
    }
}

function Get-JvmOverrides {
    if (!$env:GUI_JVM_FLAGS -or $env:GUI_ACTION -notin 'review','apply') { return }
    # The embedded rules are generated at build time from the same catalog as the C# controls.
    $rules=@{
        # GENERATED_JVM_RULES
    }
    $seen=@{}
    foreach($arg in $env:GUI_JVM_FLAGS.Split(' ')){
        $item=[regex]::Match($arg,'\A-XX:(?:[+-](?<name>[A-Za-z0-9]+)|(?<name>[A-Za-z0-9]+)=(?<n>[0-9]{1,10}))\z')
        $name=$item.Groups['name'].Value
        $value=[long]$item.Groups['n'].Value
        if(!$item.Success -or $seen.ContainsKey($name) -or $rules.Keys -cnotcontains $name){
            throw 'Unexpected or duplicate JVM flag. Check Performance.'
        }
        $limits=$rules[$name]
        if($item.Groups['n'].Success -ne ($limits.Count -eq 2) -or
           ($limits.Count -and ($value -lt $limits[0] -or $value -gt $limits[1]))){
            throw "Invalid value for $name. Check Performance."
        }
        $seen[$name]=$value
        $arg
    }
    if($seen.ParallelGCThreads -and $seen.ConcGCThreads -gt $seen.ParallelGCThreads){throw 'Concurrent GC threads cannot exceed parallel GC threads.'}
}

function Set-GuiProfile([string]$text,[bool]$portable){
    # A portable profile has no fixed collector. Only add a collector switch when the player requests one.
    if($portable){$text=(@(Get-CompatibilityCollector)+@($text)) -join [Environment]::NewLine}
    $extra=@(Get-JvmOverrides)
    if($extra.Count){return Add-JvmOverrides $text $extra $portable}
    return $text
}

function Add-JvmOverrides([string]$text,[string[]]$extra,[bool]$portable) {
    # Replace any preset entries (notably Java 27) instead of emitting conflicting switches.
    foreach($arg in $extra){
        $name=($arg.Substring(4).TrimStart('+','-') -split '=')[0]
        $text=[regex]::Replace($text,'(?m)^-XX:[+-]?'+$name+'(?:=\d+)?\r?$(?:\n)?', '')
    }
    if($portable -and ($extra -cmatch '^-XX:Shenandoah')){
        $text='-XX:+UnlockExperimentalVMOptions'+[Environment]::NewLine+$text
    }
    (@($text.TrimEnd()) + $extra) -join [Environment]::NewLine
}

function Test-SelectedFlags([string[]]$lines,[string]$major) {
    # Start only a small, empty VM. Never load mods, argument files or agents.
    $extra=@(Get-JvmOverrides)
    foreach($arg in $extra){
        $name=($arg.Substring(4).TrimStart('+','-') -split '=')[0]
        $same=@($lines | Where-Object {$_ -cmatch ('^-XX:[+-]?'+$name+'(?:=|$)')})
        if($same.Count -ne 1 -or $same[0] -cne $arg){throw "Expected one JVM flag matching $arg."}
    }
    if($major -eq 'compat'){
        $flags=@(Get-CompatibilityCollector)
    }else{
        $flags=@($lines | Where-Object { $_ -cin @('-XX:+UseG1GC','-XX:+UseShenandoahGC','-XX:+UseZGC') })
    }
    if($extra -cmatch '^-XX:Shenandoah'){
        if($flags -cnotcontains '-XX:+UseShenandoahGC'){throw 'Shenandoah settings require Shenandoah.'}
        $flags=@('-XX:+UnlockExperimentalVMOptions')+$flags
    }
    $flags+=$extra
    $flags+=@($lines | Where-Object { $_ -cin @('-XX:ConcGCThreads=1','-XX:UseAVX=0','-XX:+UseLargePages') -and $extra -cnotcontains $_ })
    if($major -eq 'compat'){
        $actual=@($lines | Where-Object { $_ -cmatch '^-XX:' })
        if(($flags -join ' ') -cne ($actual -join ' ')){throw 'Unexpected VM flags in the compatibility profile.'}
    }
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
            throw "Java $env:JavaVersion rejected the selected settings. Check the JVM flags, collector and CPU options in Performance. $reason"
        }
    }finally{$vm.Dispose()}
}
