param([Parameter(Mandatory)][string]$Before,[Parameter(Mandatory)][string]$Jdk)
$ErrorActionPreference='Stop'
$lab=(Resolve-Path "$PSScriptRoot\..").Path
$area=(New-Item -ItemType Directory -Path "$lab\build\telemetry" -Force).FullName
Push-Location $area
try {
    'package org.lwjgl.opengl; public class Display {public static boolean isActive(){return true;}}' | Set-Content Display.java -Encoding ascii
    'package org.lwjgl.openal; public class ALC10 {public static Object alcGetCurrentContext(){return ALC10.class;}}' | Set-Content ALC10.java -Encoding ascii
    # Compile each implementation with identical display and audio stubs and run it in its own JVM.
    foreach($version in 'old','new'){
        $source=if($version -eq 'old'){$Before}else{$lab}
        & "$Jdk\bin\javac.exe" -proc:none -d $version Display.java ALC10.java "$source\src\java28\Telemetry.java" "$PSScriptRoot\TelemetryBench.java"
        if($LASTEXITCODE){throw 'Java test compilation failed.'}
        Write-Output $version
        & "$Jdk\bin\java.exe" -Xms128m -Xmx128m -cp $version TelemetryBench ($version+"-"+[guid]::NewGuid().ToString("N"))
        if($LASTEXITCODE){throw 'Telemetry test failed.'}
    }
}finally{Pop-Location}
