import jdk.jfr.consumer.RecordedClass;
import jdk.jfr.consumer.RecordedEvent;
import jdk.jfr.consumer.RecordedFrame;
import jdk.jfr.consumer.RecordedMethod;
import jdk.jfr.consumer.RecordedStackTrace;
import jdk.jfr.consumer.RecordedThread;
import jdk.jfr.consumer.RecordingFile;

import java.io.PrintWriter;
import java.io.StringWriter;
import java.nio.charset.StandardCharsets;
import java.nio.file.Path;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.*;

/**
 * Adapted from the contributed LoadProfile.java. One process analyzes one
 * local recording. Persistence, grouping and comparisons belong to the GUI.
 */
public class LoadProfile {
    static void field(String name, String value) {
        if (value != null && !value.isBlank()) {
            String encoded = Base64.getEncoder().encodeToString(value.getBytes(StandardCharsets.UTF_8));
            System.out.println("PROFILE\t" + name + "\t" + encoded);
        }
    }
    public static void main(String[] args) throws Exception {
        Locale.setDefault(Locale.ROOT);
        Run run = new Run(Path.of(args[0]));
        // Find phase boundaries before attributing samples. Events from different threads
        // can appear in file order after the milestone they precede.
        run.findMilestones();
        if (run.gameStart == null) {
            field("error", "No Starsector startup markers. Open this recording in Diagnostics for a general JFR report.");
            return;
        }
        run.findFirstPlugin();
        run.collect();
        run.finish();
        run.summary().forEach(LoadProfile::field);
        run.print();
        run.flushReport();
        int n = 0;
        Map<String,Integer> totals = new HashMap<>();
        run.plugins.forEach((plugin,routes) -> totals.put(plugin, routes.values().stream().mapToInt(Integer::intValue).sum()));
        int total = totals.values().stream().mapToInt(Integer::intValue).sum();
        field("pluginSamples", Integer.toString(total));
        for (var entry : Run.top(totals, totals.size())) {
            field("plugin" + n, entry.getKey());
            field("count" + n, entry.getValue().toString());
            n++;
        }
    }
}

class Run {

    static final String[] PHASES = {"before specs", "specs", "textures/sounds", "mod onApplicationLoad", "after title"};

    final Path file;
    String build = "?", loaderProperty, loaderArgument;
    boolean inProcessRecording, frameMarkers;
    Instant recordingStart, recordingEnd;
    Instant gameStart, scriptStoreStart, streamerStart, firstPlugin, titleScreen;
    Instant rulesFirst, rulesLast, soundFirst, soundLast, scriptStoreLast;
    Instant loadingFrame, menuFrame;
    String collector = "";
    String frameThread;
    boolean lost;
    final Set<String> pluginPackages = new HashSet<>(Set.of("com.tidal."));
    final Map<String,Boolean> pluginClasses = new HashMap<>();
    final List<RecordedEvent> exceptionSamples = new ArrayList<>();
    String gameThread, streamerThread, scriptStoreThread;
    final Set<String> streamerThreads = new LinkedHashSet<>();

    final Map<String, Double> gameSleeps = new HashMap<>();
    double gameParkOnScriptStore, gameParkOther, waitOnL;

    final Map<String, Integer>[] gameJava = newMaps();
    final Map<String, Integer>[] gameNative = newMaps();
    final Map<String, Integer> streamer = new HashMap<>();
    final Map<String, Integer> sound = new HashMap<>();
    final Set<String> soundThreads = new HashSet<>();
    final Map<String, Integer> scriptStore = new HashMap<>();
    final Map<String, Map<String, Integer>> plugins = new HashMap<>();
    final Map<String, Integer> specLoaders = new HashMap<>();
    final Map<String, Integer> threadCpu = new HashMap<>();
    int loadingSamples;

    final Map<String, Integer> myThreads = new HashMap<>();
    final Map<String, Integer> myMethods = new HashMap<>();
    final Map<String, Integer> myself = new HashMap<>();
    final int[] mineByPhase = new int[5];
    final int[] gameByPhase = new int[5];
    int mySamples;
    final Map<String, Double> myAllocations = new HashMap<>();
    final Map<String, Double> calleeAllocation = new HashMap<>();

    long previousThrowables = -1;
    int loadingCounters;
    final long[] throwablesByPhase = new long[5];
    final TreeMap<Long, Long> throwablesBySecond = new TreeMap<>();
    final Map<Long, String> gameActivityBySecond = new HashMap<>();
    final Set<Long> janinoSeconds = new HashSet<>();

    final Map<String, Map<String, Duration>> locks = new HashMap<>();

    final Map<String, Double> allocationByClass = new HashMap<>();
    final Map<String, Double> byteArraySites = new HashMap<>();
    double allocationTotal;

    int gcCount;
    Duration gcPauses = Duration.ZERO, gcLongestPause = Duration.ZERO;
    long heapUsedMax;

    int compilations;
    Duration compileTime = Duration.ZERO, longestCompile = Duration.ZERO;
    String longestCompileMethod = "";

    int slowReads;
    Duration slowReadTime = Duration.ZERO;
    long slowReadBytes;

    double cpuMachine, cpuJvm;
    int cpuEvents;

    Run(Path file) {
        this.file = file;
    }

    @SuppressWarnings("unchecked")
    static Map<String, Integer>[] newMaps() {
        Map<String, Integer>[] maps = new Map[5];
        for (int i = 0; i < 5; i++) maps[i] = new HashMap<>();
        return maps;
    }

    String key() {
        return file.getFileName() + "@" + (recordingStart == null ? "?" : recordingStart.toEpochMilli());
    }

    Instant end() {
        return titleScreen != null ? titleScreen : recordingEnd;
    }

    static String typeName(RecordedFrame frame) {
        String type = frame.getMethod().getType().getName();
        return type.substring(type.lastIndexOf('.') + 1);
    }

