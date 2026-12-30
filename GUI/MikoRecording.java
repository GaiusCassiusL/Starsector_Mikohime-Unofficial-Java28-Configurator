import java.nio.file.Path;
import java.time.Duration;
import java.time.Instant;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Locale;
import jdk.jfr.consumer.RecordedEvent;
import jdk.jfr.consumer.RecordingFile;

// Local, read-only summary. The thread-start markers and background CPU check
// follow the approach in the contributor's LoadProfile.java.
public final class MikoRecording {
    // Older files keep their recorded identity even though new launchers
    // cannot select the old 20 ms preset.
    static String collectorName(RecordedEvent event) {
        if (!event.hasField("youngCollector") || !event.hasField("oldCollector")) return "Unknown";
        String names = event.getString("youngCollector")+" "+event.getString("oldCollector");
        if (names.contains("G1"))
            return event.hasField("isExplicitGCConcurrent") && event.hasField("pauseTarget") &&
                event.getBoolean("isExplicitGCConcurrent") && event.getDuration("pauseTarget").equals(Duration.ofMillis(20))
                ? "G1 (legacy tuning)" : "G1";
        if (names.contains("Shenandoah")) return "Shenandoah";
        if (names.contains("ZGC") || names.contains("ZYoung") || names.contains("ZOld")) return "ZGC";
        return "Unknown";
    }
    private static Instant earlier(Instant a, Instant b) {
        return a == null || b.isBefore(a) ? b : a;
    }
    // With fewer than 100 intervals the nearest-rank P99 is just the maximum.
    private static String p99(List<Long> intervals) {
        if (intervals.size() < 100) return "—";
        Collections.sort(intervals);
        return String.format(Locale.ROOT, "%.2f ms", intervals.get((intervals.size()*99-1)/100) / 1e6);
    }
    public static void main(String[] args) throws Exception {
        String collector = "Unknown";
        var combat = new ArrayList<Long>();
        var campaign = new ArrayList<Long>();
        Instant launch = null, title = null, loadingFrame = null, menuFrame = null;
        double peakMs = -1, cpuSum = 0;
        int samples = 0;
        boolean lost = false;
        try (var input = new RecordingFile(Path.of(args[0]))) {
            while (input.hasMoreEvents()) {
                RecordedEvent e = input.readEvent();
                Instant time = e.getStartTime();
                switch(e.getEventType().getName()) {
                    case "jdk.GCConfiguration" -> collector = collectorName(e);
                    case "jdk.GarbageCollection" -> peakMs = Math.max(peakMs,e.getDuration("longestPause").toNanos()/1e6);
                    case "jdk.CPULoad" -> {
                        double other = e.getFloat("machineTotal")-e.getFloat("jvmUser")-e.getFloat("jvmSystem");
                        if (Double.isFinite(other)) {cpuSum += other; samples++;}
                    }
                    case "jdk.DataLoss" -> lost = true;
                    case "jdk.ThreadStart" -> {
                        if (e.getStackTrace() == null) continue;
                        for (var frame : e.getStackTrace().getFrames()) {
                            var method = frame.getMethod();
                            if (method == null) continue;
                            String cls = method.getType().getName();
                            if (cls.endsWith("StarfarerLauncher") && method.getName().equals("actionPerformed"))
                                launch = earlier(launch,time);
                            if (cls.endsWith("TitleScreenState")) title = earlier(title,time);
                        }
                    }
                    // General JFR files may lack Mikohime events. Use only frames that identify their phase.
                    case "mikohime.Frame" -> {
                        if (!e.hasField("phase")) continue;
                        String phase = e.getString("phase");
                        long ns = e.getLong("interval");
                        if (ns <= 0) continue;
                        if ("loading".equals(phase)) loadingFrame = earlier(loadingFrame,time);
                        if ("menu".equals(phase)) menuFrame = earlier(menuFrame,time);
                        if ("combat".equals(phase)) combat.add(ns);
                        if ("campaign".equals(phase)) campaign.add(ns);
                    }
                }
            }
        }
        boolean fallback = launch == null || title == null;
        if (fallback) {launch = loadingFrame; title = menuFrame;}
        String load = "—";
        if (launch != null && title != null && launch.isBefore(title))
            load = String.format(Locale.ROOT,"%.2f s (%s)", Duration.between(launch,title).toNanos()/1e9,
                    fallback ? "frames" : "thread");
        double other = samples == 0 ? -1 : Math.max(0,cpuSum*100/samples);
        String cpu = samples == 0 ? "—" : String.format(Locale.ROOT,"%.1f%%",other);
        String peak = peakMs < 0 ? "—" : String.format(Locale.ROOT,"%.3f ms",peakMs);
        String line = String.join("|","MIKO_JFR",collector,load,peak,p99(combat),p99(campaign),cpu,
                other > 25 ? "High background CPU" : "",lost ? "Recording lost events" : "");
        System.out.write((line+"\n").getBytes(java.nio.charset.StandardCharsets.UTF_8));
    }
}
