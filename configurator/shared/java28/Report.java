import java.nio.file.*;
import java.time.*;
import java.util.*;
import jdk.jfr.consumer.*;

/** Run with java Report.java <recording.jfr> [more recordings]. */
class Report {
    record Group(long id,String thread,String phase) {}
    record Frame(Instant end,long nanos,long cpu,Group group) {}
    record Pause(Instant start,Instant end) {}
    final Map<Group,List<Frame>> frames=new LinkedHashMap<>();
    final List<Frame> legacy=new ArrayList<>();
    final Map<Long,DoubleSummaryStatistics> load=new TreeMap<>();
    final Map<String,List<Long>> windows=new TreeMap<>();
    final Map<String,Long> jit=new TreeMap<>();
    final DoubleSummaryStatistics mainLoad=new DoubleSummaryStatistics();
    final Map<Long,Long> heapSamples=new HashMap<>(),totalSamples=new HashMap<>();
    long deopts, failures, compileNanos, nativeTotal=-1, direct=-1;
    void frame(RecordedEvent e) {
        var t=e.getThread();
        // Older recordings lack phase labels. They need separate handling before their intervals can be compared.
        boolean modern=e.hasField("phase");
        var g=new Group(t==null?-1:t.getJavaThreadId(),t==null?"Unknown thread":t.getJavaName(),modern?e.getString("phase"):"unclassified (legacy)");
        long ns=e.getLong("interval");
        if(ns<=0) return;
        var f=new Frame(e.getStartTime(),ns,e.hasField("cpu")?e.getLong("cpu"):-1,g);
        if(modern) frames.computeIfAbsent(g,k->new ArrayList<>()).add(f);
        else legacy.add(f);
    }
    static double low(List<Frame> list,int divisor) {
        int n=(list.size()+divisor-1)/divisor;
        return 1e9/list.subList(list.size()-n,list.size()).stream().mapToLong(Frame::nanos).average().orElseThrow();
    }
    void summarize(Group g,List<Frame> list) {
        System.out.printf("%n%s #%d / %s (%d intervals)%n",g.thread,g.id,g.phase,list.size());
        list.sort(Comparator.comparingLong(Frame::nanos));
        double mean=list.stream().mapToLong(Frame::nanos).average().orElseThrow();
        double variance=list.stream().mapToDouble(f->Math.pow((f.nanos-mean)/1e6,2)).average().orElseThrow();
        System.out.printf("Average %.2f swap FPS, variance %.4f ms^2",1e9/mean,variance);
        if(list.size()>=100) System.out.printf(", 1%% low %.2f",low(list,100));
        if(list.size()>=1000) System.out.printf(", 0.1%% low %.2f",low(list,1000));
        System.out.println();
        for(int q:new int[]{50,95,99,100})
            System.out.printf(" p%d=%.3f ms",q,list.get((int)Math.ceil(list.size()*q/100.0)-1).nanos/1e6);
        System.out.println();
        long cpu=0, wall=0;
        for(var f:list) if(f.cpu>=0) { cpu+=f.cpu; wall+=f.nanos; }
        if(wall>0) System.out.printf("Render thread CPU %.2f%% of one core%n",100.0*cpu/wall);
        else if(load.containsKey(g.id)) System.out.printf("Thread CPU %.3f%% of machine (session samples)%n",100*load.get(g.id).getAverage());
        for(double limit:new double[]{1000.0/60,1000.0/30,50}) {
            long slow=0, withGC=0;
            for(var f:list) if(f.nanos>limit*1e6) {
                slow++;
                var start=f.end.minusNanos(f.nanos);
                if(pauses.stream().anyMatch(p->p.start.isBefore(f.end)&&p.end.isAfter(start))) withGC++;
            }
            System.out.printf("Intervals over %.2f ms: %d (overlapping GC: %d, without GC: %d)%n",limit,slow,withGC,slow-withGC);
        }
        for(int i=list.size()-1;i>=Math.max(0,list.size()-5);i--) {
            var f=list.get(i);
            var start=f.end.minusNanos(f.nanos);
            long overlap=pauses.stream().filter(p->p.start.isBefore(f.end)&&p.end.isAfter(start)).count();
            System.out.printf("%s %.3f ms, overlapping GC pauses: %d%n",f.end,f.nanos/1e6,overlap);
        }
    }
    void performance() {
        if(!legacy.isEmpty()) {
            // Reconstruct frame order before deciding which intervals belong together.
            legacy.sort(Comparator.comparing(Frame::end));
            Frame prev=null;
            int discarded=0;
            for(Frame f:legacy) {
                if(prev==null||prev.group.id==f.group.id)
                    frames.computeIfAbsent(f.group,k->new ArrayList<>()).add(f);
                else discarded++;
                prev=f;
            }
            System.out.printf("Legacy capture, excluded %d thread handoffs. No phase labels available.%n",discarded);
        }
        if(!pauses.isEmpty()&&last.isAfter(first)) {
            long gc=pauses.stream().mapToLong(p->Duration.between(p.start,p.end).toNanos()).sum();
            System.out.printf("Recorded GC pause overhead %.4f%% of event span%n",100.0*gc/Duration.between(first,last).toNanos());
        }
        if(!jit.isEmpty()||failures>0||deopts>0)
            System.out.printf("Recorded JIT events %s, %.2f ms compiler time, %d failure events, %d deoptimizations%n",
                jit,compileNanos/1e6,failures,deopts);
        if(nativeTotal>=0) System.out.printf("NMT peak committed %.2f MiB (JVM tracked, includes heap)%n",nativeTotal/1048576.0);
        else System.out.println("NMT data unavailable");
        long nonHeap=-1;
        for(var sample:totalSamples.entrySet()) {
            var heap=heapSamples.get(sample.getKey());
            if(heap!=null) nonHeap=Math.max(nonHeap,sample.getValue()-heap);
        }
        if(nonHeap>=0) System.out.printf("NMT peak committed excluding Java heap %.2f MiB%n",nonHeap/1048576.0);
        if(mainLoad.getCount()>0) System.out.printf("JVM main thread CPU %.3f%% of machine (%d samples)%n",100*mainLoad.getAverage(),mainLoad.getCount());
        if(direct>=0) System.out.printf("Peak sampled direct buffer usage %.2f MiB%n",direct/1048576.0);
        else System.out.println("Direct buffer data unavailable");
        windows.forEach((name,values)->{
            values.sort(Long::compare);
            System.out.printf("%s calls %d, mean %.3f ms, p95 %.3f ms, max %.3f ms%n",name,values.size(),
                values.stream().mapToLong(Long::longValue).average().orElseThrow()/1e6,
                values.get((int)Math.ceil(.95*values.size())-1)/1e6,values.get(values.size()-1)/1e6);
        });
        if(frames.isEmpty()) System.out.println("Frame timing unavailable (no Mikohime frame intervals recorded).");
        frames.forEach(this::summarize);
    }
    final List<Pause> pauses=new ArrayList<>();
    record Id(int context,int name) {}
    final Set<Id> retired=new HashSet<>();
    final Map<Id,Long> buffers=new HashMap<>();
    final Map<Id,List<Id>> sources=new HashMap<>();
    long allocations, lost, cpuSamples;
    double processCpu, machineCpu;
    Instant first,last;
    long retiredSources, uploads, deletes, peak, current, unknown;
    void audio(RecordedEvent e) {
        int context=e.hasField("context")?e.getInt("context"):0;
        Id s=new Id(context,e.getInt("source")), b=new Id(context,e.getInt("buffer"));
        switch(e.getString("action")) {
            case "source+" -> sources.put(s,new ArrayList<>());
            case "buffer+" -> {
                retired.remove(b);
                var prior=buffers.put(b,0L);
                if(prior!=null) { current-=prior; unknown++; }
            }
            case "upload" -> {
                long bytes=e.getLong("bytes");
                var prior=buffers.put(b,bytes);
                if(prior==null) unknown++;
                current+=bytes-(prior==null?0:prior);
                peak=Math.max(peak,current);
                uploads++;
            }
            case "attach","queue" -> {
                var list=sources.computeIfAbsent(s,k->new ArrayList<>());
                if(e.getString("action").equals("attach")) list.clear();
                if(b.name()!=0) { list.add(b); retired.remove(b); }
            }
            case "unqueue" -> {
                if(!sources.containsKey(s)||!sources.get(s).remove(b)) unknown++;
            }
            case "source-" -> {
                retiredSources++;
                var old=sources.remove(s);
                if(old==null) { unknown++; break; }
                for(Id id:new HashSet<>(old))
                    if(sources.values().stream().noneMatch(x->x.contains(id)))
                        retired.add(id);
            }
            case "buffer-" -> {
                deletes++;
                retired.remove(b);
                var bytes=buffers.remove(b);
                if(bytes!=null) current-=bytes; else unknown++;
            }
        }
    }
    void run(Path file) throws Exception {
        System.out.println(file);
        long events=0;
        List<RecordedEvent> audio=new ArrayList<>();
        try(var input=new RecordingFile(file)) {
            while(input.hasMoreEvents()) {
                var e=input.readEvent();
                events++;
                if(first==null||first.isAfter(e.getStartTime())) first=e.getStartTime();
                if(last==null||last.isBefore(e.getEndTime())) last=e.getEndTime();
                switch(e.getEventType().getName()) {
                    case "jdk.CPULoad" -> {
                        processCpu+=e.getFloat("jvmUser")+e.getFloat("jvmSystem");
                        machineCpu+=e.getFloat("machineTotal");
                        cpuSamples++;
                    }
                    case "jdk.ObjectAllocationSample" -> allocations+=e.getLong("weight");
                    case "jdk.DataLoss" -> lost+=e.getLong("amount");
                    case "mikohime.Frame" -> { if(e.hasField("interval")) frame(e); }
                    case "mikohime.Window" -> windows.computeIfAbsent(e.getString("operation"),k->new ArrayList<>()).add(e.getDuration().toNanos());
                    case "jdk.NativeMemoryUsageTotal" -> {
                        nativeTotal=Math.max(nativeTotal,e.getLong("committed"));
                        totalSamples.put(e.getStartTime().toEpochMilli(),e.getLong("committed"));
                    }
                    case "jdk.NativeMemoryUsage" -> {
                        if("Java Heap".equals(e.getString("type")))
                            heapSamples.put(e.getStartTime().toEpochMilli(),e.getLong("committed"));
                    }
                    case "jdk.DirectBufferStatistics" -> direct=Math.max(direct,e.getLong("memoryUsed"));
                    case "jdk.ThreadCPULoad" -> {
                        var thread=e.getThread();
                        if(thread!=null&&"main".equals(thread.getJavaName()))
                            mainLoad.accept(e.getFloat("user")+e.getFloat("system"));
                        if(thread!=null) load.computeIfAbsent(thread.getJavaThreadId(),k->new DoubleSummaryStatistics())
                            .accept(e.getFloat("user")+e.getFloat("system"));
                    }
                    case "jdk.Compilation" -> {
                        jit.merge(String.valueOf(e.getString("compiler")),1L,Long::sum);
                        compileNanos+=e.getDuration().toNanos();
                    }
                    case "jdk.Deoptimization" -> deopts++;
                    case "jdk.CompilationFailure" -> failures++;
                    case "mikohime.Audio" -> audio.add(e);
                    case "jdk.GCPhasePause" -> pauses.add(new Pause(e.getStartTime(),e.getEndTime()));
                }
            }
        }
        System.out.printf("%d events recorded",events);
        if(first!=null) System.out.printf(" over %.2f s",Duration.between(first,last).toMillis()/1000.0);
        System.out.println();
        audio.sort(Comparator.comparing(RecordedEvent::getStartTime));
        audio.forEach(this::audio);
        if(lost>0) System.out.printf("Warning: JFR lost %d bytes%n",lost);
        if(cpuSamples>0) System.out.printf("Mean CPU: JVM %.2f%%, machine %.2f%% (%d samples)%n",
            100*processCpu/cpuSamples,100*machineCpu/cpuSamples,cpuSamples);
        if(allocations>0&&last.isAfter(first)) {
            double seconds=Duration.between(first,last).toNanos()/1e9;
            System.out.printf("Estimated allocation: %.2f MiB/s over %.2f s%n",allocations/1048576.0/seconds,seconds);
        }
        var stats=pauses.stream().mapToLong(p->Duration.between(p.start,p.end).toNanos()).sorted().toArray();
        if(stats.length>0) System.out.printf("GC pauses: %d, total %.3f ms, p95 %.3f ms, max %.3f ms%n",
            stats.length,Arrays.stream(stats).sum()/1e6,stats[(int)Math.ceil(stats.length*.95)-1]/1e6,stats[stats.length-1]/1e6);
        else System.out.println("No GC pauses recorded.");
        performance();
        if(audio.isEmpty()) {
            System.out.println("OpenAL data unavailable (no Mikohime audio events recorded).");
            return;
        }
        System.out.printf("OpenAL calls: %d uploads, %d buffer deletions, %d source retirements%n",uploads,deletes,retiredSources);
        System.out.printf("Observed outstanding: %d sources, %d buffers, %d bytes (peak %d), unmatched IDs: %d%n",
            sources.size(),buffers.size(),current,peak,unknown);
        System.out.printf("Still unreferenced after source retirement: %d bytes%n",
            retired.stream().mapToLong(id->buffers.getOrDefault(id,0L)).sum());
        System.out.println("Estimates only. Assumes successful calls, stable contexts and a complete recording.");
    }
    public static void main(String[] args) throws Exception {
        if(args.length==0) throw new IllegalArgumentException("Provide at least one JFR path");
        for(String name:args) new Report().run(Path.of(name));
    }
}
