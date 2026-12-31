import java.lang.management.ManagementFactory;
import java.nio.file.Path;
import java.util.*;
import jdk.jfr.Recording;
import jdk.jfr.consumer.RecordingFile;
import mikohime.diagnostics.Telemetry;

// Use a fixed sequence with a real JFR session, but no game or audio device.
class TelemetryBench {
    static final com.sun.management.ThreadMXBean bean=(com.sun.management.ThreadMXBean)ManagementFactory.getThreadMXBean();
    static long bytes() { return bean.getThreadAllocatedBytes(Thread.currentThread().threadId()); }
    static void tick() {
        Telemetry.frame();
        Telemetry.alGenSources(1);
        Telemetry.endWindow(Telemetry.beginWindow("test"));
    }
    static void timed(int n) {
        long allocated=bytes(),t=System.nanoTime();
        for(int i=0;i<n;i++)tick();
        double ns=(System.nanoTime()-t)/(double)n, per=(bytes()-allocated)/(double)n;
        System.out.printf(Locale.ROOT,"%.2f ns/iteration %.2f bytes/iteration%n",ns,per);
    }
    static void record(Path file) throws Exception {
        final int n=2000;
        try(var recording=new Recording()){
            for(String name:List.of("mikohime.Frame","mikohime.Audio","mikohime.Window"))recording.enable(name).withoutStackTrace();
            recording.start();
            for(int i=0;i<n;i++)tick();
            recording.stop();
            recording.dump(file);
        }
        Map<String,Integer> counts=new TreeMap<>();
        for(var e:RecordingFile.readAllEvents(file)){
            String name=e.getEventType().getName();
            if(name.startsWith("mikohime."))counts.merge(name,1,Integer::sum);
        }
        System.out.println(counts);
        if(counts.get("mikohime.Frame")<n-1||counts.get("mikohime.Frame")>n||
            counts.get("mikohime.Audio")!=n||counts.get("mikohime.Window")!=n)throw new AssertionError(counts);
    }
    public static void main(String[] args) throws Exception {
        for(int i=0;i<100000;i++)tick();
        for(int i=0;i<5;i++)timed(500000);
        // Restart recording in the same JVM to exercise event enablement after a session ends.
        record(Path.of(args[0]+".jfr"));
        for(int i=0;i<1000;i++)tick();
        record(Path.of(args[0]+"-restart.jfr"));
    }
}
