package mikohime.diagnostics;

import java.nio.Buffer;
import java.nio.IntBuffer;
import jdk.jfr.*;

/** Events describe API calls, not necessarily successful native allocations.
 * Do not call alGetError here: it would consume the application's error state. */
public final class Telemetry {
    @Name("mikohime.Frame") @StackTrace(false)
    static class Frame extends Event { @Timespan long interval; @Timespan long cpu; String phase; }
    @Name("mikohime.Audio") @StackTrace(false)
    static class Audio extends Event { String action; int context; int source; int buffer; long bytes; }

    @Name("mikohime.Window") @StackTrace(false)
    public static class Window extends Event { String operation; }
    public static Window beginWindow(String operation) {
        var event=new Window();
        event.operation=operation;
        event.begin();
        return event;
    }
    public static void endWindow(Window event) { event.commit(); }

    static final class Clock {
        long previous, cpu=-1, nextCheck;
        String phase="unknown";
    }
    private static final ThreadLocal<Clock> clocks=ThreadLocal.withInitial(Clock::new);
    private static final java.lang.management.ThreadMXBean threads=java.lang.management.ManagementFactory.getThreadMXBean();

    // Sample phase on the render thread. Avoid initializing the game API in the launcher.
    private static String phase() {
        boolean display=false, game=false, launcher=false, loading=false;
        for(var f:Thread.currentThread().getStackTrace()) {
            String c=f.getClassName();
            display|=c.equals("org.lwjgl.opengl.Display");
            launcher|=c.startsWith("com.fs.starfarer.launcher.");
            loading|=c.startsWith("com.fs.starfarer.loading.")||c.contains("ResourceLoaderState");
            game|=c.startsWith("com.fs.starfarer.BaseGameState")||c.startsWith("com.fs.starfarer.combat.");
        }
        try {
            if(display&&!org.lwjgl.opengl.Display.isActive()) return "background";
            if(loading) return "loading";
            if(!game) return launcher?"launcher":"unknown";
            var global=Class.forName("com.fs.starfarer.api.Global");
            try {
                if(global.getField("LOADING_SAVE").getBoolean(null)) return "loading";
            } catch(NoSuchFieldException ignored) {}
            Object state=global.getMethod("getCurrentState").invoke(null);
            if(!(state instanceof Enum<?> current)) return "unknown";
            String name=current.name();
            if("TITLE".equals(name)) return "menu";
            boolean combat="COMBAT".equals(name);
            if(!combat&&!"CAMPAIGN".equals(name)) return "unknown";
            String scene=combat?"combat":"campaign";
            try {
                Object engine=global.getMethod(combat?"getCombatEngine":"getSector").invoke(null);
                var api=Class.forName("com.fs.starfarer.api."+(combat?"combat.CombatEngineAPI":"campaign.SectorAPI"));
                if(engine!=null) return Boolean.TRUE.equals(api.getMethod("isPaused").invoke(engine))?scene+" paused":scene;
            } catch(ReflectiveOperationException ignored) {}
            return scene+" (pause unknown)";
        } catch(ReflectiveOperationException|LinkageError|RuntimeException ignored) { return "unknown"; }
    }
    public static void frame() {
        var clock=clocks.get();
        long now=System.nanoTime();
        long cpu=threads.isCurrentThreadCpuTimeSupported()?threads.getCurrentThreadCpuTime():-1;
        String before=clock.phase;
        if(clock.previous==0||now-clock.nextCheck>=0) {
            clock.phase=phase();
            clock.nextCheck=now+200_000_000L;
        }
        if(clock.previous!=0&&now>clock.previous) {
            var e=new Frame();
            e.interval=now-clock.previous;
            e.cpu=cpu<0||clock.cpu<0?-1:cpu-clock.cpu;
            e.phase=before.equals(clock.phase)?clock.phase:"transition";
            e.commit();
        }
        clock.previous=now;
        clock.cpu=cpu;
    }
    private static void audio(String action, int source, int buffer, long bytes) {
        var e = new Audio();
        if (!e.isEnabled()) return;
        e.context = System.identityHashCode(org.lwjgl.openal.ALC10.alcGetCurrentContext());
        e.action = action;
        e.source = source;
        e.buffer = buffer;
        e.bytes = bytes;
        e.commit();
    }
    public static void alGenSources(int id) { audio("source+",id,0,0); }
    public static void alDeleteSources(int id) { audio("source-",id,0,0); }
    public static void alGenBuffers(int id) { audio("buffer+",0,id,0); }
    public static void alDeleteBuffers(int id) { audio("buffer-",0,id,0); }
    public static void alSourceQueueBuffers(int s,int b) { audio("queue",s,b,0); }
    public static void alSourceUnqueueBuffers(int s,int b) { audio("unqueue",s,b,0); }
    public static void alSourcei(int s,int key,int b) { if(key==0x1009) audio("attach",s,b,0); }
    public static void alBufferData(int b,Buffer data,int scale) {
        audio("upload",0,b,(long)data.remaining()*scale);
    }
    private static void each(IntBuffer ids, java.util.function.IntConsumer fn) {
        for(int i=ids.position(); i<ids.limit(); i++) fn.accept(ids.get(i));
    }
    public static void alGenSources(IntBuffer ids) { each(ids,Telemetry::alGenSources); }
    public static void alDeleteSources(IntBuffer ids) { each(ids,Telemetry::alDeleteSources); }
    public static void alGenBuffers(IntBuffer ids) { each(ids,Telemetry::alGenBuffers); }
    public static void alDeleteBuffers(IntBuffer ids) { each(ids,Telemetry::alDeleteBuffers); }
    public static void alSourceQueueBuffers(int s,IntBuffer ids) { each(ids,b->alSourceQueueBuffers(s,b)); }
    public static void alSourceUnqueueBuffers(int s,IntBuffer ids) { each(ids,b->alSourceUnqueueBuffers(s,b)); }
}