    static String frameName(RecordedFrame frame) {
        return typeName(frame) + "." + frame.getMethod().getName();
    }

    static String janinoCategory(RecordedStackTrace stack) {
        if (has(stack, "JavaSourceIClassLoader", "findIClass") && (has(stack, "ResourceFinder", null) || hasPackage(stack, "com.fs") || hasPackage(stack, "com.tidal")))
            return "janino source lookup (file layer)";
        if (has(stack, "ReflectionIClass", null) || has(stack, "ClassLoaderIClassLoader", null)) return "janino type lookup (reflection)";
        if (has(stack, "janino.Parser", null) || has(stack, "janino.Scanner", null) || has(stack, "TokenStreamImpl", null)) return "janino parsing";
        if (has(stack, "util.ClassFile", null)) return "janino class file writing";
        if (has(stack, "UnitCompiler", null)) return "janino compiling";
        return "janino other";
    }

    static boolean isPlainUtility(String type) {
        return !type.startsWith("java.lang.") && !type.startsWith("java.util.") && !type.startsWith("java.io.") && !type.startsWith("java.nio.")
                && !type.startsWith("jdk.internal.") && !type.startsWith("kotlin.") && !type.startsWith("kotlinx.");
    }

    RecordedFrame calledLibrary(RecordedStackTrace stack) {
        List<RecordedFrame> frames = stack.getFrames();
        int index = -1;
        for (int i = 0; i < frames.size(); i++) {
            if (isMine(frames.get(i).getMethod().getType().getName())) { index = i; break; }
        }
        if (index <= 0) return null;
        boolean library = false;
        for (int i = 0; i < index; i++) {
            if (isPlainUtility(frames.get(i).getMethod().getType().getName())) { library = true; break; }
        }
        if (!library) return null;
        for (int i = index - 1; i >= 0; i--) {
            String type = frames.get(i).getMethod().getType().getName();
            if (isPlainUtility(type)) return frames.get(i);
        }
        return frames.get(index - 1);
    }

    static boolean isJdk(String type) {
        return type.startsWith("java.") || type.startsWith("jdk.") || type.startsWith("sun.") || type.startsWith("com.sun.") || type.startsWith("kotlin.") || type.startsWith("kotlinx.");
    }

    boolean isMine(String type) {
        // Called for individual frames after plugin discovery has finished.
        return pluginClasses.computeIfAbsent(type, name -> {
            for (int dot = name.indexOf('.'); dot >= 0; dot = name.indexOf('.',dot+1))
                if (pluginPackages.contains(name.substring(0,dot+1))) return true;
            return false;
        });
    }

    static boolean has(RecordedStackTrace stack, String classSuffix, String method) {
        if (stack == null) return false;
        for (RecordedFrame frame : stack.getFrames()) {
            if (frame.getMethod().getType().getName().endsWith(classSuffix)
                    && (method == null || frame.getMethod().getName().equals(method))) return true;
        }
        return false;
    }

    static boolean has(RecordedStackTrace stack, String classSuffix, String method, String descriptor) {
        if (stack == null) return false;
        for (RecordedFrame frame : stack.getFrames()) {
            if (frame.getMethod().getType().getName().endsWith(classSuffix)
                    && frame.getMethod().getName().equals(method)
                    && frame.getMethod().getDescriptor().equals(descriptor)) return true;
        }
        return false;
    }

    static boolean hasPackage(RecordedStackTrace stack, String prefix) {
        if (stack == null) return false;
        for (RecordedFrame frame : stack.getFrames()) {
            if (frame.getMethod().getType().getName().startsWith(prefix)) return true;
        }
        return false;
    }

    static RecordedFrame firstNonJdk(RecordedStackTrace stack) {
        if (stack == null) return null;
        for (RecordedFrame frame : stack.getFrames()) {
            if (!isJdk(frame.getMethod().getType().getName())) return frame;
        }
        return null;
    }

    RecordedFrame innermostMine(RecordedStackTrace stack) {
        if (stack == null) return null;
        for (RecordedFrame frame : stack.getFrames()) {
            if (isMine(frame.getMethod().getType().getName())) return frame;
        }
        return null;
    }

    static String leaf(RecordedStackTrace stack) {
        if (stack == null || stack.getFrames().isEmpty()) return "?";
        return frameName(stack.getFrames().get(0));
    }

    static String firstAppFrames(RecordedStackTrace stack) {
        if (stack == null) return "?";
        StringBuilder builder = new StringBuilder();
        int taken = 0;
        for (RecordedFrame frame : stack.getFrames()) {
            if (isJdk(frame.getMethod().getType().getName())) continue;
            if (taken > 0) builder.append(" < ");
            builder.append(frameName(frame));
            if (++taken == 2) break;
        }
        return taken == 0 ? leaf(stack) : builder.toString();
    }

    static String plugin(RecordedStackTrace stack) {
        if (stack == null) return null;
        String found = null;
        List<RecordedFrame> frames = stack.getFrames();
        for (int i = frames.size() - 1; i >= 0; i--) {
            if (!frames.get(i).getMethod().getName().equals("onApplicationLoad")) continue;
            String simple = typeName(frames.get(i));
            String qualified = frames.get(i).getMethod().getType().getName();
            if (!simple.equals("Magic_modPlugin") && !simple.equals("LunaLibPlugin")) return qualified;
            found = qualified;
        }
        return found;
    }

    static String pretty(String name) {
        int dims = 0;
        while (dims < name.length() && name.charAt(dims) == '[') dims++;
        if (dims == 0) return name;
        String base = switch (name.charAt(dims)) {
            case 'B' -> "byte"; case 'I' -> "int"; case 'F' -> "float"; case 'J' -> "long"; case 'D' -> "double";
            case 'C' -> "char"; case 'S' -> "short"; case 'Z' -> "boolean";
            default -> name.substring(dims + 1, name.length() - 1);
        };
        return base + "[]".repeat(dims);
    }

