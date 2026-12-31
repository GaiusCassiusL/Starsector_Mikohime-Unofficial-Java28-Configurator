class HeapTest {
    static void check(boolean value,String what) {
        if(!value) throw new AssertionError(what);
    }
    public static void main(String[] args) throws Exception {
        // Read the expected values shared with Tests.Scan.cs. Computing them here with
        // the production formula would hide drift between the Java and Windows implementations.
        var cases=java.nio.file.Files.readAllLines(java.nio.file.Path.of(args[0]));
        check(cases.size()>1,"heap policy cases loaded");
        for(String line:cases.subList(1,cases.size())) {
            var c=line.split("\t");
            int count=Integer.parseInt(c[3]);
            var mods=new Heap.Mods(count,Long.parseLong(c[4]),count);
            var advice=Heap.advise(Long.parseLong(c[0]),Long.parseLong(c[1]),c[2],mods,false);
            check(advice.heap()==Long.parseLong(c[5]) && advice.availableBudget()==Long.parseLong(c[6]),
                    "shared Java 28 heap and warning budget "+line);
        }
        var root=java.nio.file.Files.createTempDirectory(java.nio.file.Path.of("."),"heap-assets-");
        var mod=root.resolve("sample");
        java.nio.file.Files.createDirectories(mod);
        java.nio.file.Files.writeString(root.resolve("enabled_mods.json"),"{\"enabledMods\":[\"sample\"]}");
        java.nio.file.Files.writeString(mod.resolve("mod_info.json"),"{\"id\":\"sample\"}");
        for(String file:new String[]{"cache/image.png","logs/run.txt","tmp/blob","TEMP/data",
                "debug.log.1","startup.LOG","file.tmp","data/ships.csv","graphics/cache_icon.png"}){
            var out=mod.resolve(file);
            java.nio.file.Files.createDirectories(out.getParent());
            java.nio.file.Files.write(out,new byte[1<<20]);
        }
        check(Heap.mods(root).size()==2,"generated files excluded and real assets retained");
        var vanilla=new Heap.Mods(0,0,0);
        var heavy=new Heap.Mods(100,9000,100);
        var low=Heap.advise(8192,1280,"integrated",heavy,false);
        check(low.heap()==4864&&low.pressure()&&low.availableBudget()<512,"low memory warning leaves baseline alone");
        long base=Heap.advise(32768,24576,"dedicated",vanilla,false).heap();
        check(base==3072,"vanilla");
        check(Heap.advise(32768,24576,"dedicated",heavy,false).heap()==9472,"enabled assets");
        var safe=Heap.advise(16384,12500,"dedicated",heavy,false);
        var stalled=Heap.advise(16384,12500,"dedicated",heavy,true);
        check(stalled.availableBudget()<safe.availableBudget()&&stalled.heap()==safe.heap(),"pressure only changes warnings");
        check(Heap.advise(4096,4096,"integrated",heavy,false).heap()==1024,"shared graphics reserve");
        check(Heap.peak("800M->123M 2G->128M 1024K->10K")==2048,"GC units");
        var log=root.resolve("miko-heap.log");
        var older=root.resolve("miko-heap.log.0");
        var newer=root.resolve("miko-heap.log.1");
        java.nio.file.Files.writeString(older,"[0.02s] Using G1\n1G->100M");
        java.nio.file.Files.setLastModifiedTime(older,java.nio.file.attribute.FileTime.fromMillis(1000000));
        java.nio.file.Files.writeString(newer,"[0.01s] Using Shenandoah\n3G->1G");
        java.nio.file.Files.writeString(log,"[0.01s] Using Shenandoah\n2G->1G");
        check(Heap.recentPeaks(log).equals(java.util.List.of(1024L,3072L,2048L)),"three distinct sessions");
        java.nio.file.Files.writeString(log,"[95.4s] GC(321) 4G->1G");
        check(Heap.recentPeaks(log).equals(java.util.List.of(1024L,4096L)),"size rotation stays in one session");
        for(long ram:new long[]{4096,8192,16384,32768,65536,131072}) {
            var baseline=Heap.advise(ram,ram,"unknown",heavy,false).heap();
            for(long free=0;free<=ram;free+=128) {
                var a=Heap.advise(ram,free,"unknown",heavy,false);
                check(a.heap()%256==0&&a.heap()>=512&&a.heap()<=32768,"heap bounds");
                check(a.heap()<=Math.max(512,a.limit()),"reserve");
                check(a.heap()==baseline,"free RAM changed the suggestion");
            }
        }
        System.out.println("PASS: stable heap under pressure, GPU, mods, history and budget bounds");
    }
}
