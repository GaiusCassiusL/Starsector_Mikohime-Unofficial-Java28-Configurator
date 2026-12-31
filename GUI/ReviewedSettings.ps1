# Append only. Index 5 always means artwork, including in older journals.
$targets+='starsector-core\data\config\settings.json'
function Assert-FramePath {
    $path=$PWD.Path
    foreach($part in $targets[6].Split('\')){
        $path=[IO.Path]::Combine($path,$part)
        if([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected link in game settings path.'}
    }
}
function Get-CurrentDigest([string]$Path){
    if([IO.File]::Exists($Path)){return Get-ContentDigest $Path}
    if([IO.Directory]::Exists($Path)){throw "Unexpected folder at $Path"}
    return '-'
}
function Assert-RecoveryRows($Rows,[int]$Written){
    # Validate the entire rollback before changing even the first target.
    # A failed Apply may never have reached the game file. Only validate
    # that path when the rollback actually includes its row.
    if($Rows.Count -eq 7 -and $Written -gt 6){Assert-FramePath}
    for($i=0;$i -lt $Rows.Count -and $i -lt $Written;$i++){
        if($Rows.Count -eq 7 -and $i -eq 5 -and $Rows[$i] -eq '- -'){continue}
        if($Rows[$i] -notmatch '^(-|[0-9a-f]{64}) [0-9a-f]{64}\z'){throw 'Invalid recovery journal. Backups retained.'}
        $old,$new=$Rows[$i].Split(' ')
        $dest=Join-Path $PWD $targets[$i]
        $current=Get-CurrentDigest $dest
        if($current -eq $old){continue}
        if($current -ne $new){throw "Conflicting edits to $dest. Backups retained."}
        if($old -ne '-' -and (Get-CurrentDigest "$journal\$i.old") -ne $old){throw 'Damaged backup. Journal retained.'}
        if([IO.File]::Exists("$journal\$i.replaced") -and (Get-ContentDigest "$journal\$i.replaced") -notin $old,$new){
            throw "Conflicting edits to $dest. See $journal\$i.replaced."
        }
    }
}
function Stop-SettingsConflict([int]$Index){
    [Console]::Out.WriteLine("@CONFLICT|$($targets[$Index])")
    throw "Settings changed during Apply. Review $($targets[$Index]) again."
}
function Install-ReviewedSettings {
    if([IO.Directory]::Exists($journal)){throw 'Recover the interrupted configuration before applying.'}
    $pending=@($env:SimpleOutputFile,$env:LauncherOutputFile,$env:LoggingOutputFile,$env:InfoOutputFile,$env:SilentLauncherOutputFile)
    if($env:BackgroundSource){$pending+=$env:BackgroundOutputFile}
    # Proofs contain only the files being edited. Journal rows always have
    # fixed destinations, so reserve the artwork slot when changing FPS alone.
    $order=@(0,3,2,1,4,5)
    $count=$pending.Count
    if($env:GUI_FPS_ID){
        if($env:GUI_FPS_ID -cnotmatch '^[0-9a-f]{32}\z'){throw 'Invalid FPS review file.'}
        Assert-FramePath
        $order+=$count
        if(!$env:BackgroundSource){$pending+=$null}
        $pending+="Miko_Fps.$env:GUI_FPS_ID.pending"
        $count++
    }
    $proof=$env:GUI_PROOF.Split('.')
    if($proof.Count -ne 2*$count){throw 'Incomplete review. Review the settings again.'}
    $written=0
    $null=[IO.Directory]::CreateDirectory($journal)
    try{
        # Check and back up the full set before publishing the journal. A conflict at this
        # stage is still safe to report without rolling back any live file.
        $rows=for($i=0;$i -lt $pending.Count;$i++){
            if($null -eq $pending[$i]){'- -';continue}
            $dest=Join-Path $PWD $targets[$i]
            $old=$proof[$order[$i]+$count]
            $new=$proof[$order[$i]]
            if((Get-CurrentDigest $dest) -cne $old -or (Get-ContentDigest (Join-Path $PWD $pending[$i])) -cne $new){
                Stop-SettingsConflict $i
            }
            if($old -ne '-'){
                [IO.File]::Copy($dest,"$journal\$i.old")
                if((Get-ContentDigest "$journal\$i.old") -cne $old){Stop-SettingsConflict $i}
            }
            "$old $new"
        }
        [IO.File]::WriteAllLines("$journal\draft",[string[]]$rows)
        [IO.File]::Move("$journal\draft","$journal\ready")
        for($i=0;$i -lt $pending.Count;$i++){
            if($null -eq $pending[$i]){continue}
            $dest=Join-Path $PWD $targets[$i]
            $src=Join-Path $PWD $pending[$i]
            if($i -eq 6){Assert-FramePath}
            $old,$new=$rows[$i].Split(' ')
            if((Get-ContentDigest $src) -cne $new -or (Get-CurrentDigest $dest) -cne $old){Stop-SettingsConflict $i}
            if($old -eq '-'){
                [IO.File]::Move($src,$dest)
                $written=$i+1
            }elseif($old -cne $new){
                $displaced="$journal\$i.replaced"
                [IO.File]::Replace($src,$dest,$displaced)
                # The new file is already live, even if verification or cleanup fails.
                $written=$i+1
                if((Get-ContentDigest $displaced) -cne $old){
                    # Another writer won between the check and Replace. Put its
                    # exact bytes back. Do not include this row in our rollback.
                    if((Get-CurrentDigest $dest) -ceq $new){
                        [IO.File]::Replace($displaced,$dest,$src)
                    }else{
                        [IO.File]::Move($displaced,"$dest.conflict.$([guid]::NewGuid().ToString('N'))")
                    }
                    $written=$i
                    Stop-SettingsConflict $i
                }
                [IO.File]::Delete($displaced)
            }
        }
    }catch{
        Restore-Configuration -Written $written
        throw
    }
    Close-Journal
}