    int phaseOf(Instant time) {
        if (!beforeTitle(time)) return 4;
        if (firstPlugin != null && !time.isBefore(firstPlugin)) return 3;
        if (streamerStart != null && !time.isBefore(streamerStart)) return 2;
        if (scriptStoreStart != null && !time.isBefore(scriptStoreStart)) return 1;
        return 0;
    }

    boolean beforeTitle(Instant time) {
        return titleScreen == null || time.isBefore(titleScreen);
    }

    boolean loading(Instant time) {
        return gameStart != null && !time.isBefore(gameStart) && beforeTitle(time);
    }

    void findMilestones() throws Exception {
        try (RecordingFile recording = new RecordingFile(file)) {
            while (recording.hasMoreEvents()) {
                RecordedEvent event = recording.readEvent();
                Instant time = event.getStartTime();
                if (recordingStart == null || time.isBefore(recordingStart)) recordingStart = time;
                if (recordingEnd == null || time.isAfter(recordingEnd)) recordingEnd = time;
                String type = event.getEventType().getName();
                if (type.equals("jdk.GCConfiguration")) collector = MikoRecording.collectorName(event);
                if (type.equals("jdk.InitialSystemProperty")) {
                    if ("java.system.class.loader".equals(event.getString("key"))) loaderProperty = event.getString("value");
                    continue;
                }
                if (type.equals("jdk.JVMInformation")) {
                    String arguments = event.getString("jvmArguments");
                    inProcessRecording = arguments == null || !arguments.contains("StartFlightRecording");
                    if (arguments != null) {
                        for (String argument : arguments.split("\\s+")) {
                            if (argument.startsWith("-Djava.system.class.loader=")) loaderArgument = argument.substring(argument.indexOf('=') + 1);
                        }
                    }
                    continue;
                }
                if (type.equals("jdk.DataLoss")) lost = true;
                if (type.equals("mikohime.Frame") && event.hasField("phase")) {
                    String phase = event.getString("phase");
                    if ("loading".equals(phase) && (loadingFrame == null || time.isBefore(loadingFrame))) {
                        loadingFrame = time;
                        if (event.getThread() != null) frameThread = event.getThread().getJavaName();
                    }
                    if ("menu".equals(phase) && (menuFrame == null || time.isBefore(menuFrame))) menuFrame = time;
                }
                if (!type.equals("jdk.ThreadStart")) continue;
                RecordedThread thread = event.getThread("thread");
                if (thread == null || thread.getJavaName() == null) continue;
                RecordedStackTrace stack = event.getStackTrace();
                if ((gameStart == null || time.isBefore(gameStart)) && has(stack, "StarfarerLauncher", "actionPerformed")) {
                    gameStart = time;
                    gameThread = thread.getJavaName();
                }
                if (scriptStoreStart == null && has(stack, "ScriptStore", "ö00000")) {
                    scriptStoreStart = time;
                    scriptStoreThread = thread.getJavaName();
                }
                if (has(stack, "graphics.L", "super", "(ZI)V")) {
                    if (streamerStart == null) streamerStart = time;
                    streamerThreads.add(thread.getJavaName());
                    streamerThread = String.join(", ", streamerThreads);
                }
                if ((titleScreen == null || time.isBefore(titleScreen)) && has(stack, "TitleScreenState", null)) titleScreen = time;
            }
        }
        if (loaderProperty == null) loaderProperty = loaderArgument;
        if (file.getFileName().toString().toLowerCase(Locale.ROOT).contains("vanilla")) build = "vanilla";
        else if (loaderProperty == null) build = "default loader";
        else if (loaderProperty.startsWith("com.tidal.")) build = "patched";
        else build = "other loader: " + loaderProperty;
        // Direct launches need not start the game from a launcher button.
        // Never use the end of a truncated recording as a successful title.
        if (gameStart == null || titleScreen == null || titleScreen.isBefore(gameStart)) {
            if (loadingFrame != null && (gameStart == null || menuFrame != null)) {
                frameMarkers = true;
                gameStart = loadingFrame;
                gameThread = frameThread;
                titleScreen = menuFrame;
            }
        }
        if (gameStart != null && titleScreen != null && !gameStart.isBefore(titleScreen)) titleScreen = null;
    }

    void findFirstPlugin() throws Exception {
        try (RecordingFile recording = new RecordingFile(file)) {
            while (recording.hasMoreEvents()) {
                RecordedEvent event = recording.readEvent();
                String type = event.getEventType().getName();
                if (!type.equals("jdk.ExecutionSample") && !type.equals("jdk.NativeMethodSample")) continue;
                RecordedThread thread = event.getThread("sampledThread");
                if (thread == null || !Objects.equals(thread.getJavaName(), gameThread)) continue;
                Instant time = event.getStartTime();
                if (!loading(time)) continue;
                String owner = plugin(event.getStackTrace());
                if (owner == null) continue;
                int dot = owner.lastIndexOf('.');
                if (dot > 0 && !isJdk(owner) && !owner.startsWith("com.fs.")) pluginPackages.add(owner.substring(0,dot+1));
                if (firstPlugin == null || time.isBefore(firstPlugin)) firstPlugin = time;
            }
        }
    }

