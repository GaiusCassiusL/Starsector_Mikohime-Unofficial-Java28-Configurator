    if($Action -eq 'Inspect'){
        foreach($component in Get-MikoComponentFiles){"@DATA|$($component)FilesPresent|Yes"}
        foreach($item in $items){
            $opts=foreach($key in 'enabled','overlay','forceRebuild','verboseLog','compressionLevel'){
                $default=if($key -eq 'compressionLevel'){'1'}elseif($key -in 'enabled','overlay'){'true'}else{'false'}
                $v=Get-Option $item.Text $key $default
                if($key -eq 'compressionLevel'){if($v -notmatch '^([1-9]|1[0-9]|2[0-2])$'){$v='1'}}
                elseif($v -ne 'true'){$v='false'}
                $v
            }
            "@AFAP|$($item.Folder)|$($item.Version)|$($opts -join '|')|$(Get-GuiRevision $item.Text)"
        }
        "@DATA|InvalidAfap|$invalid"
        exit 0
    }
    if($Action -in 'Options','CacheFolder','Log'){
        $item=$items|Where-Object Folder -eq $env:GUI_FOLDER
        if(!$item){throw 'Select a verified AFAP installation.'}
        if($Action -eq 'Options'){
            if((Get-GuiRevision $item.Text) -ne $env:GUI_REVISION){throw 'AFAP settings changed. Rescan before saving.'}
            $values=$env:GUI_OPTIONS.Split(',')
            if($env:GUI_OPTIONS -cnotmatch '^(true,|false,){4}([1-9]|1[0-9]|2[0-2])$'){throw 'Invalid AFAP settings.'}
            $i=0
            $text=$item.Text
            foreach($key in 'enabled','overlay','forceRebuild','verboseLog','compressionLevel'){
                $pattern='(?m)^[ \t]*'+$key+'[ \t]*[=:][^\r\n]*'
                $line=$key+'='+$values[$i++]
                if($text -match $pattern){$text=[regex]::Replace($text,$pattern,$line)}
                else{$text+=[Environment]::NewLine+$line+[Environment]::NewLine}
            }
            $path="$($item.Path)/afap.properties"
            $tmp="$path.$([guid]::NewGuid()).tmp"
            try{
                [IO.File]::WriteAllText($tmp,$text,[Text.UTF8Encoding]::new($false))
                if(Test-Path -LiteralPath $path){
                    Assert-Regular $path
                    if([IO.File]::ReadAllText($path) -cne $item.Text){throw 'AFAP settings changed. Please rescan.'}
                    [IO.File]::Replace($tmp,$path,$path+'.miko-backup')
                }elseif(!$item.Text){[IO.File]::Move($tmp,$path)}else{throw 'AFAP file removed. Please rescan.'}
            }finally{if([IO.File]::Exists($tmp)){[IO.File]::Delete($tmp)}}
        }elseif($Action -eq 'Log'){
            $path="$($item.Path)/afap.log"
            if(Test-Path -LiteralPath $path){Assert-Regular $path;Get-Content -LiteralPath $path -Tail 35}else{'No AFAP log yet.'}
        }else{
            $path=Get-Option $item.Text 'cacheDir' ''
            if(!$path){$path="$($item.Path)/cache"}
            if($env:GUI_NETWORK_CONSENT -cne 'Yes' -and ($path -notmatch '^[a-zA-Z]:[\\/]' -or [IO.DriveInfo]::new($path.Substring(0,1)).DriveType -eq 'Network')){
                throw 'Choose a local cache folder while offline.'
            }
            if($path -match '^[a-zA-Z]:[\\/]' -and (Test-Path -LiteralPath $path -PathType Container)){Invoke-Item -LiteralPath $path}
            else{throw "No local cache directory found at $path"}
        }
        exit 0
    }
