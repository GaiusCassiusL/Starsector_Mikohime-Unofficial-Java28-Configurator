# Embedded into the preview's configuration helper. Both the legacy console
# and the GUI can still recover the same five- or six-row journal.
function Get-CurrentDigest([string]$Path){
    if([IO.File]::Exists($Path)){return Get-ContentDigest $Path}
    if([IO.Directory]::Exists($Path)){throw "Unexpected folder at $Path"}
    return '-'
}
function Assert-RecoveryRows($Rows,[int]$Written){
    # Validate the entire rollback before changing even the first target.
    for($i=0;$i -lt $Rows.Count -and $i -lt $Written;$i++){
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
    $proof=$env:GUI_PROOF.Split('.')
    if($proof.Count -ne 2*$pending.Count){throw 'Incomplete review. Review the settings again.'}
    # The proof lists Info before Rouge. Journal indices must stay compatible
    # with older releases, which list Rouge first.
    $order=@(0,3,2,1,4,5)
    $written=0
    $null=[IO.Directory]::CreateDirectory($journal)
    try{
        # Check and back up the full set before publishing the journal. A conflict at this
        # stage is still safe to report without rolling back any live file.
        $rows=for($i=0;$i -lt $pending.Count;$i++){
            $dest=Join-Path $PWD $targets[$i]
            $old=$proof[$order[$i]+$pending.Count]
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
            $dest=Join-Path $PWD $targets[$i]
            $src=Join-Path $PWD $pending[$i]
            $old,$new=$rows[$i].Split(' ')
            if((Get-ContentDigest $src) -cne $new -or (Get-CurrentDigest $dest) -cne $old){Stop-SettingsConflict $i}
            if($old -eq '-'){[IO.File]::Move($src,$dest)}
            elseif($old -cne $new){
                $displaced="$journal\$i.replaced"
                [IO.File]::Replace($src,$dest,$displaced)
                if((Get-ContentDigest $displaced) -cne $old){
                    # Another writer won between the check and Replace. Put its
                    # exact bytes back. Do not include this row in our rollback.
                    if((Get-CurrentDigest $dest) -ceq $new){
                        [IO.File]::Replace($displaced,$dest,$src)
                    }else{
                        [IO.File]::Move($displaced,"$dest.conflict.$([guid]::NewGuid().ToString('N'))")
                    }
                    Stop-SettingsConflict $i
                }
                [IO.File]::Delete($displaced)
            }
            $written++
        }
    }catch{
        Restore-Configuration -Written $written
        throw
    }
    Close-Journal
}
