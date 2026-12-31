import java.nio.file.*;
import java.util.*;
import java.security.MessageDigest;
import java.util.jar.JarOutputStream;
import java.util.concurrent.TimeUnit;

/** From the repository root: java src/tooling/verification/CheckPackage.java */
class CheckPackage {
    static final Path root=Path.of("").toAbsolutePath();
    static final boolean windows=System.getProperty("os.name").startsWith("Windows");
    static final Path java=Path.of(System.getProperty("java.home"),"bin",windows?"java.exe":"java");
    static final Path dist=root.resolve("src/build/dist").resolve(windows?"windows":"linux");
    static final Path probe=root.resolve("src/tooling/verification/Runtime28Test.java");

    static void run(Path dir, Map<String,String> options, String... cmd) throws Exception {
        if(execute(dir,options,cmd)!=0) throw new IllegalStateException("Failed: "+Arrays.toString(cmd));
    }
    static int execute(Path dir, Map<String,String> options, String... cmd) throws Exception {
        var p=new ProcessBuilder(cmd).directory(dir.toFile()).inheritIO();
        p.environment().keySet().removeIf(k->k.startsWith("MIKO_"));
        p.environment().putAll(options);
        p.environment().put("ALSOFT_DRIVERS","null");
        var child=p.start();
        if(!child.waitFor(90,TimeUnit.SECONDS)) {
            child.destroyForcibly();
            throw new IllegalStateException("Timed out: "+cmd[0]);
        }
        return child.exitValue();
    }
    static String digest(Path file) throws Exception {
        return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(Files.readAllBytes(file)));
    }
    static void recovery(Path game) throws Exception {
        var dir=Files.createDirectory(game.resolve(".miko-recovery"));
        var backup=Files.writeString(dir.resolve("0.old"),"previous");
        var target=Files.writeString(game.resolve("Miko_Simple.txt"),"partial");
        var rows=new ArrayList<String>();
        rows.add(digest(backup)+" "+digest(target));
        for(String path:List.of(windows?"Miko_Rouge.bat":"Miko_Rouge.sh","mikohime/mikohime.properties","Miko_Info.txt","Miko_Silent.bat")) {
            if(!windows&&path.endsWith(".bat")) continue;
            var file=game.resolve(path);
            rows.add((Files.exists(file)?digest(file):"-")+" "+digest(target));
        }
        Files.write(dir.resolve("ready"),rows);
        var cmd=windows?new String[]{"cmd.exe","/d","/c","Configure_Me.cmd --non-interactive"}
                       :new String[]{"bash","Configure_Me.sh","--non-interactive"};
        // A rejected heap prevents the next configuration from overwriting the recovered file.
        var invalid=Map.of("MIKO_JAVA",windows?System.getProperty("java.home"):java.toString(),"MIKO_HEAP_MIB","1");
        Files.writeString(target,"manual edit");
        if(execute(game,invalid,cmd)==0||!Files.exists(backup)||!Files.readString(target).equals("manual edit"))
            throw new AssertionError("Recovery lost a conflicting edit");
        Files.writeString(target,"partial");
        if(execute(game,invalid,cmd)==0||Files.exists(dir)||!Files.readString(target).equals("previous"))
            throw new AssertionError("Recovery failed");
        System.out.println("PASS: interrupted installation recovery and conflicting edits");
    }
    public static void main(String[] args) throws Exception {
        if(Runtime.version().feature()!=28) throw new IllegalArgumentException("Use JDK 28");
        var game=Files.createTempDirectory(root.resolve("src/build"),"runtime28-");
        System.out.println("Runtime test folder: "+game);
        try(var paths=Files.walk(dist)) {
            for(Path in:paths.toList()) {
                var out=game.resolve(dist.relativize(in));
                if(Files.isDirectory(in)) Files.createDirectories(out);
                else Files.copy(in,out);
            }
        }
        var core=windows?Files.createDirectory(game.resolve("starsector-core")):game;
        var launcher=Files.createFile(game.resolve(windows?"starsector.exe":"starsector.sh"));
        if(!windows) {
            if(!launcher.toFile().setExecutable(true)) throw new IllegalStateException("chmod");
            new JarOutputStream(Files.newOutputStream(game.resolve("fs.common_obf.jar"))).close();
        }
        // Compile the copy that actually shipped. Both platforms consume the same fixture
        // as the native GUI scan, even though this test never starts the GUI.
        var heapTests=Files.createDirectory(game.resolve("heap-tests"));
        if(javax.tools.ToolProvider.getSystemJavaCompiler().run(null,null,null,"-d",heapTests.toString(),
                game.resolve("mikohime/configurator/shared/java28/Heap.java").toString(),
                probe.resolveSibling("HeapTest.java").toString())!=0) throw new AssertionError("Heap test compile");
        run(game,Map.of(),java.toString(),"-cp",heapTests.toString(),"HeapTest",root.resolve("GUI/HeapCases.tsv").toString());
        recovery(game);
        var mod=Files.createDirectories(game.resolve("mods/example"));
        Files.writeString(mod.resolve("mod_info.json"),"{\"id\":\"example\"}");
        Files.writeString(game.resolve("mods/enabled_mods.json"),"{\"enabledMods\":[\"example\"]}");
        Files.writeString(core.resolve("miko-heap.log"),"[gc] GC(4) Pause Young 4096M->71M(5000M)");
        var auto=Map.of("MIKO_GPU","integrated","MIKO_JAVA",windows?System.getProperty("java.home"):java.toString());
        if(windows) run(game,auto,"cmd.exe","/d","/c","Configure_Me.cmd --non-interactive");
        else run(game,auto,"bash","Configure_Me.sh","--non-interactive");
        String info=Files.readString(game.resolve("Miko_Info.txt"));
        if(!info.contains("shenandoah")||!Files.readAllLines(game.resolve("Miko_Simple.txt")).contains("-XX:+UseShenandoahGC"))
            throw new AssertionError("Java 28 must default to Shenandoah");
        if(!info.contains("mods 1 matched 1")||!info.contains("average GC peak 4096")||!info.contains("demand 3104 MiB")||!info.contains("GPU integrated"))
            throw new AssertionError("Missing automatic heap inputs: "+info);
        System.out.println("PASS: stable heap "+info.lines().filter(s->s.contains("GPU integrated")).findFirst().orElseThrow());
        Files.copy(probe,core.resolve("Runtime28Test.java"));
        var libs=game.resolve("mikohime/configurator/shared/java28");
        for(String mode:List.of("default","diagnostics","sync","missing","corrupt")) {
            if(mode.equals("missing")) Files.move(libs.resolve("logging.jar"),libs.resolve("agent.backup"));
            if(mode.equals("corrupt")) {
                Files.move(libs.resolve("agent.backup"),libs.resolve("logging.jar"));
                Files.writeString(libs.resolve("disruptor-3.4.4.jar"),"damaged");
                Files.writeString(libs.resolve("diagnostics.jar"),"damaged");
            }
            String gc=switch(mode) {
                case "sync" -> "zgc";
                case "default" -> "shenandoah";
                default -> "g1";
            };
            var env=Map.of("MIKO_GC",gc,"MIKO_JAVA",windows?System.getProperty("java.home"):java.toString(),
                    "MIKO_HEAP_MIB","1024","MIKO_LOGGING","Minimal",
                    "MIKO_DIAGNOSTICS",(mode.equals("diagnostics")||mode.equals("corrupt"))?"1":"0",
                    "MIKO_ASYNC",mode.equals("sync")?"0":"1");
            if(windows) run(game,env,"cmd.exe","/d","/c","Configure_Me.cmd --non-interactive");
            else run(game,env,"bash","Configure_Me.sh","--non-interactive");
            var lines=Files.readAllLines(game.resolve("Miko_Simple.txt"));
            if(lines.contains("-XX:+UseZGC")!=gc.equals("zgc")
                    ||lines.contains("-XX:+UseShenandoahGC")!=gc.equals("shenandoah")
                    ||lines.contains("-XX:+UseG1GC")!=gc.equals("g1")
                    ||lines.contains("-XX:+ExplicitGCInvokesConcurrent")
                    ||lines.contains("-XX:MaxGCPauseMillis=20"))
                throw new AssertionError("Wrong Java 28 collector "+gc);
            for(String flag:List.of("BytecodeVerificationLocal","BytecodeVerificationRemote"))
                if(Collections.frequency(lines,"-XX:-"+flag)!=1||lines.contains("-XX:+"+flag))
                    throw new AssertionError(mode+" requires -XX:-"+flag);
            if(!lines.contains("-Xmx1024m")||lines.stream().anyMatch(s->s.contains("HotCodeHeap")||s.contains("UseCompressedOops")))
                throw new AssertionError("Manual heap or JVM defaults");
            if(!lines.removeLast().equals("com.fs.starfarer.StarfarerLauncher"))
                throw new IllegalStateException("Unexpected main class");
            if(lines.stream().anyMatch(s->s.startsWith("-XX:") && (s.contains("Compiler")||s.contains("Tiered")||s.contains("CodeCache"))))
                throw new AssertionError("Expected default JVM compiler options");
            var vm=Files.write(core.resolve("probe.args"),lines);
            boolean async=mode.equals("default")||mode.equals("diagnostics");
            if(lines.stream().anyMatch(s->s.contains("diagnostics.jar"))!=mode.equals("diagnostics"))
                throw new AssertionError("Diagnostic library selection: "+mode);
            if(lines.stream().anyMatch(s->s.contains("logging.jar"))!=async)
                throw new AssertionError("Logging selection: "+mode);
            lines.add("Runtime28Test.java "+(async?"async":"sync")+(mode.equals("diagnostics")?" audio":""));
            Files.write(game.resolve("Miko_Simple.txt"),lines);
            var marker=core.resolve("probe.passed");
            Files.deleteIfExists(marker);
            if(windows) run(game,env,"cmd.exe","/d","/c","Miko_Rouge.bat");
            else run(game,env,game.resolve("Miko_Rouge.sh").toString());
            if(!Files.isRegularFile(marker)) throw new AssertionError("Launcher failed: "+mode);
            if(mode.equals("default")) run(core,env,java.toString(),"--sun-misc-unsafe-memory-access=deny",
                    "@"+vm,probe.toString(),"sync");
            if(mode.equals("diagnostics")) {
                try(var files=Files.list(core)) {
                    var recording=files.filter(p->p.toString().endsWith(".jfr")).findFirst().orElseThrow();
                    run(core,env,java.toString(),game.resolve("mikohime/configurator/shared/java28/Report.java").toString(),recording.toString());
                    int frames=0,audio=0,windowsSeen=0;
                    var metrics=new HashSet<String>();
                    var threads=new HashSet<Long>();
                    try(var input=new jdk.jfr.consumer.RecordingFile(recording)) {
                        while(input.hasMoreEvents()) {
                            var evt=input.readEvent();
                            metrics.add(evt.getEventType().getName());
                            switch(evt.getEventType().getName()) {
                                case "mikohime.Window" -> windowsSeen++;
                                case "mikohime.Frame" -> {
                                    frames++;
                                    threads.add(evt.getThread().getJavaThreadId());
                                    if(evt.getString("phase")==null||evt.getLong("interval")<=0) throw new AssertionError("Frame fields");
                                }
                                case "mikohime.Audio" -> audio++;
                            }
                        }
                    }
                    if(!metrics.containsAll(List.of("jdk.Compilation","jdk.DirectBufferStatistics","jdk.NativeMemoryUsageTotal","jdk.ThreadCPULoad")))
                        throw new AssertionError("Missing periodic telemetry");
                    if(frames!=32||audio!=10||windowsSeen!=1||threads.size()!=2) throw new AssertionError("Unexpected telemetry: "+frames+"/"+audio);
                }
            }
        }
    }
}
