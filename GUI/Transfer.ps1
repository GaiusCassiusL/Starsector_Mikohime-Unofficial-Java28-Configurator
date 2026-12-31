function Assert-MikoGameClosed {
    if(!$env:GUI_WRITE_GATE){
        if($env:GUI_ACTION){throw 'The setup window is no longer available. Retry the installation.'}
        return
    }
    $allow=$deny=$null
    try{
        # The GUI owns game detection. Ask again at the write boundary because a game
        # can start during a long download. A timeout leaves the installation unchanged.
        $allow=[Threading.EventWaitHandle]::OpenExisting("$env:GUI_WRITE_GATE-allow")
        $deny=[Threading.EventWaitHandle]::OpenExisting("$env:GUI_WRITE_GATE-deny")
        [Console]::Error.WriteLine("@CHECK_GAME|$env:GUI_WRITE_GATE")
        $answer=[Threading.WaitHandle]::WaitAny([Threading.WaitHandle[]]@($allow,$deny),15000)
        if($answer -eq 1){throw 'Close Starsector before changing this installation.'}
        if($answer -ne 0){throw 'Could not confirm that Starsector is closed. Retry the installation.'}
    }finally{
        if($allow){$allow.Dispose()}
        if($deny){$deny.Dispose()}
    }
}
function Assert-MikoInternet {
    if($env:GUI_NETWORK_CONSENT -cne 'Yes'){
        throw 'Internet access is off. Only locally verified releases are available. To allow online verification, use the internet control in Mikohime.'
    }
}
# Keep the existing archive verification and staging paths. Only replace the
# transfer itself when the GUI provides its per-operation cancellation event.
function Receive-MikoArchive([Uri]$Uri,[string]$OutFile,[int]$TimeoutSec=45,[long]$MaxBytes=0){
    Assert-MikoInternet
    if(!$env:GUI_TRANSFER -and !$MaxBytes){
        Invoke-WebRequest -UseBasicParsing -Uri $Uri -OutFile $OutFile -TimeoutSec $TimeoutSec
        return
    }
    if($Uri.Scheme -ne 'https' -or $Uri.Host -ne 'github.com'){throw 'Unexpected download location.'}
    $cancel=if($env:GUI_TRANSFER){[Threading.EventWaitHandle]::OpenExisting($env:GUI_TRANSFER)}else{[Threading.ManualResetEvent]::new($false)}
    try{
        [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
        $request=[Net.HttpWebRequest]::Create($Uri)
        $request.UserAgent='Mikohime-GUI'
        $request.Timeout=$TimeoutSec*1000
        $request.ReadWriteTimeout=30000
        $response=$request.GetResponse()
        try{
            if($response.ResponseUri.Scheme -ne 'https'){throw 'Unexpected redirect.'}
            $size=$response.ContentLength
            if($MaxBytes -and $size -gt $MaxBytes){throw 'Download exceeds the declared archive size.'}
            $stream=$response.GetResponseStream()
            $dest=[IO.File]::Open($OutFile,'CreateNew','Write','None')
            try{
                $buffer=New-Object byte[] 131072
                $count=0L
                $clock=[Diagnostics.Stopwatch]::StartNew()
                [Console]::Error.WriteLine("@TRANSFER|0|$size")
                while(($bytes=$stream.Read($buffer,0,$buffer.Length)) -gt 0){
                    if($cancel.WaitOne(0)){throw 'Download cancelled.'}
                    if($MaxBytes -and ($count+$bytes) -gt $MaxBytes){throw 'Download exceeds the declared archive size.'}
                    $dest.Write($buffer,0,$bytes)
                    $count+=$bytes
                    if($clock.ElapsedMilliseconds -ge 150){
                        [Console]::Error.WriteLine("@TRANSFER|$count|$size")
                        $clock.Restart()
                    }
                }
                if($cancel.WaitOne(0)){throw 'Download cancelled.'}
                if($size -ge 0 -and $size -ne $count){throw 'Download incomplete.'}
            }finally{$dest.Dispose();$stream.Dispose()}
        }finally{$response.Dispose()}
    }finally{
        [Console]::Error.WriteLine('@TRANSFER|done')
        $cancel.Dispose()
    }
}
