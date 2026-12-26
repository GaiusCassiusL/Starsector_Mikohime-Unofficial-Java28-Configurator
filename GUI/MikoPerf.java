import java.util.Arrays;
import java.util.Locale;

// One fresh VM per sample. A step does the same work irrespective of the
// collector, elapsed time or heap occupancy. Only java.base is required.
public final class MikoPerf {
    private static final byte[][] retained = new byte[2048][];
    private static final byte[][] transientObjects = new byte[512][];
    private static int state = 42, cursor;

    private static void step() {
        int value = state;
        for (int i = 0; i < transientObjects.length; i++) {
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
        long warmup = System.nanoTime();
        do { step(); } while (System.nanoTime() - warmup < 1_250_000_000L);
        System.out.println("MIKO_BEGIN");
        long start = System.nanoTime(), last = start;
        int count = 0;
        do {
            step();
            long now = System.nanoTime();
            samples[count++] = now - last;
            last = now;
        } while (last - start < 3_500_000_000L && count < samples.length);
        System.out.println("MIKO_END");
        if (count < 100) throw new IllegalStateException("Too few samples. Close other programs and retry.");
        Arrays.sort(samples, 0, count);
        System.out.printf(Locale.ROOT, "MIKO_RESULT %d %d %d %d%n",
                count, last - start, samples[(count * 99 - 1) / 100], samples[count - 1]);
    }
}
