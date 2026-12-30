# GUI review/apply only. Saved text is data, never a command or a VM probe.
# Keep the original spelling of quoted values when moving a flag into the block.
function Read-FlagTokens([string]$text,[switch]$InBlock) {
    $token = [regex]'\G[ \t]*(?<arg>(?:"(?:\\.|[^"\\])*"|''(?:\\.|[^''\\])*''|[^\s"''#])+)'
    foreach($line in $text.Split([char]10)){
        $line=$line.TrimEnd()
        $pos=0
        while($pos -lt $line.Length){
            $match=$token.Match($line,$pos)
            if(!$match.Success){
                if($line.Substring($pos).TrimStart().StartsWith('#')){break}
                throw 'Check the quotes in Miko_Simple.txt. Put each custom JVM flag on one line.'
            }
            $raw=$match.Groups['arg'].Value
            $value=$raw -replace '["'']',''
            if($value -ceq 'com.fs.starfarer.StarfarerLauncher'){
                if($InBlock){throw 'Keep the Starsector launcher class outside the custom JVM flags section.'}
                return
            }
            [pscustomobject]@{Raw=$raw;Value=$value}
            $pos+=$match.Length
        }
    }
}

# Positive and negative forms of a VM switch share a key. Otherwise an older custom
# entry could override a checkbox the player just changed.
function Get-FlagKey([string]$arg) {
    if($arg -cmatch '^-XX:[+-]?([A-Za-z][A-Za-z0-9_]*)(?:=|$)'){return "-XX:$($Matches[1])"}
    if($arg -cmatch '^(-D[^=\s]+)(?:=|$)'){return $Matches[1]}
    return $arg
}

function Test-CustomFlag([string]$arg) {
    # Only standalone VM options. Leave agents, argument files, classpaths,
    # launch targets and game arguments out of the custom section.
    if($arg -cmatch '^-XX:[+-]?([A-Za-z][A-Za-z0-9_]*)(?:=|$)'){
        return $Matches[1] -cnotmatch '^(Use\w+GC|InitialHeapSize|MaxHeapSize|ThreadStackSize|Flags|VMOptionsFile|OnError|OnOutOfMemoryError)$'
    }
    if($arg -cmatch '^-D([^=\s]+)(?:=|$)'){
        return $Matches[1] -cnotmatch '^(launchDirect|startRes|startFS|startSound|java\.class\.path|java\.system\.class\.loader)$'
    }
    if($arg -cmatch '^-X[A-Za-z]'){return $arg -cnotmatch '^-X(X:|ms|mx|ss|bootclasspath|run)'}
    return $arg -ceq '--enable-preview' -or
        $arg -cmatch '^--(add-opens|add-exports|add-reads|add-modules|limit-modules|enable-native-access|enable-final-field-mutation)=' -or
        $arg -cmatch '^-(ea|da|esa|dsa|enableassertions|disableassertions|verbose)(?:$|:)'
}

