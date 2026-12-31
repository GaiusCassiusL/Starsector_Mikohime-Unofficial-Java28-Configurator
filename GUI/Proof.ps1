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
    if($env:MIKO_KEEP_CUSTOM_FLAGS -eq '1'){$preferences+='Keep custom JVM flags : Yes'}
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
    # Do not include Starsector's own settings in an unrelated launcher edit.
    if($env:GUI_FPS_ID){
        if($env:GUI_FPS_ID -cnotmatch '^[0-9a-f]{32}\z'){throw 'Invalid FPS review file.'}
        $files+="Miko_Fps.$env:GUI_FPS_ID.pending"
        $targets+='starsector-core\data\config\settings.json'
    }
    if($preferences.Count){[IO.File]::AppendAllLines($env:InfoOutputFile,[string[]]$preferences)}
    $sha=[Security.Cryptography.SHA256]::Create()
    try {
        $prior=@($targets|ForEach-Object {Get-SettingsHash $_})
        if($env:GUI_ORIGINAL){
            $loaded=$env:GUI_ORIGINAL.Split('.')
            # The sixth target is replaced only when applying selected artwork.
            if($loaded.Count -ne 6){throw 'Incomplete saved settings snapshot. Reload the game.'}
            $launcherCount=if($env:BackgroundSource){6}else{5}
            for($i=0;$i -lt $launcherCount;$i++){
                if($loaded[$i] -cne $prior[$i]){
                    "@CONFLICT|$($targets[$i])"
                    exit 1
                }
            }
        }
        if($env:GUI_FPS_ID -and $prior[-1] -cne $env:GUI_FPS_OLD){
            "@CONFLICT|$($targets[-1])"
            exit 1
        }
        # Merge only into the staged argument file, after all JVM probes and
        # before hashing. Apply must reproduce the exact reviewed bytes.
        $customRecording=$null
        if($env:MIKO_KEEP_CUSTOM_FLAGS -eq '1'){
            . "$PSScriptRoot\CustomFlags.ps1"
            $customRecording=Merge-CustomFlags $targets[0] $env:SimpleOutputFile
            if((Get-SettingsHash $targets[0]) -cne $prior[0]){
                "@CONFLICT|$($targets[0])"
                exit 1
            }
        }
        $pending=@($files|ForEach-Object {Get-SettingsHash $_})
        if($env:GUI_FPS_ID -and $pending[-1] -cne $env:GUI_FPS_NEW){throw 'The staged FPS settings changed. Review again.'}
        if($pending -contains '-'){throw 'One or more generated files are missing.'}
        # Bind approval to both sets of bytes. The draft and the files it would replace can change independently.
        $digest=($pending+$prior) -join '.'
        if($env:GUI_ACTION -ne 'apply'){"@PROOF|$digest";return}
        if($digest -cne $env:GUI_PROOF){throw 'The settings files changed since review. Please review again before applying.'}
        # Both launchers start in starsector-core. JFR can create the file
        # but fails JVM startup if its parent folder does not exist. Create
        # only the known local folder, never a path taken from the argument.
        if($customRecording -match '(?:=|,)filename=(?:\.[\\/])?profiles[\\/]'){
            $null=[IO.Directory]::CreateDirectory((Join-Path $PWD.Path 'starsector-core\profiles'))
        }
        $changedExisting=$false
        for($i=0;$i -lt $targets.Count;$i++){
            if($prior[$i] -ne '-' -and $prior[$i] -cne $pending[$i]){$changedExisting=$true}
        }
        if($changedExisting){
            . "$PSScriptRoot\BackupPath.ps1"
            $backup=Get-MikoBackupPath $PWD.Path Settings
            for($i=0;$i -lt $targets.Count;$i++){
                $name=$targets[$i]
                if($prior[$i] -eq '-'){continue}
                $dest=[IO.Path]::Combine($backup,$name)
                $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
                [IO.File]::Copy($name,$dest)
                if((Get-SettingsHash $dest) -cne $prior[$i]){
                    "@CONFLICT|$name"
                    exit 1
                }
            }
            "@BACKUP|$([IO.Path]::GetFileName($backup))"
        }
    }finally{$sha.Dispose()}
}catch{[Console]::Error.WriteLine($_.Exception.Message);exit 1}
