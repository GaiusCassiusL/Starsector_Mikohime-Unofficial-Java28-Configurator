import java.util.Arrays;
import java.util.Locale;

// One fresh VM per sample. A step does the same work irrespective of the
// collector, elapsed time or heap occupancy. Management modules are optional.
public final class MikoPerf {
    private static final byte[][] retained = new byte[2048][];
    private static final byte[][] transientObjects = new byte[512][];
    private static int state = 42, cursor;

    // Unlike retained buffers, these temporaries stay local, so an optimizing
    // compiler may eliminate them. Keep the result observable in the next step.
    private static int localWork(int value) {
        int[] scratch = new int[96];
        scratch[2] = Integer.rotateLeft(value, 7);
        scratch[81] = value ^ 0x13a5;
        return scratch[2] + scratch[81];
    }

    // Isolate optional references so a trimmed java.base runtime still works.
    private static final class Counters {
        static long allocated() {
            try {
                var bean = (com.sun.management.ThreadMXBean)java.lang.management.ManagementFactory.getThreadMXBean();
                return bean.isThreadAllocatedMemoryEnabled() ? bean.getThreadAllocatedBytes(Thread.currentThread().getId()) : -1;
            } catch (LinkageError | RuntimeException unavailable) { return -1; }
        }
        static long compilation() {
            try {
                var bean = java.lang.management.ManagementFactory.getCompilationMXBean();
                return bean != null && bean.isCompilationTimeMonitoringSupported() ? bean.getTotalCompilationTime() : -1;
            } catch (LinkageError | RuntimeException unavailable) { return -1; }
        }
    }

    private static void step() {
        int value = state;
        for (int i = 0; i < transientObjects.length; i++) {
            value = localWork(value);
            // Mix small temporary objects and CPU work with larger buffers
            // retained across collections. Touch each page of the buffers.
            for (int j = 0; j < 256; j++)
                value = (value * 1664525 + 1013904223) ^ (value >>> 11);
            byte[] object = new byte[128 + (i & 7) * 128];
            object[0] = (byte)value;
            transientObjects[i] = object;
            if ((i & 63) == 0) {
                byte[] buffer = new byte[40960];
                for (int p = 0; p < buffer.length; p += 4096) buffer[p] = (byte)value;
                retained[cursor++ & 2047] = buffer;
            }
        }
        state = value;
    }

    public static void main(String[] args) {
        if (Runtime.version().feature() != Integer.parseInt(args[0]))
            throw new IllegalArgumentException("Java version changed. Rescan the game.");
        long[] samples = new long[65536];
        Runtime runtime = Runtime.getRuntime();
        Counters.allocated();
        Counters.compilation();
        // Warm up before taking counter baselines. The GUI uses MIKO_BEGIN to exclude startup pauses.
        long warmup = System.nanoTime();
        do { step(); } while (System.nanoTime() - warmup < 1_250_000_000L);
        long compiled = Counters.compilation(), allocated = Counters.allocated(), high = 0;
        System.out.println("MIKO_BEGIN");
        long start = System.nanoTime(), last = start;
        int count = 0;
        do {
            step();
            if ((count & 31) == 0) high = Math.max(high, runtime.totalMemory() - runtime.freeMemory());
            long now = System.nanoTime();
            samples[count++] = now - last;
            last = now;
        } while (last - start < 3_500_000_000L && count < samples.length);
        System.out.println("MIKO_END");
        long finalBytes = Counters.allocated(), finalTime = Counters.compilation();
        if (count < 100) throw new IllegalStateException("Too few samples. Close other programs and retry.");
        Arrays.sort(samples, 0, count);
        System.out.println(String.format(Locale.ROOT, "MIKO_RESULT %d %d %d %d",
                count, last - start, samples[(count * 99 - 1) / 100], samples[count - 1]));
        System.out.println(String.format(Locale.ROOT, "MIKO_METRICS %d %d %d %d",
                samples[(count * 999 - 1) / 1000],
                allocated < 0 || finalBytes < allocated ? -1 : finalBytes - allocated,
                high, compiled < 0 || finalTime < compiled ? -1 : finalTime - compiled));
    }
}
