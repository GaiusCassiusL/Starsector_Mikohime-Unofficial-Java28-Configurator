$ErrorActionPreference='Stop'
function Get-SettingsHash([string]$name){
    if(![IO.File]::Exists($name)){return '-'}
    $stream=[IO.File]::OpenRead($name)
    try{[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}finally{$stream.Dispose()}
}
try {
    $files=@($env:SimpleOutputFile,$env:InfoOutputFile,$env:LoggingOutputFile,$env:LauncherOutputFile,$env:SilentLauncherOutputFile)
    $targets=@('Miko_Simple.txt','Miko_Info.txt','mikohime\mikohime.properties','Miko_Rouge.bat','Miko_Silent.bat')
    # Effective JVM flags alone cannot distinguish explicit values from defaults.
    $preferences=@()
    if($env:GUI_JVM_FLAGS){$preferences+="JVM flags            : $env:GUI_JVM_FLAGS"}
    if($env:JavaProfile -eq '28'){
        $initial=if($env:MIKO_INITIAL_MIB){'Yes'}else{'No'}
        $touch=if($env:MIKO_PRETOUCH){'Yes'}else{'No'}
        $afap=if($env:MIKO_AFAP -eq 'auto'){'Automatic'}elseif($env:MIKO_AFAP -eq '1'){'Selected'}else{'Disabled'}
        $preferences+="Initial heap override : $initial"
        $preferences+="Pre-touch override   : $touch"
        $preferences+="AFAP preference      : $afap"
    }
    if($env:BackgroundSource){
        $files+=$env:BackgroundOutputFile
        $targets+='mikohime\launcher_bg.jpg'
    }else{$preferences+='Artwork preference   : Keep current'}
    if($preferences.Count){[IO.File]::AppendAllLines($env:InfoOutputFile,[string[]]$preferences)}
    $sha=[Security.Cryptography.SHA256]::Create()
    try {
        $pending=@($files|ForEach-Object {Get-SettingsHash $_})
        $prior=@($targets|ForEach-Object {Get-SettingsHash $_})
        if($pending -contains '-'){throw 'One or more generated files are missing.'}
        $digest=($pending+$prior) -join '.'
    }finally{$sha.Dispose()}
    if($env:GUI_ORIGINAL){
        $loaded=$env:GUI_ORIGINAL.Split('.')
        # The sixth target is replaced only when applying selected artwork.
        if($loaded.Count -ne 6){throw 'Incomplete saved settings snapshot. Reload the game.'}
        for($i=0;$i -lt $targets.Count;$i++){
            if($loaded[$i] -cne $prior[$i]){
                "@CONFLICT|$($targets[$i])"
                exit 1
            }
        }
    }
    if($env:GUI_ACTION -eq 'apply'){
        if($digest -cne $env:GUI_PROOF){throw 'The settings files changed since review. Please review again before applying.'}
        if($prior[0] -ne '-' -and ($pending -join '.') -cne ($prior -join '.')){
            . "$PSScriptRoot\BackupPath.ps1"
            $backup=Get-MikoBackupPath $PWD.Path Settings
            foreach($name in $targets){
                if(![IO.File]::Exists($name)){continue}
                $dest=[IO.Path]::Combine($backup,$name)
                $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
                [IO.File]::Copy($name,$dest)
            }
            "@BACKUP|$([IO.Path]::GetFileName($backup))"
        }
    }else{"@PROOF|$digest"}
}catch{[Console]::Error.WriteLine($_.Exception.Message);exit 1}