    void collect() throws Exception {
        try (RecordingFile recording = new RecordingFile(file)) {
            while (recording.hasMoreEvents()) {
                RecordedEvent event = recording.readEvent();
                String type = event.getEventType().getName();
                Instant time = event.getStartTime();
                switch (type) {
                    case "jdk.ExecutionSample", "jdk.NativeMethodSample" -> sample(event, type.equals("jdk.NativeMethodSample"), time);
                    case "jdk.ThreadSleep" -> sleep(event, time);
                    case "jdk.ThreadPark", "jdk.JavaMonitorWait" -> park(event, time);
                    case "jdk.JavaMonitorEnter" -> lock(event, time);
                    case "jdk.ObjectAllocationSample" -> allocation(event, time);
                    case "jdk.ExceptionStatistics" -> exceptionSamples.add(event);
                    case "jdk.GarbageCollection" -> {
                        if (!loading(time)) break;
                        gcCount++;
                        gcPauses = gcPauses.plus(event.getDuration("sumOfPauses"));
                        Duration longest = event.getDuration("longestPause");
                        if (longest.compareTo(gcLongestPause) > 0) gcLongestPause = longest;
                    }
                    case "jdk.GCHeapSummary" -> { if (loading(time)) heapUsedMax = Math.max(heapUsedMax, event.getLong("heapUsed")); }
                    case "jdk.Compilation" -> compilation(event, time);
                    case "jdk.FileRead" -> {
                        if (!loading(time)) break;
                        slowReads++;
                        slowReadTime = slowReadTime.plus(event.getDuration());
                        slowReadBytes += Math.max(0, event.getLong("bytesRead"));
                    }
                    case "jdk.CPULoad" -> {
                        if (!loading(time)) break;
                        cpuEvents++;
                        cpuMachine += event.getFloat("machineTotal");
                        cpuJvm += event.getFloat("jvmUser") + event.getFloat("jvmSystem");
                    }
                    default -> { }
                }
            }
        }
    }

    void finish() {
        // Thread-local JFR chunks can contain out-of-order cumulative counters.
        exceptionSamples.sort(Comparator.comparing(RecordedEvent::getStartTime));
        for (RecordedEvent event : exceptionSamples) exceptions(event, event.getStartTime());
    }

    String gameJavaCategory(RecordedStackTrace stack) {
        RecordedFrame app = firstNonJdk(stack);
        if (app != null && isMine(app.getMethod().getType().getName())) return "plugin code: " + frameName(app);
        if (has(stack, "rules.Rules", "super")) return "rules.csv";
        if (has(stack, "graphics.L", null)) return "polling L";
        if (has(stack, "TextureLoader", null)) {
            if (has(stack, "Raster", null) || has(stack, "SampleModel", null) || has(stack, "TextureLoader", "super", "(Ljava/awt/image/BufferedImage;Lcom/fs/graphics/Texture;)Ljava/nio/ByteBuffer;") && leaf(stack).startsWith("TextureLoader")) return "texture conversion";
            return "texture other";
        }
        if (has(stack, "Throwable", null)) return "creating exceptions";
        if (has(stack, "JSONObject", "quote") || has(stack, "JSONObject", "toString")) return "json serialize (toString/quote)";
        if (has(stack, "JSONTokener", null)) return "json parse";
        if (has(stack, "loading.G", null)) return "csv parse (G)";
        if (has(stack, "ClassLoader", "loadClass") || has(stack, "ClassLoader", "defineClass")) return "class loading";
        if (has(stack, "LoadingUtils", null) || has(stack, "com.fs.util.C", null)) return "LoadingUtils / C";
        if (has(stack, "SpecStore", null)) return "specs other";
        if (app != null) {
            String type = app.getMethod().getType().getName();
            int dot = type.lastIndexOf('.');
            return "other: " + (dot < 0 ? type : type.substring(0, dot));
        }
        return "other: jdk only";
    }

    String nativeCategory(RecordedStackTrace stack) {
        String method = stack == null || stack.getFrames().isEmpty() ? "?" : stack.getFrames().get(0).getMethod().getName();
        String category;
        if (method.equals("getBooleanAttributes") || method.equals("GetFileAttributesEx0") || method.equals("list") || method.equals("getLength")) category = "file exists/list";
        else if (method.equals("open0")) category = "file open";
        else if (method.equals("readBytes") || method.equals("read0") || method.equals("readBytes0")) category = "file read";
        else if (method.equals("close0")) category = "file close";
        else if (method.equals("writeBytes")) category = "file write (logging)";
        else if (method.equals("nglTexImage2D") || method.equals("nglTexSubImage2D")) category = "gl texture upload";
        else if (method.startsWith("ngl") || method.equals("nSwapBuffers") || method.equals("nUpdate") || method.startsWith("nCreate") || method.equals("nMakeCurrent") || method.equals("nDestroy") || method.equals("nSetGammaRamp")) category = "gl other";
        else if (method.startsWith("nal")) category = "openal";
        else if (method.contains("flate")) category = "zip/deflate";
        else category = "native other: " + method;
        RecordedFrame app = firstNonJdk(stack);
        if (app != null && isMine(app.getMethod().getType().getName())) category += " (from plugin code)";
        return category;
    }

