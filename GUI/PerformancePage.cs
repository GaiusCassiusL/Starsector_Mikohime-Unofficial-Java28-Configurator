internal partial class Mikohime
{
    void Performance()
    {
        Header("Performance", "Set the game’s FPS limit and tune Java performance.");
        // The compatibility profile can use any supported runtime, including Java 28.
        // Choose controls from the active profile rather than the version number alone.
        if (modern)
        {
            var box = Card("Garbage collector", "Shenandoah is the Java 28 default. If your runtime does not support it, choose G1.");
            CollectorChoice(box, new[] { "g1", "zgc", "shenandoah" }, new[] { "G1", "ZGC   •   Experimental", "Shenandoah   •   Recommended" });
        }
        else if (compatibility)
        {
            var box = Card("Garbage collector", "Choose the JDK default for maximum compatibility. Review checks whether this runtime accepts your selection.");
            CollectorChoice(box, new[] { "default", "g1", "zgc", "shenandoah" }, new[] { "JDK default", "G1", "ZGC", "Shenandoah" });
        }
        else
            Card("Java preset", "Enable the compatibility profile in Java & memory to choose a collector.");
        FrameControls();
        var cpu = Card("CPU & system memory", scan.Get("LogicalProcessorCount", "Unknown") + " logical processors detected.");
        Toggle(cpu, "Low-core mode", "LOW_CORE", true, true);
        Toggle(cpu, "Older CPU compatibility   •   disable AVX", "OLD_CPU", Tx("LOW_CORE") == "1");
        Toggle(cpu, "Windows large pages", "LARGE_PAGES", scan.Get("LargePagesPrivilegeStatus").StartsWith("Assigned"));
        Text(cpu, "Lock pages in memory privilege    /    " + scan.Get("LargePagesPrivilegeStatus", "Unknown"), 13, soft, false, 6);
        JvmFlagControls();
    }
}
