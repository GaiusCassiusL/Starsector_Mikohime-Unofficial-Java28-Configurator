param([string]$Jre17,[switch]$UseBuiltTests)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$jdk=& "$PSScriptRoot\Test-Jdk.ps1"
$game=Join-Path $PSScriptRoot 'obj\Perf Test'
$core=Join-Path $game 'starsector-core'
$runtime=Join-Path $game 'Test Java 28'
$marker=Join-Path $game 'starsector.exe'
if(!(Test-Path -LiteralPath $game)){
    $null=New-Item -ItemType Directory -Path $core
    $null=New-Item -ItemType File -Path $marker
}
if((Get-Item -LiteralPath $marker).Length -ne 0){throw 'Expected an isolated perf fixture.'}
if($Jre17 -and !(Test-Path -LiteralPath "$game\Test Java 17")){
    Copy-Item -LiteralPath $Jre17 -Destination "$game\Test Java 17" -Recurse
}
if(!(Test-Path -LiteralPath "$runtime\bin\java.exe")){
    & "$jdk\bin\jlink.exe" --add-modules java.base,jdk.jfr --output $runtime
    if($LASTEXITCODE){throw 'Cannot build local test runtime'}
}
@'
package testmod;
public class ExamplePlugin {
    static volatile long value;
    public static void onApplicationLoad(){
        long end=System.nanoTime()+850000000L;
        while(System.nanoTime()<end){
            for(int i=0;i<30000;i++)value=value*31+i;
        }
    }
}
'@ | Set-Content -LiteralPath "$game\ExamplePlugin.java" -Encoding ascii
@'
import jdk.jfr.*;
class StarfarerLauncher {
    static void actionPerformed() throws Exception {Thread t=new Thread(SampleSession::play,"Game");t.start();t.join();}
}
class TitleScreenState {
    static void enter() throws Exception {Thread t=new Thread(()->{});t.start();t.join();}
}
class SampleSession {
    @Name("mikohime.Frame") @StackTrace(false)
    static class Frame extends Event { long interval; String phase; }
    static void frame(String phase,long ns){
        Frame f=new Frame();f.phase=phase;f.interval=ns;f.commit();
    }
    static boolean title;
    static void play(){
        frame("loading",1000000);
        if(title)testmod.ExamplePlugin.onApplicationLoad();
        for(int i=0;i<100;i++){
            frame("combat",12000000);
            frame("campaign",18000000);
            frame("combat paused",200000000);
        }
        System.gc();
        try{
            Thread.sleep(250);
            if (title) {TitleScreenState.enter();frame("menu",1000000);}
        }catch(Exception ex){throw new RuntimeException(ex);}
    }
    public static void main(String[] args) throws Exception {
        if(args.length>0 && args[0].equals("before")){
            try(Recording recording=new Recording()){
                recording.enable(Frame.class);
                recording.enable("jdk.GarbageCollection");
                recording.enable("jdk.GCHeapSummary");
                recording.enable("jdk.ExceptionStatistics").withPeriod(java.time.Duration.ofMillis(50));
                recording.start();
                for(int i=0;i<2000;i++)try{throw new Exception();}catch(Exception ignored){}
                System.gc();Thread.sleep(200);
                frame("loading",1000000);Thread.sleep(300);
                for(int i=0;i<17;i++)try{throw new Exception();}catch(Exception ignored){}
                Thread.sleep(300);frame("menu",1000000);
                recording.stop();recording.dump(java.nio.file.Path.of(args[1]));
            }
            return;
        }
        title=args.length>0;
        if(title)StarfarerLauncher.actionPerformed();else play();
    }
}
'@ | Set-Content -LiteralPath "$game\SampleSession.java" -Encoding ascii
& "$jdk\bin\javac.exe" -d $core "$game\SampleSession.java" "$game\ExamplePlugin.java"
if($LASTEXITCODE){throw 'Cannot build test event source'}
# Keep complete, partial and corrupt recordings together so discovery and per-file errors are exercised.
$session=New-Item -ItemType Directory -Path (Join-Path $core ('session-'+[guid]::NewGuid().ToString('N')))
Push-Location $session.FullName
try{
    & "$runtime\bin\java.exe" -Xmx256m '-XX:+UseG1GC' '-XX:+ExplicitGCInvokesConcurrent' '-XX:MaxGCPauseMillis=20' '-XX:StartFlightRecording=settings=profile,filename=tuned test.jfr,dumponexit=true' -cp .. SampleSession title
    if($LASTEXITCODE){throw 'Cannot record test session'}
    & "$runtime\bin\java.exe" -Xmx256m '-XX:+UseZGC' '-XX:StartFlightRecording=settings=profile,filename=incomplete.jfr,dumponexit=true' -cp .. SampleSession
    if($LASTEXITCODE){throw 'Cannot record partial session'}
    Set-Content -LiteralPath 'broken.jfr' -Value 'invalid'
    $early=Join-Path $PSScriptRoot "obj\$($session.Name) before.jfr"
    & "$runtime\bin\java.exe" -Xmx256m '-XX:+UseG1GC' -cp .. SampleSession before $early
    if($LASTEXITCODE){throw 'Cannot record pre-loading GC session'}
    # A normal JVM recording outside the game folder, without any Mikohime events.
    $plain=Join-Path $PSScriptRoot "obj\$($session.Name) plain.JFR"
    $reader=if($Jre17){"$game\Test Java 17\bin\java.exe"}else{"$runtime\bin\java.exe"}
    & $reader -Xmx128m '-XX:+UseG1GC' "-XX:StartFlightRecording=settings=profile,filename=$plain,dumponexit=true" -version
    if($LASTEXITCODE -or !(Test-Path -LiteralPath $plain)){throw 'Cannot record a plain Java session'}
}finally{Pop-Location}
if(!$UseBuiltTests){& .\Build.ps1 -TestBuild}
& .\bin\GuiTests.exe --perf $session.Name | Out-Null
Copy-Item obj\test.log obj\perf.log -Force
Get-Content obj\perf.log
if((Get-Content obj\perf.log -Tail 1) -ne 'DONE'){throw 'Perf tests failed.'}
