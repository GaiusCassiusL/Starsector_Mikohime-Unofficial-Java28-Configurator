param([switch]$UseBuiltTests)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$jdk=& "$PSScriptRoot\Test-Jdk.ps1"
$test=Join-Path $PSScriptRoot 'obj\Launch Test'
$core=Join-Path $test 'starsector-core'
$marker=Join-Path $test 'starsector.exe'
$runtime=Join-Path $test 'Test Java 28'
if(!(Test-Path -LiteralPath $test)){
    $null=New-Item -ItemType Directory -Path $core
    $null=New-Item -ItemType File -Path $marker
}
if((Get-Item -LiteralPath $marker).Length -ne 0){throw 'Not a launch fixture.'}
if(!(Test-Path -LiteralPath "$runtime\bin\javaw.exe")){
    & "$jdk\bin\jlink.exe" --add-modules java.base --output $runtime
    if($LASTEXITCODE){throw 'Test runtime build failed.'}
}
# Give the stand-in the real main class name so process detection sees the same launch target.
$src=Join-Path $test 'StarfarerLauncher.java'
@'
package com.fs.starfarer;
import java.nio.file.*;
public class StarfarerLauncher {
    public static void main(String[] args) throws Exception {
        if (System.getProperty("launchDirect")==null && System.getProperty("startRes")==null &&
                System.getProperty("startFS")==null && System.getProperty("startSound")==null) {
            Files.writeString(Path.of("launcher.txt"), System.getProperty("probe"));
            return;
        }
        if (!"true".equals(System.getProperty("launchDirect")) ||
                !System.getProperty("startRes","").matches("[0-9]+x[0-9]+") ||
                !System.getProperty("startFS","").matches("true|false") ||
                !System.getProperty("startSound","").matches("true|false")) {
            throw new AssertionError("Expected a direct game launch");
        }
        Files.writeString(Path.of("probe.txt"),System.getProperty("probe"));
        Files.writeString(Path.of("direct-"+ProcessHandle.current().pid()+".txt"),System.getProperty("startRes"));
        Thread.sleep(2000);
    }
}
'@ | Set-Content -LiteralPath $src -Encoding ascii
& "$jdk\bin\javac.exe" -d $core $src
if($LASTEXITCODE){throw 'Test class build failed.'}
& "$jdk\bin\javac.exe" -d obj ModBuild.java
if($LASTEXITCODE){throw 'Mod build fixture compilation failed.'}
foreach($name in 'Miko_Silent.bat','Miko_Rouge.bat','Miko_Simple.txt','starsector-core\probe.txt','starsector-core\launcher.txt'){
    $path=Join-Path $test $name
    if(Test-Path -LiteralPath $path){[IO.File]::Delete($path)}
}
if(!$UseBuiltTests){& .\Build.ps1 -TestBuild}
& .\bin\GuiTests.exe --launch | Out-Null
Copy-Item obj\test.log obj\launch.log -Force
Get-Content obj\launch.log
if((Get-Content obj\launch.log -Tail 1) -ne 'DONE'){throw 'Launch test failed.'}