    void sample(RecordedEvent event, boolean nativeSample, Instant time) {
        RecordedThread thread = event.getThread("sampledThread");
        if (thread == null || thread.getJavaName() == null) return;
        String name = thread.getJavaName();
        RecordedStackTrace stack = event.getStackTrace();
        boolean loading = loading(time);
        if (!nativeSample && loading) {
            pluginActivity(stack, name, time);
            threadCpu.merge(name, 1, Integer::sum);
            loadingSamples++;
        }
        if (name.equals(gameThread)) gameSample(stack, nativeSample, time);
        if (!loading) return;
        if (streamerThreads.contains(name)) {
            String category;
            if (has(stack, "graphics.L", "Õ00000")) category = has(stack, "com.fs.util.C", null) ? "sound bytes: resolve/open (C)" : "sound bytes: read";
            else if (has(stack, "com.fs.util.C", null)) category = "image: resolve/open (C)";
            else if (has(stack, "ImageIO", null) || has(stack, "PNGImageReader", null) || has(stack, "JPEGImageReader", null) || hasPackage(stack, "java.util.zip")) category = "image: decode";
            else category = "other";
            streamer.merge((nativeSample ? "N " : "J ") + category, 1, Integer::sum);
        }
        if (!nativeSample && hasPackage(stack, "com.jcraft.")) {
            if (soundFirst == null || time.isBefore(soundFirst)) soundFirst = time;
            if (soundLast == null || time.isAfter(soundLast)) soundLast = time;
            soundThreads.add(name);
        }
        if (name.startsWith("pool-1") && !nativeSample) {
            String top = leaf(stack);
            String category;
            if (has(stack, "jorbis.Block", "synthesis")) category = "jorbis decode (synthesis)";
            else if (top.equals("G.read")) category = "per-byte G.read";
            else if (has(stack, "sound.G", "<init>") || has(stack, "DspState", "init")) category = "decoder setup";
            else if (has(stack, "sound.J", null)) category = "copying (J, ByteArrayOutputStream)";
            else if (has(stack, "jorbis", null) || has(stack, "jogg", null)) category = "jorbis other";
            else category = "other";
            sound.merge(category, 1, Integer::sum);
        }
        if (name.equals(scriptStoreThread) && !nativeSample) {
            if (scriptStoreLast == null || time.isAfter(scriptStoreLast)) scriptStoreLast = time;
            String category;
            if (hasPackage(stack, "org.codehaus")) category = janinoCategory(stack);
            else if (has(stack, "ClassLoader", "loadClass")) category = "class loading";
            else if (has(stack, "Class", "newInstance") || has(stack, "Constructor", "newInstance")) category = "instantiating (probe)";
            else category = "other: " + leaf(stack);
            scriptStore.merge(category, 1, Integer::sum);
            if (category.startsWith("janino")) janinoSeconds.add(Duration.between(gameStart, time).toSeconds());
        }
    }

    void pluginActivity(RecordedStackTrace stack, String threadName, Instant time) {
        RecordedFrame mine = innermostMine(stack);
        int phase = phaseOf(time);
        if (threadName.equals(gameThread)) gameByPhase[phase]++;
        if (mine == null) return;
        mySamples++;
        myThreads.merge(threadName, 1, Integer::sum);
        myMethods.merge(frameName(mine), 1, Integer::sum);
        RecordedFrame app = firstNonJdk(stack);
        if (app == mine) myself.merge(frameName(mine) + (stack.getFrames().get(0) == mine ? "" : "  (in jdk/kotlin calls)"), 1, Integer::sum);
        if (threadName.equals(gameThread)) mineByPhase[phase]++;
    }

    void gameSample(RecordedStackTrace stack, boolean nativeSample, Instant time) {
        if (gameStart == null || time.isBefore(gameStart)) return;
        int phase = phaseOf(time);
        if (phase == 4) return;
        if (!nativeSample && has(stack, "rules.Rules", "super")) {
            if (rulesFirst == null || time.isBefore(rulesFirst)) rulesFirst = time;
            if (rulesLast == null || time.isAfter(rulesLast)) rulesLast = time;
        }
        String category = nativeSample ? nativeCategory(stack) : gameJavaCategory(stack);
        (nativeSample ? gameNative : gameJava)[phase].merge(category, 1, Integer::sum);
        long second = Duration.between(gameStart, time).toSeconds();
        String pluginName = plugin(stack);
        if (pluginName != null) {
            String route;
            if (has(stack, "LoadingUtils", null) || has(stack, "com.fs.util.C", null)) route = "through game file layer (LoadingUtils/C)";
            else if (has(stack, "TextureLoader", null) || has(stack, "graphics.L", null)) route = "through game texture loading";
            else if (has(stack, "Throwable", null)) route = "creating exceptions";
            else route = "other plugin activity";
            plugins.computeIfAbsent(pluginName, unused -> new HashMap<>()).merge(route, 1, Integer::sum);
            gameActivityBySecond.putIfAbsent(second, "plugin " + pluginName);
        } else if (phase == 1) {
            if (has(stack, "rules.Rules", "super")) gameActivityBySecond.put(second, "rules.csv");
            String loader = null;
            if (stack != null) {
                List<RecordedFrame> frames = stack.getFrames();
                for (int i = frames.size() - 1; i >= 0; i--) {
                    String simple = typeName(frames.get(i));
                    if ((simple.endsWith("Loader") || simple.equals("Rules")) && !simple.equals("ResourceLoaderState") && !simple.endsWith("ClassLoader")) {
                        loader = simple;
                        break;
                    }
                }
            }
            specLoaders.merge(loader == null ? "SpecStore (direct)" : loader, 1, Integer::sum);
            gameActivityBySecond.putIfAbsent(second, "specs: " + (loader == null ? "SpecStore" : loader));
        } else if (phase == 2) {
            gameActivityBySecond.putIfAbsent(second, "textures/sounds");
        }
    }

    void sleep(RecordedEvent event, Instant time) {
        RecordedThread thread = event.getThread("eventThread");
        if (thread == null || !Objects.equals(thread.getJavaName(), gameThread) || !loading(time)) return;
        boolean onL = has(event.getStackTrace(), "graphics.L", null);
        String caller = onL ? "waiting on L (image streamer)" : firstAppFrames(event.getStackTrace());
        double seconds = event.getDuration().toNanos() / 1e9;
        gameSleeps.merge(caller, seconds, Double::sum);
        if (onL) waitOnL += seconds;
    }

    void park(RecordedEvent event, Instant time) {
        RecordedThread thread = event.getThread("eventThread");
        if (thread == null || !Objects.equals(thread.getJavaName(), gameThread) || !loading(time)) return;
        double seconds = event.getDuration().toNanos() / 1e9;
        if (has(event.getStackTrace(), "ScriptStore", null)) gameParkOnScriptStore += seconds;
        else gameParkOther += seconds;
    }

    void lock(RecordedEvent event, Instant time) {
        if (!loading(time)) return;
        RecordedClass monitor = event.getValue("monitorClass");
        RecordedThread thread = event.getThread("eventThread");
        locks.computeIfAbsent(monitor == null ? "?" : monitor.getName(), unused -> new HashMap<>())
                .merge(thread == null ? "?" : thread.getJavaName(), event.getDuration(), Duration::plus);
    }

