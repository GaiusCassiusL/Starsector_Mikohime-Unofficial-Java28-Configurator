param([string]$Package,[string]$AfapZip,[string]$Game,[string]$Jdk)
$ErrorActionPreference='Stop'
$base=Join-Path $env:TEMP ('MikoRC1-'+[guid]::NewGuid())
[IO.Compression.ZipFile]::ExtractToDirectory($Package,$base)
Set-Location $base
$base
$null=New-Item -ItemType Directory starsector-core,mods
$null=New-Item -ItemType File starsector.exe
Copy-Item "$Game/starsector-core/fr.jar" starsector-core
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File mikohime/configurator/windows/AFAP.ps1 -Action Import -Archive $AfapZip
if($LASTEXITCODE){throw 'Import failed'}
Rename-Item mods/AFAP AFAP-0.4.2
$null=New-Item -ItemType Directory mods/AFAP-0.4.2/cache
'{"enabledMods":["afap"]}'|Set-Content mods/enabled_mods.json -Encoding ascii
$env:MIKO_JAVA=$Jdk
$env:MIKO_HEAP_MIB='2048'
$env:MIKO_FAST_RENDERING='1'
$env:MIKO_ASYNC='0'
$env:MIKO_AFAP_FOLDER=''
$agent='mods/AFAP-0.4.2/agent/AFAPAgent.jar'
@"
import io.github.cyrrp.afap.*;
import java.nio.file.*;
public class TestProfile {
 public static void main(String[] args)throws Exception {
   var g=Path.of("..").toRealPath();
   var mod=g.resolve("mods/AFAP-0.4.2");
   var cfg=new AfapConfig(mod,g,mod.resolve("cache"),1,true,false,false,false);
   System.out.println(ProfileStore.fingerprint(cfg));
   System.gc();
 }
}
"@|Set-Content TestProfile.java

& "$Jdk/bin/javac.exe" -cp $agent TestProfile.java
if($LASTEXITCODE){throw 'compile'}
function Generate($mode){
    $env:MIKO_AFAP=$mode
    & cmd.exe /d /c 'Configure_Me.cmd --non-interactive' > setup.log
    if($LASTEXITCODE){Get-Content setup.log -Tail 12;throw 'Generation failed'}
    $lines=Get-Content Miko_Simple.txt
    $rotation=if($mode -eq '0'){1}else{0}
    if(@($lines -match 'AFAPAgent.jar').Count -ne (1-$rotation)){throw 'AFAP selection'}
    $script:logArg="-Xlog:gc=info:file=miko-heap.log:uptime:filecount=2,filesize=1M"
    if($script:logArg -notin $lines){throw 'Rotation policy'}
    $expected=[int]($Jdk -match 'Miko[\\/]*$')
    if(@($lines -ceq '-XX:+AllowUnverifiedAgentClasses').Count -ne $expected){throw 'Incorrect agent flag for selected JDK'}
    "PASS mode $mode $script:logArg"
}
function Get-ProfileKey {
    Push-Location starsector-core
    try{
        $key=& "$Jdk/bin/java.exe" --add-exports=java.base/jdk.internal.misc=ALL-UNNAMED $script:logArg -cp "../$agent;.." TestProfile
        if($LASTEXITCODE -or $key -notmatch '^[a-f0-9]{64}$'){throw 'Profile probe failed'}
        $key
    }finally{Pop-Location}
}
# Start with a launcher that names the previous folder. The new folder must yield a stable cache key.
'"-javaagent:../mods/AFAP-0.4.1/agent/AFAPAgent.jar"' |Set-Content Miko_Simple.txt
Generate auto
if(!(Select-String -SimpleMatch 'AFAP-0.4.2/agent/AFAPAgent.jar' Miko_Simple.txt)){throw 'Stale path'}
$first=Get-ProfileKey
$second=Get-ProfileKey
$third=Get-ProfileKey
if($first -ne $second -or $first -ne $third -or !(Test-Path starsector-core/miko-heap.log.0) -or !(Test-Path starsector-core/miko-heap.log.1)){throw 'Fingerprint changed or missing log rotation'}
"PASS AFAP 0.4.2 path upgrade, three matching profiles and two rotated logs $first"
Generate 0
'PASS disabled'
