# The interactive legacy console shares the GUI's per-user preference.
# Only exit code 10 allows access. Errors and unattended use default to offline.
$ErrorActionPreference='Stop'
try {
    # A redirected profile could contact a network server just to read the offline preference.
    $profileDir=[Environment]::GetFolderPath('LocalApplicationData','DoNotVerify')
    if($profileDir -notmatch '^[a-zA-Z]:[\\/]' -or [IO.DriveInfo]::new($profileDir.Substring(0,1)).DriveType -eq 'Network'){exit 0}
    $folder=[IO.Path]::Combine($profileDir,'Mikohime')
    $path=[IO.Path]::Combine($folder,'internet-access.txt')
    foreach($entry in $profileDir,$folder,$path){
        if((Test-Path -LiteralPath $entry) -and ([IO.File]::GetAttributes($entry) -band [IO.FileAttributes]::ReparsePoint)){exit 0}
    }
    if([IO.File]::Exists($path) -and [IO.FileInfo]::new($path).Length -le 3){
        $value=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($path))
        if($value -ceq 'Yes'){exit 10}
        if($value -ceq 'No'){exit 0}
    }
    if([Console]::IsInputRedirected){exit 0}
    Write-Host 'Mikohime remembers this choice for your Windows account. Change it in the GUI with the Internet button.'
    $answer=Read-Host 'Allow internet access for version checks, verification and downloads? [y/N]'
    $allow=$answer -in 'y','yes'
    $null=[IO.Directory]::CreateDirectory($folder)
    $choice=if($allow){'Yes'}else{'No'}
    [IO.File]::WriteAllText($path,$choice,[Text.Encoding]::ASCII)
    if($allow){exit 10}
} catch {
    Write-Host 'Could not load or save your internet preference. Mikohime will stay offline.'
}
exit 0
