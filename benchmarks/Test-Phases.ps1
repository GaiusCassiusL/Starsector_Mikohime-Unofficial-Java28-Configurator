# Exercise the actual diagnostics JAR using game API fixtures, without launching Starsector.
param([Parameter(Mandatory)][string]$Jdk)
$ErrorActionPreference='Stop'
$lab=(Resolve-Path "$PSScriptRoot\..").Path
$jar=(Resolve-Path "$lab\src\build\dist\windows\mikohime\configurator\shared\java28\diagnostics.jar").Path
$area=(New-Item -ItemType Directory -Path "$lab\build\phase-test" -Force).FullName
Push-Location $area
try {
    # The overlay reads these API names through reflection. Changing a stub name can silently
    # test the missing-API fallback instead of the intended transition.
    @'
package org.lwjgl.opengl;
public class Display {
    public static boolean foreground=true;
    public static boolean isActive(){return foreground;}
    public static void tick(){mikohime.diagnostics.Telemetry.frame();}
}
'@ | Set-Content Display.java -Encoding ascii
    @'
package com.fs.starfarer.api;
import com.fs.starfarer.api.combat.CombatEngineAPI;
import com.fs.starfarer.api.campaign.SectorAPI;
public class Global {
    public enum State { TITLE, COMBAT, CAMPAIGN }
    public static State state=State.TITLE;
    public static boolean LOADING_SAVE,paused;
    public static State getCurrentState(){return state;}
    public static CombatEngineAPI getCombatEngine(){return ()->paused;}
    public static SectorAPI getSector(){return ()->paused;}
}
'@ | Set-Content Global.java -Encoding ascii
    'package com.fs.starfarer.api.combat; public interface CombatEngineAPI {boolean isPaused();}' | Set-Content CombatEngineAPI.java -Encoding ascii
    'package com.fs.starfarer.api.campaign; public interface SectorAPI {boolean isPaused();}' | Set-Content SectorAPI.java -Encoding ascii
    'package com.fs.starfarer.launcher; public class Launcher {public static void run(){org.lwjgl.opengl.Display.tick();org.lwjgl.opengl.Display.tick();}}' | Set-Content Launcher.java -Encoding ascii
    @'
package com.fs.starfarer;
import java.nio.file.*;
import java.util.*;
import jdk.jfr.*;
import jdk.jfr.consumer.*;
import org.lwjgl.opengl.Display;
import com.fs.starfarer.api.Global;
import com.fs.starfarer.launcher.Launcher;
public class BaseGameStateFixture {
    static void tick() throws Exception {
        Thread.sleep(230);
        Display.tick();
        Display.tick();
    }
    public static void main(String[] args) throws Exception {
        var file=Path.of("phases-"+UUID.randomUUID()+".jfr");
        var required=new HashSet<>(List.of("transition","launcher","menu","campaign","campaign paused","combat","combat paused","loading","background"));
        try(var rec=new Recording()){
            rec.enable("mikohime.Frame");rec.start();
            var thread=new Thread(Launcher::run);thread.start();thread.join();
            tick();
            Global.state=Global.State.CAMPAIGN;tick();
            Global.paused=true;tick();
            Global.state=Global.State.COMBAT;tick();
            Global.paused=false;tick();
            Global.LOADING_SAVE=true;tick();
            Display.foreground=false;tick();
            rec.stop();rec.dump(file);
        }
        for(var event:RecordingFile.readAllEvents(file)){
            if(!event.getEventType().getName().equals("mikohime.Frame"))continue;
            String phase=event.getString("phase");
            if(required.remove(phase))System.out.println("PASS "+phase);
        }
        if(!required.isEmpty())throw new AssertionError("Missing phases "+required);
    }
}
'@ | Set-Content BaseGameStateFixture.java -Encoding ascii
    & "$Jdk\bin\javac.exe" -proc:none -cp $jar -d . Display.java CombatEngineAPI.java SectorAPI.java Launcher.java Global.java BaseGameStateFixture.java
    if($LASTEXITCODE){throw 'Fixture compiler failed.'}
    & "$Jdk\bin\java.exe" -cp ".;$jar" com.fs.starfarer.BaseGameStateFixture
    if($LASTEXITCODE){throw 'Phase detection failed.'}
}finally{Pop-Location}
