import java.nio.file.*;
import java.util.*;
import java.util.regex.*;
import java.util.concurrent.TimeUnit;
import java.lang.management.ManagementFactory;

/** Java 28 configurator. All quantities in MiB. Only reads local metadata. */
class Heap {
    static final long MB=1L<<20;
    static final boolean windows=System.getProperty("os.name").startsWith("Windows");
    static String read(Path p) {
        try {
            if(!Files.isSymbolicLink(p)&&Files.size(p)<=2*MB) return Files.readString(p);
        } catch(Exception ignored) {}
        return "";
    }
    static long number(String text,String regex,long fallback) {
        var m=Pattern.compile(regex).matcher(text);
        try { if(m.find()) return Long.parseLong(m.group(1)); } catch(NumberFormatException ignored) {}
        return fallback;
    }
    static String gpu() {
        var override=System.getenv("MIKO_GPU");
        if(Set.of("integrated","dedicated","unknown").contains(String.valueOf(override))) return override;
        try {
            if(windows) {
                var shell=Path.of(System.getenv("SystemRoot"),"System32","WindowsPowerShell","v1.0","powershell.exe");
                var proc=new ProcessBuilder(shell.toString(),"-NoProfile","-NonInteractive","-Command",
                    "(Get-CimInstance Win32_VideoController).Name").redirectError(ProcessBuilder.Redirect.DISCARD).start();
                if(!proc.waitFor(4,TimeUnit.SECONDS)) { proc.destroyForcibly(); return "unknown"; }
                String names=new String(proc.getInputStream().readAllBytes()).toLowerCase(Locale.ROOT);
                if(names.matches("(?s).*(intel.*(uhd|iris|hd graphics)|radeon\\(tm\\) graphics|radeon [6789]\\d\\d[m]).*")) return "integrated";
                if(names.matches("(?s).*(nvidia|radeon rx|intel.*arc a\\d).*")) return "dedicated";
            } else {
                boolean dedicated=false;
                try(var cards=Files.newDirectoryStream(Path.of("/sys/class/drm"),"card[0-9]")) {
                    for(Path card:cards) {
                        Path device=card.resolve("device");
                        if(read(device.resolve("vendor")).trim().equals("0x10de")) dedicated=true;
                        if(Files.exists(device.resolve("mem_info_vram_total"))) {
                            if(number(read(device.resolve("mem_info_vram_total")),"(\\d+)",0)<2L*1024*MB) return "integrated";
                            dedicated=true;
                        }
                        if(read(device.resolve("vendor")).trim().equals("0x8086")&&device.toRealPath().endsWith("0000:00:02.0")) return "integrated";
                    }
                }
                if(dedicated) return "dedicated";
            }
        } catch(Exception ignored) {}
        return "unknown";
    }
    record Mods(int count,long size,int matched) {}
    static Mods mods(Path root) {
        String json=read(root.resolve("enabled_mods.json"));
        var ids=new HashSet<String>();
        var list=Pattern.compile("\"enabledMods\"\\s*:\\s*\\[([^]]*)]").matcher(json);
        if(list.find()) {
            var values=Pattern.compile("\"([^\"\\r\\n]+)\"").matcher(list.group(1));
            while(values.find()) ids.add(values.group(1));
        }
        int count=ids.size();
        long[] bytes={0};
        var generated=Set.of("cache","caches",".cache","fr-resource-cache","logs","log","tmp","temp",".tmp","__pycache__");
        if(count>0) try(var dirs=Files.newDirectoryStream(root)) {
            for(Path dir:dirs) {
                if(Files.isSymbolicLink(dir)) continue;
                var id=Pattern.compile("(?m)(?:^|[,{])\\s*\"id\"\\s*:\\s*\"([^\"]+)\"").matcher(read(dir.resolve("mod_info.json")));
                if(!id.find()||!ids.remove(id.group(1))) continue;
                // AFAP stores generated copies of game resources alongside its agent.
                Path resources="afap".equalsIgnoreCase(id.group(1)) ? dir.resolve("agent") : dir;
                try {
                    Files.walkFileTree(resources, EnumSet.noneOf(FileVisitOption.class), 12, new SimpleFileVisitor<Path>() {
                        int remaining=50000;
                        public FileVisitResult preVisitDirectory(Path p, java.nio.file.attribute.BasicFileAttributes a) {
                            if(--remaining<0) return FileVisitResult.TERMINATE;
                            if(!p.equals(resources) && generated.contains(p.getFileName().toString().toLowerCase(Locale.ROOT)))
                                return FileVisitResult.SKIP_SUBTREE;
                            return FileVisitResult.CONTINUE;
                        }
                        public FileVisitResult visitFile(Path p, java.nio.file.attribute.BasicFileAttributes a) {
                            if(--remaining<0) return FileVisitResult.TERMINATE;
                            if(a.isRegularFile()) {
                                String name=p.getFileName().toString().toLowerCase(Locale.ROOT);
                                if(!name.endsWith(".log") && !name.endsWith(".tmp") && !name.endsWith(".temp")
                                    && !name.endsWith(".lock") && !(name.contains(".log.") && name.matches(".*[.]log[.][0-9]+")))
                                    bytes[0]+=Math.min(a.size(),16384*MB);
                            }
                            return FileVisitResult.CONTINUE;
                        }
                        public FileVisitResult visitFileFailed(Path p, java.io.IOException e) {
                            return --remaining<0 ? FileVisitResult.TERMINATE : FileVisitResult.CONTINUE;
                        }
                    });
                } catch(Exception ignored) {}
            }
        } catch(Exception ignored) {}
        return new Mods(count,bytes[0]/MB,count-ids.size());
    }
    static long peak(String gc) {
        long max=0;
        var m=Pattern.compile("(\\d{1,7})([KMG])->").matcher(gc);
        while(m.find()) {
            long n=Long.parseLong(m.group(1));
            max=Math.max(max,switch(m.group(2)){case "K" -> n/1024; case "G" -> n*1024; default -> n;});
        }
        return max;
    }
    record Advice(long heap,long demand,long budget,boolean pressure) {}
    static Advice advise(long ram,long avail,String gpu,Mods mods,long peak,boolean stall) {
        boolean pressure=stall||avail<ram/5;
        long reserve=Math.max(1536,ram/10)+switch(gpu){case "integrated" -> 1536;case "dedicated" -> 0;default -> 768;};
        long budget=Math.min(ram*3/5,Math.min(avail*(pressure?45:70)/100,avail-reserve));
        long demand=Math.max(3072+32L*mods.count+mods.size/3,peak+peak/4);
        long heap=Math.max(512,Math.min(32768,Math.min((demand+255)/256*256,budget/256*256)));
        return new Advice(heap,demand,budget,pressure);
    }
    public static void main(String[] args) {
        var os=(com.sun.management.OperatingSystemMXBean)ManagementFactory.getOperatingSystemMXBean();
        long ram=os.getTotalMemorySize()/MB, avail=os.getFreeMemorySize()/MB;
        if(ram<=0) ram=4096;
        boolean stall=false;
        if(!windows) {
            String mem=read(Path.of("/proc/meminfo"));
            avail=number(mem,"MemAvailable:\\s*(\\d+)",avail*1024)/1024;
            var cg=Path.of("/sys/fs/cgroup");
            long limit=number(read(cg.resolve("memory.max")),"(\\d+)",Long.MAX_VALUE)/MB;
            long used=number(read(cg.resolve("memory.current")),"(\\d+)",0)/MB;
            avail=Math.min(avail,limit-used);
            stall=number(read(Path.of("/proc/pressure/memory")),"some avg10=(\\d+)",0)>=1;
        }
        avail=Math.max(0,Math.min(avail,ram));
        var gpu=gpu();
        var mods=mods(Path.of("mods"));
        var log=Path.of(windows?"starsector-core/miko-heap.log":"miko-heap.log");
        long prior=peak(read(log));
        // The active log holds the latest session. Never mix in a previous launch.
        // A zero value means no usable collection has been recorded.
        var a=advise(ram,avail,gpu,mods,prior,stall);
        System.out.printf(Locale.ROOT,"%d|RAM %d MiB, available %d, GPU %s, pressure %s, mods %d matched %d, assets %d MiB, prior GC peak %d MiB, demand %d MiB%s%n",
            a.heap,ram,avail,gpu,a.pressure?"high":"normal",mods.count,mods.matched,mods.size,prior,a.demand,
            a.budget<512?" - INSUFFICIENT RAM, free memory before launch":a.heap<a.demand?" - limited by budget or cap":"");
    }
}
