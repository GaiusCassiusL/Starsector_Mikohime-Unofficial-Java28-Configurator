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
import jdk.jfr.*;
class StarfarerLauncher {
    static void actionPerformed() throws Exception {Thread t=new Thread(()->{});t.start();t.join();}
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
    public static void main(String[] args) throws Exception {
        if (args.length>0) StarfarerLauncher.actionPerformed();
        frame("loading",1000000);
        for(int i=0;i<100;i++){
            frame("combat",12000000);
            frame("campaign",18000000);
            frame("combat paused",200000000);
        }
        System.gc();
        Thread.sleep(250);
        if (args.length>0) {TitleScreenState.enter();frame("menu",1000000);}
    }
}
'@ | Set-Content -LiteralPath "$game\SampleSession.java" -Encoding ascii
& "$jdk\bin\javac.exe" -d $core "$game\SampleSession.java"
if($LASTEXITCODE){throw 'Cannot build test event source'}
$session=New-Item -ItemType Directory -Path (Join-Path $core ('session-'+[guid]::NewGuid().ToString('N')))
Push-Location $session.FullName
try{
    & "$runtime\bin\java.exe" -Xmx256m '-XX:+UseG1GC' '-XX:+ExplicitGCInvokesConcurrent' '-XX:MaxGCPauseMillis=20' '-XX:StartFlightRecording=settings=profile,filename=tuned test.jfr,dumponexit=true' -cp .. SampleSession title
    if($LASTEXITCODE){throw 'Cannot record test session'}
    & "$runtime\bin\java.exe" -Xmx256m '-XX:+UseZGC' '-XX:StartFlightRecording=settings=profile,filename=incomplete.jfr,dumponexit=true' -cp .. SampleSession
    if($LASTEXITCODE){throw 'Cannot record partial session'}
    Set-Content -LiteralPath 'broken.jfr' -Value 'invalid'
}finally{Pop-Location}
if(!$UseBuiltTests){& .\Build.ps1 -TestBuild}
& .\bin\GuiTests.exe --perf $session.Name | Out-Null
Copy-Item obj\test.log obj\perf.log -Force
Get-Content obj\perf.log
if((Get-Content obj\perf.log -Tail 1) -ne 'DONE'){throw 'Perf tests failed.'}