    void allocation(RecordedEvent event, Instant time) {
        if (!loading(time)) return;
        RecordedClass objectClass = event.getValue("objectClass");
        double weight = event.getLong("weight");
        String name = objectClass == null ? "?" : pretty(objectClass.getName());
        RecordedFrame mine = innermostMine(event.getStackTrace());
        if (mine != null) {
            RecordedFrame library = calledLibrary(event.getStackTrace());
            if (library == null) myAllocations.merge(frameName(mine) + "  " + name, weight, Double::sum);
            else calleeAllocation.merge(frameName(mine) + " -> " + frameName(library) + "  " + name, weight, Double::sum);
        }
        allocationTotal += weight;
        allocationByClass.merge(name, weight, Double::sum);
        if (name.equals("byte[]")) byteArraySites.merge(firstAppFrames(event.getStackTrace()), weight, Double::sum);
    }

    void exceptions(RecordedEvent event, Instant time) {
        if (gameStart == null || time.isBefore(gameStart)) return;
        long value = event.getLong("throwables");
        // This is a cumulative JVM counter. Only differences between
        // samples inside the measured window belong to startup.
        if (loading(time)) loadingCounters++;
        if (previousThrowables >= 0) {
            long delta = Math.max(0, value - previousThrowables);
            throwablesByPhase[phaseOf(time)] += delta;
            if (loading(time)) throwablesBySecond.merge(Duration.between(gameStart, time).toSeconds(), delta, Long::sum);
        }
        previousThrowables = value;
    }

    long throwablesBeforeTitle() {
        long total = 0;
        for (int i = 0; i < 4; i++) total += throwablesByPhase[i];
        return total;
    }

    void compilation(RecordedEvent event, Instant time) {
        if (!loading(time)) return;
        compilations++;
        compileTime = compileTime.plus(event.getDuration());
        if (event.getDuration().compareTo(longestCompile) > 0) {
            longestCompile = event.getDuration();
            RecordedMethod method = event.getValue("method");
            longestCompileMethod = method == null ? "?" : method.getType().getName() + "." + method.getName();
        }
    }

    static double secs(Instant from, Instant to) {
        if (from == null || to == null || to.isBefore(from)) return Double.NaN;
        return Duration.between(from, to).toMillis() / 1000.0;
    }

    static String seconds(Instant from, Instant to) {
        double value = secs(from, to);
        return Double.isNaN(value) ? "n/a" : String.format("%.1f s", value);
    }

    static String number(double value) {
        return Double.isNaN(value) ? "" : String.format(java.util.Locale.ROOT, "%.3f", value);
    }

    // Estimate background CPU from the gap between machine and JVM load. A missing
    // sample is unknown and must not make a session look idle.
    double otherCpuPercent() {
        if (cpuEvents == 0) return Double.NaN;
        return Math.max(0, (cpuMachine - cpuJvm) / cpuEvents) * 100;
    }

    Map<String, String> summary() {
        Map<String, String> row = new LinkedHashMap<>();
        Instant end = end();
        boolean reached = titleScreen != null;
        row.put("key", key());
        row.put("file", file.getFileName().toString());
        row.put("recorded", recordingStart == null ? "" : DateTimeFormatter.ofPattern("yyyy-MM-dd HH:mm").withZone(ZoneId.systemDefault()).format(recordingStart));
        row.put("markers", frameMarkers ? "frames" : "thread");
        row.put("collector",collector);
        row.put("lost", String.valueOf(lost));
        row.put("build", build);
        row.put("reachedTitle", String.valueOf(reached));
        row.put("otherCpuPct", number(otherCpuPercent()));
        row.put("total", number(secs(gameStart, end)));
        row.put("window", number(secs(gameStart, scriptStoreStart)));
        row.put("specs", number(secs(scriptStoreStart, streamerStart)));
        row.put("rules", number(secs(rulesFirst, rulesLast)));
        row.put("textures", number(secs(streamerStart, firstPlugin != null ? firstPlugin : end)));
        row.put("mods", number(secs(firstPlugin, end)));
        row.put("waitStreamer", number(waitOnL));
        row.put("soundEnd", number(secs(gameStart, soundLast)));
        if (loadingCounters >= 2) row.put("throwables", String.valueOf(throwablesBeforeTitle()));
        if (!allocationByClass.isEmpty()) row.put("allocGiB", number(allocationTotal / (1L << 30)));
        if (gcCount > 0) row.put("gcPauseMs", number(gcPauses.toNanos() / 1e6));
        if (gcCount > 0) row.put("gcLongest", number(gcLongestPause.toNanos() / 1e6));
        if (heapUsedMax > 0) row.put("heapPeak", number(heapUsedMax / (double)(1L << 30)));
        if (compilations > 0) row.put("jit", number(compileTime.toNanos() / 1e9));
        if (slowReads > 0) row.put("readSeconds", number(slowReadTime.toNanos() / 1e9));
        if (!locks.isEmpty()) row.put("blocked", number(locks.values().stream()
                .flatMap(byThread -> byThread.values().stream()).mapToDouble(t -> t.toNanos() / 1e9).sum()));
        row.put("myCodePct", number(loadingSamples == 0 ? Double.NaN : 100.0 * mySamples / loadingSamples));
        return row;
    }

    static <T extends Comparable<T>> List<Map.Entry<String, T>> top(Map<String, T> map, int limit) {
        List<Map.Entry<String, T>> entries = new ArrayList<>(map.entrySet());
        entries.sort((a, b) -> b.getValue().compareTo(a.getValue()));
        return entries.subList(0, Math.min(limit, entries.size()));
    }

    void shares(String title, Map<String, Integer> map, int limit) {
        int total = map.values().stream().mapToInt(Integer::intValue).sum();
        if (total == 0) return;
        out.println(title + " (" + total + " samples)");
        for (Map.Entry<String, Integer> entry : top(map, limit)) {
            out.printf("  %5.1f%%  %6d  %s%n", 100.0 * entry.getValue() / total, entry.getValue(), entry.getKey());
        }
    }

