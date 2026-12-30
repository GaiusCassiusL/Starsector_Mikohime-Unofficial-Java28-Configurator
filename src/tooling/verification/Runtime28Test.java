import java.nio.*;
import java.nio.file.*;
import org.lwjgl.MemoryUtil;
import org.lwjgl.openal.*;
import org.apache.logging.log4j.LogManager;
import org.apache.logging.log4j.core.async.AsyncLoggerContext;

/** Run with the generated argument file, replacing only the game's main class. */
class Runtime28Test {
    static void check(boolean ok, String message) {
        if (!ok) throw new AssertionError(message);
    }
    public static void main(String[] args) throws Exception {
        var ctx = LogManager.getContext(false);
        boolean async = args[0].equals("async");
        System.out.println("Context: " + ctx.getClass());
        check((ctx instanceof AsyncLoggerContext) == async, "wrong logger context");
        var logger = org.apache.log4j.Logger.getLogger("runtime-test");
        var path = Path.of(System.getProperty("com.fs.starfarer.settings.paths.logs"), "starsector.log");
        String token = "check-" + System.nanoTime() + "-";
        for (int i=0; i<2048; i++) logger.info(token + i);
        logger.error(token + "exception", new IllegalArgumentException("test-stack"));
        LogManager.shutdown();
        var lines = Files.readAllLines(path);
        var messages = lines.stream().filter(s -> s.contains(token)).toList();
        check(messages.size()==2049,"missing or duplicate messages: " + messages.size());
        for (int i=0;i<2048;i++) check(messages.get(i).endsWith(token+i),"out of order: "+i);
        check(lines.stream().anyMatch(s->s.contains("IllegalArgumentException: test-stack")), "no exception");
        ByteBuffer b=ByteBuffer.allocateDirect(64).order(ByteOrder.nativeOrder());
        long start=MemoryUtil.getAddress(b);
        check(start!=0 && MemoryUtil.getAddress(b.position(8))==start+8, "buffer offset");
        check(MemoryUtil.getAddress(b.asIntBuffer().position(2))==start+16,"typed offset");
        if (args.length > 1) {
            var display=Class.forName("org.lwjgl.opengl.Display",false,Runtime28Test.class.getClassLoader());
            check(display.getProtectionDomain().getCodeSource().getLocation().toString().contains("diagnostics.jar"),"overlay");
            var frame=Class.forName("mikohime.diagnostics.Telemetry").getMethod("frame");
            // Include one slow interval and a second thread so the report has a visible outlier
            // and can detect accidental mixing of independent frame clocks.
            for(int i=0;i<30;i++) { Thread.sleep(i==14 ? 55 : 5); frame.invoke(null); }
            var worker=new Thread(()->{
                try { for(int i=0;i<4;i++) frame.invoke(null); }
                catch(Exception e) { throw new AssertionError(e); }
            },"second-render");
            worker.start();
            worker.join();
            var telemetry=frame.getDeclaringClass();
            var event=telemetry.getMethod("beginWindow",String.class).invoke(null,"testCursor");
            telemetry.getMethod("endWindow",event.getClass()).invoke(null,event);
            for(String name:new String[]{"WindowsDisplay","LinuxDisplay"})
                Class.forName("org.lwjgl.opengl."+name,false,Runtime28Test.class.getClassLoader()).getDeclaredMethods();
            // Allow the one-second periodic JFR events to fire on fast hosts.
            Thread.sleep(1200);
            AL.create();
            try {
                int source=AL10.alGenSources();
                var ids=ByteBuffer.allocateDirect(8).order(ByteOrder.nativeOrder()).asIntBuffer();
                AL10.alGenBuffers(ids);
                for(int i=0;i<2;i++) AL10.alBufferData(ids.get(i),AL10.AL_FORMAT_MONO8,b,8000);
                AL10.alSourceQueueBuffers(source,ids);
                AL10.alDeleteSources(source);
                AL10.alDeleteBuffers(ids);
                check(AL10.alGetError()==AL10.AL_NO_ERROR,"OpenAL lifecycle");
            } finally { AL.destroy(); }
        }
        Files.writeString(Path.of("probe.passed"),args[0]);
        System.out.println("PASS: ordered logging, exception, shutdown, LWJGL offsets" + (args.length>1?", diagnostic overlay and OpenAL":""));
    }
}
