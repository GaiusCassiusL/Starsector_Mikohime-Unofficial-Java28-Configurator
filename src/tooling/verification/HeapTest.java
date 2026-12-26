class HeapTest {
    static void check(boolean value,String what) {
        if(!value) throw new AssertionError(what);
    }
    public static void main(String[] args) throws Exception {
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
        var low=Heap.advise(8192,1280,"integrated",heavy,12000,false);
        check(low.heap()==512&&low.pressure()&&low.budget()<512,"low memory warning");
        long base=Heap.advise(32768,24576,"dedicated",vanilla,0,false).heap();
        check(base==3072,"vanilla");
        check(Heap.advise(32768,24576,"dedicated",heavy,0,false).heap()>base,"enabled assets");
        check(Heap.advise(32768,24576,"dedicated",vanilla,4096,false).heap()==5120,"history");
        long safe=Heap.advise(16384,6144,"dedicated",heavy,0,false).heap();
        check(Heap.advise(16384,6144,"integrated",heavy,0,false).heap()<safe,"shared graphics");
        check(Heap.advise(16384,6144,"dedicated",heavy,0,true).heap()<safe,"pressure");
        check(Heap.peak("800M->123M 2G->128M 1024K->10K")==2048,"GC units");
        for(long ram:new long[]{4096,8192,16384,32768,65536,131072}) {
            for(long free=0;free<=ram;free+=128) {
                var a=Heap.advise(ram,free,"unknown",heavy,49000,false);
                check(a.heap()%256==0&&a.heap()>=512&&a.heap()<=32768,"heap bounds");
                check(a.heap()<=Math.max(512,a.budget()),"reserve");
            }
        }
        System.out.println("PASS: memory pressure, GPU, mods, history and budget bounds");
    }
}