    final StringWriter buffer = new StringWriter();
    final PrintWriter out = new PrintWriter(buffer);
    String section = "loading";

    void flushReport() {
        out.flush();
        LoadProfile.field(section, buffer.toString().strip());
        buffer.getBuffer().setLength(0);
    }

    void header(String title) {
        out.printf("%n%s%n", title.toUpperCase(Locale.ROOT));
    }

    void print() {
        Instant end = end();
        out.println(file.getFileName() + "   loader: " + build + (loaderProperty != null ? " (" + loaderProperty + ")" : "")
                + "   recording: " + (inProcessRecording ? "started in process" : "started by JVM flag"));
        out.println("game thread " + Objects.toString(gameThread, "unknown") + ", streamer " + Objects.toString(streamerThread,"unknown") + ", script store " + Objects.toString(scriptStoreThread,"unknown")
                + (titleScreen == null ? "   (title marker missing, phases end at the end of the recording)" : "")
                + (frameMarkers ? "   (timing based on Mikohime frame markers)" : ""));

        header("phases (wall clock, from game thread start)");
        out.println("window and contexts      " + seconds(gameStart, scriptStoreStart));
        out.println("specs                    " + seconds(scriptStoreStart, streamerStart) + "   (rules.csv " + seconds(rulesFirst, rulesLast) + ")");
        out.println("textures and sounds      " + seconds(streamerStart, firstPlugin != null ? firstPlugin : end) + (firstPlugin == null && streamerStart != null ? "   (no plugin marker)" : ""));
        out.println("mod onApplicationLoad    " + seconds(firstPlugin, end));
        out.println((titleScreen == null ? "TOTAL to recording end   " : "TOTAL to title           ") + seconds(gameStart, end));

        header("machine load during loading (check before comparing runs)");
        if (cpuEvents > 0) {
            double machine = cpuMachine / cpuEvents, jvm = cpuJvm / cpuEvents;
            out.printf("average CPU: machine %.0f%%, this JVM %.0f%%, other processes %.0f%%%n", machine * 100, jvm * 100, otherCpuPercent());
        } else out.println("no CPU load events in this recording");

        header("game thread: where the wall time went");
        gameSleeps.entrySet().stream().sorted((a, b) -> Double.compare(b.getValue(), a.getValue())).limit(5)
                .forEach(e -> out.printf("  sleeping %7.1f s  %s%n", e.getValue(), e.getKey()));
        out.printf("  parked   %7.1f s  waiting on ScriptStore (join)%n", gameParkOnScriptStore);
        out.printf("  parked   %7.1f s  other%n", gameParkOther);
        Map<String, Duration> gameLocks = new HashMap<>();
        locks.forEach((monitor, byThread) -> { Duration d = byThread.get(gameThread); if (d != null) gameLocks.put(monitor, d); });
        top(gameLocks, 4).forEach(e -> out.printf("  blocked  %7.2f s  on %s%n", e.getValue().toMillis() / 1000.0, e.getKey()));

        for (int phase = 1; phase <= 3; phase++) {
            header("game thread CPU and native, phase: " + PHASES[phase]);
            shares("java (CPU)", gameJava[phase], 10);
            shares("native (file, GL, OpenAL; sampled in rotation, compare within this list only)", gameNative[phase], 8);
        }

        header("spec loading by loader (game thread, java + native samples)");
        int specTotal = specLoaders.values().stream().mapToInt(Integer::intValue).sum();
        top(specLoaders, 10).forEach(e -> out.printf("  %5.1f%%  %6d  %s%n", 100.0 * e.getValue() / Math.max(1, specTotal), e.getValue(), e.getKey()));

        header("image streamer L (" + Objects.toString(streamerThread,"unknown") + ")");
        shares("samples", streamer, 8);

        header("sound decode pool");
        out.println("jorbis decoding from " + seconds(gameStart, soundFirst) + " to " + seconds(gameStart, soundLast) + " after game start ("
                + seconds(soundFirst, soundLast) + " on " + soundThreads.size() + " thread(s): " + new java.util.TreeSet<>(soundThreads) + ")"
                + (soundLast != null && firstPlugin != null && soundLast.isAfter(firstPlugin) ? "   (decoding overlapped plugin startup)" : ""));
        if (soundLast != null && streamerStart != null) out.printf("decoding ended %.1f s into the %.1f s textures and sounds phase%n", secs(streamerStart, soundLast), secs(streamerStart, firstPlugin != null ? firstPlugin : end));
        shares("CPU", sound, 7);

        header("script store worker (" + Objects.toString(scriptStoreThread,"unknown") + ")");
        out.println("last busy " + seconds(gameStart, scriptStoreLast) + " after game start; game thread waited " + String.format("%.1f s", gameParkOnScriptStore) + " on its join");
        shares("CPU", scriptStore, 6);

        flushReport();
        section = "plugins";
        header("Plugin packages during loading");
        out.println("Includes com.tidal and packages identified through onApplicationLoad.");
        out.println("Shared packages can include other code.");
        if (inProcessRecording) out.println("note: this recording started in process");
        out.printf("%d java samples with plugin code on the stack, %.1f%% of all java samples during loading%n",
                mySamples, loadingSamples == 0 ? 0 : 100.0 * mySamples / loadingSamples);
        out.print("game thread share by phase:");
        for (int phase = 0; phase < 4; phase++) out.printf("  %s %.1f%%", PHASES[phase], gameByPhase[phase] == 0 ? 0 : 100.0 * mineByPhase[phase] / gameByPhase[phase]);
        out.println();
        shares("by thread", myThreads, 8);
        shares("inclusive, by innermost plugin method on the stack", myMethods, 12);
        shares("self, (or the JDK/Kotlin calls it makes) at the top", myself, 10);
        double myAllocations = this.myAllocations.values().stream().mapToDouble(Double::doubleValue).sum();
        if (myAllocations > 0) {
            out.printf("allocated by plugin code itself (incl. JDK/Kotlin utilities it calls): %.2f GiB%n", myAllocations / (1L << 30));
            this.myAllocations.entrySet().stream().sorted((a, b) -> Double.compare(b.getValue(), a.getValue())).limit(8)
                    .forEach(e -> out.printf("  %8.3f GiB  %s%n", e.getValue() / (1L << 30), e.getKey()));
        }
        double calleeAllocationTotal = calleeAllocation.values().stream().mapToDouble(Double::doubleValue).sum();
        if (calleeAllocationTotal > 0) {
            out.printf("allocated inside libraries plugin code calls: %.2f GiB%n", calleeAllocationTotal / (1L << 30));
            calleeAllocation.entrySet().stream().sorted((a, b) -> Double.compare(b.getValue(), a.getValue())).limit(8)
                    .forEach(e -> out.printf("  %8.3f GiB  %s%n", e.getValue() / (1L << 30), e.getKey()));
        }
        Map<String, Duration> myLocks = new HashMap<>();
        locks.forEach((monitor, byThread) -> { if (isMine(monitor)) myLocks.put(monitor, byThread.values().stream().reduce(Duration.ZERO, Duration::plus)); });
        top(myLocks, 5).forEach(e -> out.printf("  lock %7.2f s  %s%n", e.getValue().toMillis() / 1000.0, e.getKey()));

        header("mod onApplicationLoad by plugin (game thread samples)");
        List<Map.Entry<String, Integer>> pluginTotals = new ArrayList<>();
        plugins.forEach((name, routes) -> pluginTotals.add(Map.entry(name, routes.values().stream().mapToInt(Integer::intValue).sum())));
        pluginTotals.sort((a, b) -> b.getValue() - a.getValue());
        for (Map.Entry<String, Integer> entry : pluginTotals.subList(0, Math.min(10, pluginTotals.size()))) {
            out.printf("  %6d  %s%n", entry.getValue(), entry.getKey());
            top(plugins.get(entry.getKey()), 4).forEach(r -> out.printf("%5.1f%%  %s%n", 100.0 * r.getValue() / entry.getValue(), r.getKey()));
        }

        flushReport();
        section = "advanced";
        header("exceptions (all throwables, from the JVM counter)");
        if (loadingCounters < 2) out.println("Too few exception counter samples during loading.");
        else {
        out.println("Exceptions between loading samples: " + throwablesBeforeTitle());
        for (int i = 0; i < 5; i++) out.printf("  %-24s %8d%n", PHASES[i], throwablesByPhase[i]);
        out.println("busiest seconds, with what the game thread was doing:");
        throwablesBySecond.entrySet().stream().sorted((a, b) -> Long.compare(b.getValue(), a.getValue())).limit(8)
                .forEach(e -> out.printf("  t=%4ds  %7d   %s%n", e.getKey(), e.getValue(), gameActivityBySecond.getOrDefault(e.getKey(), "")
                        + (janinoSeconds.contains(e.getKey()) ? "  + janino compiling on " + scriptStoreThread : "")));

        }
        header("lock contention (blocked time over the JFR threshold, by monitor and thread)");
        List<Map.Entry<String, Duration>> lockTotals = new ArrayList<>();
        locks.forEach((monitor, byThread) -> lockTotals.add(Map.entry(monitor, byThread.values().stream().reduce(Duration.ZERO, Duration::plus))));
        lockTotals.sort((a, b) -> b.getValue().compareTo(a.getValue()));
        for (Map.Entry<String, Duration> entry : lockTotals.subList(0, Math.min(6, lockTotals.size()))) {
            out.printf("  %7.2f s  %s%n", entry.getValue().toMillis() / 1000.0, entry.getKey());
            top(locks.get(entry.getKey()), 3).forEach(t -> out.printf("              %7.2f s  %s%n", t.getValue().toMillis() / 1000.0, t.getKey()));
        }

        header("allocation (sampled weights, game start to title)");
        if (allocationByClass.isEmpty()) out.println("No sampled allocations recorded.");
        else out.printf("total about %.1f GiB%n", allocationTotal / (1L << 30));
        allocationByClass.entrySet().stream().sorted((a, b) -> Double.compare(b.getValue(), a.getValue())).limit(6)
                .forEach(e -> out.printf("  %5.1f%%  %8.2f GiB  %s%n", 100 * e.getValue() / allocationTotal, e.getValue() / (1L << 30), e.getKey()));
        out.println("byte[] by allocation site:");
        byteArraySites.entrySet().stream().sorted((a, b) -> Double.compare(b.getValue(), a.getValue())).limit(6)
                .forEach(e -> out.printf("  %5.1f%%  %8.2f GiB  %s%n", 100 * e.getValue() / allocationTotal, e.getValue() / (1L << 30), e.getKey()));

        header("GC, JIT, file reads, threads");
        out.println("Only events present in the recording are counted.");
        out.printf("GC: %d collections, pauses %.1f ms total, longest %.2f ms, max heap used %.2f GiB%n",
                gcCount, gcPauses.toNanos() / 1e6, gcLongestPause.toNanos() / 1e6, heapUsedMax / (double) (1L << 30));
        out.printf("JIT: %d compilations over threshold, %.1f s summed over compiler threads (runs beside the game), longest %.0f ms (%s)%n",
                compilations, compileTime.toMillis() / 1000.0, longestCompile.toNanos() / 1e6, longestCompileMethod);
        out.printf("slow file reads (over threshold): %d reads, %.1f s, %.1f MiB%n", slowReads, slowReadTime.toMillis() / 1000.0, slowReadBytes / 1048576.0);
        shares("CPU samples per thread during loading", threadCpu, 8);
    }
}
