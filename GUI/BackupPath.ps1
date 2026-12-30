# Only the GUI promotes pending backups once the backend has committed.
function Get-MikoBackupPath([string]$Root,[ValidateSet('Settings','Components')][string]$Category,[string]$Prefix=''){
    $name=$env:GUI_BACKUP_NAME
    if(!$name){
        # Direct invocation of the installer outside the GUI.
        $name=$Prefix+[DateTime]::Now.ToString('yyyyMMdd-HHmmss-fff',[Globalization.CultureInfo]::InvariantCulture)+'-'+[guid]::NewGuid().ToString('N').Substring(0,8)
    }elseif($name -cnotmatch ('^'+[regex]::Escape($Prefix)+'[0-9]{8}-[0-9]{6}-[0-9]{3}-[0-9a-f]{8}\.pending\z')){
        throw 'Invalid backup name.'
    }
    $path=$Root
    # Check every existing ancestor. A normal-looking destination can sit under a linked parent.
    foreach($part in 'mikohime','backups',$Category,$name){
        $path=[IO.Path]::Combine($path,$part)
        try{$attrs=[IO.File]::GetAttributes($path)}
        catch [IO.FileNotFoundException]{continue}
        catch [IO.DirectoryNotFoundException]{continue}
        if($attrs -band [IO.FileAttributes]::ReparsePoint){throw "Linked backup path: $path"}
        if($part -eq $name -or !($attrs -band [IO.FileAttributes]::Directory)){throw "Backup path is occupied: $path"}
    }
    return $path
}