function Merge-CustomFlags([string]$source,[string]$pending) {
    $begin='# ----- Custom JVM flags -----'
    $end='# ----- End custom JVM flags -----'
    $main='com.fs.starfarer.StarfarerLauncher'
    $newline=[Environment]::NewLine
    $utf8=[Text.UTF8Encoding]::new($false,$true)
    $saved=''
    if([IO.File]::Exists($source)){
        if([IO.FileInfo]::new($source).Length -gt 2MB){throw 'Miko_Simple.txt is unexpectedly large.'}
        $saved=[IO.File]::ReadAllText($source,$utf8)
    }
    $generated=[IO.File]::ReadAllText($pending,$utf8)
    # The JVM treats everything after the main class as application arguments.
    $insert=$generated.LastIndexOf($main,[StringComparison]::Ordinal)
    if($insert -lt 0 -or $generated.Substring($insert).TrimEnd() -cne $main){throw 'Missing Starsector launcher class.'}

    # Keep comments, indentation, quoting and blank lines inside the user's
    # section. Never guess which text to move if a marker has been damaged.
    $marker='(?im)^[ \t]*# ----- (?:End )?custom JVM flags -----[ \t]*\r?$'
    $markers=[regex]::Matches($saved,$marker)
    $body=''
    if($markers.Count){
        if($markers.Count -ne 2 -or $markers[0].Value.Trim() -ine $begin -or $markers[1].Value.Trim() -ine $end){
            throw 'Repair the custom JVM flag markers in Miko_Simple.txt. Use one opening line and one closing line.'
        }
        $start=$markers[0].Index+$markers[0].Length+1
        $body=$saved.Substring($start,$markers[1].Index-$start)
        $saved=$saved.Remove($markers[0].Index,$markers[1].Index+$markers[1].Length-$markers[0].Index)
    }
    if($env:GUI_CUSTOM_ID){
        if($env:GUI_CUSTOM_ID -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Invalid custom flags draft.'}
        $path="Miko_Custom.$env:GUI_CUSTOM_ID.pending"
        # The GUI owns a delete-on-close handle for the duration of this call.
        $stream=[IO.File]::Open($path,'Open','Read',([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
        try {
            $reader=[IO.StreamReader]::new($stream,$utf8)
            try {$body=$reader.ReadToEnd()} finally {$reader.Dispose()}
        } finally {$stream.Dispose()}
        if($body -match $marker){throw 'Enter only the flags and comments in Performance. Mikohime adds the section markers.'}
        if($body.Length){$body+=$newline}
    }

    # Account for disabled controls too. A collector change, unchecking an
    # override or switching profiles must never revive the old setting.
    $owned=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach($flag in (Read-FlagTokens $generated)){[void]$owned.Add((Get-FlagKey $flag.Value))}
    foreach($name in $env:GUI_MANAGED_XX.Split(' ')){[void]$owned.Add("-XX:$name")}
    # The frame/OpenAL hook and JFR output settings are independent. A custom
    # recording replaces the generated recording, leaving the hook untouched.
    $recordingKey='-XX:StartFlightRecording'
    [void]$owned.Remove($recordingKey)
    foreach($name in 'AlwaysPreTouch','AlwaysPreTouchStacks','UseLargePages','UseAVX',
        'NativeMemoryTracking','AllowUnverifiedAgentClasses','ShowCodeDetailsInExceptionMessages',
        'ExtensiveErrorReports','ErrorLogSecondaryErrorDetails','PrintCommandLineFlags','ThreadPriorityPolicy'){
        [void]$owned.Add("-XX:$name")
    }
    foreach($option in '-DAsyncLogger.WaitStrategy','-Dsun.java2d.renderer.useLogger','-Xlog:gc+init','-Xlog:async'){
        [void]$owned.Add($option)
    }
    $preset=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    # Earlier Java 28 launchers generated a single backup. Do not migrate that
    # default as a loose override of the new rotation policy.
    [void]$preset.Add('-Xlog:gc=info:file=miko-heap.log:uptime:filecount=1,filesize=1M')
    if($env:GUI_SAVED_PROFILE -in '17','27','28'){
        $path=Join-Path $PSScriptRoot "..\shared\jvm\java-$env:GUI_SAVED_PROFILE.args"
        foreach($line in [IO.File]::ReadAllLines($path)){[void]$preset.Add($line.Trim())}
    }
    $outside=@(Read-FlagTokens $saved)
    if($outside.Value -cmatch '^-XX:StartFlightRecording='){
        # Don't migrate our own preset into the custom block when the user
        # switches diagnostics off. Read the default from the packaged generator.
        $generator=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Configurator.Generation.cmd'))
        $default=[regex]::Match($generator,'echo "(-XX:StartFlightRecording=[^"\r\n]+)"')
        if(!$default.Success){throw 'The built-in Flight Recorder preset is missing.'}
        [void]$preset.Add($default.Groups[1].Value)
    }
    if($outside.Value -ccontains '-XX:+UseG1GC' -and $outside.Value -ccontains '-XX:+ExplicitGCInvokesConcurrent' -and
       $outside.Value -ccontains '-XX:MaxGCPauseMillis=20'){
        [void]$preset.Add('-XX:+ExplicitGCInvokesConcurrent')
        [void]$preset.Add('-XX:MaxGCPauseMillis=20')
    }
    $explicit=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $extra=[Text.StringBuilder]::new()
    $recording=$null
    foreach($inBlock in $true,$false){
        $tokens=if($inBlock){Read-FlagTokens $body -InBlock}else{$outside}
        foreach($item in $tokens){
            $arg=$item.Value
            $key=Get-FlagKey $arg
            if($owned.Contains($key) -or !(Test-CustomFlag $arg)){
                if($inBlock){throw "Remove $key from the custom JVM flags section in Performance. Keep only standalone JVM flags here."}
                continue
            }
            # An editor value supersedes the old loose flag on the first
            # migration. Repeatable flags keep distinct commands in order.
            if($key -cin '-XX:CompileCommand','-XX:CompileOnly'){ $key=$arg }
            if(!$inBlock -and ($preset.Contains($arg) -or $explicit.Contains($key))){continue}
            if($key -ceq $recordingKey){
                if($recording){throw 'Keep only one custom -XX:StartFlightRecording option in Performance.'}
                $recording=$arg
            }
            if($inBlock){[void]$explicit.Add($key)}else{[void]$extra.AppendLine($item.Raw)}
        }
    }
    if($recording){
        $generated=$generated -creplace '(?m)^"-XX:StartFlightRecording=[^"\r\n]+"\r?\n',''
        $insert=$generated.LastIndexOf($main,[StringComparison]::Ordinal)
    }
    $block=$begin+$newline+$body+$extra.ToString()+$end+$newline
    $result=$generated.Insert($insert,$block)
    if($result.Contains([char]0) -or $utf8.GetByteCount($result) -gt 2MB){throw 'Invalid custom flags or Miko_Simple.txt larger than 2 MiB.'}
    [IO.File]::WriteAllText($pending,$result,$utf8)
    return $recording
}
