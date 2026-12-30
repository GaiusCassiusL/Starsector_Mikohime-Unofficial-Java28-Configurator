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
    // EventType follows recording enable/disable changes without allocating an event per call.
    private static final EventType frames=EventType.getEventType(Frame.class);
    private static final EventType sounds=EventType.getEventType(Audio.class);
    private static final EventType windows=EventType.getEventType(Window.class);
    public static Window beginWindow(String operation) {
        if(!windows.isEnabled()) return null;
        var event=new Window();
        event.operation=operation;
        event.begin();
        return event;
    }
    public static void endWindow(Window event) { if(event!=null) event.commit(); }

    static final class Clock implements java.util.function.Consumer<StackWalker.StackFrame> {
        boolean display, game, launcher, loading;
        public void accept(StackWalker.StackFrame f) {
            String c=f.getClassName();
            display|=c.equals("org.lwjgl.opengl.Display");
            launcher|=c.startsWith("com.fs.starfarer.launcher.");
            loading|=c.startsWith("com.fs.starfarer.loading.")||c.contains("ResourceLoaderState");
            game|=c.startsWith("com.fs.starfarer.BaseGameState")||c.startsWith("com.fs.starfarer.combat.");
        }
        long previous, cpu=-1, nextCheck;
        String phase="unknown";
    }
    private static final ThreadLocal<Clock> clocks=ThreadLocal.withInitial(Clock::new);
    private static final java.lang.management.ThreadMXBean threads=java.lang.management.ManagementFactory.getThreadMXBean();

    // Sample phase on the render thread. Avoid initializing the game API in the launcher.
    private static final StackWalker walker=StackWalker.getInstance();
    private static final class GameApi {
        static java.lang.reflect.Method lookup(String owner,String name) {
            try { return Class.forName("com.fs.starfarer.api."+owner,false,Telemetry.class.getClassLoader()).getMethod(name); }
            catch(ReflectiveOperationException|LinkageError|RuntimeException ex) { return null; }
        }
        static java.lang.reflect.Field loading() {
            try { return Class.forName("com.fs.starfarer.api.Global",false,Telemetry.class.getClassLoader()).getField("LOADING_SAVE"); }
            catch(ReflectiveOperationException|LinkageError|RuntimeException ex) { return null; }
        }
        static final java.lang.reflect.Field loading=loading();
        static final java.lang.reflect.Method state=lookup("Global","getCurrentState"),
            combat=lookup("Global","getCombatEngine"), sector=lookup("Global","getSector"),
            combatPaused=lookup("combat.CombatEngineAPI","isPaused"), campaignPaused=lookup("campaign.SectorAPI","isPaused");
    }
    private static String phase(Clock clock) {
        try {
            clock.display=clock.game=clock.launcher=clock.loading=false;
            walker.forEach(clock);
            if(clock.display&&!org.lwjgl.opengl.Display.isActive()) return "background";
            if(clock.loading) return "loading";
            if(!clock.game) return clock.launcher?"launcher":"unknown";
            if(GameApi.loading!=null&&GameApi.loading.getBoolean(null)) return "loading";
            if(GameApi.state==null) return "unknown";
            Object state=GameApi.state.invoke(null);
            if(!(state instanceof Enum<?> current)) return "unknown";
            String name=current.name();
            if("TITLE".equals(name)) return "menu";
            boolean combat="COMBAT".equals(name);
            if(!combat&&!"CAMPAIGN".equals(name)) return "unknown";
            String scene=combat?"combat":"campaign";
            try {
                var getter=combat?GameApi.combat:GameApi.sector;
                var paused=combat?GameApi.combatPaused:GameApi.campaignPaused;
                if(getter!=null&&paused!=null) {
                    Object engine=getter.invoke(null);
                    if(engine!=null) return Boolean.TRUE.equals(paused.invoke(engine))?scene+" paused":scene;
                }
            } catch(ReflectiveOperationException ignored) {}
            return scene+" (pause unknown)";
        } catch(ReflectiveOperationException|LinkageError|RuntimeException ignored) { return "unknown"; }
    }
    public static void frame() {
        var clock=clocks.get();
        if(!frames.isEnabled()) { clock.previous=0; return; }
        long now=System.nanoTime();
        long cpu=threads.isCurrentThreadCpuTimeSupported()?threads.getCurrentThreadCpuTime():-1;
        String before=clock.phase;
        // Phase detection consults the game API. Sample it less often than frame timing
        // and mark a change as a transition so neither phase inherits the whole interval.
        if(clock.previous==0||now-clock.nextCheck>=0) {
            clock.phase=phase(clock);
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
        if(!sounds.isEnabled()) return;
        var e = new Audio();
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
    // Absolute reads leave the caller's buffer position intact for the OpenAL operation.
    private static void each(IntBuffer ids, java.util.function.IntConsumer fn) {
        if(!sounds.isEnabled()) return;
        for(int i=ids.position(); i<ids.limit(); i++) fn.accept(ids.get(i));
    }
    public static void alGenSources(IntBuffer ids) { each(ids,Telemetry::alGenSources); }
    public static void alDeleteSources(IntBuffer ids) { each(ids,Telemetry::alDeleteSources); }
    public static void alGenBuffers(IntBuffer ids) { each(ids,Telemetry::alGenBuffers); }
    public static void alDeleteBuffers(IntBuffer ids) { each(ids,Telemetry::alDeleteBuffers); }
    public static void alSourceQueueBuffers(int s,IntBuffer ids) { if(sounds.isEnabled()) each(ids,b->alSourceQueueBuffers(s,b)); }
    public static void alSourceUnqueueBuffers(int s,IntBuffer ids) { if(sounds.isEnabled()) each(ids,b->alSourceUnqueueBuffers(s,b)); }
}
