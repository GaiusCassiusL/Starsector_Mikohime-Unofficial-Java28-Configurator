# Used both by the writer's independent snapshot and by the installer.
function Test-MikoCacheAgent([string]$path){
    try{
        if(![IO.File]::Exists($path) -or ([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint)){return $false}
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip=[IO.Compression.ZipFile]::OpenRead($path)
        try{
            $manifest=$zip.GetEntry('META-INF/MANIFEST.MF')
            $entry=$zip.GetEntry('dev/frresourcecache/FrResourceCacheAgent.class')
            if(!$manifest -or $manifest.Length -gt 65536 -or !$entry -or $entry.Length -lt 10 -or $entry.Length -gt 4194304){return $false}
            $reader=[IO.StreamReader]::new($manifest.Open())
            try{if($reader.ReadToEnd() -cnotmatch '(?m)^Premain-Class: dev\.frresourcecache\.FrResourceCacheAgent\r?$'){return $false}}
            finally{$reader.Dispose()}
            # A valid manifest can survive a truncated JAR. Read the referenced class to the end.
            $stream=$entry.Open()
            try{
                foreach($byte in 202,254,186,190){if($stream.ReadByte() -ne $byte){return $false}}
                $buffer=[byte[]]::new(8192)
                $count=4
                while(($n=$stream.Read($buffer,0,$buffer.Length)) -gt 0){
                    $count+=$n
                    if($count -gt $entry.Length){return $false}
                }
                return $count -eq $entry.Length
            }finally{$stream.Dispose()}
        }finally{$zip.Dispose()}
    }catch{return $false}
}
